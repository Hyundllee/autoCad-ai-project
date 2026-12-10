using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace AiCad.Engine
{
    /// <summary>
    /// 작도 규칙(rules.json). 점(.) 경로로 꺼낸다: R.N("clearance.door_floor")
    /// 기본 규칙은 DLL 안에 들어 있고, %APPDATA%\AiCadAssistant\rules.json이 있으면 그것을 쓴다.
    /// </summary>
    public sealed class Rules
    {
        public readonly Dictionary<string, object> Data;
        /// <summary>사용자가 저장한 기호 모양 (예: "garment" → 내 셔츠). 없으면 기본 모양.</summary>
        public readonly Dictionary<string, Shape> Shapes = new Dictionary<string, Shape>();

        public Rules(Dictionary<string, object> data) { Data = data; }

        public static Rules FromJson(string json)
        {
            var d = MiniJson.Parse(json) as Dictionary<string, object>;
            if (d == null) throw new FormatException("rules.json 형식이 잘못되었습니다");
            return new Rules(d);
        }

        public static string UserRulesPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiCadAssistant", "rules.json");

        /// <summary>사용자 규칙 파일이 있으면 그것을, 없으면 DLL에 내장된 기본 규칙을 읽고, 기억한 규칙·기호를 덮어쓴다.</summary>
        public static Rules Load()
        {
            var r = File.Exists(UserRulesPath) ? FromJson(File.ReadAllText(UserRulesPath, Encoding.UTF8)) : Default();
            UserMemory.Load().ApplyTo(r);
            return r;
        }

        /// <summary>숫자 규칙 값 바꾸기 (있는 항목만)</summary>
        public void Set(string path, double value)
        {
            var keys = path.Split('.');
            object v = Data;
            for (int i = 0; i < keys.Length - 1; i++)
                if (!(v is Dictionary<string, object> d) || !d.TryGetValue(keys[i], out v))
                    throw new KeyNotFoundException($"규칙에 '{path}' 항목이 없습니다");
            if (!(v is Dictionary<string, object> last) || !last.TryGetValue(keys[keys.Length - 1], out object old) || !IsNumber(old))
                throw new KeyNotFoundException($"규칙에 '{path}' 숫자 항목이 없습니다");
            last[keys[keys.Length - 1]] = value;
        }

        private static bool IsNumber(object o) => o is double || o is int || o is long || o is float || o is decimal;

        /// <summary>AI가 바꿀 수 있는 숫자 규칙들 (도면 스타일·치수 문자 설정은 뺌): 경로 → 지금 값</summary>
        public SortedDictionary<string, double> AdjustableNumbers()
        {
            var res = new SortedDictionary<string, double>(StringComparer.Ordinal);
            void Walk(Dictionary<string, object> d, string prefix)
            {
                foreach (var kv in d)
                {
                    string p = prefix.Length == 0 ? kv.Key : prefix + "." + kv.Key;
                    if (p.StartsWith("style", StringComparison.Ordinal) || p.StartsWith("_", StringComparison.Ordinal)) continue;
                    if (kv.Value is Dictionary<string, object> sub) Walk(sub, p);
                    else if (IsNumber(kv.Value)) res[p] = Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture);
                }
            }
            Walk(Data, "");
            return res;
        }

        public static Rules Default()
        {
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.EndsWith("rules.json", StringComparison.OrdinalIgnoreCase)) continue;
                using (var s = asm.GetManifestResourceStream(name))
                using (var r = new StreamReader(s, Encoding.UTF8))
                    return FromJson(r.ReadToEnd());
            }
            throw new InvalidOperationException("기본 rules.json이 DLL에 들어 있지 않습니다");
        }

        public object Get(string path)
        {
            object v = Data;
            foreach (var k in path.Split('.'))
            {
                if (!(v is Dictionary<string, object> d) || !d.TryGetValue(k, out v))
                    throw new KeyNotFoundException($"규칙에 '{path}' 항목이 없습니다");
            }
            return v;
        }

        public double N(string path) => Convert.ToDouble(Get(path), CultureInfo.InvariantCulture);
        public string S(string path) => Convert.ToString(Get(path), CultureInfo.InvariantCulture);
        public Dictionary<string, object> O(string path) => (Dictionary<string, object>)Get(path);
        public List<object> L(string path) => (List<object>)Get(path);

        /// <summary>장 높이 분절: 0 또는 5 단위 (rounding.height_split_unit). 반올림은 Python과 같은 짝수 반올림.</summary>
        public double RoundHeight(double v)
        {
            double u = N("rounding.height_split_unit");
            return u * Math.Round(v / u, MidpointRounding.ToEven);
        }

        /// <summary>EQ 가로 분할: 정수로 나누고 나머지는 한 칸에 몰기 (rounding.eq_remainder: last | first)</summary>
        public List<int> EqSplit(int total, int n)
        {
            var parts = new List<int>();
            for (int i = 0; i < n; i++) parts.Add(total / n);
            int rest = total - (total / n) * n;
            parts[S("rounding.eq_remainder") == "last" ? n - 1 : 0] += rest;
            return parts;
        }
    }
}
