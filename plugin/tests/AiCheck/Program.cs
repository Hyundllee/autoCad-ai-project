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
    Console.WriteLine("[Claude 구독 (claude -p, 가짜 claude)]");
    {
      string bin = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aicad_fakebin"); Directory.CreateDirectory(bin);
      string fakeExe = System.IO.Path.Combine(bin, "claude");
      File.Copy(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../fake_claude.py"), fakeExe, true);
      System.Diagnostics.Process.Start("chmod", "+x " + fakeExe).WaitForExit();
      string logf = System.IO.Path.Combine(bin, "log.json");
      Environment.SetEnvironmentVariable("FAKE_LOG", logf);
      Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "should-be-removed");
      Environment.SetEnvironmentVariable("PATH", bin + System.IO.Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
      Check(ClaudeCodeProvider.FindExe() == fakeExe, "PATH에서 claude 찾기");
      var t4 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json"))), Rules.Default());
      var a4 = new Assistant(new ClaudeCodeProvider("", ""), t4);
      Environment.SetEnvironmentVariable("FAKE_MODE", "edit");
      bool ch4 = await a4.RunAsync("가구2 선반 6개로", CancellationToken.None);
      Check(ch4 && Convert.ToDouble(t4.Project.Find("가구2")["shelves_per_section"]) == 6 && a4.LastUsage.Calls == 1, "JSON 답의 도구 호출 실행 + 한 번에 끝");
      Check(a4.LastUsage.CacheRead == 3000 && a4.LastUsage.Output == 40, "토큰 집계");
      var lg = (System.Collections.Generic.Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(logf));
      var args = ((System.Collections.Generic.List<object>)lg["args"]).Select(x => (string)x).ToList();
      int ti = args.IndexOf("--tools");
      Check(args[0] == "-p" && ti >= 0 && args[ti + 1] == "" && args[args.IndexOf("--model") + 1] == "sonnet" && !args.Contains("--bare"), "인자: -p, 기본 도구 끔(--tools \"\"), 모델 sonnet, --bare 안 씀");
      Check(args.Contains("--no-session-persistence") && args.Contains("--strict-mcp-config") && args[args.IndexOf("--output-format") + 1] == "json", "인자: 세션 안 남김, MCP 끔, JSON 출력");
      Check(((string)lg["system"]).Contains("update_furniture") && ((string)lg["system"]).Contains("답하는 형식"), "안내문 파일에 도구 목록·답 형식");
      Check(((string)lg["stdin"]).Contains("[사용자] 가구2 선반 6개로") && ((string)lg["stdin"]).Contains("## 지금 도면"), "입력에 지금 도면 + 대화");
      Check(!(bool)lg["api_key_env"], "ANTHROPIC_API_KEY 빼고 실행 (구독으로 쓰게)");
      Check(((string)lg["cwd"]).Contains("AiCadAssistant"), "빈 작업 폴더에서 실행");
      Check(!Directory.GetFiles(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AiCadAssistant", "claude"), "system-*").Any(), "임시 안내문 파일 지움");
      Environment.SetEnvironmentVariable("FAKE_MODE", "text");
      await a4.RunAsync("하나 더 넣어줘", CancellationToken.None);
      Check(a4.History.Last().Text == "벽 사이 폭이 얼마인가요?" && a4.History.Last().Calls.Count == 0, "``` 로 감싼 JSON도 읽기, 질문만 한 답");
      lg = (System.Collections.Generic.Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(logf));
      Check(((string)lg["stdin"]).Contains("[도구 결과] update_furniture") && ((string)lg["stdin"]).Contains("[도우미] {"), "이전 도구 호출·결과도 대화에 포함");
      Environment.SetEnvironmentVariable("FAKE_MODE", "plain");
      var r5 = await new ClaudeCodeProvider("", "haiku").SendAsync(new SystemPrompt("x"), new System.Collections.Generic.List<ChatMessage> { ChatMessage.User("연결 확인") }, new System.Collections.Generic.List<ToolDef>(), CancellationToken.None);
      Check(r5.Text == "확인" && r5.Calls.Count == 0, "JSON이 아닌 답은 글 그대로 (연결 테스트)");
      foreach (var mode in new[] { "login", "crash" })
      {
        Environment.SetEnvironmentVariable("FAKE_MODE", mode);
        try { await new ClaudeCodeProvider("", "").SendAsync(new SystemPrompt("x"), new System.Collections.Generic.List<ChatMessage> { ChatMessage.User("a") }, new System.Collections.Generic.List<ToolDef>(), CancellationToken.None); Check(false, mode + ": 오류가 나야 함"); }
        catch (AiError e) { Console.WriteLine("    " + e.Message.Replace("\n", "\n    ")); Check(mode != "login" || e.Message.Contains("로그인"), mode + ": 한글 오류 안내"); }
      }
      try { await new ClaudeCodeProvider("/no/such/claude", "").SendAsync(new SystemPrompt("x"), new System.Collections.Generic.List<ChatMessage>(), new System.Collections.Generic.List<ToolDef>(), CancellationToken.None); }
      catch (AiError e) { Check(e.Message.Contains("실행 파일이 없습니다"), "잘못된 경로 안내"); }
      Check(Pricing.Krw(new ClaudeCodeProvider("", ""), a4.LastUsage) == null, "구독 방식은 원 단위 비용 표시 안 함");
    }
    Console.WriteLine("[선택한 부분]");
    {
      var t5 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json"))), Rules.Default());
      var br5 = t5.Project.Build(t5.Rules); var dd = br5.Drawing;
      var allParts = dd.Rects.Select(x => x.Part).Concat(dd.Lines.Select(x => x.Part)).Concat(dd.Plines.Select(x => x.Part)).Concat(dd.Arcs.Select(x => x.Part))
                     .Concat(dd.Hatches.Select(x => x.Part)).Concat(dd.Dims.Select(x => x.Part)).Concat(dd.Texts.Select(x => x.Part)).ToList();
      Check(allParts.All(x => !string.IsNullOrEmpty(x)), $"모든 객체에 부분 이름 ({allParts.Count}개)");
      foreach (var want in new[] { "도어 도면 · 도어 3", "몸통 도면 · 2번 통 · 서랍", "몸통 도면 · 1번 통 · 상부장 옷봉", "몸통 도면 · 1번 통 · 의류 표현",
                                   "도어 도면 · 2번 통 · 손잡이", "몸통 도면 · 3번 통 · 상부장 선반 2", "TOP VIEW · 1번 통 · 도어 2", "도면 제목", "치수" })
        Check(allParts.Contains(want), "부분 있음: " + want);
      Console.WriteLine("    예: " + string.Join(" | ", allParts.Distinct().Where(x => x.Contains("2번 통")).Take(8)));
      t5.GetSelection = () => new System.Collections.Generic.List<Picked> { new Picked { Id = "가구2", Count = 2, Parts = { "몸통 도면 · 2번 통 · 하부장 선반 1" } } };
      var as5 = new Assistant(new Fake(), t5);
      string dyn = as5.Prompt().Dynamic;
      Check(dyn.Contains("## 지금 선택") && dyn.Contains("가구2: 몸통 도면 · 2번 통 · 하부장 선반 1"), "선택한 부분이 안내문(변동 부분)에 들어감");
      Check(!as5.Prompt().Static.Contains("## 지금 선택"), "고정 안내문은 그대로 (캐시 유지)");
      string selRes = t5.Execute(new ToolCall { Id = "s", Name = "get_selection" }, out bool _c);
      Check(selRes.Contains("\"parts\":[\"몸통 도면 · 2번 통 · 하부장 선반 1\"]"), "get_selection: 부분 목록");
      t5.GetSelection = () => new System.Collections.Generic.List<Picked>();
      Check(!as5.Prompt().Dynamic.Contains("지금 선택"), "선택 없으면 안내문에 없음");
    }
    Console.WriteLine("[도구 정의]");
    var defs = tools.Definitions();
    Console.WriteLine("    " + string.Join(", ", defs.Select(d => d.Name)));
    var hs = (System.Collections.Generic.Dictionary<string, object>)defs.First(d => d.Name == "add_hinged_wardrobe").Schema["properties"];
    Check(hs.ContainsKey("depth") && hs.ContainsKey("shelves_per_section"), "여닫이장 도구에 입력 항목 포함");
    Console.WriteLine(fails == 0 ? "\n전체 통과 ✅" : $"\n실패 {fails}개 ❌");
    return fails; } }
