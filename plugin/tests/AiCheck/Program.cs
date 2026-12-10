using System; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks; using AiCad; using AiCad.Ai; using AiCad.Engine;
class P {
  static int fails = 0;
  static void Check(bool c, string m) { Console.WriteLine((c ? "  통과: " : "  실패: ") + m); if (!c) fails++; }
  static async Task<int> Main(string[] a) {
    string url = "http://127.0.0.1:" + a[0];
    var proj = Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json")));
    var tools = new DrawingTools(proj, Rules.Default()); int draws = 0; tools.OnChanged = (p, br) => draws++;
    Console.WriteLine("[Claude]");
    var asst = new Assistant(new ClaudeProvider("key", "claude-test") { BaseUrl = url }, tools);
    asst.OnEvent = (k, t) => Console.WriteLine($"    ({k}) {t}");
    bool changed = await asst.RunAsync("안방에 2400 폭 2통 여닫이장 넣고 가구2 선반은 4개로", CancellationToken.None);
    Check(changed && draws == 2, $"도면 다시 그리기 2번 (실제 {draws})");
    Check(tools.Project.Furniture.Count == 3 && tools.Project.Find("안방장") != null, "안방장 추가됨");
    Check(Convert.ToDouble(tools.Project.Find("가구2")["shelves_per_section"]) == 4, "가구2 선반 4개");
    Check(Convert.ToDouble(tools.Project.Find("안방장")["wall_w"]) == 2400, "잘못된 수정(100mm)은 반영 안 됨");
    Check(asst.LastUsage.Input == 300 && asst.LastUsage.CacheWrite == 3500 && asst.LastUsage.CacheRead == 3000, "토큰 집계 (캐시 쓰기·읽기 포함)");
    var krw = Pricing.Krw(new ClaudeProvider("k", "claude-sonnet-5-5"), asst.LastUsage);
    Console.WriteLine($"    예상 비용 (Sonnet 단가로): {Pricing.Text(krw)} / {Pricing.Tokens(asst.LastUsage)}");
    Check(krw > 0 && Pricing.Krw(new OpenAiProvider("k", "gpt"), asst.LastUsage) == null, "비용 계산 (Claude 원 단위, OpenAI는 토큰만)");
    var sp = asst.Prompt();
    Check(!sp.Static.Contains("가구2") && sp.Dynamic.Contains("가구2") && sp.Dynamic.Contains("계산"), "안내문: 고정 부분엔 가구 없음, 변동 부분에 가구+계산 결과");
    var a9 = new Assistant(null, tools) { MaxTurns = 2 };
    for (int i = 0; i < 5; i++) { a9.History.Add(ChatMessage.User("q" + i)); a9.History.Add(new ChatMessage { Role = "assistant", Text = "a" + i }); }
    var rh = a9.RecentHistory();
    Check(rh.Count == 4 && rh[0].Text == "q3", "오래된 대화 빼기 (최근 2개만)");
    Console.WriteLine("[OpenAI]");
    var asst2 = new Assistant(new OpenAiProvider("key", "gpt-test") { BaseUrl = url }, tools);
    asst2.OnEvent = (k, t) => Console.WriteLine($"    ({k}) {t}");
    changed = await asst2.RunAsync("가구1 지워줘", CancellationToken.None);
    Check(changed && tools.Project.Find("가구1") == null && tools.Project.Furniture.Count == 2, "가구1 삭제됨");
    Check(asst2.History.Count == 4 && asst2.History.Last().Text == "가구1을 지웠어요.", "대화 기록 4줄 (user, call, result, answer)");
    Check(asst2.LastUsage.CacheRead == 4000 && asst2.LastUsage.Input == 1000, "OpenAI 캐시 토큰 분리");
    Console.WriteLine("[오류 처리]");
    foreach (IAiProvider bad in new IAiProvider[] { new ClaudeProvider("bad", "x") { BaseUrl = url }, new OpenAiProvider("bad", "x") { BaseUrl = url }, new ClaudeProvider("", "x") }) {
      var a3 = new Assistant(bad, tools);
      try { await a3.RunAsync("안녕", CancellationToken.None); Check(false, "오류가 나야 함"); }
      catch (AiError e) { Console.WriteLine("    " + e.Message.Replace("\n", "\n    ")); Check(a3.History.Count == 0, $"{bad.DisplayName}: 실패한 요청은 대화 기록에서 빠짐"); }
    }
    var noNet = new Assistant(new ClaudeProvider("k", "x") { BaseUrl = "http://127.0.0.1:1" }, tools);
    try { await noNet.RunAsync("안녕", CancellationToken.None); } catch (AiError e) { Check(e.Message.Contains("연결하지 못했습니다"), "연결 안 될 때 한글 안내"); }
    Console.WriteLine("[도구 정의]");
    var defs = tools.Definitions();
    Console.WriteLine("    " + string.Join(", ", defs.Select(d => d.Name)));
    var hs = (System.Collections.Generic.Dictionary<string, object>)defs.First(d => d.Name == "add_hinged_wardrobe").Schema["properties"];
    Check(hs.ContainsKey("depth") && hs.ContainsKey("shelves_per_section"), "여닫이장 도구에 입력 항목 포함");
    Console.WriteLine(fails == 0 ? "\n전체 통과 ✅" : $"\n실패 {fails}개 ❌");
    return fails; } }
