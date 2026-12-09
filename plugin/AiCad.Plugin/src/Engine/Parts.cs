using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AiCad.Engine
{
    /// <summary>
    /// 재단표(판재) + 철물 목록. 같은 부재·두께·치수는 수량을 합친다.
    /// 판재 치수: 가로 × 세로 (측판은 깊이 × 높이). 모르는 값은 null → '?'
    /// </summary>
    public sealed class Parts
    {
        public sealed class Panel { public string Name; public double? T, A, B; public int Qty; public string Note; }
        public sealed class Hw { public string Name; public double? Length; public int Qty; public string Note; }

        public readonly string Id;
        public readonly List<Panel> Panels = new List<Panel>();
        public readonly List<Hw> Hardware = new List<Hw>();

        public Parts(string id) { Id = id; }

        public void AddPanel(string name, double? t, double? a, double? b, int qty, string note = "")
        {
            foreach (var r in Panels)
                if (r.Name == name && r.T == t && r.A == a && r.B == b) { r.Qty += qty; return; }
            Panels.Add(new Panel { Name = name, T = t, A = a, B = b, Qty = qty, Note = note });
        }

        public void AddHw(string name, double? length, int qty, string note = "")
            => Hardware.Add(new Hw { Name = name, Length = length, Qty = qty, Note = note });

        /// <summary>같은 부재끼리 모아서(처음 나온 순서), 그 안에서는 치수 순</summary>
        public List<Panel> Rows
        {
            get
            {
                var order = new Dictionary<string, int>();
                foreach (var r in Panels) if (!order.ContainsKey(r.Name)) order[r.Name] = order.Count;
                return Panels.Select((r, i) => new { r, i })
                             .OrderBy(x => order[x.r.Name]).ThenBy(x => x.r.A ?? 0).ThenBy(x => x.r.B ?? 0).ThenBy(x => x.i)
                             .Select(x => x.r).ToList();
            }
        }

        public bool Missing => Panels.Any(r => r.A == null || r.B == null);

        private static string Num(double? v)
        {
            if (v == null) return "?";
            double x = Math.Round(v.Value, 1);
            return x == Math.Floor(x) ? x.ToString("#,##0", CultureInfo.InvariantCulture) : x.ToString("#,##0.0", CultureInfo.InvariantCulture);
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "panels", Rows.Select(r => (object)new Dictionary<string, object>
                    { { "name", r.Name }, { "t", r.T }, { "a", r.A }, { "b", r.B }, { "qty", r.Qty }, { "note", r.Note } }).ToList() },
                { "hardware", Hardware.Select(r => (object)new Dictionary<string, object>
                    { { "name", r.Name }, { "length", r.Length }, { "qty", r.Qty }, { "note", r.Note } }).ToList() },
                { "missing_values", Missing },
            };
        }

        public static string ToMarkdown(IEnumerable<Parts> list, string title = "재단표")
        {
            var sb = new StringBuilder();
            sb.Append("# ").Append(title).Append("\n\n치수 단위 mm · 가로 × 세로 (측판은 깊이 × 높이) · `?` = 입력되지 않은 값\n\n");
            foreach (var p in list)
            {
                sb.Append("## ").Append(p.Id).Append("\n\n| 부재 | 두께 | 가로 | 세로 | 수량 | 비고 |\n|---|---|---|---|---|---|\n");
                foreach (var r in p.Rows)
                    sb.Append($"| {r.Name} | {(r.T.HasValue ? Num(r.T) + "T" : "?")} | {Num(r.A)} | {Num(r.B)} | {r.Qty} | {r.Note} |\n");
                if (p.Hardware.Count > 0)
                {
                    sb.Append("\n| 철물 | 길이 | 수량 | 비고 |\n|---|---|---|---|\n");
                    foreach (var r in p.Hardware)
                        sb.Append($"| {r.Name} | {(r.Length.HasValue ? Num(r.Length) : "")} | {r.Qty} | {r.Note} |\n");
                }
                if (p.Missing) sb.Append("\n> ⚠ 입력되지 않은 값(`?`)이 있습니다. 가구 사양에 `depth`(몸통 깊이)를 넣으면 채워집니다.\n");
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>엑셀에서 바로 열리는 CSV (UTF-8 BOM은 저장할 때 붙인다)</summary>
        public static string ToCsv(IEnumerable<Parts> list)
        {
            var sb = new StringBuilder("가구,구분,부재,두께(T),가로,세로,수량,비고\r\n");
            string C(object v)
            {
                string s = v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
                return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            }
            string R1(double? v) => v.HasValue ? Math.Round(v.Value, 1).ToString("0.#", CultureInfo.InvariantCulture) : "?";
            foreach (var p in list)
            {
                foreach (var r in p.Rows)
                    sb.Append(string.Join(",", C(p.Id), "판재", C(r.Name), r.T.HasValue ? R1(r.T) : "?", R1(r.A), R1(r.B), r.Qty, C(r.Note))).Append("\r\n");
                foreach (var r in p.Hardware)
                    sb.Append(string.Join(",", C(p.Id), "철물", C(r.Name), "", r.Length.HasValue ? R1(r.Length) : "", "", r.Qty, C(r.Note))).Append("\r\n");
            }
            return sb.ToString();
        }
    }
}
