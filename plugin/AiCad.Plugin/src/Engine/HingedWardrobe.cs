using System;
using System.Collections.Generic;
using System.Globalization;
using static AiCad.Engine.Param;

namespace AiCad.Engine
{
    /// <summary>여닫이장: 통마다 도어 2짝, 몸통은 상하 절반 분절, 장마다 이동선반 EQ. 도어 도면 + 몸통 도면 + TOP VIEW.</summary>
    public sealed class HingedWardrobe : IFurnitureType
    {
        public string TypeName => "hinged_wardrobe";
        public string Label => "여닫이장";
        public string Description => "벽과 벽 사이에 들어가는 여닫이장. 통마다 여닫이 도어 2짝(쌍문), 몸통은 하부장/상부장 절반 분절, " +
                                     "장마다 이동선반을 같은 간격(EQ)으로 넣는다. 도어 도면, 몸통 도면, TOP VIEW를 그린다.";

        public Dictionary<string, Param> Params { get; } = new Dictionary<string, Param>
        {
            { "wall_w", P("int", "벽 사이 폭", "mm", min: 400, max: 6000, example: 2928.0) },
            { "wall_h", P("int", "바닥~천장 높이", "mm", min: 1500, max: 3000, example: 2345.0) },
            { "depth", P("int", "전체 깊이 (몸통 + 도어)", "mm", min: 200, max: 800, example: 375.0) },
            { "clear_left", P("int", "왼쪽 벽 여유", "mm", def: 0.0, min: 0, max: 100) },
            { "clear_right", P("int", "오른쪽 벽 여유", "mm", def: 0.0, min: 0, max: 100) },
            { "cabinets", P("int", "통 수", min: 1, max: 8, example: 3.0) },
            { "shelves_per_section", P("int", "하부장·상부장 각각의 이동선반 개수", def: 3.0, min: 0, max: 10) },
        };

        public List<string> Check(Dictionary<string, object> s) => new List<string>();

        private sealed class Calc
        {
            public double B_W, B_H, B_D, T, DBOT, DTOP, CBOT, DT, dy0, dy1, cy0, CARC, LOW, UP, CD;
            public int NCAB, NSH;
            public List<int> cw, dw;
            public List<double> cab_x, door_x;
        }

        private static Calc Compute(Rules R, Dictionary<string, object> s)
        {
            var c = new Calc
            {
                B_W = Sp.D(s, "wall_w"), B_H = Sp.D(s, "wall_h"), B_D = Sp.D(s, "depth"),
                NCAB = Sp.I(s, "cabinets"), NSH = Sp.I(s, "shelves_per_section"),
                T = R.N("material.panel_t"), DBOT = R.N("clearance.door_floor"), DTOP = R.N("clearance.door_ceiling"),
                CBOT = R.N("clearance.carcass_floor"), DT = R.N("door.thickness"),
            };
            int xL = Sp.I(s, "clear_left"), xR = Sp.I(s, "wall_w") - Sp.I(s, "clear_right");
            c.cw = R.EqSplit(xR - xL, c.NCAB);                      // 정수 EQ 분할, 나머지는 한 칸에 몰기
            c.dw = new List<int>();
            foreach (var w in c.cw) c.dw.AddRange(R.EqSplit(w, 2)); // 통마다 여닫이 2짝
            c.cab_x = new List<double> { xL };
            foreach (var w in c.cw) c.cab_x.Add(c.cab_x[c.cab_x.Count - 1] + w);
            c.door_x = new List<double> { xL };
            foreach (var w in c.dw) c.door_x.Add(c.door_x[c.door_x.Count - 1] + w);
            c.dy0 = c.DBOT; c.dy1 = c.B_H - c.DTOP; c.cy0 = c.CBOT;
            c.CARC = c.dy1 - c.cy0;                                 // 몸통 상단 = 도어 상단
            c.LOW = R.RoundHeight(c.CARC / 2); c.UP = c.CARC - c.LOW; // 절반 분절 (0/5 단위)
            c.CD = c.B_D - c.DT;
            return c;
        }

        private static string I(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public Dictionary<string, object> Build(Canvas d, Dictionary<string, object> spec, double oy)
        {
            var R = d.R; var c = Compute(R, spec);
            double B_W = c.B_W, B_H = c.B_H, B_D = c.B_D, T = c.T, DT = c.DT, dy0 = c.dy0, dy1 = c.dy1, cy0 = c.cy0, LOW = c.LOW;
            int NCAB = c.NCAB, NSH = c.NSH;
            double WALL = R.N("layout.wall_t");
            var hd = R.O("door.handle");
            double HW = Convert.ToDouble(hd["w"]), HH = Convert.ToDouble(hd["h"]), HY = Convert.ToDouble(hd["center_y"]), HEDGE = Convert.ToDouble(hd["edge"]);
            double SWING = R.N("door.topview_swing_angle");
            Func<double, double> Y = v => oy + v;

            void Walls(double wx, string view)
            {
                d.SetPart(view, 0, "벽·바닥");
                d.Rect("A-WALL", wx - WALL, Y(0), wx, Y(B_H)); d.Rect("A-WALL", wx + B_W, Y(0), wx + B_W + WALL, Y(B_H));
                d.Hatch(wx - WALL, Y(0), wx, Y(B_H)); d.Hatch(wx + B_W, Y(0), wx + B_W + WALL, Y(B_H));
                d.Line("A-FLOOR", wx - WALL, Y(0), wx + B_W + WALL, Y(0)); d.Line("A-FLOOR", wx, Y(B_H), wx + B_W, Y(B_H));
            }

            // ---------- 도어 도면 ----------
            d.BeginView("front");
            double ox = 0; Walls(ox, "도어 도면");
            var xs = new List<double>();
            foreach (var x in c.door_x) xs.Add(ox + x);
            for (int i = 0; i < 2 * NCAB; i++)
            {
                double a = xs[i], b = xs[i + 1];
                d.SetPart("도어 도면", i / 2 + 1, $"도어 {i + 1}");
                d.Rect("DOOR", a, Y(dy0), b, Y(dy1));
                double hx = i % 2 == 0 ? a : b, ex = i % 2 == 0 ? b : a;
                double mid = Y((dy0 + dy1) / 2);
                d.Line("DOOR-OPEN", ex, Y(dy0), hx, mid); d.Line("DOOR-OPEN", ex, Y(dy1), hx, mid);
                if (i % 2 == 1)   // 통마다 오른쪽 도어: 여는 쪽(왼쪽 끝)에 손잡이
                {
                    double h1 = a + HEDGE;
                    d.SetPart("도어 도면", i / 2 + 1, "손잡이");
                    d.Rect("HANDLE", h1, Y(HY - HH / 2), h1 + HW, Y(HY + HH / 2));
                }
            }
            d.SetPart("도어 도면", NCAB, "손잡이");
            double hx1 = xs[xs.Count - 2] + HEDGE + HW;
            d.Dim(hx1, Y(0), hx1, Y(HY), hx1 + 120, Y(HY / 2));          // 손잡이 센터 높이
            var top = new List<double> { ox }; top.AddRange(xs); top.Add(ox + B_W);
            d.ChainTop(top, Y(B_H), ox, ox + B_W);
            d.ChainLeft(ox - WALL, new[] { 0, dy0, dy1, B_H }, 0, B_H, Y);
            d.Title(ox + B_W / 2, Y(-R.N("style.title_offset")), $"도어 도면  W{I(B_W)} x H{I(B_H)} x D{I(B_D)}");

            // ---------- 몸통 도면 ----------
            d.BeginView("interior");
            ox = R.N("layout.interior_offset_x"); Walls(ox, "몸통 도면");
            double labDy = R.N("style.label_above_shelf"), inner = R.N("dimension.inner_offset");

            void Shelves(double il, double ir, double ib, double it, double? dimX, int cn, string sec)
            {
                double g = (it - ib - NSH * T) / (NSH + 1), y = ib;
                for (int k = 0; k < NSH; k++)
                {
                    double ys = y + g;
                    d.SetPart("몸통 도면", cn, $"{sec} 선반 {k + 1}");
                    d.Rect("SHELF", il, Y(ys), ir, Y(ys + T));
                    d.Text((il + ir) / 2, Y(ys + T + labDy), R.S("labels.movable_shelf"));
                    if (dimX.HasValue) d.Dim(dimX.Value, Y(y), dimX.Value, Y(ys), dimX.Value - inner, Y((y + ys) / 2));
                    y = ys + T;
                }
                d.SetPart("몸통 도면", cn, sec + " 맨 위 칸");
                if (dimX.HasValue) d.Dim(dimX.Value, Y(y), dimX.Value, Y(it), dimX.Value - inner, Y((y + it) / 2));
            }

            for (int ci = 0; ci < NCAB; ci++)
            {
                double L = ox + c.cab_x[ci], Rr = ox + c.cab_x[ci + 1], il = L + T, ir = Rr - T, ym = cy0 + LOW;
                var boards = new[] { new[] { L, cy0, il, dy1 }, new[] { ir, cy0, Rr, dy1 },
                                     new[] { il, cy0, ir, cy0 + T }, new[] { il, ym - T, ir, ym },     // 하부장 바닥/천판
                                     new[] { il, ym, ir, ym + T }, new[] { il, dy1 - T, ir, dy1 } };  // 상부장 바닥/천판
                var names = new[] { "왼쪽 측판", "오른쪽 측판", "하부장 바닥판", "하부장 천판(분절 경계)", "상부장 바닥판(분절 경계)", "상부장 천판" };
                for (int k = 0; k < boards.Length; k++) { var a = boards[k]; d.SetPart("몸통 도면", ci + 1, names[k]); d.Rect("CARCASS", a[0], Y(a[1]), a[2], Y(a[3])); }
                double? dx = ci == NCAB - 1 ? il + 80 : (double?)null;
                Shelves(il, ir, cy0 + T, ym - T, dx, ci + 1, "하부장"); Shelves(il, ir, ym + T, dy1 - T, dx, ci + 1, "상부장");
            }
            var top2 = new List<double> { ox };
            foreach (var x in c.cab_x) top2.Add(ox + x);
            top2.Add(ox + B_W);
            d.ChainTop(top2, Y(B_H), ox, ox + B_W);
            d.ChainLeft(ox - WALL, new[] { 0, cy0, cy0 + LOW, dy1, B_H }, 0, B_H, Y);
            d.Title(ox + B_W / 2, Y(-R.N("style.title_offset")), $"몸통 도면  {I(T)}T / 이동선반 장마다 {NSH}개 EQ");

            if (!d.Overlay)   // 겹쳐 그린 가구는 TOP VIEW 생략
            {
            // ---------- TOP VIEW (도어 도면 아래, 뒷벽이 위) ----------
            d.BeginView("top");
            ox = 0; double PY = oy - R.N("layout.topview_offset_y") - d.BelowExtra; Func<double, double> P = v => PY - v;
            double CD = c.CD;
            var walls3 = new[] { new[] { ox - WALL, P(0), ox + B_W + WALL, P(-WALL) },
                                 new[] { ox - WALL, P(B_D), ox, P(0) }, new[] { ox + B_W, P(B_D), ox + B_W + WALL, P(0) } };
            d.SetPart("TOP VIEW", 0, "벽");
            foreach (var a in walls3) d.Rect("A-WALL", a[0], a[1], a[2], a[3]);
            foreach (var a in walls3) d.Hatch(a[0], a[1], a[2], a[3]);
            for (int ci = 0; ci < NCAB; ci++)
            {
                double L = ox + c.cab_x[ci], Rr = ox + c.cab_x[ci + 1];
                d.SetPart("TOP VIEW", ci + 1, "몸통");
                d.Rect("CARCASS", L, P(CD), Rr, P(0)); d.Rect("CARCASS", L, P(CD), L + T, P(0)); d.Rect("CARCASS", Rr - T, P(CD), Rr, P(0));
            }
            double ca = Math.Cos(SWING * Math.PI / 180), sa = Math.Sin(SWING * Math.PI / 180);
            for (int i = 0; i < 2 * NCAB; i++)
            {
                double a = ox + c.door_x[i], b = ox + c.door_x[i + 1], w = b - a;
                d.SetPart("TOP VIEW", i / 2 + 1, $"도어 {i + 1}");
                d.Rect("DOOR", a, P(B_D), b, P(CD));
                double yf = P(B_D);
                // 열림 표시: 힌지에서 살짝 열린 점선 + 끝 짧은 원호
                if (i % 2 == 0) { d.Line("DOOR-SWING", a, yf, a + w * ca, yf - w * sa); d.Arc("DOOR-SWING", a, yf, w, 360 - SWING, 0); }
                else { d.Line("DOOR-SWING", b, yf, b - w * ca, yf - w * sa); d.Arc("DOOR-SWING", b, yf, w, 180, 180 + SWING); }
            }
            var top3 = new List<double> { ox };
            foreach (var x in c.cab_x) top3.Add(ox + x);
            top3.Add(ox + B_W);
            d.ChainTop(top3, P(-WALL), ox, ox + B_W);
            d.ChainLeft(ox - WALL, new[] { 0, CD, B_D }, 0, B_D, P);
            d.Title(ox + B_W / 2, P(B_D) - 350, $"TOP VIEW  D{I(B_D)} (몸통 {I(CD)} + 도어 {I(DT)}T)");

            }

            var dwl = c.dw.ConvertAll(x => (object)(double)x); var cwl = c.cw.ConvertAll(x => (object)(double)x);
            return new Dictionary<string, object>
            {
                { "id", Sp.S(spec, "id") }, { "door_w", dwl }, { "cab_w", cwl }, { "lower", LOW }, { "upper", c.UP },
                { "gap_lower", (LOW - 2 * T - NSH * T) / (NSH + 1) }, { "gap_upper", (c.UP - 2 * T - NSH * T) / (NSH + 1) },
            };
        }

        public Parts Parts(Rules R, Dictionary<string, object> spec)
        {
            var c = Compute(R, spec);
            double T = c.T, DT = c.DT, CD = c.CD; int n = c.NCAB;
            var p = new Parts(Sp.S(spec, "id"));
            foreach (var w in c.dw) p.AddPanel("도어", DT, w, c.dy1 - c.dy0, 1, "여닫이");
            foreach (var w in c.cw)
            {
                double iw = w - 2 * T;
                p.AddPanel("하부장 측판", T, CD, c.LOW, 2);
                p.AddPanel("하부장 바닥판·천판", T, iw, CD, 2);
                p.AddPanel("상부장 측판", T, CD, c.UP, 2);
                p.AddPanel("상부장 바닥판·천판", T, iw, CD, 2);
                if (c.NSH > 0) p.AddPanel("이동선반", T, iw, CD, 2 * c.NSH, "깊이 조정 가능");
            }
            var hd = R.O("door.handle");
            p.AddHw("손잡이", Convert.ToDouble(hd["h"]), n, $"통마다 1개, 센터 바닥에서 {I(Convert.ToDouble(hd["center_y"]))}");
            p.AddHw("경첩", null, 2 * n, "도어 수 기준 — 도어당 경첩 수(높이에 따라 3~4개)를 곱해서 발주");
            return p;
        }
    }
}
