using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AiCad.Ai
{
    /// <summary>AI가 부를 수 있는 도구 하나</summary>
    public sealed class ToolDef
    {
        public string Name;
        public string Description;
        public Dictionary<string, object> Schema;   // JSON Schema (type: object)
    }

    public sealed class ToolCall
    {
        public string Id;
        public string Name;
        public Dictionary<string, object> Args = new Dictionary<string, object>();
    }

    /// <summary>대화 한 줄. 회사마다 형식이 달라서, 여기서는 공통 형식으로 들고 있다가 보낼 때 바꾼다.</summary>
    public sealed class ChatMessage
    {
        public string Role;                 // user | assistant | tool
        public string Text;                 // user/assistant 글, tool 결과
        public List<ToolCall> Calls = new List<ToolCall>();   // assistant가 부른 도구
        public string ToolCallId;           // tool 결과가 어떤 호출에 대한 것인지
        public string ToolName;

        public static ChatMessage User(string text) => new ChatMessage { Role = "user", Text = text };
        public static ChatMessage ToolResult(ToolCall c, string result) => new ChatMessage { Role = "tool", Text = result, ToolCallId = c.Id, ToolName = c.Name };
    }

    public sealed class AiReply
    {
        public string Text = "";
        public List<ToolCall> Calls = new List<ToolCall>();
        public string StopReason;
        /// <summary>InputTokens = 캐시에 없던 입력, CacheRead = 캐시에서 싸게 읽은 입력, CacheWrite = 이번에 캐시에 저장한 입력</summary>
        public int InputTokens, OutputTokens, CacheRead, CacheWrite, CacheWrite1h;   // CacheWrite1h ⊂ CacheWrite
    }

    /// <summary>
    /// 시스템 안내문. Static(작도 규칙·일하는 방식)은 매번 같아서 캐시해 두고 싸게 다시 읽고,
    /// Dynamic(지금 도면의 가구 목록)만 매번 새로 보낸다.
    /// </summary>
    public sealed class SystemPrompt
    {
        public string Static = "";
        public string Dynamic = "";
        public SystemPrompt() { }
        public SystemPrompt(string stat, string dyn = "") { Static = stat ?? ""; Dynamic = dyn ?? ""; }
        public string Combined => string.IsNullOrEmpty(Dynamic) ? Static : Static + "\n\n" + Dynamic;
    }

    /// <summary>요청 한 번(사용자 글 하나)에 쓴 토큰 합계</summary>
    public sealed class Usage
    {
        public int Input, Output, CacheRead, CacheWrite, CacheWrite1h, Calls;
        public void Add(AiReply r) { Input += r.InputTokens; Output += r.OutputTokens; CacheRead += r.CacheRead; CacheWrite += r.CacheWrite; CacheWrite1h += r.CacheWrite1h; Calls++; }
        public void Add(Usage u) { Input += u.Input; Output += u.Output; CacheRead += u.CacheRead; CacheWrite += u.CacheWrite; CacheWrite1h += u.CacheWrite1h; Calls += u.Calls; }
    }

    /// <summary>AI 회사 연결 (Claude, OpenAI …)</summary>
    public interface IAiProvider
    {
        string DisplayName { get; }
        string Model { get; }
        Task<AiReply> SendAsync(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools, CancellationToken ct);
    }

    /// <summary>사용자에게 보여줄 AI 연결 오류 (한글)</summary>
    public sealed class AiError : Exception
    {
        public AiError(string message) : base(message) { }
    }

    internal static class Http
    {
        private static HttpClient client;

        public static HttpClient Client
        {
            get
            {
                if (client != null) return client;
#if NETFRAMEWORK
                // .NET Framework 4.8 (AutoCAD 2023·2024): TLS 1.2를 켜야 AI 서버에 연결된다
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
                client = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
                return client;
            }
        }

        /// <summary>HTTP 상태 코드를 사람이 알아볼 수 있는 한글 오류로</summary>
        public static AiError Error(string who, int status, string body)
        {
            string detail = "";
            try
            {
                if (MiniJson.Parse(body) is Dictionary<string, object> d && d.TryGetValue("error", out object e))
                    detail = e is Dictionary<string, object> ed && ed.TryGetValue("message", out object m) ? Convert.ToString(m) : Convert.ToString(e);
            }
            catch (FormatException) { detail = body.Length > 300 ? body.Substring(0, 300) : body; }
            string head;
            switch (status)
            {
                case 400: head = "요청 형식 오류"; break;
                case 401: head = "API 키가 올바르지 않습니다. 설정에서 키를 확인하세요"; break;
                case 403: head = "이 API 키로는 사용할 수 없는 기능이나 모델입니다"; break;
                case 404: head = "모델 이름을 찾을 수 없습니다. 설정의 모델 이름을 확인하세요"; break;
                case 429: head = "사용량 한도나 요청 속도 제한에 걸렸습니다. 잠시 후 다시 시도하거나 결제·한도를 확인하세요"; break;
                case 500: case 502: case 503: case 529: head = "AI 서버가 일시적으로 응답하지 않습니다. 잠시 후 다시 시도하세요"; break;
                default: head = $"오류 (HTTP {status})"; break;
            }
            return new AiError($"[{who}] {head}" + (string.IsNullOrEmpty(detail) ? "" : $"\n  자세히: {detail}"));
        }
    }
}
