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
        public List<Dictionary<string, object>> Furniture = new List<Dictionary<string, object>>();

        public static Project FromJson(string json)
        {
            var d = MiniJson.Parse(json) as Dictionary<string, object>;
            if (d == null) throw new FormatException("가구 목록 JSON 형식이 잘못되었습니다");
            var p = new Project { Name = d.TryGetValue("name", out object n) && n is string s ? s : "" };
            if (d.TryGetValue("furniture", out object f) && f is List<object> list)
                foreach (var x in list)
                    if (x is Dictionary<string, object> spec) p.Furniture.Add(spec);
            return p;
        }

        public Dictionary<string, object> ToDict() => new Dictionary<string, object>
        {
            { "name", Name }, { "furniture", Furniture.Cast<object>().ToList() },
        };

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
                canvas.DimBottom = specs[i].TryGetValue("dim_side", out object ds) && Convert.ToString(ds, CultureInfo.InvariantCulture) == "bottom";
                double keepOy = oy;
                if (overlay) oy = placed[with];   // 같은 정면도: 먼저 그린 가구와 같은 바닥
                else if (i > 0)
                {
                    // 기본은 layout.furniture_spacing_y 간격. 위 가구가 아래로 길면(TOP VIEW 등) 겹치지 않게 더 내린다
                    double top = (specs[i].TryGetValue("wall_h", out object wh) ? Convert.ToDouble(wh, CultureInfo.InvariantCulture) : 2400) + 450;
                    oy = Math.Min(oy - gap, prevMin - 600 - top);
                }
                canvas.FloorY = oy;
                placed[canvas.Owner] = oy;
                res.Info.Add(ft.Build(canvas, specs[i], oy));
                res.Parts.Add(ft.Parts(rules, specs[i]));
                prevMin = overlay ? Math.Min(prevMin, MinY(canvas.D, canvas.Owner, oy)) : MinY(canvas.D, canvas.Owner, oy);
                if (overlay) oy = Math.Min(keepOy, oy);
                canvas.Overlay = false; canvas.DimBottom = false;
            }
            return res;
        }
    }
}
