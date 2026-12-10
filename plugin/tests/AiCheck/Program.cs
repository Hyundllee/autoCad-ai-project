using System; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks; using AiCad; using AiCad.Ai; using AiCad.Engine;
class Fake : IAiProvider {
  public System.Collections.Generic.List<AiReply> Script = new System.Collections.Generic.List<AiReply>(); public int Calls; public System.Collections.Generic.List<System.Collections.Generic.IList<ChatMessage>> Seen = new System.Collections.Generic.List<System.Collections.Generic.IList<ChatMessage>>();
  public string DisplayName => "Fake"; public string Model => "claude-sonnet-5-5";
  public Task<AiReply> SendAsync(SystemPrompt s, System.Collections.Generic.IList<ChatMessage> h, System.Collections.Generic.IList<ToolDef> t, CancellationToken ct) { Seen.Add(new System.Collections.Generic.List<ChatMessage>(h)); return Task.FromResult(Script[Calls++]); } }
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
    Check(!sp.Static.Contains("2928") && !sp.Static.Contains("계산:") && sp.Dynamic.Contains("가구2") && sp.Dynamic.Contains("계산"), "안내문: 고정 부분엔 가구 없음, 변동 부분에 가구+계산 결과");
    var a9 = new Assistant(null, tools) { MaxTurns = 2 };
    for (int i = 0; i < 5; i++) { a9.History.Add(ChatMessage.User("q" + i)); a9.History.Add(new ChatMessage { Role = "assistant", Text = "a" + i }); }
    var rh = a9.RecentHistory();
    Check(rh.Count == 4 && rh[0].Text == "q3", "오래된 대화 빼기 (최근 2개만)");
    Console.WriteLine("[한 번에 끝내기]");
    var fake = new Fake();
    var call = new ToolCall { Id = "t1", Name = "update_furniture", Args = new System.Collections.Generic.Dictionary<string, object> { { "id", "가구2" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "shelves_per_section", 5.0 } } } } };
    fake.Script.Add(new AiReply { Text = "가구2 선반을 장마다 5개로 바꿀게요.", Calls = { call } });
    fake.Script.Add(new AiReply { Text = "네, 가구2는 여닫이장이에요." });
    var a5 = new Assistant(fake, tools); var events = new System.Collections.Generic.List<string>(); a5.OnEvent = (k, t) => events.Add(k + ":" + t);
    await a5.RunAsync("가구2 선반 5개로", CancellationToken.None);
    Check(fake.Calls == 1 && Convert.ToDouble(tools.Project.Find("가구2")["shelves_per_section"]) == 5, "수정 성공 시 AI 호출 1번으로 끝");
    Check(events.Exists(e => e.StartsWith("tool:   ↳ 가구2 · 통 폭") && e.Contains("하부장")), "계산 결과를 플러그인이 직접 표시: " + events.FindLast(e => e.Contains("↳")));
    await a5.RunAsync("가구2는 무슨 가구야?", CancellationToken.None);
    var msgs = ClaudeProvider.ToMessages(fake.Seen[1]);
    bool alternate = true; for (int i = 1; i < msgs.Count; i++) alternate &= ((System.Collections.Generic.Dictionary<string, object>)msgs[i])["role"] != ((System.Collections.Generic.Dictionary<string, object>)msgs[i - 1])["role"];
    var lastContent = (System.Collections.Generic.List<object>)((System.Collections.Generic.Dictionary<string, object>)msgs[msgs.Count - 1])["content"];
    Check(alternate && msgs.Count == 3 && lastContent.Count == 2, "다음 질문은 도구 결과와 한 메시지로 합쳐서 보냄 (역할 번갈아)");
    var oin = OpenAiProvider.ToInput(fake.Seen[1]);
    Check(oin.Count == 5, "OpenAI 형식도 유지 (user, assistant, call, output, user)");
    var u = new Usage { Input = 300, CacheWrite = 2300, CacheWrite1h = 2300, CacheRead = 0, Output = 60 };
    var u2 = new Usage { Input = 300, CacheRead = 2300, Output = 60 };
    Console.WriteLine($"    Sonnet 예상: 첫 요청(1시간 캐시 저장) {Pricing.Text(Pricing.Krw(new ClaudeProvider("k","claude-sonnet-5-5"), u))}, 이어서 {Pricing.Text(Pricing.Krw(new ClaudeProvider("k","claude-sonnet-5-5"), u2))} / Haiku 이어서 {Pricing.Text(Pricing.Krw(new ClaudeProvider("k","claude-haiku-5-5"), u2))}");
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
