using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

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

        // ---- 가구마다 정하는 배치 (Project가 가구를 그리기 전에 정함) ----
        /// <summary>지금 그리는 가구의 바닥 y (도면 좌표)</summary>
        public double FloorY;
        /// <summary>가로 치수를 바닥 아래에 (dim_side: bottom). 기본은 천장 위.</summary>
        public bool DimBottom;
        /// <summary>다른 가구와 같은 정면도에 겹쳐 그림 (place_with): 벽·바닥과 TOP VIEW는 먼저 그린 가구 것을 쓰고, 높이 치수는 더 왼쪽에</summary>
        public bool Overlay;
        /// <summary>그리지 않을 도면 (views에 없는 것): front | interior | top</summary>
        public readonly HashSet<string> HiddenViews = new HashSet<string>();
        private string view = "";
        /// <summary>도면 하나를 그리기 시작 (front = 정면도·도어 도면, interior = 내부도·몸통 도면, top = TOP VIEW)</summary>
        public void BeginView(string v) { view = v; }
        private bool Hidden => HiddenViews.Contains(view);

        /// <summary>가로 치수를 바닥 아래에 둘 때 TOP VIEW를 이만큼 더 내린다</summary>
        public double BelowExtra => DimBottom ? 450 : 0;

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
            if (Hidden) return;
            double v = px == qx ? Math.Abs(qy - py) : Math.Abs(qx - px);
            bool need = v >= R.N("dimension.comma_from") || !IsInt(v);
            D.Dims.Add(new DimE { Owner = Owner, Part = Part == null ? "치수" : Part + " 치수", Layer = "DIM", P = new Pt(px, py), Q = new Pt(qx, qy), Loc = new Pt(lx, ly), Text = need ? Fmt(v) : null });
        }

        public void Text(double x, double y, string s, double? h = null)
        {
            if (Hidden) return;
            D.Texts.Add(new TextE { Owner = Owner, Part = Part, Layer = "TEXT", At = new Pt(x, y), H = h ?? R.N("style.text_h"), S = s });
        }

        public void Title(double x, double y, string s)
        {
            // 가로 치수가 바닥 아래면 바닥 바로 아래 제목은 치수 아래로, 겹쳐 그린 가구 제목은 한 줄 더 아래로
            if (y < FloorY && FloorY - y < 600)
            {
                if (DimBottom) y -= R.N("dimension.total_offset") + 150;
                if (Overlay) y -= R.N("dimension.total_offset") + 150 + R.N("style.title_h") * 1.8;   // 먼저 그린 가구 제목 아래
            }
            string keep = Part; Part = "도면 제목";
            Text(x, y, s, R.N("style.title_h"));
            Part = keep;
        }

        /// <summary>겹쳐 그릴 때는 벽·바닥을 다시 그리지 않는다</summary>
        private bool SkipWall(string layer) => Overlay && (layer == "A-WALL" || layer == "A-FLOOR");

        public void Rect(string layer, double x0, double y0, double x1, double y1)
        {
            if (SkipWall(layer) || Hidden) return;
            D.Rects.Add(new RectE { Owner = Owner, Part = Part, Layer = layer, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 });
        }

        public void Line(string layer, double px, double py, double qx, double qy)
        {
            if (SkipWall(layer) || Hidden) return;
            D.Lines.Add(new LineE { Owner = Owner, Part = Part, Layer = layer, P = new Pt(px, py), Q = new Pt(qx, qy) });
        }

        public void Pline(string layer, List<Pt> pts, bool closed)
        {
            if (Hidden) return;
            D.Plines.Add(new PlineE { Owner = Owner, Part = Part, Layer = layer, Pts = pts, Closed = closed });
        }

        public void Hatch(double x0, double y0, double x1, double y1)
        {
            if (Overlay || Hidden) return;
            D.Hatches.Add(new HatchE { Owner = Owner, Part = Part, Layer = "A-WALL", X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 });
        }

        public void Arc(string layer, double cx, double cy, double r, double a1, double a2)
        {
            if (Hidden) return;
            D.Arcs.Add(new ArcE { Owner = Owner, Part = Part, Layer = layer, C = new Pt(cx, cy), R = r, A1 = a1, A2 = a2 });
        }

        /// <summary>위쪽: 칸별 폭 치수 체인 + 전체폭</summary>
        public void ChainTop(IList<double> xs, double y, double x0, double x1)
        {
            string keep = Part; Part = null;
            double co = R.N("dimension.chain_offset"), to = R.N("dimension.total_offset");
            if (DimBottom && y > FloorY + 1)   // 정면도·내부도의 가로 치수 → 바닥 아래 (TOP VIEW는 그대로)
            {
                y = FloorY; co = -co; to = -to;
            }
            for (int i = 0; i + 1 < xs.Count; i++)
                Dim(xs[i], y, xs[i + 1], y, (xs[i] + xs[i + 1]) / 2, y + co);
            Dim(x0, y, x1, y, (x0 + x1) / 2, y + to);
            Part = keep;
        }

        /// <summary>왼쪽: 높이 치수 체인 + 전체높이 (Y: 세로 좌표 변환).
        /// 겹쳐 그린 가구(Overlay)는 먼저 그린 가구의 같은 자리 높이 치수와 합쳐서 한 줄로 다시 그린다.</summary>
        public void ChainLeft(double x, IList<double> ys, double y0, double y1, Func<double, double> Y)
        {
            string keep = Part; Part = null;
            double xl = x - R.N("dimension.left_offset"), xt = xl - R.N("dimension.left_total_extra");
            if (!Overlay)
            {
                for (int i = 0; i + 1 < ys.Count; i++)
                    Dim(x, Y(ys[i]), x, Y(ys[i + 1]), xl, Y((ys[i] + ys[i + 1]) / 2));
                Dim(x, Y(y0), x, Y(y1), xt, Y((y0 + y1) / 2));
                Part = keep;
                return;
            }
            var pts = new List<double>();
            foreach (var v in ys) pts.Add(Y(v));
            double lo = Y(y0), hi = Y(y1);
            {
                // 같은 자리(x)의 정면도·내부도 높이 치수만 (바닥 아래 TOP VIEW 깊이 치수는 빼고)
                var old = D.Dims.Where(dm => Math.Abs(dm.P.X - x) < 1e-6 && Math.Abs(dm.Q.X - x) < 1e-6
                                             && Math.Min(dm.P.Y, dm.Q.Y) >= FloorY - 1e-6).ToList();
                foreach (var dm in old) { pts.Add(dm.P.Y); pts.Add(dm.Q.Y); lo = Math.Min(lo, Math.Min(dm.P.Y, dm.Q.Y)); hi = Math.Max(hi, Math.Max(dm.P.Y, dm.Q.Y)); D.Dims.Remove(dm); }
            }
            var sorted = pts.Select(v => Math.Round(v, 6)).Distinct().OrderBy(v => v).ToList();
            for (int i = 0; i + 1 < sorted.Count; i++)
                Dim(x, sorted[i], x, sorted[i + 1], xl, (sorted[i] + sorted[i + 1]) / 2);
            Dim(x, lo, x, hi, xt, (lo + hi) / 2);
            Part = keep;
        }
    }
}
