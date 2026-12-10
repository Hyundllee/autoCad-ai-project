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
    /// <summary>Anthropic Claude — Messages API (도구 호출: tool_use / tool_result)</summary>
    public sealed class ClaudeProvider : IAiProvider
    {
        public const string DefaultModel = "claude-sonnet-5-5";
        public string BaseUrl = "https://api.anthropic.com";
        private readonly string apiKey;

        public ClaudeProvider(string apiKey, string model)
        {
            this.apiKey = apiKey;
            Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        }

        public string DisplayName => "Claude";
        public string Model { get; }

        /// <summary>공통 대화 → Claude messages. 연속된 도구 결과는 user 메시지 하나로 묶는다.</summary>
        public static List<object> ToMessages(IList<ChatMessage> history)
        {
            var msgs = new List<object>();
            List<object> pendingResults = null;
            void Flush()
            {
                if (pendingResults == null) return;
                msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", pendingResults } });
                pendingResults = null;
            }
            foreach (var m in history)
            {
                if (m.Role == "tool")
                {
                    if (pendingResults == null) pendingResults = new List<object>();
                    pendingResults.Add(new Dictionary<string, object> { { "type", "tool_result" }, { "tool_use_id", m.ToolCallId }, { "content", m.Text ?? "" } });
                    continue;
                }
                if (m.Role == "user" && pendingResults != null)
                {
                    // 한 번에 끝낸 뒤의 다음 질문: 도구 결과와 새 질문을 한 user 메시지에 (역할이 번갈아 나오도록)
                    pendingResults.Add(new Dictionary<string, object> { { "type", "text" }, { "text", m.Text ?? "" } });
                    Flush();
                    continue;
                }
                Flush();
                if (m.Role == "user")
                {
                    msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", m.Text ?? "" } });
                }
                else
                {
                    var blocks = new List<object>();
                    if (!string.IsNullOrEmpty(m.Text)) blocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", m.Text } });
                    foreach (var c in m.Calls)
                        blocks.Add(new Dictionary<string, object> { { "type", "tool_use" }, { "id", c.Id }, { "name", c.Name }, { "input", c.Args } });
                    if (blocks.Count == 0) blocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", "(빈 응답)" } });
                    msgs.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", blocks } });
                }
            }
            Flush();
            return msgs;
        }

        /// <summary>캐시 유지 시간: 도구 설명·고정 안내문은 1시간(쉬었다 와도 다시 저장하지 않게), 대화는 5분</summary>
        public bool LongCache = true;

        private static Dictionary<string, object> Ephemeral() => new Dictionary<string, object> { { "type", "ephemeral" } };
        private Dictionary<string, object> EphemeralLong()
            => LongCache ? new Dictionary<string, object> { { "type", "ephemeral" }, { "ttl", "1h" } } : Ephemeral();

        /// <summary>
        /// 프롬프트 캐싱: 도구 설명 → 고정 안내문 → 대화 순서로 캐시 표시를 붙인다 (최대 3곳).
        /// 같은 앞부분은 다음 요청에서 기본 입력 가격의 일부만 내고 다시 읽는다.
        /// </summary>
        public Dictionary<string, object> BuildRequest(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools)
        {
            var sys = new List<object>
            {
                new Dictionary<string, object> { { "type", "text" }, { "text", system.Static }, { "cache_control", EphemeralLong() } },
            };
            if (!string.IsNullOrEmpty(system.Dynamic))
                sys.Add(new Dictionary<string, object> { { "type", "text" }, { "text", system.Dynamic } });

            var msgs = ToMessages(history);
            // 마지막 메시지에 캐시 표시: 도구를 여러 번 주고받을 때 앞 대화를 싸게 다시 읽는다
            if (msgs.Count > 0 && msgs[msgs.Count - 1] is Dictionary<string, object> last)
            {
                if (last["content"] is string text)
                    last["content"] = new List<object> { new Dictionary<string, object> { { "type", "text" }, { "text", text }, { "cache_control", Ephemeral() } } };
                else if (last["content"] is List<object> blocks && blocks.Count > 0 && blocks[blocks.Count - 1] is Dictionary<string, object> lb)
                    lb["cache_control"] = Ephemeral();
            }

            var req = new Dictionary<string, object>
            {
                { "model", Model },
                { "max_tokens", 1024 },   // 답은 짧게 (출력은 입력보다 5배 비쌈)
                { "system", sys },
                { "messages", msgs },
            };
            // 도구가 없으면(연결 테스트 등) tools 항목을 아예 보내지 않는다
            if (tools.Count > 0)
            {
                var list = tools.Select(t => (object)new Dictionary<string, object>
                    { { "name", t.Name }, { "description", t.Description }, { "input_schema", t.Schema } }).ToList();
                ((Dictionary<string, object>)list[list.Count - 1])["cache_control"] = EphemeralLong();
                req["tools"] = list;
            }
            return req;
        }

        public static AiReply ParseResponse(string body)
        {
            var d = MiniJson.Parse(body) as Dictionary<string, object> ?? throw new AiError("[Claude] 응답을 읽을 수 없습니다");
            var r = new AiReply { StopReason = d.TryGetValue("stop_reason", out object sr) ? Convert.ToString(sr, CultureInfo.InvariantCulture) : null };
            var text = new StringBuilder();
            if (d.TryGetValue("content", out object co) && co is List<object> blocks)
            {
                foreach (var b in blocks.OfType<Dictionary<string, object>>())
                {
                    string type = b.TryGetValue("type", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture) : "";
                    if (type == "text" && b.TryGetValue("text", out object tx)) text.Append(Convert.ToString(tx, CultureInfo.InvariantCulture));
                    else if (type == "tool_use")
                        r.Calls.Add(new ToolCall
                        {
                            Id = Convert.ToString(b["id"], CultureInfo.InvariantCulture),
                            Name = Convert.ToString(b["name"], CultureInfo.InvariantCulture),
                            Args = b.TryGetValue("input", out object inp) && inp is Dictionary<string, object> args ? args : new Dictionary<string, object>(),
                        });
                }
            }
            r.Text = text.ToString();
            if (d.TryGetValue("usage", out object u) && u is Dictionary<string, object> ud)
            {
                if (ud.TryGetValue("input_tokens", out object it) && it != null) r.InputTokens = (int)Convert.ToDouble(it);
                if (ud.TryGetValue("output_tokens", out object ot) && ot != null) r.OutputTokens = (int)Convert.ToDouble(ot);
                if (ud.TryGetValue("cache_read_input_tokens", out object cr) && cr != null) r.CacheRead = (int)Convert.ToDouble(cr);
                if (ud.TryGetValue("cache_creation_input_tokens", out object cw) && cw != null) r.CacheWrite = (int)Convert.ToDouble(cw);
                // 1시간 캐시 저장분은 단가가 다르다 (기본 입력의 2배, 5분은 1.25배)
                if (ud.TryGetValue("cache_creation", out object cc) && cc is Dictionary<string, object> ccd &&
                    ccd.TryGetValue("ephemeral_1h_input_tokens", out object h1) && h1 != null)
                    r.CacheWrite1h = (int)Convert.ToDouble(h1);
            }
            return r;
        }

        public async Task<AiReply> SendAsync(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(apiKey)) throw new AiError("[Claude] API 키가 없습니다. 설정에서 Anthropic API 키를 넣어 주세요");
            var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl.TrimEnd('/') + "/v1/messages")
            {
                Content = new StringContent(MiniJson.Serialize(BuildRequest(system, history, tools)), Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("x-api-key", apiKey.Trim());
            req.Headers.Add("anthropic-version", "2023-06-01");
            HttpResponseMessage res;
            try { res = await Http.Client.SendAsync(req, ct).ConfigureAwait(false); }
            catch (HttpRequestException ex) { throw new AiError("[Claude] 서버에 연결하지 못했습니다. 인터넷 연결이나 회사 방화벽을 확인하세요\n  자세히: " + ex.Message); }
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) throw Http.Error("Claude", (int)res.StatusCode, body);
            return ParseResponse(body);
        }
    }
}
