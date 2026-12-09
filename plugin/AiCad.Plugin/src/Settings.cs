using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AiCad
{
    /// <summary>사용자 설정: %APPDATA%\AiCadAssistant\settings.txt (키=값)</summary>
    public static class Settings
    {
        private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiCadAssistant");
        private static string FilePath => Path.Combine(Dir, "settings.txt");

        private static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(FilePath)) return d;
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int k = line.IndexOf('=');
                    if (k > 0) d[line.Substring(0, k).Trim()] = line.Substring(k + 1).Trim();
                }
            }
            catch (IOException) { }
            return d;
        }

        public static string Get(string key)
        {
            return Read().TryGetValue(key, out string v) ? v : null;
        }

        public static void Set(string key, string value)
        {
            try
            {
                var d = Read();
                d[key] = value;
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                foreach (var kv in d) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string LastJson
        {
            get => Get("last_json");
            set => Set("last_json", value);
        }
    }
}
