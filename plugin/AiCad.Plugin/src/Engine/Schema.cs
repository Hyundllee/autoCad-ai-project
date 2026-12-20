using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AiCad.Engine
{
    /// <summary>입력값 하나의 정의 (Python schema.P와 같은 규칙).</summary>
    public sealed class Param
    {
        public string Type;          // int | number | string | bool | object | array
        public string Label;
        public string Unit;
        public object Default;
        public double? Min, Max;
        public bool Required;
        public Dictionary<string, Param> Fields;   // object
        public Param Items;                        // array
        public List<object> Enum;
        public object Example;
        public string Note;

        public static Param P(string type, string label, string unit = null, object def = null, double? min = null, double? max = null,
                              bool? required = null, Dictionary<string, Param> fields = null, Param items = null, object example = null, string note = null)
        {
            return new Param
            {
                Type = type, Label = label, Unit = unit, Default = def, Min = min, Max = max,
                Required = required ?? (def == null), Fields = fields, Items = items, Example = example, Note = note,
            };
        }
    }

    public sealed class SpecError : Exception
    {
        public readonly List<string> Errors;
        public SpecError(List<string> errors) : base("입력값 오류:\n- " + string.Join("\n- ", errors)) { Errors = errors; }
    }

    /// <summary>가구 종류 하나 (붙박이장, 여닫이장 …)</summary>
    public interface IFurnitureType
    {
        string TypeName { get; }
        string Label { get; }
        string Description { get; }
        Dictionary<string, Param> Params { get; }
        List<string> Check(Dictionary<string, object> spec);
        Dictionary<string, object> Build(Canvas c, Dictionary<string, object> spec, double oy);
        Parts Parts(Rules r, Dictionary<string, object> spec);
    }

    public static class Schema
    {
        private static readonly Dictionary<string, string> Ko = new Dictionary<string, string>
        {
            { "int", "정수" }, { "number", "숫자" }, { "string", "문자" }, { "bool", "참/거짓" }, { "object", "묶음" }, { "array", "목록" },
        };

        private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string Show(object v)
        {
            if (v == null) return "None";
            if (v is string s) return "'" + s + "'";
            if (v is double d) return N(d);
            if (v is bool b) return b ? "True" : "False";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static object CheckValue(object value, Param p, string path, List<string> errors)
        {
            string t = p.Type;
            bool ok;
            switch (t)
            {
                case "int":
                    ok = value is double di && di == Math.Floor(di);
                    if (ok) value = (double)(long)(double)value;   // 2928.0 → 2928
                    break;
                case "number": ok = value is double; break;
                case "string": ok = value is string; break;
                case "bool": ok = value is bool; break;
                case "object": ok = value is Dictionary<string, object>; break;
                case "array": ok = value is List<object>; break;
                default: ok = false; break;
            }
            if (!ok)
            {
                errors.Add($"{path}({p.Label}): {Ko[t]}여야 합니다 (입력: {Show(value)})");
                return value;
            }
            if (p.Enum != null && !p.Enum.Contains(value))
                errors.Add($"{path}({p.Label}): {string.Join(", ", p.Enum.Select(Show))} 중 하나여야 합니다 (입력: {Show(value)})");
            if ((t == "int" || t == "number"))
            {
                double v = (double)value; string u = p.Unit ?? "";
                if (p.Min.HasValue && v < p.Min.Value) errors.Add($"{path}({p.Label}): {N(p.Min.Value)}{u} 이상이어야 합니다 (입력: {N(v)}{u})");
                if (p.Max.HasValue && v > p.Max.Value) errors.Add($"{path}({p.Label}): {N(p.Max.Value)}{u} 이하여야 합니다 (입력: {N(v)}{u})");
            }
            if (t == "object" && p.Fields != null)
                value = Fill((Dictionary<string, object>)value, p.Fields, path, errors);
            if (t == "array" && p.Items != null)
            {
                var list = (List<object>)value; var outl = new List<object>();
                for (int i = 0; i < list.Count; i++) outl.Add(CheckValue(list[i], p.Items, $"{path}[{i}]", errors));
                value = outl;
            }
            return value;
        }

        private static Dictionary<string, object> Fill(Dictionary<string, object> spec, Dictionary<string, Param> pars, string path, List<string> errors)
        {
            var outd = new Dictionary<string, object>(spec);
            foreach (var kv in pars)
            {
                string where = string.IsNullOrEmpty(path) ? kv.Key : path + "." + kv.Key;
                var p = kv.Value;
                if (!spec.TryGetValue(kv.Key, out object v) || v == null)
                {
                    if (p.Required) errors.Add($"{where}({p.Label}): 꼭 입력해야 합니다");
                    else if (p.Default != null) outd[kv.Key] = MiniJson.Clone(p.Default);
                    continue;
                }
                outd[kv.Key] = CheckValue(v, p, where, errors);
            }
            foreach (var k in spec.Keys)
            {
                if (pars.ContainsKey(k) || k.StartsWith("_") || k == "id" || k == "type") continue;
                errors.Add($"{(string.IsNullOrEmpty(path) ? "" : path + ".")}{k}: 알 수 없는 항목입니다 (가능: {string.Join(", ", pars.Keys)})");
            }
            return outd;
        }

        /// <summary>모든 가구에 공통인 배치 항목 (치수 위치, 겹쳐 그리기)</summary>
        public static readonly Dictionary<string, Param> Common = new Dictionary<string, Param>
        {
            { "dim_side", WithEnum(Param.P("string", "가로 폭 치수 위치: top = 천장 위(기본), bottom = 바닥 아래", required: false), "top", "bottom") },
            { "place_with", Param.P("string", "이 가구를 겹쳐 그릴 가구 id (같은 정면도·내부도에 함께, 예: 상부장을 하부장 도면에)", required: false,
                                    note: "먼저 그린 가구 id. 벽·바닥·TOP VIEW는 그 가구 것을 쓰고, 높이 치수는 먼저 그린 가구 것과 합쳐 한 줄로") },
            { "views", Views() },
            { "extras", Param.P("array", "직접 넣는 도형·글자 (점선, 선, 사각형, 글자) — 다시 그려도 남음", required: false,
                                items: Param.P("object", "도형 하나", fields: new Dictionary<string, Param>
                                {
                                    { "view", WithEnum(Param.P("string", "도면: front = 정면도, interior = 내부도, top = TOP VIEW"), "front", "interior", "top") },
                                    { "shape", WithEnum(Param.P("string", "line = 선, rect = 사각형, text = 글자"), "line", "rect", "text") },
                                    { "x0", Param.P("number", "시작 x (왼쪽 벽 안쪽에서)", "mm") },
                                    { "y0", Param.P("number", "시작 y (정면도·내부도는 바닥에서, TOP VIEW는 뒷벽에서 앞으로)", "mm") },
                                    { "x1", Param.P("number", "끝 x (선·사각형)", "mm", required: false) },
                                    { "y1", Param.P("number", "끝 y (선·사각형)", "mm", required: false) },
                                    { "dashed", Param.P("bool", "점선", required: false) },
                                    { "text", Param.P("string", "글자 (text, 또는 사각형 안 글자)", required: false) },
                                }),
                                note: "가구 사양으로 표현할 수 없는 표시만. 좌표는 그 가구 기준 mm") },
            { "notes", Param.P("array", "도면 메모 (정면도 위에 한 줄씩, 예: 도어 PET 무광 화이트, 상판 인조대리석 12T)", required: false,
                               items: Param.P("string", "메모 한 줄")) },
        };

        private static Param Views()
        {
            var p = Param.P("array", "그릴 도면 (없으면 전부): front = 정면도(도어), interior = 내부도(몸통), top = TOP VIEW", required: false,
                            items: WithEnum(Param.P("string", "도면"), "front", "interior", "top"));
            return p;
        }

        private static Param WithEnum(Param p, params string[] v) { p.Enum = v.Cast<object>().ToList(); return p; }

        private static Dictionary<string, Param> WithCommon(Dictionary<string, Param> pars)
        {
            var d = new Dictionary<string, Param>(pars);
            foreach (var kv in Common) if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;
            return d;
        }

        /// <summary>가구 사양을 검사하고 기본값을 채운 새 사양을 돌려준다. 문제가 있으면 SpecError.</summary>
        public static Dictionary<string, object> Validate(Dictionary<string, object> spec, IFurnitureType ft)
        {
            var errors = new List<string>();
            string sid = spec.TryGetValue("id", out object idv) && idv is string ids && ids.Length > 0 ? ids : "(id 없음)";
            var outd = Fill(spec, WithCommon(ft.Params), "", errors);
            if (errors.Count == 0) errors.AddRange(ft.Check(outd));
            if (errors.Count > 0) throw new SpecError(errors.Select(e => $"[{sid}] {e}").ToList());
            return outd;
        }

        // ---------- AI 도구용 JSON Schema ----------
        private static readonly Dictionary<string, string> Js = new Dictionary<string, string>
        {
            { "int", "integer" }, { "number", "number" }, { "string", "string" }, { "bool", "boolean" }, { "object", "object" }, { "array", "array" },
        };

        public static Dictionary<string, object> ToJsonSchema(Param p)
        {
            var s = new Dictionary<string, object> { { "type", Js[p.Type] } };
            string desc = p.Label + (p.Unit != null ? $" ({p.Unit})" : "");
            if (p.Note != null) desc += ". " + p.Note;
            s["description"] = desc;
            if (p.Min.HasValue) s["minimum"] = p.Min.Value;
            if (p.Max.HasValue) s["maximum"] = p.Max.Value;
            if (p.Default != null) s["default"] = p.Default;
            if (p.Enum != null) s["enum"] = p.Enum;
            if (p.Type == "object" && p.Fields != null)
            {
                s["properties"] = p.Fields.ToDictionary(kv => kv.Key, kv => (object)ToJsonSchema(kv.Value));
                s["required"] = p.Fields.Where(kv => kv.Value.Required).Select(kv => (object)kv.Key).ToList();
            }
            if (p.Type == "array" && p.Items != null) s["items"] = ToJsonSchema(p.Items);
            return s;
        }

        /// <summary>가구 종류 하나의 입력 형식 (AI가 가구를 추가할 때 채울 값)</summary>
        public static Dictionary<string, object> FurnitureSchema(IFurnitureType ft, bool allOptional = false)
        {
            var props = new Dictionary<string, object>
            {
                { "id", new Dictionary<string, object> { { "type", "string" }, { "description", "가구 이름 (예: 가구1, 안방 붙박이장). 도면 안에서 겹치면 안 됨" } } },
            };
            foreach (var kv in WithCommon(ft.Params)) props[kv.Key] = ToJsonSchema(kv.Value);
            var req = new List<object> { "id" };
            if (!allOptional) req.AddRange(ft.Params.Where(kv => kv.Value.Required).Select(kv => (object)kv.Key));
            return new Dictionary<string, object> { { "type", "object" }, { "properties", props }, { "required", req } };
        }
    }
}
