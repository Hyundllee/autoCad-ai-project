using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AiCad.Ui
{
    /// <summary>
    /// API 키 암호화 (Windows DPAPI, 현재 Windows 사용자만 풀 수 있음).
    /// .NET 4.8 / 8 / 10 모두 같은 코드로 쓰려고 crypt32.dll을 직접 부른다 (추가 라이브러리 없음).
    /// </summary>
    public static class SecretStore
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DataBlob { public int cbData; public IntPtr pbData; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DataBlob pDataIn, string szDataDescr, IntPtr pOptionalEntropy,
                                                    IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
                                                      IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] data = Encoding.UTF8.GetBytes(plain);
            return Convert.ToBase64String(Run(data, true));
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(stored), false)); }
            catch (FormatException) { return ""; }
            catch (InvalidOperationException) { return ""; }   // 다른 PC·사용자에서 저장된 값
        }

        private static byte[] Run(byte[] input, bool protect)
        {
            var inBlob = new DataBlob { cbData = input.Length, pbData = Marshal.AllocHGlobal(input.Length) };
            var outBlob = new DataBlob();
            try
            {
                Marshal.Copy(input, 0, inBlob.pbData, input.Length);
                bool ok = protect
                    ? CryptProtectData(ref inBlob, "AiCadAssistant", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob)
                    : CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob);
                if (!ok) throw new InvalidOperationException("API 키 암호화/복호화 실패 (오류 " + Marshal.GetLastWin32Error() + ")");
                var result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
    }

    /// <summary>AI 연결 설정 (%APPDATA%\AiCadAssistant\settings.txt, 키는 암호화)</summary>
    public static class AiSettings
    {
        public const string Claude = "claude";
        public const string OpenAI = "openai";
        /// <summary>개인용: PC의 Claude Code(claude -p)로 내 Claude 구독 사용 (API 키 없음). 판매용에서는 뺀다.</summary>
        public const string ClaudeCode = "claudecode";

        private static string Norm(string v) => v == OpenAI ? OpenAI : v == ClaudeCode ? ClaudeCode : Claude;

        public static string Provider
        {
            get => Norm(Settings.Get("ai_provider"));
            set => Settings.Set("ai_provider", Norm(value));
        }

        /// <summary>Claude Code 실행 파일 위치 (비우면 자동으로 찾음)</summary>
        public static string ClaudeExe
        {
            get => Settings.Get("claude_exe") ?? "";
            set => Settings.Set("claude_exe", (value ?? "").Trim().Trim('"'));
        }

        /// <summary>바로 쓸 수 있는지: API 방식은 키가 있어야, 구독 방식은 claude를 찾을 수 있어야</summary>
        public static bool Ready(string provider)
            => provider == ClaudeCode ? Ai.ClaudeCodeProvider.FindExe(ClaudeExe) != null : HasKey(provider);

        public static string Model(string provider) => Settings.Get("model_" + provider) ?? "";
        public static void SetModel(string provider, string model) => Settings.Set("model_" + provider, (model ?? "").Trim());

        public static string Key(string provider) => SecretStore.Unprotect(Settings.Get("key_" + provider));
        public static void SetKey(string provider, string key) => Settings.Set("key_" + provider, SecretStore.Protect((key ?? "").Trim()));
        public static bool HasKey(string provider) => !string.IsNullOrEmpty(Settings.Get("key_" + provider));

        public static Ai.IAiProvider Create()
        {
            string p = Provider;
            if (p == OpenAI) return new Ai.OpenAiProvider(Key(OpenAI), Model(OpenAI));
            if (p == ClaudeCode) return new Ai.ClaudeCodeProvider(ClaudeExe, Model(ClaudeCode));
            return new Ai.ClaudeProvider(Key(Claude), Model(Claude));
        }
    }
}
