using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AiCad.Engine;

namespace AiCad.Ai
{
    /// <summary>
    /// 대화 진행: 사용자 글 → AI → (도구 실행 → AI)… → 최종 답.
    /// AutoCAD 플러그인과 시험 프로그램이 같이 쓴다 (AutoCAD에 의존하지 않음).
    /// </summary>
    public sealed class Assistant
    {
        public const int MaxSteps = 12;

        public IAiProvider Provider;
        public readonly DrawingTools Tools;
        public readonly List<ChatMessage> History = new List<ChatMessage>();
        public int InputTokens, OutputTokens;

        /// <summary>화면에 보여줄 진행 상황: (종류, 내용). 종류: assistant | tool | error</summary>
        public Action<string, string> OnEvent;

        public Assistant(IAiProvider provider, DrawingTools tools)
        {
            Provider = provider;
            Tools = tools;
        }

        public void Reset() => History.Clear();

        public string SystemPrompt()
        {
            var R = Tools.Rules;
            var sb = new StringBuilder();
            sb.Append("너는 'MOA CAD AI 도우미'다. 오토캐드 안에서 일하는 가구 제작 도면 도우미다. 사용자는 붙박이장·여닫이장 같은 가구 도면을 그리는 실무자다.\n\n");
            sb.Append("## 일하는 방식\n");
            sb.Append("- 도면은 반드시 도구로만 바꾼다. 좌표나 치수를 직접 계산해서 말하지 말고, 가구 사양 값만 정해서 도구에 넘긴다. 치수 계산과 작도 규칙은 도면 엔진이 처리한다.\n");
            sb.Append("- 벽 사이 폭, 높이, 깊이, 통 수처럼 꼭 필요한 값이 빠졌으면 추측하지 말고 짧게 물어본다. 기본값이 있는 항목은 물어보지 않고 기본값을 쓴다.\n");
            sb.Append("- 기존 가구를 고칠 때는 list_furniture로 현재 사양을 먼저 확인하고 update_furniture를 쓴다.\n");
            sb.Append("- 도구가 ok:false를 돌려주면 도면은 바뀌지 않은 것이다. 오류를 읽고 값을 고쳐 다시 시도하거나 사용자에게 물어본다.\n");
            sb.Append("- 가구를 지우는 건 사용자가 분명히 원할 때만 한다.\n");
            sb.Append("- 단위는 mm. 답은 한국어로 짧게: 무엇을 바꿨는지, 계산된 주요 치수(통 폭, 하부장·상부장 높이 등), 확인이 필요한 점.\n");
            sb.Append("- 답은 채팅 말풍선에 그대로 보인다. 마크다운 기호(**, #, 표)를 쓰지 말고 짧은 문장과 '- ' 목록만 쓴다. 재단표 전체는 패널의 [재단표] 버튼으로 볼 수 있다고 안내한다.\n");
            sb.Append("- 도면에 반영된 변경은 패널의 [되돌리기] 버튼으로 취소할 수 있다고 필요할 때 알려준다.\n\n");
            sb.Append("## 이 사무소의 작도 규칙 (엔진이 자동 적용)\n");
            sb.Append($"- 몸통 판 두께 {Num(R.N("material.panel_t"))}T, 도어 두께 {Num(R.N("door.thickness"))}T\n");
            sb.Append($"- 몸통만 바닥에서 {Num(R.N("clearance.carcass_floor"))} 띄움, 도어는 바닥 {Num(R.N("clearance.door_floor"))}·천장 {Num(R.N("clearance.door_ceiling"))} 띄움\n");
            sb.Append($"- 장 높이는 {Num(R.N("rounding.height_split_unit"))} 단위로 분절, EQ 가로 분할은 정수로 나누고 나머지는 한 칸에 몰기\n");
            sb.Append($"- 서랍은 도어 위 손 넣는 공간 {Num(R.N("drawer.hand_space"))} + 몸통 두께 선반, 서랍 양옆 마감재 {Num(R.N("drawer.side_filler"))}\n");
            sb.Append("- 상하 분절 경계는 판 2장, 장 한통 높이 치수는 바닥판·천판 포함\n\n");
            sb.Append("## 지금 도면의 가구 목록\n");
            sb.Append(Tools.Project.Furniture.Count == 0 ? "(아직 없음)\n" : MiniJson.Serialize(Tools.Project.ToDict()) + "\n");
            return sb.ToString();
        }

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>사용자 글 하나를 처리한다. 도면이 바뀌었으면 true.</summary>
        public async Task<bool> RunAsync(string userText, CancellationToken ct)
        {
            bool anyChange = false;
            int start = History.Count;
            History.Add(ChatMessage.User(userText));
            try
            {
                for (int step = 0; step < MaxSteps; step++)
                {
                    ct.ThrowIfCancellationRequested();
                    var reply = await Provider.SendAsync(SystemPrompt(), History, Tools.Definitions(), ct);
                    InputTokens += reply.InputTokens; OutputTokens += reply.OutputTokens;
                    History.Add(new ChatMessage { Role = "assistant", Text = reply.Text, Calls = reply.Calls });
                    if (!string.IsNullOrWhiteSpace(reply.Text)) OnEvent?.Invoke("assistant", reply.Text.Trim());
                    if (reply.Calls.Count == 0) return anyChange;

                    foreach (var call in reply.Calls)
                    {
                        OnEvent?.Invoke("tool", Describe(call));
                        string result = Tools.Execute(call, out bool changed);
                        anyChange |= changed;
                        if (result.Contains("\"ok\":false")) OnEvent?.Invoke("tool", "   ↳ 반영 안 됨: " + FirstError(result));
                        History.Add(ChatMessage.ToolResult(call, result));
                    }
                }
                OnEvent?.Invoke("error", $"AI가 {MaxSteps}번 넘게 도구를 불러서 멈췄습니다. 요청을 조금 더 구체적으로 해 주세요.");
                return anyChange;
            }
            catch (Exception)
            {
                // AI 연결 오류·취소: 짝이 맞지 않는 대화가 남지 않도록 이번 요청을 대화 기록에서 뺀다
                // (도면에 이미 반영된 변경은 그대로 두고, 되돌리기로 취소할 수 있다)
                if (!anyChange) History.RemoveRange(start, History.Count - start);
                else TrimDangling();
                throw;
            }
        }

        /// <summary>마지막 assistant의 도구 호출에 결과가 없으면 지운다 (다음 요청이 거절되지 않게)</summary>
        private void TrimDangling()
        {
            while (History.Count > 0)
            {
                var last = History[History.Count - 1];
                if (last.Role == "assistant" && last.Calls.Count > 0) { History.RemoveAt(History.Count - 1); continue; }
                break;
            }
            if (History.Count > 0 && History[History.Count - 1].Role == "user") History.RemoveAt(History.Count - 1);
        }

        private static string FirstError(string json)
        {
            try
            {
                if (MiniJson.Parse(json) is Dictionary<string, object> d && d.TryGetValue("errors", out object e) && e is List<object> l && l.Count > 0)
                    return Convert.ToString(l[0], CultureInfo.InvariantCulture);
            }
            catch (FormatException) { }
            return "";
        }

        /// <summary>입력 항목 이름을 한글 설명으로 (shelves_per_section → 이동선반 개수)</summary>
        private static string LabelOf(string key)
        {
            foreach (var ft in FurnitureTypes.All.Values)
                if (ft.Params.TryGetValue(key, out Param p))
                    return p.Label;
            return key == "id" ? "이름" : key;
        }

        private static string ValueText(object v)
        {
            if (v == null) return "없앰";
            if (v is double d) return d.ToString("#,##0.###", CultureInfo.InvariantCulture);
            if (v is string s) return s;
            return MiniJson.Serialize(v);
        }

        public static string Describe(ToolCall c)
        {
            string id = c.Args.TryGetValue("id", out object v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            switch (c.Name)
            {
                case "list_furniture": return "› 가구 목록 확인";
                case "update_furniture":
                    string ch = c.Args.TryGetValue("changes", out object co) && co is Dictionary<string, object> cd
                        ? string.Join(", ", cd.Select(kv => $"{LabelOf(kv.Key)} → {ValueText(kv.Value)}")) : "";
                    return $"› {id} 수정: {ch}";
                case "remove_furniture": return $"› {id} 삭제";
                case "get_cutlist": return "› 재단표 확인" + (id.Length > 0 ? $": {id}" : "");
                case "get_selection": return "› 도면에서 선택한 가구 확인";
            }
            if (c.Name.StartsWith("add_", StringComparison.Ordinal) && FurnitureTypes.All.TryGetValue(c.Name.Substring(4), out IFurnitureType ft))
            {
                string size = c.Args.TryGetValue("wall_w", out object w) ? $" (폭 {ValueText(w)}" + (c.Args.TryGetValue("cabinets", out object n) ? $", {ValueText(n)}통)" : ")") : "";
                return $"› {ft.Label} 추가: {id}{size}";
            }
            return "› " + c.Name;
        }
    }
}
