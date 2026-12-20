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
      var lim = ((ClaudeCodeProvider)a4.Provider).LastLimit;
      Console.WriteLine("    한도 표시: " + lim?.Text());
      Check(lim != null && lim.Type == "five_hour" && Math.Abs(lim.UsedPercent.Value - 82) < 1e-6 && lim.ResetsAt.HasValue && lim.Text().Contains("남은 18%") && lim.Text().StartsWith("⚠"), "구독 한도 읽기 (5시간 82% 사용, 경고)");
      var lg = (System.Collections.Generic.Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(logf));
      var args = ((System.Collections.Generic.List<object>)lg["args"]).Select(x => (string)x).ToList();
      int ti = args.IndexOf("--tools");
      Check(args[0] == "-p" && ti >= 0 && args[ti + 1] == "" && args[args.IndexOf("--model") + 1] == "sonnet" && !args.Contains("--bare"), "인자: -p, 기본 도구 끔(--tools \"\"), 모델 sonnet, --bare 안 씀");
      Check(args.Contains("--no-session-persistence") && args.Contains("--strict-mcp-config") && args[args.IndexOf("--output-format") + 1] == "stream-json" && args.Contains("--verbose"), "인자: 세션 안 남김, MCP 끔, stream-json 출력");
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
    Console.WriteLine("[기억: 규칙·내 기호]");
    {
      UserMemory.FilePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aicad_mem_test.json");
      if (File.Exists(UserMemory.FilePath)) File.Delete(UserMemory.FilePath);
      var t6 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json"))), Rules.Default());
      int redraws = 0; BuildResult lastBr = null; t6.OnChanged = (pp, b) => { redraws++; lastBr = b; };
      Func<BuildResult, double> handleY = b => b.Drawing.Rects.Where(r => r.Layer == "HANDLE").Select(r => (r.Y0 + r.Y1) / 2).First();
      double before = handleY(t6.Project.Build(t6.Rules));
      string r1 = t6.Execute(new ToolCall { Name = "remember", Args = { { "text", "손잡이 센터는 바닥에서 1000" }, { "rule", "door.handle.center_y" }, { "value", 1000.0 } } }, out bool c1);
      Check(c1 && redraws == 1 && Math.Abs(handleY(lastBr) - before + 100) < 1e-6, "규칙 기억 → 바로 다시 그림 (손잡이 1100 → 1000)");
      Check(File.Exists(UserMemory.FilePath) && UserMemory.Load().Notes.Count == 1, "memory.json에 저장");
      var fresh = Rules.Default(); UserMemory.Load().ApplyTo(fresh);
      Check(fresh.N("door.handle.center_y") == 1000, "다음에 켜도 적용 (파일에서 다시 읽기)");
      string r2 = t6.Execute(new ToolCall { Name = "remember", Args = { { "text", "서랍 높이는 항상 250" } } }, out bool c2);
      Check(!c2 && r2.Contains("\"number\":2"), "글로만 기억 (도면은 그대로)");
      var as6 = new Assistant(new Fake(), t6);
      string st6 = as6.StaticPrompt();
      Check(st6.Contains("1. 손잡이 센터는 바닥에서 1000") && st6.Contains("2. 서랍 높이는 항상 250"), "기억이 안내문(고정 부분)에 들어감");
      string bad = t6.Execute(new ToolCall { Name = "remember", Args = { { "text", "x" }, { "rule", "style.text_h" }, { "value", 10.0 } } }, out bool _b);
      Check(bad.Contains("\"ok\":false"), "바꿀 수 없는 규칙은 거절");
      t6.Execute(new ToolCall { Name = "remember", Args = { { "text", "손잡이 센터 950" }, { "rule", "door.handle.center_y" }, { "value", 950.0 } } }, out bool _c);
      Check(t6.Memory.Notes.Count == 2 && t6.Rules.N("door.handle.center_y") == 950, "같은 규칙을 다시 정하면 새 값으로 바꿈");
      t6.Execute(new ToolCall { Name = "forget", Args = { { "number", 2.0 } } }, out bool c3);
      Check(c3 && t6.Rules.N("door.handle.center_y") == 1100 && t6.Memory.Notes.Count == 1, "잊기 → 기본값(1100)으로 돌아감");
      // 내 셔츠: 사각형 하나 + 원호 하나 (도면 좌표)
      var shape = new Shape();
      shape.Plines.Add(new Shape.PolyPart { Closed = true, Pts = { new Pt(5000, 3000), new Pt(5300, 3000), new Pt(5300, 2300), new Pt(5000, 2300) } });
      shape.Arcs.Add(new Shape.ArcPart { C = new Pt(5150, 3020), R = 20, A1 = 0, A2 = 180 });
      string none = t6.Execute(new ToolCall { Name = "save_symbol", Args = { { "kind", "garment" } } }, out bool _n);
      Check(none.Contains("선택한 선이 없습니다"), "선택 없으면 안내");
      t6.CaptureShape = () => shape;
      string r4 = t6.Execute(new ToolCall { Name = "save_symbol", Args = { { "kind", "garment" }, { "label", "내 셔츠" } } }, out bool c4);
      Console.WriteLine("    " + r4);
      int shirtsDefault = t6.Project.Build(Rules.Default()).Drawing.Plines.Count(x => x.Layer == "SHIRT");
      var shirts = lastBr.Drawing.Plines.Where(x => x.Layer == "SHIRT").ToList();
      Check(c4 && shirts.Count == 2 && lastBr.Drawing.Arcs.Count(x => x.Layer == "SHIRT") == 2 && shirtsDefault == 22, $"의류 2벌이 내 셔츠 모양으로 (기본 셔츠 선 {shirtsDefault}개 → 내 모양)");
      Check(r4.Contains("300 x 740"), "크기 그대로 (300 x 740, 원호 포함)");
      var top = shirts[0].Pts.Max(q => q.Y);
      var rodY = lastBr.Drawing.Rects.Where(x => x.Layer == "ROD").Select(x => (x.Y0 + x.Y1) / 2).OrderByDescending(v => v).First();
      Check(UserMemory.Load().Shapes.ContainsKey("garment") && st6 != as6.StaticPrompt() && as6.StaticPrompt().Contains("내 셔츠"), "기호 저장 + 안내문에 표시");
      t6.Execute(new ToolCall { Name = "reset_symbol", Args = { { "kind", "garment" } } }, out bool c5);
      Check(c5 && lastBr.Drawing.Plines.Count(x => x.Layer == "SHIRT") == 22, "기본 셔츠로 되돌리기");
      File.Delete(UserMemory.FilePath);
    }
    Console.WriteLine("[새 도면]");
    {
      var t7 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json"))), Rules.Default());
      string gotName = null; Project gotCopy = null;
      t7.CreateDrawing = (n, p, ow) => { gotName = n; gotCopy = p; if (n == "있음" && !ow) throw new InvalidOperationException("같은 이름 파일이 이미 있습니다"); return "C:\\도면\\" + n + ".dwg"; };
      string r7 = t7.Execute(new ToolCall { Name = "new_drawing", Args = { { "name", "Drawing2.dwg" }, { "copy_ids", new System.Collections.Generic.List<object> { "가구1" } } } }, out bool c7);
      Check(!c7 && gotName == "Drawing2" && gotCopy.Furniture.Count == 1 && gotCopy.Find("가구1") != null && r7.Contains("Drawing2.dwg"), "새 도면: 이름 정리(.dwg 뗌) + 가구1 복사, 지금 도면은 그대로");
      gotCopy.Furniture[0]["wall_w"] = 9999.0;
      Check(Convert.ToDouble(t7.Project.Find("가구1")["wall_w"]) == 1840, "복사본을 바꿔도 원래 가구는 안 바뀜");
      Check(t7.Execute(new ToolCall { Name = "new_drawing", Args = { { "name", "있음" } } }, out bool _x).Contains("이미 있습니다"), "같은 이름 → 묻도록 안내");
      Check(t7.Execute(new ToolCall { Name = "new_drawing", Args = { { "name", "a/b" } } }, out bool _y).Contains("쓸 수 없는 글자"), "파일 이름 검사");
      Check(t7.Execute(new ToolCall { Name = "new_drawing", Args = { { "name", "x" }, { "copy_ids", new System.Collections.Generic.List<object> { "없는가구" } } } }, out bool _z).Contains("가구가 없습니다"), "없는 가구 복사 거절");
      Check(Assistant.ResultSummary(r7).Contains("새 도면 저장") && Assistant.ResultSummary(r7).Contains("가구 1개 복사"), "결과 표시: " + Assistant.ResultSummary(r7));
    }
    Console.WriteLine("[부르는 말 '동구리']");
    {
      string rq;
      Check(WakeWord.Match("동구리 여기 선반 하나 더 넣어줘", "동구리", out rq) && rq == "여기 선반 하나 더 넣어줘", "동구리 + 요청 → " + rq);
      Check(WakeWord.Match("동구리야, 이 문 손잡이 위로 올려줘.", "동구리", out rq) && rq == "이 문 손잡이 위로 올려줘.", "동구리야, … → " + rq);
      Check(WakeWord.Match("동 구 리 아래 칸 서랍으로 바꿔줘", "동구리", out rq) && rq == "아래 칸 서랍으로 바꿔줘", "띄어 읽어도 + '아래'는 안 잘림 → " + rq);
      Check(WakeWord.Match("동그리 여기 지워줘", "동구리", out rq) && rq == "여기 지워줘", "비슷한 소리(동그리)도 → " + rq);
      Check(WakeWord.Match("동구리", "동구리", out rq) && rq == "", "부르기만 하면 요청은 다음 말에서");
      Check(!WakeWord.Match("어제 동구리라는 고양이를 봤는데 너무 귀엽더라", "동구리", out rq), "문장 중간에 우연히 나온 말은 무시");
      Check(!WakeWord.Match("선반 하나 더 넣어줘", "동구리", out rq), "부르는 말 없으면 무시");
      Check(WakeWord.Match("모아 여기 바꿔줘", "모아", out rq) && rq == "여기 바꿔줘", "부르는 말 바꾸기(모아)");
      var t8 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "sample.json"))), Rules.Default());
      var as8 = new Assistant(new Fake(), t8);
      t8.Pointer = "가구2 · 몸통 도면 · 2번 통 · 하부장 선반 1 (x 5230, y 1180)";
      string d8 = as8.Prompt().Dynamic;
      Check(d8.StartsWith("## 가리킨 곳") && d8.Contains("하부장 선반 1 (x 5230"), "가리킨 곳이 안내문 맨 앞에");
      Check(as8.Prompt().Static.Contains("'가리킨 곳'이 있으면"), "'여기' = 가리킨 곳 규칙");
      t8.Pointer = null;
      Check(!as8.Prompt().Dynamic.Contains("가리킨 곳"), "가리킨 곳 없으면 안 넣음");
    }
    Console.WriteLine("[작도 규칙 바꾸기: 폭 0/5단위 · 마감재 바닥까지]");
    {
      UserMemory.FilePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aicad_mem_rule_test.json");
      if (File.Exists(UserMemory.FilePath)) File.Delete(UserMemory.FilePath);
      var pj = Project.FromJson("{\"name\":\"t\",\"furniture\":[{\"id\":\"가구1\",\"type\":\"builtin_wardrobe\",\"wall_w\":2400,\"wall_h\":2340,\"depth\":600,\"cabinets\":3,\"doors\":6}]}");
      var t7 = new DrawingTools(pj, Rules.Default());
      BuildResult lb = null; t7.OnChanged = (pp, b) => lb = b;
      var br7 = pj.Build(t7.Rules);
      Func<BuildResult, System.Collections.Generic.List<double>> doorWs = b => b.Drawing.Rects.Where(r => r.Layer == "DOOR").Select(r => Math.Round(r.X1 - r.X0, 6)).ToList();
      var dws = doorWs(br7);
      Check(dws.Count == 6 && dws.All(w => w % 5 == 0) && Math.Abs(dws.Sum() - 2360) < 1e-6, "기본: 도어 폭 0/5단위 (" + string.Join("/", dws) + ")");
      var cabL = br7.Drawing.Rects.Where(r => r.Layer == "CARCASS").Select(r => r.X0).Distinct().OrderBy(x => x).ToList();
      Func<BuildResult, System.Collections.Generic.List<double>> fillerBottoms = b => b.Drawing.Rects.Where(r => r.Layer == "FILLER" && r.X1 - r.X0 == 20).Select(r => r.Y0).ToList();
      var fbs = fillerBottoms(br7);
      Check(fbs.Count == 4 && fbs[0] == 20 && fbs[1] == 20 && fbs[2] == 0 && fbs[3] == 0, "기본: 정면도 마감재는 도어 높이, 내부도 마감재는 바닥까지");
      var info7 = br7.Info[0]["cab_w"] as System.Collections.Generic.List<object>;
      Check(info7 != null && info7.All(o => Convert.ToDouble(o) % 5 == 0), "기본: 통 폭 0/5단위");
      string s1 = t7.Execute(new ToolCall { Name = "set_rule", Args = { { "rule", "rounding.width_split_unit" }, { "value", 0.0 } } }, out bool sc1);
      Check(sc1 && lb != null && doorWs(lb).Any(w => Math.Abs(w - 393.333333) < 1e-3), "set_rule: 폭 단위 0 → 393.33 (예전처럼)");
      t7.Execute(new ToolCall { Name = "set_rule", Args = { { "rule", "rounding.width_split_unit" }, { "value", 5.0 }, { "text", "도어·통 폭은 0 또는 5단위로" } } }, out bool sc2);
      Check(sc2 && doorWs(lb).All(w => w % 5 == 0) && t7.Memory.Notes.Count == 1 && t7.Memory.Notes[0].Text == "도어·통 폭은 0 또는 5단위로", "set_rule: 다시 5단위 + 기억 한 줄로 바꿈");
      t7.Execute(new ToolCall { Name = "set_rule", Args = { { "rule", "filler.interior_to_floor" }, { "value", 0.0 } } }, out bool sc3);
      Check(sc3 && fillerBottoms(lb)[2] == 20, "set_rule: 내부도 마감재 도어 높이로");
      string s4 = t7.Execute(new ToolCall { Name = "set_rule", Args = { { "rule", "filler.interior_to_floor" }, { "value", 2.0 } } }, out bool sc4);
      Check(!sc4 && s4.Contains("0(도어 높이) 또는 1(바닥까지)"), "set_rule: 0/1 아닌 값 거절");
      var sr = tools.Definitions().First(d => d.Name == "set_rule");
      Check(sr.Description.Contains("rounding.width_split_unit") && sr.Description.Contains("filler.interior_to_floor"), "set_rule 설명에 규칙 뜻 포함");
      Check(new Assistant(new Fake(), t7).StaticPrompt().Contains("set_rule"), "안내문: 그리는 방식 바꾸기는 set_rule");
      var old = Rules.FromJson("{\"rounding\":{\"height_split_unit\":5}}"); Rules.FillMissing(old.Data, Rules.Default().Data);
      Check(old.N("rounding.width_split_unit") == 5 && old.N("filler.interior_to_floor") == 1, "예전 규칙 파일에 새 항목 채움");
      File.Delete(UserMemory.FilePath);
    }
    Console.WriteLine("[칸 목록 가구: 주방 하부장 등]");
    {
      var t8 = new DrawingTools(new Project(), Rules.Default());
      BuildResult kb = null; t8.OnChanged = (pp, b) => kb = b;
      var kitchen = MiniJson.Parse("{\"id\":\"주방 하부장\",\"wall_w\":3035,\"wall_h\":2300,\"wing_left\":665,\"wing_right\":848,\"kick_h\":150,\"body_h\":740,\"top_t\":12,\"neck_channel\":25," +
        "\"filler_left\":20,\"filler_right\":20,\"modules\":[{\"kind\":\"drawer\",\"w\":445,\"count\":2},{\"kind\":\"sink\",\"w\":1000},{\"kind\":\"dishwasher\",\"w\":600},{\"kind\":\"spice\",\"w\":200},{\"kind\":\"drawer\",\"w\":750,\"count\":2}]}") as System.Collections.Generic.Dictionary<string, object>;
      string kr = t8.Execute(new ToolCall { Name = "add_kitchen_lower", Args = kitchen }, out bool kc);
      Check(kc && kb != null, "사용자 질문 그대로: 주방 하부장 그리기 성공");
      var ki = kb.Info[0];
      Check(Convert.ToDouble(ki["door_h"]) == 715 && Convert.ToDouble(ki["total_h"]) == 902, "도어 715 (= 740 − 목찬넬 25), 전체 902 (150 + 740 + 12)");
      var drawers = kb.Drawing.Rects.Where(r => r.Layer == "DRAWER" && r.X0 < 3000).Select(r => Math.Round(r.Y1 - r.Y0, 6)).ToList();
      Check(drawers.Count == 4 && drawers.All(h => h == 345), "2단 서랍 마이다 345 + 찬넬 25 + 345 (" + string.Join("/", drawers) + ")");
      var chain = kb.Drawing.Dims.Where(x => Math.Abs(x.P.Y - x.Q.Y) < 1e-6 && x.P.X < 3100 && x.P.Y > 2000).Select(x => Math.Round(Math.Abs(x.Q.X - x.P.X))).ToList();
      Check(string.Join(",", chain) == "20,445,500,500,600,200,750,20,3035", "정면도 폭 치수: " + string.Join(",", chain));
      Check(kb.Drawing.Rects.Any(r => r.Layer == "COUNTER") && kb.Drawing.Rects.Any(r => r.Layer == "KICK") && kb.Drawing.Rects.Count(r => r.Layer == "HANDLE") >= 4, "상판·걸레받이·찬넬 그림");
      Check(kb.Drawing.Texts.Any(x => x.S == "식기세척기") && kb.Drawing.Texts.Any(x => x.S == "싱크볼"), "식기세척기 공간·싱크볼 표시");
      Check(kb.Drawing.Texts.Any(x => x.S.StartsWith("TOP VIEW") && x.S.Contains("665") && x.S.Contains("848")), "TOP VIEW 날개벽 665 / 848");
      var bad1 = MiniJson.Clone(kitchen) as System.Collections.Generic.Dictionary<string, object>; bad1["id"] = "틀린장"; bad1["wall_w"] = 3000.0;
      string br1 = t8.Execute(new ToolCall { Name = "add_kitchen_lower", Args = bad1 }, out bool bc1);
      Check(!bc1 && br1.Contains("35 넘칩니다"), "칸 폭 합이 벽과 안 맞으면 차이를 알려 줌");
      var md = (System.Collections.Generic.List<object>)bad1["modules"]; ((System.Collections.Generic.Dictionary<string, object>)md[1]).Remove("w");
      string br2 = t8.Execute(new ToolCall { Name = "add_kitchen_lower", Args = bad1 }, out bool bc2);
      Check(bc2 && kb.Info[1]["modules"].ToString().Length > 0 && ((System.Collections.Generic.List<object>)kb.Info[1]["modules"])[1].ToString().StartsWith("싱크볼장 965"), "w를 비운 칸에 남는 폭 (965)");
      var up = MiniJson.Parse("{\"id\":\"상부장\",\"wall_w\":3035,\"wall_h\":2300,\"body_h\":720,\"modules\":[{\"kind\":\"drawer\",\"w\":2995}]}") as System.Collections.Generic.Dictionary<string, object>;
      string ur = t8.Execute(new ToolCall { Name = "add_kitchen_upper", Args = up }, out bool uc);
      Check(!uc && ur.Contains("kind"), "상부장에 서랍은 거절 (종류 검사)");
      ((System.Collections.Generic.Dictionary<string, object>)((System.Collections.Generic.List<object>)up["modules"])[0])["kind"] = "door";
      t8.Execute(new ToolCall { Name = "add_kitchen_upper", Args = up }, out bool uc2);
      Check(uc2 && Convert.ToDouble(kb.Info[2]["bottom"]) == 1580, "상부장: 천장에 붙여 몸통 720 → 아래 끝 1580");
      var ys = kb.Specs.Select((fs, i) => kb.Drawing.Texts.Where(x => x.Owner == Convert.ToString(fs["id"])).Min(x => x.At.Y)).ToList();
      var tops = kb.Specs.Select(fs => kb.Drawing.Rects.Where(r => r.Owner == Convert.ToString(fs["id"])).Max(r => r.Y1)).ToList();
      Check(tops[1] < ys[0] - 300 && tops[2] < ys[1] - 300, "가구끼리 겹치지 않게 아래로 배치 (TOP VIEW 포함)");
      foreach (var tn in new[] { "kitchen_lower", "kitchen_upper", "tall_cabinet", "shoe_cabinet", "storage_cabinet", "modular_cabinet" })
        Check(t8.Definitions().Any(dd => dd.Name == "add_" + tn), "도구 있음: add_" + tn);
      var ksch = (System.Collections.Generic.Dictionary<string, object>)t8.Definitions().First(dd => dd.Name == "add_kitchen_lower").Schema["properties"];
      Check(MiniJson.Serialize(ksch["modules"]).Contains("\"enum\":[\"door\",\"drawer\",\"sink\",\"dishwasher\""), "칸 종류 목록이 도구 입력 형식에 들어감");
    }
    Console.WriteLine("[치수 위치 · 한 정면도에 겹쳐 그리기]");
    {
      var t9 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "kitchen_sample.json"))), Rules.Default());
      BuildResult b9 = null; t9.OnChanged = (pp, b) => b9 = b;
      t9.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", "주방 하부장" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "dim_side", "bottom" } } } } }, out bool d1);
      var hd = b9.Drawing.Dims.Where(x => Math.Abs(x.P.Y - x.Q.Y) < 1e-6 && x.P.X >= 0 && x.P.X < 3100 && x.P.Y > -500).ToList();
      Check(d1 && hd.Count > 0 && hd.All(x => x.P.Y == 0 && x.Loc.Y < 0), "dim_side bottom: 정면도 가로 치수가 바닥 아래로");
      var up9 = MiniJson.Parse("{\"id\":\"주방 상부장\",\"wall_w\":3035,\"wall_h\":2300,\"body_h\":720,\"place_with\":\"주방 하부장\",\"dim_side\":\"top\",\"modules\":[{\"kind\":\"door\",\"w\":1445},{\"kind\":\"hood\",\"w\":800},{\"kind\":\"flap\",\"w\":750}]}") as System.Collections.Generic.Dictionary<string, object>;
      t9.Execute(new ToolCall { Name = "add_kitchen_upper", Args = up9 }, out bool d2);
      var upRects = b9.Drawing.Rects.Where(r => r.Owner == "주방 상부장").ToList();
      Check(d2 && upRects.Min(r => r.Y0) >= 1500 && upRects.Max(r => r.Y1) <= 2300 && !upRects.Any(r => r.Layer == "A-WALL"), "place_with: 상부장이 하부장 정면도 안에 (벽은 다시 안 그림)");
      var topDims = b9.Drawing.Dims.Where(x => x.Owner == "주방 상부장" && Math.Abs(x.P.Y - x.Q.Y) < 1e-6 && x.P.X < 3100).ToList();
      Check(topDims.Count > 0 && topDims.All(x => x.P.Y == 2300 && x.Loc.Y > 2300), "상부장 가로 치수는 천장 위, 하부장은 바닥 아래");
      var leftH = b9.Drawing.Dims.Where(x => x.P.X == -100 && x.Q.X == -100 && Math.Min(x.P.Y, x.Q.Y) >= 0).Select(x => Math.Round(Math.Abs(x.Q.Y - x.P.Y))).ToList();
      Check(string.Join(",", leftH.OrderBy(v => v)) == "12,25,150,678,715,720,2300", "높이 치수 한 줄로 합침: " + string.Join(",", leftH));
      Check(!b9.Drawing.Texts.Any(x => x.Owner == "주방 상부장" && x.S.StartsWith("TOP VIEW")), "겹친 가구는 TOP VIEW 생략");
      var bad9 = MiniJson.Clone(up9) as System.Collections.Generic.Dictionary<string, object>; bad9["id"] = "x"; bad9["place_with"] = "없는가구";
      string r9 = t9.Execute(new ToolCall { Name = "add_kitchen_upper", Args = bad9 }, out bool d3);
      Check(!d3 && r9.Contains("먼저 그린 가구 id"), "place_with: 없는 가구면 안내");
      Check(MiniJson.Serialize(t9.Definitions().First(dd => dd.Name == "add_builtin_wardrobe").Schema).Contains("dim_side"), "모든 가구 도구에 dim_side·place_with");
    }
    Console.WriteLine("[예측 기능: 도면 고르기·메모·손잡이·쿡탑·복사·도면 정보]");
    {
      var t10 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "kitchen_sample.json"))), Rules.Default());
      BuildResult b10 = null; t10.OnChanged = (pp, b) => b10 = b;
      var kid = "주방 하부장";
      t10.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", kid }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "views", new System.Collections.Generic.List<object> { "front", "interior" } } } } } }, out bool e1);
      Check(e1 && !b10.Drawing.Texts.Any(x => x.S.StartsWith("TOP VIEW")) && b10.Drawing.Texts.Any(x => x.S.Contains("내부도")), "views: TOP VIEW 빼고 그리기");
      t10.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", kid }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "notes", new System.Collections.Generic.List<object> { "도어 PET 무광 화이트", "상판 인조대리석 12T" } } } } } }, out bool e2);
      var nt = b10.Drawing.Texts.Where(x => x.S.StartsWith("※ ")).ToList();
      Check(e2 && nt.Count == 2 && nt.All(x => x.At.Y > 2300 + 330), "notes: 정면도 위에 메모 2줄");
      var mods = (System.Collections.Generic.List<object>)MiniJson.Clone(t10.Project.Find(kid)["modules"]);
      ((System.Collections.Generic.Dictionary<string, object>)mods[4])["cooktop"] = true;
      t10.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", kid }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "handle", "bar" }, { "modules", mods }, { "views", null } } } } }, out bool e3);
      int hnd = b10.Drawing.Rects.Count(r => r.Layer == "HANDLE" && r.Part != null && r.Part.Contains("손잡이"));
      Check(e3 && hnd == 7, $"handle bar: 도어 3 + 서랍 4 = 손잡이 {hnd}개");
      Check(b10.Drawing.Arcs.Count(x => x.Layer == "APPLIANCE") == 4 && b10.Parts[0].Hardware.Any(h => h.Name == "쿡탑 타공"), "cooktop: TOP VIEW 화구 4개 + 재단표 타공");
      t10.Execute(new ToolCall { Name = "copy_furniture", Args = { { "id", kid }, { "new_id", "작은방 하부장" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "notes", null } } } } }, out bool e4);
      Check(e4 && b10.Specs.Count == 2 && Convert.ToString(b10.Specs[1]["id"]) == "작은방 하부장" && !b10.Specs[1].ContainsKey("notes"), "copy_furniture: 같은 사양 + 바꾼 점만");
      string inf = t10.Execute(new ToolCall { Name = "set_drawing_info", Args = { { "site", "OO아파트 101동" }, { "client", "김OO" }, { "date", "2026-12-20" } } }, out bool e5);
      Check(e5 && b10.Drawing.Texts.Any(x => x.S.Contains("현장 OO아파트 101동") && x.S.Contains("날짜 2026-12-20")) && t10.Project.ToJson().Contains("\"info\""), "set_drawing_info: 첫 가구 위 표시 + 저장");
      Check(Assistant.ResultSummary(inf).Contains("현장 OO아파트"), "도면 정보 결과 표시");
      var r10 = Project.FromJson(t10.Project.ToJson()); Check(r10.Info.Count == 3, "도면 정보가 도면 파일에 저장·다시 읽힘");
    }
    Console.WriteLine("[치수 글자 겹침 · 속서랍 · 직접 그리기]");
    {
      var t11 = new DrawingTools(Project.FromJson(File.ReadAllText(System.IO.Path.Combine(a[1], "engine", "projects", "kitchen_sample.json"))), Rules.Default());
      BuildResult b11 = t11.Project.Build(t11.Rules); t11.OnChanged = (pp, b) => b11 = b;
      var f20 = b11.Drawing.Dims.Where(x => Math.Abs(x.P.Y - x.Q.Y) < 1e-6 && Math.Abs(Math.Abs(x.Q.X - x.P.X) - 20) < 1e-6 && x.P.Y == 2300).ToList();
      Check(f20.Count >= 2 && f20.All(x => x.TextAt.HasValue) && f20.Any(x => x.TextAt.Value.X < 0), "휠라 20 치수 글자를 밖으로 (왼쪽 휠라는 왼쪽 바깥)");
      var w445 = b11.Drawing.Dims.First(x => Math.Abs(Math.Abs(x.Q.X - x.P.X) - 445) < 1e-6 && x.P.Y == 2300);
      Check(!w445.TextAt.HasValue, "넓은 치수(445)는 그대로 가운데");
      var mods = (System.Collections.Generic.List<object>)MiniJson.Clone(t11.Project.Find("주방 하부장")["modules"]);
      ((System.Collections.Generic.Dictionary<string, object>)mods[4])["inner"] = new System.Collections.Generic.List<object> { new System.Collections.Generic.Dictionary<string, object> { { "drawer", 1.0 }, { "h", 160.0 } } };
      t11.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", "주방 하부장" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "modules", mods } } } } }, out bool g1);
      var inr = b11.Drawing.Rects.Where(r => r.Layer == "DRAWER-IN").ToList();
      Check(g1 && inr.Count == 2 && inr.All(r => Math.Abs(r.Y1 - r.Y0 - 160) < 1e-6) && b11.Drawing.Texts.Any(x => x.S == "속서랍 H160"), "속서랍 H160 점선 (정면도 + 내부도)");
      Check(t11.Rules.O("style").ContainsKey("hidden_layers") && ((System.Collections.Generic.List<object>)t11.Rules.O("style")["hidden_layers"]).Contains("DRAWER-IN"), "속서랍 레이어는 점선");
      Check(b11.Parts[0].Hardware.Any(h => h.Name == "속서랍"), "재단표에 속서랍");
      mods = (System.Collections.Generic.List<object>)MiniJson.Clone(mods);
      ((System.Collections.Generic.Dictionary<string, object>)((System.Collections.Generic.List<object>)((System.Collections.Generic.Dictionary<string, object>)mods[4])["inner"])[0])["h"] = 400.0;
      string ge = t11.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", "주방 하부장" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "modules", mods } } } } }, out bool g2);
      Check(!g2 && ge.Contains("서랍 앞판 높이 345"), "속서랍이 서랍보다 크면 안내");
      var ex = new System.Collections.Generic.List<object> {
        new System.Collections.Generic.Dictionary<string, object> { { "view", "front" }, { "shape", "line" }, { "x0", 100.0 }, { "y0", 1000.0 }, { "x1", 900.0 }, { "y1", 1000.0 }, { "dashed", true } },
        new System.Collections.Generic.Dictionary<string, object> { { "view", "top" }, { "shape", "rect" }, { "x0", 0.0 }, { "y0", 0.0 }, { "x1", 300.0 }, { "y1", 300.0 }, { "text", "콘센트" } } };
      string g3r = t11.Execute(new ToolCall { Name = "update_furniture", Args = { { "id", "주방 하부장" }, { "changes", new System.Collections.Generic.Dictionary<string, object> { { "extras", ex } } } } }, out bool g3);
      Check(g3 && b11.Drawing.Lines.Any(l => l.Layer == "EXTRA-HIDDEN" && l.P.Y == 1000 && l.P.X == 100) && b11.Drawing.Texts.Any(x => x.S == "콘센트" && x.At.Y < -1000), "extras: 정면도 점선 + TOP VIEW 사각형·글자");
    }
    Console.WriteLine("[도구 정의]");
    var defs = tools.Definitions();
    Console.WriteLine("    " + string.Join(", ", defs.Select(d => d.Name)));
    var hs = (System.Collections.Generic.Dictionary<string, object>)defs.First(d => d.Name == "add_hinged_wardrobe").Schema["properties"];
    Check(hs.ContainsKey("depth") && hs.ContainsKey("shelves_per_section"), "여닫이장 도구에 입력 항목 포함");
    Console.WriteLine(fails == 0 ? "\n전체 통과 ✅" : $"\n실패 {fails}개 ❌");
    return fails; } }
