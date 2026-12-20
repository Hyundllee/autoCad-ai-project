using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace AiCad.Ui
{
    /// <summary>
    /// 항상 듣기: Windows에 들어 있는 Microsoft 음성 인식(Windows.Media.SpeechRecognition, 한국어)을
    /// Windows PowerShell 5.1로 실행해서 말한 문장을 한 줄씩 받는다.
    /// (플러그인 DLL에 WinRT 참조를 넣지 않아도 되므로 AutoCAD 2023~2027 모두 같은 방식으로 동작)
    ///
    /// 출력 줄: READY | TEXT 문장 | STATUS 상태 | ERR 이유
    /// </summary>
    public sealed class VoiceListener : IDisposable
    {
        private Process proc;
        /// <summary>한 줄씩 (다른 스레드에서 불림)</summary>
        public Action<string, string> OnLine;   // (종류, 내용)
        public Action<int> OnExit;
        public bool Running => proc != null && !proc.HasExited;

        /// <summary>마지막 실행 기록 (문제 확인용): %APPDATA%\AiCadAssistant\voice.log</summary>
        /// <summary>음성 인식 엔진(언어 팩)이 아예 없는 경우 — 이때는 Windows 음성 입력(Win+H)으로 조용히 바꾼다</summary>
        public static bool IsMissingEngine(string e)
            => e != null && (e.Contains("NoSpeechLanguage") || e.Contains("TopicLanguageNotSupported") || e.Contains("80070002") || e.Contains("지정된 파일을 찾을 수 없습니다"));

        public static string LogPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiCadAssistant", "voice.log");

        // 출력: INFO … | READY | TEXT 문장 | STATUS 상태 | ERR 이유
        // -Once: 한 문장만 듣고 끝 (🎤 말하기). 없으면 계속 듣기 (👂 동구리).
        // 고친 점 (0.7.0): 인식 실패 상태(네트워크·마이크·언어)를 조용히 무시하던 것 → 3번 연속이면 ERR로 알림,
        //   한국어 음성 인식이 설치됐는지 먼저 확인, BOM 없는 UTF-8 출력, WinRT 대기를 MTA로.
        public const string Script = @"
param([string]$Lang = 'ko-KR', [switch]$Once)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$out = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$out.AutoFlush = $true
function Say($s) { $out.WriteLine($s) }
try {
  Add-Type -AssemblyName System.Runtime.WindowsRuntime
  $asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
  function Await($op, [Type]$t) { $task = $asTask.MakeGenericMethod($t).Invoke($null, @($op)); [void]$task.Wait(-1); $task.Result }
  [void][Windows.Media.SpeechRecognition.SpeechRecognizer, Windows.Media.SpeechRecognition, ContentType = WindowsRuntime]
  [void][Windows.Globalization.Language, Windows.Globalization, ContentType = WindowsRuntime]
  $langs = @([Windows.Media.SpeechRecognition.SpeechRecognizer]::SupportedTopicLanguages | ForEach-Object { $_.LanguageTag })
  Say ('INFO os=' + [Environment]::OSVersion.Version + ' langs=' + ($langs -join ','))
  if ($langs.Count -eq 0) { Say 'ERR NoSpeechLanguage'; exit 3 }
  if (-not ($langs -contains $Lang)) { Say ('ERR TopicLanguageNotSupported ' + $Lang); exit 3 }
  $language = [Windows.Globalization.Language]::new($Lang)
  $rec = [Windows.Media.SpeechRecognition.SpeechRecognizer]::new($language)
  if ($Once) { $rec.Timeouts.InitialSilenceTimeout = [TimeSpan]::FromSeconds(8) } else { $rec.Timeouts.InitialSilenceTimeout = [TimeSpan]::FromSeconds(20) }
  $rec.Timeouts.EndSilenceTimeout = [TimeSpan]::FromMilliseconds(1200)
  $c = Await ($rec.CompileConstraintsAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionCompilationResult])
  if ([string]$c.Status -ne 'Success') { Say ('ERR compile ' + $c.Status); exit 2 }
  Say 'READY'
  $bad = 0; $last = ''
  while ($true) {
    $r = Await ($rec.RecognizeAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionResult])
    $st = [string]$r.Status
    if ($st -eq 'Success') {
      $bad = 0
      if ($r.Text) { Say ('TEXT ' + $r.Text) } else { Say 'STATUS NoMatch' }
      if ($Once) { exit 0 }
    } elseif ($st -eq 'TimeoutExceeded' -or $st -eq 'UserCanceled' -or $st -eq 'PauseLimitExceeded') {
      $bad = 0
      if ($Once) { Say ('STATUS ' + $st); exit 0 }
    } else {
      Say ('STATUS ' + $st)
      if ($st -eq $last) { $bad++ } else { $bad = 1; $last = $st }
      if ($Once -or $bad -ge 3) { Say ('ERR ' + $st); exit 4 }
      Start-Sleep -Milliseconds 800
    }
  }
} catch {
  $m = $_.Exception.Message
  if ($_.Exception.InnerException) { $m = $_.Exception.InnerException.Message }
  $h = ''
  try { $h = '{0:X8}' -f $_.Exception.HResult } catch {}
  try { if ($_.Exception.InnerException) { $h = '{0:X8}' -f $_.Exception.InnerException.HResult } } catch {}
  Say ('ERR ' + $h + ' ' + $m)
  exit 1
}
";

        private readonly object logLock = new object();

        private void Log(string line)
        {
            lock (logLock)
            {
                try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff ") + line + Environment.NewLine, new UTF8Encoding(false)); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>once = 한 문장만 듣고 끝 (🎤 말하기)</summary>
        public void Start(string lang = "ko-KR", bool once = false)
        {
            Stop();
            string dir = Path.Combine(Path.GetTempPath(), "AiCadAssistant");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "listen.ps1");
            File.WriteAllText(file, Script, new UTF8Encoding(true));   // PowerShell 5.1은 BOM이 있어야 UTF-8로 읽는다
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.WriteAllText(LogPath, $"MOA CAD 음성 인식 기록 ({DateTime.Now:yyyy-MM-dd HH:mm}, {(once ? "말하기" : "항상 듣기")}, {lang}){Environment.NewLine}", new UTF8Encoding(false));
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(ps)) ps = "powershell.exe";
            if (string.IsNullOrWhiteSpace(lang) || lang.IndexOfAny(new[] { ' ', '"', '\'', ';' }) >= 0) lang = "ko-KR";
            var psi = new ProcessStartInfo
            {
                FileName = ps,
                Arguments = $"-NoProfile -NonInteractive -MTA -ExecutionPolicy Bypass -File \"{file}\" -Lang {lang}" + (once ? " -Once" : ""),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                string line = e.Data.Trim().TrimStart('\uFEFF');
                Log(line);
                int sp = line.IndexOf(' ');
                string kind = sp < 0 ? line : line.Substring(0, sp), rest = sp < 0 ? "" : line.Substring(sp + 1);
                OnLine?.Invoke(kind, rest);
            };
            proc.ErrorDataReceived += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                Log("STDERR " + e.Data.Trim());
                OnLine?.Invoke("ERR", e.Data.Trim());
            };
            var me = proc;
            proc.Exited += (s, e) =>
            {
                int code = 0;
                // 남은 출력(ERR 줄)을 먼저 다 받은 뒤 끝났다고 알린다 — 그래야 '왜' 멈췄는지 안내할 수 있다
                try { me.WaitForExit(); code = me.ExitCode; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                Log("EXIT " + code);
                if (me == proc) OnExit?.Invoke(code);
            };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            Log("START " + psi.FileName + " " + psi.Arguments);
        }

        public void Stop()
        {
            var p = proc;
            proc = null;
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            p.Dispose();
        }

        public void Dispose() => Stop();

        /// <summary>오류 줄을 알아보기 쉬운 한글 안내로</summary>
        public static string Explain(string err)
        {
            if (IsMissingEngine(err))
                return "이 PC에는 Windows 음성 인식 언어가 설치돼 있지 않아요. 설정 > 시간 및 언어 > 언어 및 지역 > 한국어 > 언어 옵션에서 '음성 인식'을 설치하면 👂 항상 듣기를 쓸 수 있어요.";

            string e = err ?? "";
            if (e.Contains("80045509") || e.IndexOf("privacy", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Windows의 '온라인 음성 인식'이 꺼져 있어요. Windows 설정 > 개인 정보 및 보안 > 음성 에서 '온라인 음성 인식'을 켠 뒤 다시 켜 주세요.";
            if (e.Contains("80070005") || e.IndexOf("access", StringComparison.OrdinalIgnoreCase) >= 0)
                return "마이크 사용이 막혀 있어요. Windows 설정 > 개인 정보 및 보안 > 마이크 에서 '데스크톱 앱이 마이크에 액세스하도록 허용'을 켜 주세요.";
            if (e.Contains("8004503A") || e.IndexOf("language", StringComparison.OrdinalIgnoreCase) >= 0 || e.Contains("TopicLanguageNotSupported"))
                return "한국어 음성 인식을 쓸 수 없어요. Windows 설정 > 시간 및 언어 > 언어 및 지역 > 한국어 > 언어 옵션에서 '음성 인식'을 설치해 주세요.";
            if (e.Contains("NetworkFailure"))
                return "음성 인식 서버에 연결하지 못했어요. Microsoft 음성 인식은 인터넷이 필요해요 (회사 방화벽·폐쇄망이면 막힐 수 있어요). 인터넷 연결과 Windows '온라인 음성 인식'을 확인해 주세요.";
            if (e.Contains("MicrophoneUnavailable") || e.IndexOf("microphone", StringComparison.OrdinalIgnoreCase) >= 0)
                return "마이크를 찾지 못했어요. 마이크 연결과 Windows 소리 설정의 입력 장치(기본 장치)를 확인해 주세요.";
            if (e.Contains("AudioQualityFailure"))
                return "소리가 너무 작거나 시끄러워서 알아듣지 못했어요. 마이크 볼륨(Windows 소리 설정 > 입력)을 올리고 다시 말해 주세요.";
            if (e.Contains("GrammarCompilationFailure") || e.Contains("compile"))
                return "음성 인식 준비에 실패했어요. Windows 설정 > 시간 및 언어 > 음성에서 한국어 음성 인식이 설치됐는지 확인해 주세요.";
            return "음성 인식을 시작하지 못했어요: " + e + "\n자세한 기록: " + LogPath;
        }
    }
}
