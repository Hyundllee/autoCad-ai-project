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

        public const string Script = @"
param([string]$Lang = 'ko-KR')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
function Say($s) { [Console]::Out.WriteLine($s); [Console]::Out.Flush() }
try {
  Add-Type -AssemblyName System.Runtime.WindowsRuntime
  $asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
  function Await($op, [Type]$t) { $task = $asTask.MakeGenericMethod($t).Invoke($null, @($op)); [void]$task.Wait(-1); $task.Result }
  [void][Windows.Media.SpeechRecognition.SpeechRecognizer, Windows.Media.SpeechRecognition, ContentType = WindowsRuntime]
  [void][Windows.Globalization.Language, Windows.Globalization, ContentType = WindowsRuntime]
  $language = [Windows.Globalization.Language]::new($Lang)
  $rec = [Windows.Media.SpeechRecognition.SpeechRecognizer]::new($language)
  $rec.Timeouts.InitialSilenceTimeout = [TimeSpan]::FromSeconds(20)
  $rec.Timeouts.EndSilenceTimeout = [TimeSpan]::FromMilliseconds(1200)
  $rec.Timeouts.BabbleTimeout = [TimeSpan]::FromSeconds(0)
  $c = Await ($rec.CompileConstraintsAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionCompilationResult])
  if ($c.Status -ne 'Success') { Say ('ERR compile ' + $c.Status); exit 2 }
  Say 'READY'
  while ($true) {
    $r = Await ($rec.RecognizeAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionResult])
    if ($r.Status -eq 'Success') { if ($r.Text) { Say ('TEXT ' + $r.Text) } }
    else { Say ('STATUS ' + $r.Status); Start-Sleep -Milliseconds 500 }
  }
} catch {
  $m = $_.Exception.Message
  if ($_.Exception.InnerException) { $m = $_.Exception.InnerException.Message }
  $h = ''
  try { $h = '{0:X8}' -f $_.Exception.HResult } catch {}
  Say ('ERR ' + $h + ' ' + $m)
  exit 1
}
";

        public void Start(string lang = "ko-KR")
        {
            Stop();
            string dir = Path.Combine(Path.GetTempPath(), "AiCadAssistant");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "listen.ps1");
            File.WriteAllText(file, Script, new UTF8Encoding(true));   // PowerShell 5.1은 BOM이 있어야 UTF-8로 읽는다
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(ps)) ps = "powershell.exe";
            var psi = new ProcessStartInfo
            {
                FileName = ps,
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{file}\" -Lang {lang}",
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                string line = e.Data.Trim();
                int sp = line.IndexOf(' ');
                string kind = sp < 0 ? line : line.Substring(0, sp), rest = sp < 0 ? "" : line.Substring(sp + 1);
                OnLine?.Invoke(kind, rest);
            };
            proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) OnLine?.Invoke("ERR", e.Data.Trim()); };
            var me = proc;
            proc.Exited += (s, e) => { int code = 0; try { code = me.ExitCode; } catch (InvalidOperationException) { } if (me == proc) OnExit?.Invoke(code); };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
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
            string e = err ?? "";
            if (e.Contains("80045509") || e.IndexOf("privacy", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Windows의 '온라인 음성 인식'이 꺼져 있어요. Windows 설정 > 개인 정보 및 보안 > 음성 에서 '온라인 음성 인식'을 켠 뒤 다시 켜 주세요.";
            if (e.Contains("80070005") || e.IndexOf("access", StringComparison.OrdinalIgnoreCase) >= 0)
                return "마이크 사용이 막혀 있어요. Windows 설정 > 개인 정보 및 보안 > 마이크 에서 '데스크톱 앱이 마이크에 액세스하도록 허용'을 켜 주세요.";
            if (e.Contains("8004503A") || e.IndexOf("language", StringComparison.OrdinalIgnoreCase) >= 0 || e.Contains("TopicLanguageNotSupported"))
                return "한국어 음성 인식을 쓸 수 없어요. Windows 설정 > 시간 및 언어 > 언어 및 지역 > 한국어 > 언어 옵션에서 '음성 인식'을 설치해 주세요.";
            if (e.IndexOf("microphone", StringComparison.OrdinalIgnoreCase) >= 0 || e.Contains("AudioQualityFailure"))
                return "마이크를 찾지 못했어요. 마이크 연결과 Windows 소리 설정의 입력 장치를 확인해 주세요.";
            return "음성 인식을 시작하지 못했어요: " + e;
        }
    }
}
