using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AiCad.Engine
{
    /// <summary>가구 종류 등록부. 새 가구 종류를 만들면 여기에 추가한다.</summary>
    public static class FurnitureTypes
    {
        public static readonly Dictionary<string, IFurnitureType> All = new Dictionary<string, IFurnitureType>
        {
            { "builtin_wardrobe", new BuiltinWardrobe() },   // 붙박이장
            { "hinged_wardrobe", new HingedWardrobe() },     // 여닫이장
            { "kitchen_lower", new ModularCabinet(ModularCabinet.Presets[0]) },     // 주방 하부장
            { "kitchen_upper", new ModularCabinet(ModularCabinet.Presets[1]) },     // 주방 상부장
            { "tall_cabinet", new ModularCabinet(ModularCabinet.Presets[2]) },      // 키큰장·냉장고장
            { "shoe_cabinet", new ModularCabinet(ModularCabinet.Presets[3]) },      // 신발장
            { "storage_cabinet", new ModularCabinet(ModularCabinet.Presets[4]) },   // 일반 수납장
            { "modular_cabinet", new ModularCabinet(ModularCabinet.Presets[5]) },   // 범용 모듈형 가구
        };
    }

    public sealed class BuildResult
    {
        public DrawingData Drawing;
        public List<Dictionary<string, object>> Info = new List<Dictionary<string, object>>();
        public List<Parts> Parts = new List<Parts>();
        public List<Dictionary<string, object>> Specs = new List<Dictionary<string, object>>();
    }

    /// <summary>
    /// 한 도면에 들어가는 가구 목록 (engine/projects/*.json과 같은 형식).
    /// { "name": "...", "furniture": [ { "id": "가구1", "type": "builtin_wardrobe", ... }, ... ] }
    /// </summary>
    public sealed class Project
    {
        public string Name = "";
        /// <summary>도면 정보 (현장명, 고객, 작성자, 날짜, 메모 …) — 첫 가구 위에 표시</summary>
        public Dictionary<string, object> Info = new Dictionary<string, object>();
        public static readonly Dictionary<string, string> InfoLabels = new Dictionary<string, string>
        {
            { "site", "현장" }, { "client", "고객" }, { "designer", "작성" }, { "date", "날짜" }, { "scale", "축척" }, { "note", "메모" },
        };
        public List<Dictionary<string, object>> Furniture = new List<Dictionary<string, object>>();

        public static Project FromJson(string json)
        {
            var d = MiniJson.Parse(json) as Dictionary<string, object>;
            if (d == null) throw new FormatException("가구 목록 JSON 형식이 잘못되었습니다");
            var p = new Project { Name = d.TryGetValue("name", out object n) && n is string s ? s : "" };
            if (d.TryGetValue("info", out object io) && io is Dictionary<string, object> info) p.Info = info;
            if (d.TryGetValue("furniture", out object f) && f is List<object> list)
                foreach (var x in list)
                    if (x is Dictionary<string, object> spec) p.Furniture.Add(spec);
            return p;
        }

        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object> { { "name", Name } };
            if (Info.Count > 0) d["info"] = Info;
            d["furniture"] = Furniture.Cast<object>().ToList();
            return d;
        }

        public string ToJson(bool indent = true) => MiniJson.Serialize(ToDict(), indent);

        public Project Clone() => FromJson(ToJson(false));

        public Dictionary<string, object> Find(string id)
            => Furniture.FirstOrDefault(s => s.TryGetValue("id", out object v) && Convert.ToString(v, CultureInfo.InvariantCulture) == id);

        /// <summary>모든 가구를 검사하고 기본값을 채운 목록. 오류는 한꺼번에 모아서 SpecError.</summary>
        public List<Dictionary<string, object>> Validate()
        {
            var errors = new List<string>(); var specs = new List<Dictionary<string, object>>();
            var ids = Furniture.Select(s => s.TryGetValue("id", out object v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : null).ToList();
            foreach (var dup in ids.Where(i => i != null).GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key))
                errors.Add($"id '{dup}'가 여러 번 쓰였습니다. 가구마다 다른 이름을 쓰세요");
            for (int i = 0; i < Furniture.Count; i++)
            {
                var spec = Furniture[i];
                string t = spec.TryGetValue("type", out object tv) ? Convert.ToString(tv, CultureInfo.InvariantCulture) : null;
                string label = string.IsNullOrEmpty(ids[i]) ? (i + 1).ToString(CultureInfo.InvariantCulture) : ids[i];
                if (t == null || !FurnitureTypes.All.ContainsKey(t))
                {
                    errors.Add($"[{label}] 알 수 없는 가구 종류: {t ?? "None"} (가능: {string.Join(", ", FurnitureTypes.All.Keys)})");
                    continue;
                }
                if (string.IsNullOrEmpty(ids[i])) { errors.Add($"[{i + 1}번째 가구] id(가구 이름)를 입력해야 합니다"); continue; }
                try { specs.Add(Schema.Validate(spec, FurnitureTypes.All[t])); }
                catch (SpecError e) { errors.AddRange(e.Errors); }
            }
            var seen = new HashSet<string>();
            foreach (var s in specs)
            {
                string id = Convert.ToString(s["id"], CultureInfo.InvariantCulture);
                if (s.TryGetValue("place_with", out object pw) && pw != null)
                {
                    string w = Convert.ToString(pw, CultureInfo.InvariantCulture);
                    if (w == id) errors.Add($"[{id}] place_with: 자기 자신과는 겹쳐 그릴 수 없습니다");
                    else if (!seen.Contains(w))
                        errors.Add($"[{id}] place_with: '{w}'는 이 가구보다 먼저 그린 가구 id여야 합니다 (지금 가구: {string.Join(", ", seen)})");
                }
                seen.Add(id);
            }
            if (errors.Count > 0) throw new SpecError(errors);
            return specs;
        }

        private static double NoteGap(Rules r) => r.N("style.text_h") * 1.7;

        private static double SpecD(Dictionary<string, object> s, string k, double def)
            => s.TryGetValue(k, out object v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def;

        /// <summary>메모: 정면도 위 (가로 치수 위) 가운데에 한 줄씩</summary>
        private static void DrawNotes(Canvas c, Dictionary<string, object> spec, List<string> notes, double oy)
        {
            if (notes.Count == 0) return;
            c.BeginView("");
            double w = SpecD(spec, "wall_w", 2000), h = SpecD(spec, "wall_h", 2400), g = NoteGap(c.R);
            double y0 = oy + h + c.R.N("dimension.total_offset") + 150;
            c.Part = "메모";
            for (int k = 0; k < notes.Count; k++) c.Text(w / 2, y0 + (notes.Count - 1 - k) * g, "※ " + notes[k]);
            c.Part = null;
        }

        /// <summary>직접 넣는 도형·글자 (extras): 가구 기준 좌표 → 도면 좌표</summary>
        private static void DrawExtras(Canvas c, Dictionary<string, object> spec, double oy)
        {
            if (!(spec.TryGetValue("extras", out object eo) && eo is List<object> list) || list.Count == 0) return;
            double ix = c.R.N("layout.interior_offset_x");
            double py = oy - c.R.N("layout.topview_offset_y") - c.BelowExtra;
            foreach (var o in list.OfType<Dictionary<string, object>>())
            {
                string v = Convert.ToString(o["view"], CultureInfo.InvariantCulture), sh = Convert.ToString(o["shape"], CultureInfo.InvariantCulture);
                c.BeginView(v);
                Func<double, double> X = x => (v == "interior" ? ix : 0) + x;
                Func<double, double> Yy = y => v == "top" ? py - y : oy + y;
                double x0 = SpecD(o, "x0", 0), y0 = SpecD(o, "y0", 0), x1 = SpecD(o, "x1", x0), y1 = SpecD(o, "y1", y0);
                bool dashed = o.TryGetValue("dashed", out object db) && db is bool bd && bd;
                string layer = dashed ? "EXTRA-HIDDEN" : "EXTRA";
                string txt = o.TryGetValue("text", out object to) && to != null ? Convert.ToString(to, CultureInfo.InvariantCulture) : null;
                c.Part = "추가 표시" + (txt != null ? " · " + txt : "");
                if (sh == "line") c.Line(layer, X(x0), Yy(y0), X(x1), Yy(y1));
                else if (sh == "rect")
                {
                    c.Rect(layer, X(Math.Min(x0, x1)), Math.Min(Yy(y0), Yy(y1)), X(Math.Max(x0, x1)), Math.Max(Yy(y0), Yy(y1)));
                    if (txt != null) c.Text(X((x0 + x1) / 2), (Yy(y0) + Yy(y1)) / 2, txt);
                }
                else if (txt != null) c.Text(X(x0), Yy(y0), txt);
            }
            c.Part = null;
            c.BeginView("");
        }

        /// <summary>도면 정보: 첫 가구 위에 "현장 ○○ · 고객 ○○ · 작성 ○○ · 날짜 ○○"</summary>
        private void DrawInfo(Canvas c, Dictionary<string, object> spec, double oy)
        {
            var parts = new List<string>();
            foreach (var kv in InfoLabels)
                if (Info.TryGetValue(kv.Key, out object v) && v != null && Convert.ToString(v, CultureInfo.InvariantCulture).Trim().Length > 0)
                    parts.Add($"{kv.Value} {Convert.ToString(v, CultureInfo.InvariantCulture).Trim()}");
            if (parts.Count == 0) return;
            c.BeginView("");
            double w = SpecD(spec, "wall_w", 2000), h = SpecD(spec, "wall_h", 2400);
            c.Part = "도면 정보";
            c.Text(w / 2, oy + h + c.R.N("dimension.total_offset") + 350, string.Join("   ·   ", parts), c.R.N("style.title_h"));
            c.Part = null;
        }

        /// <summary>가구 하나가 그린 것 중 가장 아래 y</summary>
        private static double MinY(DrawingData d, string owner, double def)
        {
            double m = def;
            foreach (var r in d.Rects) if (r.Owner == owner) m = Math.Min(m, Math.Min(r.Y0, r.Y1));
            foreach (var l in d.Lines) if (l.Owner == owner) m = Math.Min(m, Math.Min(l.P.Y, l.Q.Y));
            foreach (var t in d.Texts) if (t.Owner == owner) m = Math.Min(m, t.At.Y - t.H);
            foreach (var x in d.Dims) if (x.Owner == owner) m = Math.Min(m, Math.Min(x.Loc.Y, Math.Min(x.P.Y, x.Q.Y)));
            foreach (var a in d.Arcs) if (a.Owner == owner) m = Math.Min(m, a.C.Y - a.R);
            foreach (var p in d.Plines) if (p.Owner == owner) foreach (var q in p.Pts) m = Math.Min(m, q.Y);
            return m;
        }

        /// <summary>검사한 뒤 한 도면에 위에서 아래로 배치해서 그리고, 재단표도 만든다.</summary>
        public BuildResult Build(Rules rules)
        {
            var specs = Furniture.Count == 0 ? new List<Dictionary<string, object>>() : Validate();
            var canvas = new Canvas(rules, Name);
            double gap = rules.N("layout.furniture_spacing_y");
            var res = new BuildResult { Drawing = canvas.D, Specs = specs };
            double oy = 0, prevMin = 0;
            var placed = new Dictionary<string, double>();   // 가구 id → 바닥 y
            for (int i = 0; i < specs.Count; i++)
            {
                var ft = FurnitureTypes.All[Convert.ToString(specs[i]["type"], CultureInfo.InvariantCulture)];
                canvas.Owner = Convert.ToString(specs[i]["id"], CultureInfo.InvariantCulture);
                canvas.Part = null;
                string with = specs[i].TryGetValue("place_with", out object pw) && pw != null ? Convert.ToString(pw, CultureInfo.InvariantCulture) : null;
                bool overlay = !string.IsNullOrEmpty(with) && placed.ContainsKey(with);
                canvas.Overlay = overlay;
                canvas.HiddenViews.Clear();
                if (specs[i].TryGetValue("views", out object vw) && vw is List<object> vl && vl.Count > 0)
                    foreach (var v in new[] { "front", "interior", "top" })
                        if (!vl.Any(o => Convert.ToString(o, CultureInfo.InvariantCulture) == v)) canvas.HiddenViews.Add(v);
                var notes = specs[i].TryGetValue("notes", out object no) && no is List<object> nl ? nl.Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)).ToList() : new List<string>();
                canvas.DimBottom = specs[i].TryGetValue("dim_side", out object ds) && Convert.ToString(ds, CultureInfo.InvariantCulture) == "bottom";
                double keepOy = oy;
                if (overlay) oy = placed[with];   // 같은 정면도: 먼저 그린 가구와 같은 바닥
                else if (i > 0)
                {
                    // 기본은 layout.furniture_spacing_y 간격. 위 가구가 아래로 길면(TOP VIEW 등) 겹치지 않게 더 내린다
                    double top = (specs[i].TryGetValue("wall_h", out object wh) ? Convert.ToDouble(wh, CultureInfo.InvariantCulture) : 2400) + 450
                                 + (notes.Count > 0 ? 150 + notes.Count * NoteGap(rules) : 0);
                    oy = Math.Min(oy - gap, prevMin - 600 - top);
                }
                canvas.FloorY = oy;
                canvas.BeginView("");
                placed[canvas.Owner] = oy;
                res.Info.Add(ft.Build(canvas, specs[i], oy));
                res.Parts.Add(ft.Parts(rules, specs[i]));
                DrawNotes(canvas, specs[i], notes, oy);
                DrawExtras(canvas, specs[i], oy);
                if (i == 0) DrawInfo(canvas, specs[i], oy + (notes.Count > 0 ? 150 + notes.Count * NoteGap(rules) : 0));
                canvas.HiddenViews.Clear();
                prevMin = overlay ? Math.Min(prevMin, MinY(canvas.D, canvas.Owner, oy)) : MinY(canvas.D, canvas.Owner, oy);
                if (overlay) oy = Math.Min(keepOy, oy);
                canvas.Overlay = false; canvas.DimBottom = false;
            }
            return res;
        }
    }
}
