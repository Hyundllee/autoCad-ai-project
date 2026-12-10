using System;
using System.Collections.Generic;
using System.Globalization;

namespace AiCad.Engine
{
    /// <summary>도형을 모으는 캔버스. 결과는 플러그인이 그대로 그리는 DrawingData.</summary>
    public sealed class Canvas
    {
        public readonly Rules R;
        public readonly DrawingData D = new DrawingData();
        /// <summary>지금 그리는 가구 id. 엔티티에 붙여서 도면에서 어떤 가구인지 알 수 있게 한다.</summary>
        public string Owner;
        /// <summary>
        /// 지금 그리는 부분 (예: "몸통 도면 · 2번 통 · 하부장 선반 1"). 도면에서 선을 골랐을 때 어느 부분인지 알려 준다.
        /// 도면 데이터(JSON)에는 넣지 않는다 — 플러그인 안에서만 쓴다.
        /// </summary>
        public string Part;
        /// <summary>도면 이름 + 부분 (예: Part("몸통 도면", 2, "측판"))</summary>
        public void SetPart(string view, int cabinet, string name)
            => Part = view + (cabinet > 0 ? $" · {cabinet}번 통" : "") + (string.IsNullOrEmpty(name) ? "" : " · " + name);

        public Canvas(Rules rules, string name)
        {
            R = rules;
            D.Version = 2;
            D.Name = name ?? "";
            var st = D.Style;
            foreach (var kv in R.O("style.layers")) st.Layers[kv.Key] = (int)Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture);
            foreach (var h in R.L("style.hidden_layers")) st.HiddenLayers.Add(Convert.ToString(h, CultureInfo.InvariantCulture));
            st.HiddenLtScale = R.N("style.hidden_ltscale");
            st.TextStyle = R.S("style.text_style");
            st.Font = R.S("style.font");
            st.DimStyle = "AI-DIM";
            foreach (var kv in R.O("style.dimvars")) st.DimVars[kv.Key.ToUpperInvariant()] = Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture);
            st.HatchPattern = R.S("style.hatch.pattern");
            st.HatchScale = R.N("style.hatch.scale");
            st.HatchColor = (int)R.N("style.hatch.color");
        }

        /// <summary>치수 문자: 1,000 이상 또는 소수면 직접 지정(천단위 콤마), 아니면 null(오토캐드 측정값)</summary>
        public static string Fmt(double v)
        {
            v = Math.Round(v + 1e-9, 2, MidpointRounding.ToEven);
            if (v == Math.Floor(v)) return v.ToString("#,##0", CultureInfo.InvariantCulture);
            return v.ToString("#,##0.00", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        }

        private static bool IsInt(double v) => v == Math.Floor(v);

        public void Dim(double px, double py, double qx, double qy, double lx, double ly)
        {
            double v = px == qx ? Math.Abs(qy - py) : Math.Abs(qx - px);
            bool need = v >= R.N("dimension.comma_from") || !IsInt(v);
            D.Dims.Add(new DimE { Owner = Owner, Part = Part == null ? "치수" : Part + " 치수", Layer = "DIM", P = new Pt(px, py), Q = new Pt(qx, qy), Loc = new Pt(lx, ly), Text = need ? Fmt(v) : null });
        }

        public void Text(double x, double y, string s, double? h = null)
        {
            D.Texts.Add(new TextE { Owner = Owner, Part = Part, Layer = "TEXT", At = new Pt(x, y), H = h ?? R.N("style.text_h"), S = s });
        }

        public void Title(double x, double y, string s)
        {
            string keep = Part; Part = "도면 제목";
            Text(x, y, s, R.N("style.title_h"));
            Part = keep;
        }

        public void Rect(string layer, double x0, double y0, double x1, double y1)
            => D.Rects.Add(new RectE { Owner = Owner, Part = Part, Layer = layer, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 });

        public void Line(string layer, double px, double py, double qx, double qy)
            => D.Lines.Add(new LineE { Owner = Owner, Part = Part, Layer = layer, P = new Pt(px, py), Q = new Pt(qx, qy) });

        public void Pline(string layer, List<Pt> pts, bool closed)
            => D.Plines.Add(new PlineE { Owner = Owner, Part = Part, Layer = layer, Pts = pts, Closed = closed });

        public void Hatch(double x0, double y0, double x1, double y1)
            => D.Hatches.Add(new HatchE { Owner = Owner, Part = Part, Layer = "A-WALL", X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 });

        public void Arc(string layer, double cx, double cy, double r, double a1, double a2)
            => D.Arcs.Add(new ArcE { Owner = Owner, Part = Part, Layer = layer, C = new Pt(cx, cy), R = r, A1 = a1, A2 = a2 });

        /// <summary>위쪽: 칸별 폭 치수 체인 + 전체폭</summary>
        public void ChainTop(IList<double> xs, double y, double x0, double x1)
        {
            string keep = Part; Part = null;
            double co = R.N("dimension.chain_offset"), to = R.N("dimension.total_offset");
            for (int i = 0; i + 1 < xs.Count; i++)
                Dim(xs[i], y, xs[i + 1], y, (xs[i] + xs[i + 1]) / 2, y + co);
            Dim(x0, y, x1, y, (x0 + x1) / 2, y + to);
            Part = keep;
        }

        /// <summary>왼쪽: 높이 치수 체인 + 전체높이 (Y: 세로 좌표 변환)</summary>
        public void ChainLeft(double x, IList<double> ys, double y0, double y1, Func<double, double> Y)
        {
            string keep = Part; Part = null;
            double xl = x - R.N("dimension.left_offset");
            for (int i = 0; i + 1 < ys.Count; i++)
                Dim(x, Y(ys[i]), x, Y(ys[i + 1]), xl, Y((ys[i] + ys[i + 1]) / 2));
            Dim(x, Y(y0), x, Y(y1), xl - R.N("dimension.left_total_extra"), Y((y0 + y1) / 2));
            Part = keep;
        }
    }
}
