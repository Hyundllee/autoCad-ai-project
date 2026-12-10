using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AiCad.Ai
{
    /// <summary>
    /// 개인용: PC에 설치된 Claude Code(claude -p)를 불러서 내 Claude 구독(Pro·Max 등)으로 쓴다. API 키가 필요 없다.
    ///
    /// ※ 개인 사용 전용. Anthropic은 다른 회사 제품이 고객의 Claude 구독(Free·Pro·Max) 로그인으로
    ///   요청을 대신 보내는 것을 허용하지 않는다. 판매용 버전에서는 이 연결을 빼고 API 키 방식만 둔다.
    ///
    /// 동작: claude 기본 도구(파일·명령 실행 등)는 모두 끄고, 우리 안내문으로 바꾼 뒤,
    /// AI가 "부를 도구 목록"을 JSON 글로 답하게 해서 기존 도구 실행 흐름에 그대로 태운다.
    /// </summary>
    public sealed class ClaudeCodeProvider : IAiProvider
    {
        public const string DefaultModel = "sonnet";
        public int TimeoutSeconds = 180;
        private readonly string exePath;   // 비어 있으면 자동으로 찾는다
        private int callSeq;

        public ClaudeCodeProvider(string exePath, string model)
        {
            this.exePath = (exePath ?? "").Trim().Trim('"');
            Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        }

        public string DisplayName => "Claude 구독";

        /// <summary>claude가 마지막으로 알려 준 구독 한도 정보 (없으면 null)</summary>
        public LimitInfo LastLimit { get; private set; }

        /// <summary>구독 사용 한도 (claude stream-json의 rate_limit_event). 필드가 없을 수 있어 모두 선택 값.</summary>
        public sealed class LimitInfo
        {
            public string Status;        // allowed | allowed_warning | rejected …
            public string Type;          // five_hour | seven_day …
            public DateTime? ResetsAt;   // 현지 시각
            public double? UsedPercent;  // 0~100

            public string Text()
            {
                string kind;
                switch (Type ?? "")
                {
                    case "five_hour": kind = "5시간 한도"; break;
                    case "seven_day": kind = "주간 한도"; break;
                    case "seven_day_opus": kind = "주간 Opus 한도"; break;
                    case "seven_day_sonnet": kind = "주간 Sonnet 한도"; break;
                    case "": kind = "구독 한도"; break;
                    default: kind = Type.Replace('_', ' ') + " 한도"; break;
                }
                var parts = new List<string>();
                string st = (Status ?? "").ToLowerInvariant();
                if (st == "rejected") parts.Add("⛔ " + kind + " 도달");
                else if (st.Contains("warning")) parts.Add("⚠ " + kind + " 거의 다 씀");
                else parts.Add(kind);
                if (UsedPercent.HasValue) parts.Add($"{Math.Round(UsedPercent.Value):0}% 사용 (남은 {Math.Max(0, 100 - Math.Round(UsedPercent.Value)):0}%)");
                else if (st == "allowed") parts.Add("여유 있음");
                if (ResetsAt.HasValue)
                {
                    var r = ResetsAt.Value;
                    parts.Add((r.Date == DateTime.Now.Date ? r.ToString("HH:mm", CultureInfo.InvariantCulture) : r.ToString("M/d HH:mm", CultureInfo.InvariantCulture)) + " 초기화");
                }
                return string.Join(" · ", parts);
            }

            public static LimitInfo From(Dictionary<string, object> d)
            {
                object Get(params string[] keys) { foreach (var k in keys) if (d.TryGetValue(k, out object v) && v != null) return v; return null; }
                var li = new LimitInfo
                {
                    Status = Convert.ToString(Get("status"), CultureInfo.InvariantCulture),
                    Type = Convert.ToString(Get("rateLimitType", "rate_limit_type", "type"), CultureInfo.InvariantCulture),
                };
                object u = Get("utilization", "usedPercent", "used_percent", "percent");
                if (u is double || u is int || u is long)
                {
                    double x = Convert.ToDouble(u, CultureInfo.InvariantCulture);
                    li.UsedPercent = x <= 1.0 ? x * 100 : x;
                }
                object ra = Get("resetsAt", "resets_at");
                if (ra is double || ra is int || ra is long)
                {
                    double t = Convert.ToDouble(ra, CultureInfo.InvariantCulture);
                    if (t > 1e12) t /= 1000;   // 밀리초면 초로
                    li.ResetsAt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime();
                }
                else if (ra is string rs && DateTime.TryParse(rs, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime dt))
                    li.ResetsAt = DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime();
                return li;
            }
        }
        public string Model { get; }

        // ---------------- claude 실행 파일 찾기 ----------------

        /// <summary>claude 실행 파일 경로. 못 찾으면 null.</summary>
        public static string FindExe(string preferred = null)
        {
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                string p = preferred.Trim().Trim('"');
                return File.Exists(p) ? p : null;
            }
            bool win = Path.DirectorySeparatorChar == '\\';
            string[] names = win ? new[] { "claude.exe", "claude.cmd" } : new[] { "claude" };
            var dirs = new List<string>();
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".local", "bin"));        // 공식 설치 프로그램 위치
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(appData)) dirs.Add(Path.Combine(appData, "npm"));            // npm 설치 위치
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                if (!string.IsNullOrWhiteSpace(d)) dirs.Add(d.Trim().Trim('"'));
            foreach (string d in dirs)
                foreach (string n in names)
                {
                    try { string f = Path.Combine(d, n); if (File.Exists(f)) return f; }
                    catch (ArgumentException) { }   // PATH에 이상한 글자가 있는 항목
                }
            return null;
        }

        // ---------------- 보낼 내용 만들기 ----------------

        /// <summary>안내문 파일 내용: 우리 고정 안내문 + 도구 목록 + 답하는 형식</summary>
        public static string BuildSystem(SystemPrompt system, IList<ToolDef> tools)
        {
            var sb = new StringBuilder(system.Static);
            sb.Append("\n\n## 답하는 형식 (반드시 지킨다)\n");
            if (tools.Count == 0)
            {
                sb.Append("도구는 없다. JSON 한 개로만 답한다: {\"text\":\"사용자에게 보일 글\",\"calls\":[]}\n");
                return sb.ToString();
            }
            sb.Append("너는 파일·명령 도구를 쓸 수 없고, 아래 '도면 도구'만 쓸 수 있다. 도구는 직접 실행하지 말고 부를 목록만 적는다.\n");
            sb.Append("답은 JSON 한 개만 쓴다. 앞뒤에 다른 글, ``` 표시를 붙이지 않는다.\n");
            sb.Append("{\"text\":\"사용자에게 보일 글(없으면 빈 문자열)\",\"calls\":[{\"name\":\"도구 이름\",\"args\":{…}}]}\n");
            sb.Append("- 도구를 부르지 않을 때는 \"calls\":[]\n");
            sb.Append("- 도구 실행 결과는 다음 대화에 '[도구 결과]'로 들어온다. 결과를 본 뒤 다시 같은 형식으로 답한다.\n\n");
            sb.Append("## 도면 도구 (args는 각 도구의 JSON Schema를 따른다)\n");
            foreach (var t in tools)
                sb.Append("- ").Append(t.Name).Append(": ").Append(t.Description)
                  .Append("\n  args: ").Append(MiniJson.Serialize(t.Schema)).Append('\n');
            return sb.ToString();
        }

        /// <summary>표준 입력으로 보낼 내용: 지금 도면 + 최근 대화</summary>
        public static string BuildInput(SystemPrompt system, IList<ChatMessage> history)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(system.Dynamic)) sb.Append(system.Dynamic.TrimEnd()).Append("\n\n");
            sb.Append("## 대화\n");
            foreach (var m in history)
            {
                if (m.Role == "user") sb.Append("[사용자] ").Append(m.Text).Append('\n');
                else if (m.Role == "tool") sb.Append("[도구 결과] ").Append(m.ToolName).Append(": ").Append(m.Text).Append('\n');
                else
                {
                    var calls = m.Calls.Select(c => (object)new Dictionary<string, object> { { "name", c.Name }, { "args", c.Args } }).ToList();
                    sb.Append("[도우미] ").Append(MiniJson.Serialize(new Dictionary<string, object> { { "text", m.Text ?? "" }, { "calls", calls } })).Append('\n');
                }
            }
            sb.Append("\n위 대화에 이어서 [도우미]의 다음 답을 정해진 JSON 형식으로만 써라.");
            return sb.ToString();
        }

        /// <summary>claude에 넘길 인자. 기본 도구·MCP·슬래시 명령을 끄고, 세션 기록을 남기지 않는다.</summary>
        public string BuildArgs(string systemFile)
        {
            return string.Join(" ", new[]
            {
                "-p",
                "--output-format", "stream-json", "--verbose",   // 한 줄씩: 한도 정보(rate_limit_event) + 마지막 결과(result)
                "--model", Quote(Model),
                "--system-prompt-file", Quote(systemFile),
                "--tools", "\"\"",
                "--strict-mcp-config",
                "--disable-slash-commands",
                "--no-session-persistence",
                "--max-turns", "1",
            });
        }

        private static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "") + "\"";

        // ---------------- 결과 읽기 ----------------

        /// <summary>claude 결과 → AiReply. stream-json(여러 줄)과 json(한 줄) 모두 읽는다.</summary>
        public AiReply ParseOutput(string stdout)
        {
            Dictionary<string, object> d = null;
            foreach (var raw in (stdout ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith("{", StringComparison.Ordinal)) continue;
                Dictionary<string, object> m;
                try { m = MiniJson.Parse(line) as Dictionary<string, object>; }
                catch (FormatException) { continue; }
                if (m == null) continue;
                string type = m.TryGetValue("type", out object ty) ? Convert.ToString(ty, CultureInfo.InvariantCulture) : "";
                if (type == "rate_limit_event" && m.TryGetValue("rate_limit_info", out object ri) && ri is Dictionary<string, object> rid)
                    LastLimit = LimitInfo.From(rid);
                else if (type == "result" || m.ContainsKey("result")) d = m;
            }
            if (d == null)
            {
                try { d = MiniJson.Parse(LastJsonLine(stdout)) as Dictionary<string, object>; }
                catch (FormatException) { d = null; }
            }
            if (d == null) throw new AiError("[Claude 구독] 응답을 읽을 수 없습니다\n  자세히: " + Short(stdout));

            string result = d.TryGetValue("result", out object rs) ? Convert.ToString(rs, CultureInfo.InvariantCulture) ?? "" : "";
            bool isError = d.TryGetValue("is_error", out object ie) && ie is bool b && b;
            string subtype = d.TryGetValue("subtype", out object st) ? Convert.ToString(st, CultureInfo.InvariantCulture) : "";
            if (isError || (subtype ?? "").StartsWith("error", StringComparison.Ordinal))
                throw Friendly(result.Length > 0 ? result : subtype);

            var r = new AiReply { StopReason = subtype };
            if (d.TryGetValue("usage", out object u) && u is Dictionary<string, object> ud)
            {
                r.InputTokens = Int(ud, "input_tokens");
                r.OutputTokens = Int(ud, "output_tokens");
                r.CacheRead = Int(ud, "cache_read_input_tokens");
                r.CacheWrite = Int(ud, "cache_creation_input_tokens");
            }
            ReadAnswer(result, r);
            return r;
        }

        /// <summary>AI 답(JSON 글)에서 text와 calls를 꺼낸다. JSON이 아니면 글 전체를 답으로 본다.</summary>
        public void ReadAnswer(string result, AiReply r)
        {
            string s = (result ?? "").Trim();
            int a = s.IndexOf('{'), z = s.LastIndexOf('}');
            Dictionary<string, object> ans = null;
            if (a >= 0 && z > a)
            {
                try { ans = MiniJson.Parse(s.Substring(a, z - a + 1)) as Dictionary<string, object>; }
                catch (FormatException) { ans = null; }
            }
            if (ans == null || !(ans.ContainsKey("text") || ans.ContainsKey("calls"))) { r.Text = s; return; }
            r.Text = ans.TryGetValue("text", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture) ?? "" : "";
            if (ans.TryGetValue("calls", out object cs) && cs is List<object> list)
                foreach (var item in list.OfType<Dictionary<string, object>>())
                {
                    string name = item.TryGetValue("name", out object n) ? Convert.ToString(n, CultureInfo.InvariantCulture) : "";
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    r.Calls.Add(new ToolCall
                    {
                        Id = "cc_" + Interlocked.Increment(ref callSeq).ToString(CultureInfo.InvariantCulture),
                        Name = name.Trim(),
                        Args = item.TryGetValue("args", out object g) && g is Dictionary<string, object> args ? args : new Dictionary<string, object>(),
                    });
                }
        }

        private static string LastJsonLine(string stdout)
        {
            string s = (stdout ?? "").Trim();
            if (s.StartsWith("{", StringComparison.Ordinal)) return s;
            // 혹시 앞에 다른 글(경고 등)이 찍혔으면 마지막 { … } 줄을 쓴다
            var lines = s.Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
                if (lines[i].TrimStart().StartsWith("{", StringComparison.Ordinal)) return string.Join("\n", lines, i, lines.Length - i);
            return s;
        }

        private static int Int(Dictionary<string, object> d, string k)
            => d.TryGetValue(k, out object v) && v != null ? (int)Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0;

        private static string Short(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 300 ? s.Substring(0, 300) + "…" : s;
        }

        /// <summary>claude 오류 글을 알아보기 쉬운 한글 안내로</summary>
        public static AiError Friendly(string raw)
        {
            string t = (raw ?? "").Trim();
            string low = t.ToLowerInvariant();
            string head;
            if (low.Contains("login") || low.Contains("log in") || low.Contains("not logged") || low.Contains("authenticat") || low.Contains("oauth") || low.Contains("invalid api key"))
                head = "Claude 로그인이 필요합니다. PowerShell에서 claude 를 한 번 실행해 내 Claude 계정으로 로그인한 뒤 다시 시도하세요";
            else if (low.Contains("usage limit") || low.Contains("rate limit") || low.Contains("limit reached") || low.Contains("limit will reset") || low.Contains("overloaded"))
                head = "구독 사용 한도에 걸렸거나 서버가 바쁩니다. 한도가 풀린 뒤(또는 잠시 후) 다시 시도하세요";
            else if (low.Contains("model") && (low.Contains("not found") || low.Contains("invalid") || low.Contains("not available")))
                head = "모델 이름을 확인하세요 (sonnet · haiku · opus)";
            else if (low.Contains("max turns") || low.Contains("max_turns"))
                head = "AI가 한 번에 답을 끝내지 못했습니다. 요청을 조금 짧게 나눠서 다시 해 보세요";
            else head = "Claude Code 실행 중 오류";
            return new AiError("[Claude 구독] " + head + (t.Length > 0 ? "\n  자세히: " + Short(t) : ""));
        }

        // ---------------- 실행 ----------------

        public async Task<AiReply> SendAsync(SystemPrompt system, IList<ChatMessage> history, IList<ToolDef> tools, CancellationToken ct)
        {
            string exe = FindExe(exePath);
            if (exe == null)
                throw new AiError(string.IsNullOrEmpty(exePath)
                    ? "[Claude 구독] Claude Code(claude)를 찾지 못했습니다. Claude Code를 설치하고 PowerShell에서 claude 를 한 번 실행해 로그인하세요.\n  설치돼 있다면 설정에서 claude 실행 파일 위치를 직접 넣어 주세요"
                    : "[Claude 구독] 설정의 claude 실행 파일이 없습니다: " + exePath);

            // 빈 작업 폴더에서 실행: 다른 폴더의 CLAUDE.md·설정·hook이 끼어들지 않게
            string work = Path.Combine(Path.GetTempPath(), "AiCadAssistant", "claude");
            Directory.CreateDirectory(work);
            string sysFile = Path.Combine(work, "system-" + Guid.NewGuid().ToString("N") + ".md");
            File.WriteAllText(sysFile, BuildSystem(system, tools), new UTF8Encoding(false));
            try
            {
                var run = await RunProcess(exe, BuildArgs(sysFile), work, BuildInput(system, history), ct).ConfigureAwait(false);
                if (run.ExitCode != 0 && !run.Stdout.TrimStart().StartsWith("{", StringComparison.Ordinal))
                    throw Friendly(run.Stderr.Trim().Length > 0 ? run.Stderr : run.Stdout);
                return ParseOutput(run.Stdout);
            }
            finally
            {
                try { File.Delete(sysFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private sealed class RunResult { public int ExitCode; public string Stdout = "", Stderr = ""; }

        private Task<RunResult> RunProcess(string exe, string args, string cwd, string input, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    WorkingDirectory = cwd,
                };
                if (exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
                {
                    // npm으로 설치한 claude.cmd는 cmd를 거쳐 실행
                    psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
                    psi.Arguments = "/d /s /c \"\"" + exe + "\" " + args + "\"";
                }
                else { psi.FileName = exe; psi.Arguments = args; }
                // API 키 환경 변수가 있으면 claude가 구독 대신 API 요금으로 쓰므로 뺀다
                psi.EnvironmentVariables.Remove("ANTHROPIC_API_KEY");
                psi.EnvironmentVariables.Remove("ANTHROPIC_AUTH_TOKEN");
                psi.EnvironmentVariables["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";

                Process p;
                try { p = Process.Start(psi); }
                catch (System.ComponentModel.Win32Exception ex) { throw new AiError("[Claude 구독] claude를 실행하지 못했습니다\n  자세히: " + ex.Message); }
                using (p)
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    try
                    {
                        using (var w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)))
                            w.Write(input);   // 다 쓰면 닫아서 입력 끝을 알린다
                    }
                    catch (IOException) { }   // claude가 먼저 끝난 경우 (오류는 아래 출력으로 알 수 있다)

                    int waited = 0;
                    while (!p.WaitForExit(200))
                    {
                        waited += 200;
                        if (ct.IsCancellationRequested || waited > TimeoutSeconds * 1000)
                        {
                            try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                            ct.ThrowIfCancellationRequested();
                            throw new AiError($"[Claude 구독] {TimeoutSeconds}초 안에 답이 없어 멈췄습니다. 다시 시도하세요");
                        }
                    }
                    p.WaitForExit();
                    return new RunResult { ExitCode = p.ExitCode, Stdout = outTask.Result ?? "", Stderr = errTask.Result ?? "" };
                }
            }, CancellationToken.None);
        }
    }
}
