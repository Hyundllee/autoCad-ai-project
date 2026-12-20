using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AiCad
{
    // 엔진이 만든 도면 JSON(format: aicad-drawing)을 담는 구조. AutoCAD에 의존하지 않는다.

    public struct Pt
    {
        public double X, Y;
        public Pt(double x, double y) { X = x; Y = y; }
    }

    public sealed class RectE { public string Layer, Owner, Part; public double X0, Y0, X1, Y1; }
    public sealed class LineE { public string Layer, Owner, Part; public Pt P, Q; }
    public sealed class PlineE { public string Layer, Owner, Part; public List<Pt> Pts = new List<Pt>(); public bool Closed; }
    public sealed class ArcE { public string Layer, Owner, Part; public Pt C; public double R, A1, A2; }
    public sealed class HatchE { public string Layer, Owner, Part; public double X0, Y0, X1, Y1; }
    public sealed class DimE
    {
        public string Layer, Owner, Part; public Pt P, Q, Loc; public string Text;
        /// <summary>치수 글자 위치를 따로 정할 때 (좁은 치수는 글자를 밖으로). null이면 AutoCAD 기본 (가운데)</summary>
        public Pt? TextAt;
    }
    public sealed class TextE { public string Layer, Owner, Part; public Pt At; public double H; public string S; }

    public sealed class StyleInfo
    {
        public Dictionary<string, int> Layers = new Dictionary<string, int>();
        public List<string> HiddenLayers = new List<string>();
        public double HiddenLtScale = 1;
        public string TextStyle = "KOR";
        public string Font = "malgun.ttf";
        public string DimStyle = "AI-DIM";
        public Dictionary<string, double> DimVars = new Dictionary<string, double>();
        public string HatchPattern = "ANSI31";
        public double HatchScale = 10;
        public int HatchColor = 8;
    }

    public sealed class DrawingData
    {
        public const string Format = "aicad-drawing";
        public int Version;
        public string Name = "";
        public StyleInfo Style = new StyleInfo();
        public List<RectE> Rects = new List<RectE>();
        public List<LineE> Lines = new List<LineE>();
        public List<PlineE> Plines = new List<PlineE>();
        public List<ArcE> Arcs = new List<ArcE>();
        public List<HatchE> Hatches = new List<HatchE>();
        public List<DimE> Dims = new List<DimE>();
        public List<TextE> Texts = new List<TextE>();

        public int Count => Rects.Count + Lines.Count + Plines.Count + Arcs.Count + Hatches.Count + Dims.Count + Texts.Count;

        public static DrawingData Load(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("도면 JSON 파일을 찾을 수 없습니다", path);
            return FromJson(File.ReadAllText(path, Encoding.UTF8));
        }

        public static DrawingData FromJson(string json)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) throw new FormatException("도면 JSON의 최상위가 { } 묶음이 아닙니다");
            string fmt = Str(root, "format", "");
            if (fmt != Format)
                throw new FormatException($"MOA CAD 도면 데이터 파일이 아닙니다 (format: '{fmt}'). 엔진의 build.py가 만든 .json 파일을 선택하세요");

            var d = new DrawingData
            {
                Version = (int)Num(root, "version", 0),
                Name = Str(root, "name", ""),
            };
            if (d.Version < 2) throw new FormatException($"도면 JSON 버전 {d.Version}은 지원하지 않습니다. 엔진을 최신으로 다시 실행하세요");

            if (root.TryGetValue("style", out object so) && so is Dictionary<string, object> st)
            {
                var s = d.Style;
                if (st.TryGetValue("layers", out object lo) && lo is Dictionary<string, object> lay)
                    foreach (var kv in lay) s.Layers[kv.Key] = (int)ToD(kv.Value);
                if (st.TryGetValue("hidden_layers", out object ho) && ho is List<object> hl)
                    foreach (var h in hl) s.HiddenLayers.Add(Convert.ToString(h));
                s.HiddenLtScale = Num(st, "hidden_ltscale", 1);
                s.TextStyle = Str(st, "text_style", s.TextStyle);
                s.Font = Str(st, "font", s.Font);
                s.DimStyle = Str(st, "dim_style", s.DimStyle);
                if (st.TryGetValue("dimvars", out object dvo) && dvo is Dictionary<string, object> dv)
                    foreach (var kv in dv) s.DimVars[kv.Key.ToUpperInvariant()] = ToD(kv.Value);
                if (st.TryGetValue("hatch", out object hto) && hto is Dictionary<string, object> ht)
                {
                    s.HatchPattern = Str(ht, "pattern", s.HatchPattern);
                    s.HatchScale = Num(ht, "scale", s.HatchScale);
                    s.HatchColor = (int)Num(ht, "color", s.HatchColor);
                }
            }

            var ents = Obj(root, "entities");
            foreach (var o in Arr(ents, "rects"))
                d.Rects.Add(new RectE { Layer = Str(o, "layer", "0"), X0 = Num(o, "x0"), Y0 = Num(o, "y0"), X1 = Num(o, "x1"), Y1 = Num(o, "y1") });
            foreach (var o in Arr(ents, "lines"))
                d.Lines.Add(new LineE { Layer = Str(o, "layer", "0"), P = P2(o, "p"), Q = P2(o, "q") });
            foreach (var o in Arr(ents, "plines"))
            {
                var pl = new PlineE { Layer = Str(o, "layer", "0"), Closed = o.TryGetValue("closed", out object c) && c is bool b && b };
                if (o.TryGetValue("pts", out object po) && po is List<object> pts)
                    foreach (var p in pts) pl.Pts.Add(ToPt(p));
                d.Plines.Add(pl);
            }
            foreach (var o in Arr(ents, "arcs"))
                d.Arcs.Add(new ArcE { Layer = Str(o, "layer", "0"), C = P2(o, "c"), R = Num(o, "r"), A1 = Num(o, "a1"), A2 = Num(o, "a2") });
            foreach (var o in Arr(ents, "hatches"))
                d.Hatches.Add(new HatchE { Layer = Str(o, "layer", "0"), X0 = Num(o, "x0"), Y0 = Num(o, "y0"), X1 = Num(o, "x1"), Y1 = Num(o, "y1") });
            foreach (var o in Arr(ents, "dims"))
                d.Dims.Add(new DimE { Layer = Str(o, "layer", "DIM"), P = P2(o, "p"), Q = P2(o, "q"), Loc = P2(o, "loc"), Text = Str(o, "text", null) });
            foreach (var o in Arr(ents, "texts"))
                d.Texts.Add(new TextE { Layer = Str(o, "layer", "TEXT"), At = P2(o, "pt"), H = Num(o, "h"), S = Str(o, "s", "") });
            return d;
        }

        // ---------- 읽기 도우미 ----------
        private static Dictionary<string, object> Obj(Dictionary<string, object> o, string key)
        {
            if (o.TryGetValue(key, out object v) && v is Dictionary<string, object> d) return d;
            throw new FormatException($"'{key}' 항목이 없습니다");
        }

        private static IEnumerable<Dictionary<string, object>> Arr(Dictionary<string, object> o, string key)
        {
            if (!o.TryGetValue(key, out object v) || v == null) yield break;
            if (!(v is List<object> list)) throw new FormatException($"'{key}'는 목록이어야 합니다");
            foreach (var item in list)
            {
                if (!(item is Dictionary<string, object> d)) throw new FormatException($"'{key}' 안에 잘못된 항목이 있습니다");
                yield return d;
            }
        }

        private static double ToD(object v)
        {
            if (v is double d) return d;
            if (v is bool b) return b ? 1 : 0;
            throw new FormatException($"숫자가 와야 합니다 (값: {v ?? "null"})");
        }

        private static double Num(Dictionary<string, object> o, string key, double? def = null)
        {
            if (o.TryGetValue(key, out object v) && v != null) return ToD(v);
            if (def.HasValue) return def.Value;
            throw new FormatException($"'{key}' 값이 없습니다");
        }

        private static string Str(Dictionary<string, object> o, string key, string def)
        {
            return o.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : def;
        }

        private static Pt ToPt(object v)
        {
            if (v is List<object> l && l.Count >= 2) return new Pt(ToD(l[0]), ToD(l[1]));
            throw new FormatException("좌표는 [x, y] 형식이어야 합니다");
        }

        private static Pt P2(Dictionary<string, object> o, string key)
        {
            if (o.TryGetValue(key, out object v)) return ToPt(v);
            throw new FormatException($"'{key}' 좌표가 없습니다");
        }
    }
}
