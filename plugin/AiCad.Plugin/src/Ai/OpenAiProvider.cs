using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AiCad.Ai
{
    /// <summary>
    /// OpenAI — Responses API (/v1/responses). 최신 모델은 도구 호출에 Responses API가 필요하다.
    /// 도구 호출: output의 function_call → 다음 요청 input에 function_call + function_call_output
    /// </summary>
    public sealed class OpenAiProvider : IAiProvider
    {
        public const string DefaultModel = "gpt-5.5";
        public string BaseUrl = "https://api.openai.com";
        private readonly string apiKey;

        public OpenAiProvider(string apiKey, string model)
        {
            this.apiKey = apiKey;
            Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        }

        public string DisplayName => "OpenAI";
        public string Model { get; }

        public static List<object> ToInput(IList<ChatMessage> history)
        {
            var input = new List<object>();
            foreach (var m in history)
            {
                if (m.Role == "user")
                    input.Add(new Dictionary<string, object> { { "role", "user" }, { "content", m.Text ?? "" } });
                else if (m.Role == "assistant")
                {
                    if (!string.IsNullOrEmpty(m.Text))
                        input.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", m.Text } });
                    foreach (var c in m.Calls)
                        input.Add(new Dictionary<string, object>
                        {
                            { "type", "function_call" }, { "call_id", c.Id }, { "name", c.Name }, { "arguments", MiniJson.Serialize(c.Args) },
                        });
                }
                else if (m.Role == "tool")
                    input.Add(new Dictionary<string, object> { { "type", "function_call_output" }, { "call_id", m.ToolCallId }, { "output", m.Text ?? "" } });
            }
            return input;
        }

        /// <summary>OpenAI는 앞부분이 같으면 자동으로 캐시한다 → 고정 안내문을 앞에, 바뀌는 가구 목록을 뒤에 둔다</summary>
        public Dictionary<string, object> BuildRequest(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools)
        {
            var req = new Dictionary<string, object>
            {
                { "model", Model },
                { "instructions", system.Combined },
                { "input", ToInput(history) },
                { "max_output_tokens", 2048 },
            };
            // 도구가 없으면(연결 테스트 등) tools 항목을 아예 보내지 않는다
            if (tools.Count > 0) req["tools"] = tools.Select(t => (object)new Dictionary<string, object>
                    { { "type", "function" }, { "name", t.Name }, { "description", t.Description }, { "parameters", t.Schema } }).ToList();
            return req;
        }

        public static AiReply ParseResponse(string body)
        {
            var d = MiniJson.Parse(body) as Dictionary<string, object> ?? throw new AiError("[OpenAI] 응답을 읽을 수 없습니다");
            var r = new AiReply { StopReason = d.TryGetValue("status", out object st) ? Convert.ToString(st, CultureInfo.InvariantCulture) : null };
            var text = new StringBuilder();
            if (d.TryGetValue("output", out object oo) && oo is List<object> items)
            {
                foreach (var it in items.OfType<Dictionary<string, object>>())
                {
                    string type = it.TryGetValue("type", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture) : "";
                    if (type == "message" && it.TryGetValue("content", out object co) && co is List<object> parts)
                    {
                        foreach (var p in parts.OfType<Dictionary<string, object>>())
                            if (p.TryGetValue("type", out object pt) && Convert.ToString(pt) == "output_text" && p.TryGetValue("text", out object tx))
                                text.Append(Convert.ToString(tx, CultureInfo.InvariantCulture));
                    }
                    else if (type == "function_call")
                    {
                        string argsJson = it.TryGetValue("arguments", out object a) ? Convert.ToString(a, CultureInfo.InvariantCulture) : "{}";
                        Dictionary<string, object> args;
                        try { args = MiniJson.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
                        catch (FormatException) { args = new Dictionary<string, object> { { "_parse_error", argsJson } }; }
                        r.Calls.Add(new ToolCall
                        {
                            Id = Convert.ToString(it.TryGetValue("call_id", out object cid) ? cid : it["id"], CultureInfo.InvariantCulture),
                            Name = Convert.ToString(it["name"], CultureInfo.InvariantCulture),
                            Args = args,
                        });
                    }
                }
            }
            r.Text = text.ToString();
            if (d.TryGetValue("usage", out object u) && u is Dictionary<string, object> ud)
            {
                int input = ud.TryGetValue("input_tokens", out object i) && i != null ? (int)Convert.ToDouble(i) : 0;
                int cached = ud.TryGetValue("input_tokens_details", out object det) && det is Dictionary<string, object> dd &&
                             dd.TryGetValue("cached_tokens", out object ct) && ct != null ? (int)Convert.ToDouble(ct) : 0;
                r.InputTokens = Math.Max(0, input - cached);   // OpenAI의 input_tokens는 캐시분 포함
                r.CacheRead = cached;
                if (ud.TryGetValue("output_tokens", out object o) && o != null) r.OutputTokens = (int)Convert.ToDouble(o);
            }
            if (r.StopReason == "incomplete" && r.Calls.Count == 0 && r.Text.Length == 0)
                throw new AiError("[OpenAI] 응답이 중간에 끊겼습니다 (출력 길이 한도). 요청을 나눠서 다시 시도하세요");
            return r;
        }

        public async Task<AiReply> SendAsync(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(apiKey)) throw new AiError("[OpenAI] API 키가 없습니다. 설정에서 OpenAI API 키를 넣어 주세요");
            var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl.TrimEnd('/') + "/v1/responses")
            {
                Content = new StringContent(MiniJson.Serialize(BuildRequest(system, history, tools)), Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("Authorization", "Bearer " + apiKey.Trim());
            HttpResponseMessage res;
            try { res = await Http.Client.SendAsync(req, ct).ConfigureAwait(false); }
            catch (HttpRequestException ex) { throw new AiError("[OpenAI] 서버에 연결하지 못했습니다. 인터넷 연결이나 회사 방화벽을 확인하세요\n  자세히: " + ex.Message); }
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) throw Http.Error("OpenAI", (int)res.StatusCode, body);
            return ParseResponse(body);
        }
    }
}
