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
            var r = Default();
            if (File.Exists(UserRulesPath))
            {
                // 예전 규칙 파일에 없는 새 항목(예: rounding.width_split_unit)은 기본값으로 채운다
                r = FromJson(File.ReadAllText(UserRulesPath, Encoding.UTF8));
                FillMissing(r.Data, Default().Data);
            }
            UserMemory.Load().ApplyTo(r);
            return r;
        }

        /// <summary>target에 없는 항목을 defaults에서 복사 (있는 값은 그대로)</summary>
        public static void FillMissing(Dictionary<string, object> target, Dictionary<string, object> defaults)
        {
            foreach (var kv in defaults)
            {
                if (!target.TryGetValue(kv.Key, out object v)) target[kv.Key] = MiniJson.Clone(kv.Value);
                else if (v is Dictionary<string, object> sub && kv.Value is Dictionary<string, object> dsub) FillMissing(sub, dsub);
            }
        }

        /// <summary>AI에게 알려 줄 규칙 설명 (경로 → 뜻, 쓸 수 있는 값). 목록에 있는 규칙은 AI가 바로 바꿀 수 있다.</summary>
        public static readonly Dictionary<string, string> Help = new Dictionary<string, string>
        {
            { "rounding.width_split_unit", "붙박이장 정면도 도어 폭·내부도 통 폭을 나누는 단위. 5=0 또는 5단위(예: 395/390), 1=소수점 없이 정수, 0=소수점 그대로 똑같이" },
            { "rounding.eq_width_unit", "여닫이장 EQ 가로 분할(통·도어 폭) 단위. 1=정수 + 나머지 한 칸, 5=0 또는 5단위" },
            { "rounding.height_split_unit", "장 높이(하부장·상부장) 분절 단위" },
            { "filler.interior_to_floor", "내부도 양옆 마감재(휠라) 아래 끝. 1=바닥까지, 0=도어 아래 끝 높이" },
            { "filler.front_to_floor", "정면도 양옆 마감재(휠라) 아래 끝. 1=바닥까지, 0=도어 아래 끝 높이" },
            { "clearance.filler_w", "양옆 마감재(휠라) 폭" },
            { "clearance.door_floor", "도어 아래 띄움(바닥에서)" },
            { "clearance.door_ceiling", "도어 위 띄움(천장에서)" },
            { "clearance.carcass_floor", "몸통 아래 띄움(바닥에서)" },
            { "door.handle.center_y", "손잡이 센터 높이(바닥에서)" },
        };

        /// <summary>값 범위 검사 (0/1 스위치 등). 문제가 있으면 한글 오류, 없으면 null.</summary>
        public static string CheckValue(string path, double value)
        {
            if (path.StartsWith("filler.", StringComparison.Ordinal) && value != 0 && value != 1)
                return $"{path}는 0(도어 높이) 또는 1(바닥까지)만 됩니다";
            if ((path == "rounding.width_split_unit" || path == "rounding.eq_width_unit") && (value < 0 || value > 100 || value != Math.Floor(value)))
                return $"{path}는 0~100 사이 정수여야 합니다 (예: 5 = 0 또는 5단위)";
            if (path == "rounding.height_split_unit" && (value < 1 || value > 100))
                return "rounding.height_split_unit은 1~100 사이여야 합니다";
            return null;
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
        /// <summary>없으면 기본값 (예전 규칙 파일·시험용 규칙)</summary>
        public double NOr(string path, double def)
        {
            try { return N(path); } catch (KeyNotFoundException) { return def; }
        }
        public string S(string path) => Convert.ToString(Get(path), CultureInfo.InvariantCulture);
        public Dictionary<string, object> O(string path) => (Dictionary<string, object>)Get(path);
        public List<object> L(string path) => (List<object>)Get(path);

        /// <summary>장 높이 분절: 0 또는 5 단위 (rounding.height_split_unit). 반올림은 Python과 같은 짝수 반올림.</summary>
        public double RoundHeight(double v)
        {
            double u = N("rounding.height_split_unit");
            return u * Math.Round(v / u, MidpointRounding.ToEven);
        }

        /// <summary>
        /// 가로 분할 (도어·통 폭): unit 단위로 나눈다. 단위 묶음은 고르게(칸끼리 차이 최대 1단위),
        /// 단위보다 작은 나머지는 한 칸에 (rounding.eq_remainder: last | first). unit이 0 이하면 소수점 그대로 똑같이.
        /// 예: 2360을 6칸, 5단위 → 390, 390, 395, 395, 395, 395
        /// </summary>
        public List<double> SplitWidth(double total, int n, double unit)
        {
            var parts = new List<double>();
            if (unit <= 0) { for (int i = 0; i < n; i++) parts.Add(total / n); return parts; }
            long steps = (long)Math.Floor(total / unit + 1e-9);
            long baseSteps = steps / n, extra = steps - baseSteps * n;
            double residue = total - steps * unit;
            bool last = S("rounding.eq_remainder") == "last";
            for (int i = 0; i < n; i++)
            {
                bool more = last ? i >= n - extra : i < extra;
                parts.Add((baseSteps + (more ? 1 : 0)) * unit);
            }
            parts[last ? n - 1 : 0] += residue;
            return parts;
        }

        /// <summary>EQ 가로 분할: 정수로 나누고 나머지는 한 칸에 몰기 (rounding.eq_remainder: last | first).
        /// rounding.eq_width_unit이 2 이상이면 그 단위로 나눈다 (SplitWidth).</summary>
        public List<int> EqSplit(int total, int n)
        {
            double unit = Data.ContainsKey("rounding") && O("rounding").ContainsKey("eq_width_unit") ? N("rounding.eq_width_unit") : 1;
            if (unit > 1) return SplitWidth(total, n, unit).ConvertAll(v => (int)Math.Round(v));
            var parts = new List<int>();
            for (int i = 0; i < n; i++) parts.Add(total / n);
            int rest = total - (total / n) * n;
            parts[S("rounding.eq_remainder") == "last" ? n - 1 : 0] += rest;
            return parts;
        }
    }
}
