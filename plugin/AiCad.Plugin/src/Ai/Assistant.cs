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
        /// <summary>도면 수정이 모두 성공하면 두 번째 AI 호출 없이 끝낸다</summary>
        public bool FinishEarly = true;
        /// <summary>AI에게 보내는 최근 대화 수 (사용자 글 기준). 오래된 대화는 빼서 비용을 줄인다.</summary>
        public int MaxTurns = 6;

        public IAiProvider Provider;
        public readonly DrawingTools Tools;
        public readonly List<ChatMessage> History = new List<ChatMessage>();
        public int InputTokens, OutputTokens;
        /// <summary>마지막 요청에 쓴 토큰, 이 대화 전체에 쓴 토큰</summary>
        public Usage LastUsage = new Usage(), TotalUsage = new Usage();

        /// <summary>화면에 보여줄 진행 상황: (종류, 내용). 종류: assistant | tool | error</summary>
        public Action<string, string> OnEvent;

        public Assistant(IAiProvider provider, DrawingTools tools)
        {
            Provider = provider;
            Tools = tools;
        }

        public void Reset() => History.Clear();

        /// <summary>매번 같은 부분 (캐시됨): 역할, 일하는 방식, 작도 규칙</summary>
        public string StaticPrompt()
        {
            var R = Tools.Rules;
            var sb = new StringBuilder();
            sb.Append("너는 'MOA CAD AI 도우미'다. 오토캐드 안에서 가구 제작 도면(붙박이장·여닫이장·주방 하부장·상부장·키큰장·냉장고장·신발장·수납장 등)을 그리고 고치는 도우미다.\n\n");
            sb.Append("## 일하는 방식\n");
            sb.Append("- 도면은 도구로만 바꾼다. 좌표·치수를 직접 계산하지 말고 가구 사양 값만 정해서 넘긴다. 계산과 작도 규칙은 도면 엔진이 처리한다.\n");
            sb.Append("- 벽 사이 폭·높이·깊이·통 수처럼 꼭 필요한 값이 빠졌으면 추측하지 말고 짧게 묻는다. 기본값이 있는 항목은 묻지 않는다.\n");
            sb.Append("- 지금 도면의 가구 목록과 계산 결과는 아래 '지금 도면' 부분에 이미 있다. list_furniture는 사용자가 도면을 직접 바꿨다고 할 때만 부른다.\n");
            sb.Append("- 기존 가구는 update_furniture로 바꿀 항목만 넘긴다. 여러 가구를 바꿀 땐 도구를 한 번에 여러 개 불러도 된다.\n");
            sb.Append("- 도면을 바꾸는 도구(add_·update_furniture·remove_furniture)를 부를 때는 같은 응답에 사용자에게 보여줄 설명을 1~2줄로 함께 쓴다 (예: \"가구2 선반을 장마다 4개로 바꿀게요.\"). 도구가 모두 성공하면 그 설명이 그대로 보이고 계산된 치수는 도우미 화면이 따로 보여준다. 치수를 직접 계산해서 쓰지 않는다.\n");
            sb.Append("- 도구가 ok:false면 도면은 바뀌지 않은 것이다. 오류를 읽고 값을 고쳐 다시 하거나 사용자에게 묻는다.\n");
            sb.Append("- 가구 삭제는 사용자가 분명히 원할 때만.\n");
            sb.Append("- '여기', '이거'는 '가리킨 곳'이 있으면 그것을, 없으면 '지금 선택'을 본다. 부분 이름(도어 n, n번 통, 하부장 선반 n, 측판 등)으로 무엇을 가리키는지 판단하고, 답할 때 그 이름으로 말한다 (예: \"가구2 2번 통 하부장 선반 1\").\n");
            sb.Append("- 사양은 가구 전체 값(예: 장마다 선반 수)이라서 한 통·한 판만 따로 바꿀 수 없으면, 가구 전체에 적용된다고 짧게 알리고 그렇게 할지 묻는다.\n");
            sb.Append("- 답은 채팅 말풍선에 보인다. 한국어로 1~2줄, 꼭 필요할 때만 더. 마크다운 기호(**, #, 표) 없이 짧은 문장과 '- ' 목록만.\n");
            sb.Append("- 재단표 전체는 패널의 [재단표] 버튼, 취소는 [되돌리기] 버튼으로 할 수 있다고 필요할 때 안내한다.\n\n");
            sb.Append("## 작도 규칙 (엔진이 자동 적용)\n");
            sb.Append($"- 몸통 {Num(R.N("material.panel_t"))}T, 도어 {Num(R.N("door.thickness"))}T\n");
            sb.Append($"- 몸통만 바닥에서 {Num(R.N("clearance.carcass_floor"))} 띄움, 도어는 바닥 {Num(R.N("clearance.door_floor"))}·천장 {Num(R.N("clearance.door_ceiling"))}\n");
            sb.Append($"- 장 높이 {Num(R.N("rounding.height_split_unit"))} 단위 분절, 여닫이장 EQ 가로 분할 {Num(R.NOr("rounding.eq_width_unit", 1))} 단위 + 나머지 한 칸에\n");
            double wu = R.NOr("rounding.width_split_unit", 0);
            sb.Append(wu > 0 ? $"- 붙박이장 도어·통 폭은 {Num(wu)} 단위로 나눔 (칸끼리 차이 최대 {Num(wu)})\n" : "- 붙박이장 도어·통 폭은 소수점 그대로 똑같이 나눔\n");
            sb.Append($"- 양옆 마감재(휠라) 아래 끝: 정면도 {(R.NOr("filler.front_to_floor", 0) == 1 ? "바닥까지" : "도어 높이")}, 내부도 {(R.NOr("filler.interior_to_floor", 0) == 1 ? "바닥까지" : "도어 높이")}\n");
            sb.Append("- 이런 그리는 방식(폭 나누는 단위, 마감재 높이, 띄움 치수 등)을 바꿔 달라고 하면 set_rule로 바로 바꾼다. 규칙 목록에 정말 없는 것만 못 한다고 말한다.\n");
            sb.Append($"- 서랍: 손 넣는 공간 {Num(R.N("drawer.hand_space"))} + 몸통 두께 선반, 양옆 마감재 {Num(R.N("drawer.side_filler"))}\n");
            sb.Append("- 상하 분절 경계는 판 2장, 장 높이 치수는 바닥판·천판 포함\n");
            sb.Append("- 칸 목록 가구(주방 하부장·상부장, 키큰장, 신발장, 수납장, 모듈형): 사용자가 말한 칸을 왼쪽부터 modules에 그대로 넣는다 (w.445 2단 서랍장 → {kind:drawer, w:445, count:2}). " +
                      "칸 폭 합 + 양쪽 휠라 = 벽 사이 폭이어야 하고, 안 맞으면 엔진이 차이를 알려 준다. 맞는 종류가 없으면 modular_cabinet(범용)으로 그린다. '못 그린다'고 하기 전에 범용으로 표현할 수 있는지 먼저 본다. " +
                      "칸을 바꿀 때 update_furniture의 modules에는 바꾼 칸만이 아니라 전체 칸 목록을 다시 넣는다.\n");
            sb.Append("- 배치·치수 위치는 가구마다 정한다: 가로 폭 치수를 바닥 쪽에 → dim_side:'bottom' (기본 'top' = 천장 위). " +
                      "두 가구를 한 정면도에 (예: 상부장 + 하부장) → 나중 가구에 place_with:'먼저 그린 가구 id' (벽·TOP VIEW 공유, 높이 치수는 한 줄로 합침). " +
                      "예: '상부장 치수는 위, 하부장 치수는 바닥' → 하부장 dim_side:'bottom', 상부장 place_with:'하부장 id'·dim_side:'top'. 이런 요청을 못 한다고 하지 않는다.\n");
            sb.Append("- 모든 가구 공통: views(그릴 도면만: front/interior/top, 예: '평면도 빼줘' → ['front','interior']), notes(도면 메모: 자재·색상·시공 메모). " +
                      "칸 목록 가구: handle('bar' = 바 손잡이, 'none' = 찬넬·푸시), 칸 cooktop:true(쿡탑·인덕션 자리). " +
                      "현장명·고객·날짜 → set_drawing_info, '똑같은 장 하나 더'·'폭만 다르게' → copy_furniture.\n");
            sb.Append("- 서랍 안 속서랍 → 그 칸 inner:[{drawer:번호(위에서 1), h:높이}] (점선으로 그림). " +
                      "사양으로 표현할 수 없는 표시(점선·선·사각형·글자)는 그 가구 extras에 넣는다 (좌표: 왼쪽 벽 안쪽·바닥 기준 mm, 다시 그려도 남음). " +
                      "좁은 치수 글자(휠라 20 등)는 엔진이 자동으로 밖으로 뺀다. '못 한다'고 하기 전에 extras로 할 수 있는지 먼저 본다.\n");
            sb.Append("\n## 기억\n");
            sb.Append("- 사용자가 '기억해', '앞으로 항상', '다음에도'라고 하면 remember로 저장한다. 작도 규칙 숫자면 rule·value를 넣어 바로 도면에 반영한다.\n");
            sb.Append("- '이 셔츠(옷) 모양 기억해'처럼 도면에 그린 모양을 기억하라고 하면 save_symbol. 저장된 기억을 지우라고 하면 forget / reset_symbol.\n");
            string mem = Tools.Memory?.PromptText() ?? "";
            if (mem.Length > 0) sb.Append('\n').Append(mem);
            return sb.ToString();
        }

        /// <summary>매번 바뀌는 부분: 지금 도면의 가구 사양과 계산 결과 (짧게)</summary>
        public string DynamicPrompt()
        {
            var p = Tools.Project;
            var sb = new StringBuilder("## 지금 도면\n");
            if (p.Furniture.Count == 0) { sb.Append("(가구 없음)\n"); AppendPointer(sb); return sb.ToString(); }
            AppendSelection(sb);
            AppendPointer(sb);
            BuildResult br = null;
            try { br = p.Build(Tools.Rules); } catch (SpecError) { }
            for (int i = 0; i < p.Furniture.Count; i++)
            {
                sb.Append("- ").Append(MiniJson.Serialize(p.Furniture[i]));
                if (br != null && i < br.Info.Count)
                {
                    var info = new Dictionary<string, object>(br.Info[i]);
                    info.Remove("id");
                    sb.Append(" → 계산: ").Append(MiniJson.Serialize(info));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public SystemPrompt Prompt() => new SystemPrompt(StaticPrompt(), DynamicPrompt());

        /// <summary>말로 '여기'라고 했을 때 마우스가 가리킨 곳</summary>
        private void AppendPointer(StringBuilder sb)
        {
            if (string.IsNullOrEmpty(Tools.Pointer)) return;
            sb.Insert(0, "## 가리킨 곳 (사용자가 말하는 순간 마우스가 있던 곳 = '여기', '이거', '이 칸')\n- " + Tools.Pointer + "\n\n");
        }

        /// <summary>도면에서 고른 것이 있으면 안내문에 같이 넣는다 (get_selection 호출을 아껴서 왕복·요금 절약)</summary>
        private void AppendSelection(StringBuilder sb)
        {
            List<Picked> sel = null;
            try { sel = Tools.GetSelection?.Invoke(); } catch (Exception) { sel = null; }
            if (sel == null || sel.Count == 0) return;
            var lines = new StringBuilder("## 지금 선택 (사용자가 도면에서 고른 것)\n");
            foreach (var pk in sel) lines.Append("- ").Append(pk.Describe()).Append('\n');
            sb.Insert(0, lines.Append('\n').ToString());
        }

        /// <summary>최근 MaxTurns개의 사용자 글부터 보낸다 (도구 호출·결과 짝은 깨지지 않게 사용자 글 경계에서 자름)</summary>
        public List<ChatMessage> RecentHistory()
        {
            int users = 0;
            for (int i = History.Count - 1; i >= 0; i--)
            {
                if (History[i].Role != "user") continue;
                if (++users == MaxTurns) return History.GetRange(i, History.Count - i);
            }
            return History;
        }

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>사용자 글 하나를 처리한다. 도면이 바뀌었으면 true.</summary>
        public async Task<bool> RunAsync(string userText, CancellationToken ct)
        {
            bool anyChange = false;
            int start = History.Count;
            LastUsage = new Usage();
            History.Add(ChatMessage.User(userText));
            try
            {
                for (int step = 0; step < MaxSteps; step++)
                {
                    ct.ThrowIfCancellationRequested();
                    var reply = await Provider.SendAsync(Prompt(), RecentHistory(), Tools.Definitions(), ct);
                    InputTokens += reply.InputTokens; OutputTokens += reply.OutputTokens;
                    LastUsage.Add(reply); TotalUsage.Add(reply);
                    History.Add(new ChatMessage { Role = "assistant", Text = reply.Text, Calls = reply.Calls });
                    if (!string.IsNullOrWhiteSpace(reply.Text)) OnEvent?.Invoke("assistant", reply.Text.Trim());
                    if (reply.Calls.Count == 0) return anyChange;

                    bool allEditsOk = reply.Calls.Count > 0 && !string.IsNullOrWhiteSpace(reply.Text);
                    var summaries = new List<string>();
                    foreach (var call in reply.Calls)
                    {
                        OnEvent?.Invoke("tool", Describe(call));
                        string result = Tools.Execute(call, out bool changed);
                        anyChange |= changed;
                        bool ok = !result.Contains("\"ok\":false");
                        if (!ok) OnEvent?.Invoke("tool", "   ↳ 반영 안 됨: " + FirstError(result));
                        else { string sm = ResultSummary(result); if (sm != null) summaries.Add(sm); }
                        if (!ok || !IsEdit(call.Name)) allEditsOk = false;
                        History.Add(ChatMessage.ToolResult(call, result));
                    }
                    // 한 번에 끝내기: 도면 수정이 모두 성공했고 AI가 설명을 이미 썼으면, 결과를 다시 보내 답을 받지 않는다 (요금 절약)
                    if (FinishEarly && allEditsOk)
                    {
                        foreach (var sm in summaries) OnEvent?.Invoke("tool", sm);
                        return anyChange;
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

        private static bool IsEdit(string name)
            => name == "update_furniture" || name == "remove_furniture" || name == "copy_furniture" || name == "set_drawing_info" || name == "new_drawing" || name == "remember" || name == "set_rule" || name == "forget" || name == "save_symbol" || name == "reset_symbol" || (name.StartsWith("add_", StringComparison.Ordinal) && FurnitureTypes.All.ContainsKey(name.Substring(4)));

        private static readonly Dictionary<string, string> CalcLabels = new Dictionary<string, string>
        {
            { "cab_w", "통 폭" }, { "door_w", "도어 폭" }, { "door_h", "도어 높이" }, { "lower", "하부장" }, { "upper", "상부장" },
            { "carcass_h", "몸통 높이" }, { "total_h", "전체 높이" }, { "sec_lower", "하부 옷칸" }, { "sec_upper", "상부 옷칸" }, { "gap_lower", "하부 선반 간격" }, { "gap_upper", "상부 선반 간격" },
        };

        /// <summary>도구 결과의 계산값을 한 줄로: "↳ 가구2 · 통 폭 974/974/975 · 하부장 1,140 · 상부장 1,135"</summary>
        public static string ResultSummary(string json)
        {
            try
            {
                if (!(MiniJson.Parse(json) is Dictionary<string, object> d)) return null;
                string id = d.TryGetValue("id", out object iv) ? Convert.ToString(iv, CultureInfo.InvariantCulture) : "";
                if (d.TryGetValue("remembered", out object rem))
                    return $"   ↳ 기억함 ({ValueText(d["number"])}번) · 다음 대화와 다른 도면에도 적용" + (d.TryGetValue("redrawn", out object rd) && rd is bool rb && rb ? " · 도면 다시 그림" : "");
                if (d.TryGetValue("created", out object cr))
                    return $"   ↳ 새 도면 저장: {cr}" + (d["copied"] is List<object> cl && cl.Count > 0 ? $" · 가구 {cl.Count}개 복사" : "") + " · 곧 열려요";
                if (d.TryGetValue("info", out object inf) && inf is Dictionary<string, object> infd)
                    return "   ↳ 도면 정보: " + (infd.Count == 0 ? "지움" : string.Join(" · ", infd.Select(kv => $"{(Project.InfoLabels.TryGetValue(kv.Key, out string l3) ? l3 : kv.Key)} {kv.Value}")));
                if (d.TryGetValue("forgot", out object fg)) return $"   ↳ 기억에서 지움: {fg}";
                if (d.TryGetValue("saved", out object sv))
                    return $"   ↳ 내 기호 저장: {d["label"]} (선 {ValueText(d["lines"])}개, {d["size"]}) · 다음부터 이 모양으로 그림";
                if (d.TryGetValue("reset", out object rs)) return "   ↳ 기본 모양으로 되돌림";
                if (d.TryGetValue("action", out object act) && Convert.ToString(act) == "removed") return $"   ↳ {id} 삭제됨 · 남은 가구 {(d.TryGetValue("furniture_count", out object fc) ? ValueText(fc) : "?")}개";
                if (!(d.TryGetValue("calculated", out object co) && co is Dictionary<string, object> calc)) return null;
                var parts = new List<string>();
                foreach (var kv in CalcLabels)
                {
                    if (!calc.TryGetValue(kv.Key, out object v) || v == null) continue;
                    if (v is List<object> lst && lst.Count > 4) continue;   // 도어 폭처럼 길면 생략 (도면에 치수로 있음)
                    string t = v is List<object> l ? string.Join("/", l.Select(ValueText)) : ValueText(v);
                    parts.Add($"{kv.Value} {t}");
                }
                string warn = d.ContainsKey("cutlist_warning") ? " · 재단표에 빈 값 있음(깊이 등)" : "";
                return parts.Count == 0 ? null : $"   ↳ {id} · " + string.Join(" · ", parts) + warn;
            }
            catch (FormatException) { return null; }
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
            if (v is double d) return d.ToString("#,##0.#", CultureInfo.InvariantCulture);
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
                case "copy_furniture": return $"› {id} 복사 → " + (c.Args.TryGetValue("new_id", out object ni) ? Convert.ToString(ni, CultureInfo.InvariantCulture) : "");
                case "set_drawing_info": return "› 도면 정보: " + string.Join(", ", c.Args.Select(kv => $"{(Project.InfoLabels.TryGetValue(kv.Key, out string lb2) ? lb2 : kv.Key)} {ValueText(kv.Value)}"));
                case "get_cutlist": return "› 재단표 확인" + (id.Length > 0 ? $": {id}" : "");
                case "get_selection": return "› 도면에서 선택한 가구 확인";
                case "new_drawing": return "› 새 도면 만들기: " + (c.Args.TryGetValue("name", out object nm) ? Convert.ToString(nm, CultureInfo.InvariantCulture) : "");
                case "remember": return "› 기억: " + (c.Args.TryGetValue("text", out object tx) ? Convert.ToString(tx, CultureInfo.InvariantCulture) : "");
                case "set_rule":
                    string rt = c.Args.TryGetValue("text", out object st) && st != null ? Convert.ToString(st, CultureInfo.InvariantCulture) : "";
                    if (rt.Length == 0) rt = (c.Args.TryGetValue("rule", out object rr) ? Convert.ToString(rr, CultureInfo.InvariantCulture) : "") + " → " + (c.Args.TryGetValue("value", out object rv) ? ValueText(rv) : "");
                    return "› 작도 규칙 바꾸기: " + rt;
                case "forget": return "› 기억 지우기: " + (c.Args.TryGetValue("number", out object nb) ? ValueText(nb) + "번" : "");
                case "save_symbol": return "› 선택한 모양을 내 기호로 저장" + (c.Args.TryGetValue("label", out object lb) ? $": {lb}" : "");
                case "reset_symbol": return "› 내 기호를 기본 모양으로";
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
