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
            if (errors.Count > 0) throw new SpecError(errors);
            return specs;
        }

        /// <summary>검사한 뒤 한 도면에 위에서 아래로 배치해서 그리고, 재단표도 만든다.</summary>
        public BuildResult Build(Rules rules)
        {
            var specs = Furniture.Count == 0 ? new List<Dictionary<string, object>>() : Validate();
            var canvas = new Canvas(rules, Name);
            double gap = rules.N("layout.furniture_spacing_y");
            var res = new BuildResult { Drawing = canvas.D, Specs = specs };
            for (int i = 0; i < specs.Count; i++)
            {
                var ft = FurnitureTypes.All[Convert.ToString(specs[i]["type"], CultureInfo.InvariantCulture)];
                canvas.Owner = Convert.ToString(specs[i]["id"], CultureInfo.InvariantCulture);
                canvas.Part = null;
                res.Info.Add(ft.Build(canvas, specs[i], i == 0 ? 0 : -i * gap));
                res.Parts.Add(ft.Parts(rules, specs[i]));
            }
            return res;
        }
    }
}
