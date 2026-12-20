using System;
using System.Collections.Generic;
using System.Linq;
using static AiCad.Engine.Param;

namespace AiCad.Engine
{
    /// <summary>붙박이장: 통마다 하부장 + 상부장(이동선반 + 머릿장), 옷봉, 선택적으로 서랍·의류 표현.</summary>
    public sealed class BuiltinWardrobe : IFurnitureType
    {
        public string TypeName => "builtin_wardrobe";
        public string Label => "붙박이장";
        public string Description => "벽과 벽 사이를 채우는 붙박이장. 통마다 하부장(옷봉) + 상부장(옷봉, 이동선반, 머릿장)으로 상하 분절된다. " +
                                     "양옆 마감재, 여닫이 도어. 정면도(도어)와 내부도(몸통)를 그린다.";

        public Dictionary<string, Param> Params { get; } = new Dictionary<string, Param>
        {
            { "wall_w", P("int", "벽 사이 폭", "mm", min: 400, max: 6000, example: 1840.0) },
            { "wall_h", P("int", "바닥~천장 높이", "mm", min: 1500, max: 3000, example: 2340.0) },
            { "depth", P("int", "몸통 깊이", "mm", min: 200, max: 800, required: false, note: "재단표의 측판·선반 깊이에 쓰인다. 없으면 재단표에 '?'로 표시") },
            { "cabinets", P("int", "통 수", min: 1, max: 8, example: 2.0) },
            { "doors", P("int", "문짝 수", min: 1, max: 16, example: 4.0, note: "통 수의 배수 권장") },
            { "head_h", P("int", "머릿장 내부 높이", "mm", def: 250.0, min: 0, max: 800) },
            { "garments", P("object", "의류 표현", required: false, fields: new Dictionary<string, Param>
                {
                    { "cabinet", P("int", "의류를 그릴 통 번호(1부터)", min: 1, max: 8) },
                    { "offsets", P("array", "통 안쪽에서 옷 위치들", "mm", items: P("number", "x 위치", "mm", min: 0)) },
                }) },
            { "drawer", P("object", "하부 서랍", required: false, fields: new Dictionary<string, Param>
                {
                    { "cabinet", P("int", "서랍을 넣을 통 번호(1부터)", min: 1, max: 8) },
                    { "h", P("int", "서랍 도어 높이", "mm", def: 200.0, min: 80, max: 600) },
                }) },
        };

        public List<string> Check(Dictionary<string, object> s)
        {
            var e = new List<string>();
            int n = Sp.I(s, "cabinets");
            foreach (var k in new[] { "garments", "drawer" })
                if (s.ContainsKey(k) && Sp.I(Sp.Obj(s, k), "cabinet") > n)
                    e.Add($"{k}.cabinet: 통 번호는 1~{n} 사이여야 합니다 (입력: {Sp.I(Sp.Obj(s, k), "cabinet")})");
            return e;
        }

        private sealed class Calc
        {
            public double W, H, F, BOT, TOP, CBOT, T, HEAD, INNER, y0, y1, yc0, CARC, LOWER, UPPER;
            public int NCAB, NDOOR;
            /// <summary>도어 폭·통 폭 (rounding.width_split_unit 단위로 나눔)과 왼쪽 끝 위치 (마감재 안쪽 기준)</summary>
            public List<double> DWs, CWs, DoorX, CabX;
            /// <summary>마감재 아래 끝 (정면도·내부도)</summary>
            public double FillerBotFront, FillerBotInterior;
        }

        private static Calc Compute(Rules R, Dictionary<string, object> s)
        {
            var c = new Calc
            {
                W = Sp.D(s, "wall_w"), H = Sp.D(s, "wall_h"), F = R.N("clearance.filler_w"),
                BOT = R.N("clearance.door_floor"), TOP = R.N("clearance.door_ceiling"), CBOT = R.N("clearance.carcass_floor"),
                T = R.N("material.panel_t"), HEAD = Sp.D(s, "head_h"), NCAB = Sp.I(s, "cabinets"), NDOOR = Sp.I(s, "doors"),
            };
            c.INNER = c.W - 2 * c.F;
            // 통 폭 → 도어 폭: 도어 수가 통 수의 배수면 통마다 나눠서 도어 경계가 통 경계와 맞게
            double unit = R.NOr("rounding.width_split_unit", 0);
            c.CWs = R.SplitWidth(c.INNER, c.NCAB, unit);
            if (unit > 0 && c.NDOOR % c.NCAB == 0)
            {
                c.DWs = new List<double>();
                foreach (var w in c.CWs) c.DWs.AddRange(R.SplitWidth(w, c.NDOOR / c.NCAB, unit));
            }
            else c.DWs = R.SplitWidth(c.INNER, c.NDOOR, unit);
            c.CabX = Edges(c.F, c.CWs, unit); c.DoorX = Edges(c.F, c.DWs, unit);
            c.y0 = c.BOT; c.y1 = c.H - c.TOP; c.yc0 = c.CBOT;
            c.CARC = c.y1 - c.yc0;                                   // 몸통 전체 높이
            double secTot = c.CARC - (5 * c.T + c.HEAD);             // 판 5장 + 머릿장 제외한 옷칸 합
            c.LOWER = R.RoundHeight(2 * c.T + secTot / 2);           // 하부장 높이 (0/5 단위)
            c.UPPER = c.CARC - c.LOWER;
            c.FillerBotFront = R.NOr("filler.front_to_floor", 0) == 1 ? 0 : c.y0;
            c.FillerBotInterior = R.NOr("filler.interior_to_floor", 0) == 1 ? 0 : c.y0;
            return c;
        }

        /// <summary>폭 목록 → 경계 위치 (단위가 0이면 예전과 같은 F + i × 폭)</summary>
        private static List<double> Edges(double start, List<double> widths, double unit)
        {
            var xs = new List<double> { start };
            for (int i = 0; i < widths.Count; i++)
                xs.Add(unit > 0 ? xs[i] + widths[i] : start + (i + 1) * widths[i]);
            return xs;
        }

        /// <summary>계산 결과에 넣을 폭: 모두 같으면 숫자 하나, 다르면 목록</summary>
        private static object WidthInfo(List<double> ws)
        {
            foreach (var w in ws) if (Math.Abs(w - ws[0]) > 1e-9) return ws.ConvertAll(x => (object)x);
            return ws[0];
        }

        public Dictionary<string, object> Build(Canvas d, Dictionary<string, object> spec, double oy)
        {
            var R = d.R; var c = Compute(R, spec);
            double W = c.W, H = c.H, F = c.F, BOT = c.BOT, T = c.T, HEAD = c.HEAD;
            double y0 = c.y0, y1 = c.y1, yc0 = c.yc0, LOWER = c.LOWER;
            int NCAB = c.NCAB, NDOOR = c.NDOOR;
            double WALL = R.N("layout.wall_t");
            Func<double, double> Y = v => oy + v;

            void Walls(double ox, string view, double fb)
            {
                d.SetPart(view, 0, "벽·바닥");
                d.Rect("A-WALL", ox - WALL, Y(0), ox, Y(H)); d.Rect("A-WALL", ox + W, Y(0), ox + W + WALL, Y(H));
                d.Hatch(ox - WALL, Y(0), ox, Y(H)); d.Hatch(ox + W, Y(0), ox + W + WALL, Y(H));
                d.Line("A-FLOOR", ox - WALL, Y(0), ox + W + WALL, Y(0)); d.Line("A-FLOOR", ox, Y(H), ox + W, Y(H));
                d.SetPart(view, 0, "왼쪽 마감재"); d.Rect("FILLER", ox, Y(fb), ox + F, Y(y1));
                d.SetPart(view, 0, "오른쪽 마감재"); d.Rect("FILLER", ox + W - F, Y(fb), ox + W, Y(y1));
            }

            // ---------- 정면도 (도어) ----------
            d.BeginView("front");
            Walls(0, "도어 도면", c.FillerBotFront);
            var xs = c.DoorX;
            for (int i = 0; i < NDOOR; i++)
            {
                double a = xs[i], b = xs[i + 1];
                d.SetPart("도어 도면", 0, $"도어 {i + 1}");
                d.Rect("DOOR", a, Y(y0), b, Y(y1));
                double hx = i % 2 == 0 ? a : b, ex = i % 2 == 0 ? b : a;   // 쌍문: 왼쪽 문 좌힌지 / 오른쪽 문 우힌지
                double mid = Y((y0 + y1) / 2);
                d.Line("DOOR-OPEN", ex, Y(y0), hx, mid); d.Line("DOOR-OPEN", ex, Y(y1), hx, mid);
            }
            var top = new List<double> { 0 }; top.AddRange(xs); top.Add(W);
            d.ChainTop(top, Y(H), 0, W);
            d.ChainLeft(-WALL, new[] { 0, BOT, y1, H }, 0, H, Y);
            d.Title(W / 2, Y(-R.N("style.title_offset")), R.S("labels.front_title"));

            // ---------- 내부도 (몸통) ----------
            d.BeginView("interior");
            double ox2 = R.N("layout.interior_offset_x");
            Walls(ox2, "몸통 도면", c.FillerBotInterior);
            double yb = yc0 + T, ys_a = yc0 + LOWER - T, ys_b = yc0 + LOWER + T;
            double yt = y1 - T, yh = yt - HEAD, ys2 = yh - T;
            var gar = spec.ContainsKey("garments") ? Sp.Obj(spec, "garments") : null;
            var drw = spec.ContainsKey("drawer") ? Sp.Obj(spec, "drawer") : null;
            double labDy = R.N("style.label_above_shelf");
            for (int ci = 0; ci < NCAB; ci++)
            {
                double L = ox2 + c.CabX[ci], Rr = ox2 + c.CabX[ci + 1], il = L + T, ir = Rr - T;
                int cn = ci + 1; const string V = "몸통 도면";
                var boards = new[] { new[] { L, yc0, il, y1 }, new[] { ir, yc0, Rr, y1 }, new[] { il, yc0, ir, yb }, new[] { il, yt, ir, y1 },
                                     new[] { il, ys_a, ir, ys_a + T }, new[] { il, ys_a + T, ir, ys_b } };   // 분절 경계: 판 2장
                var names = new[] { "왼쪽 측판", "오른쪽 측판", "하부장 바닥판", "상부장 천판", "하부장 천판(분절 경계)", "상부장 바닥판(분절 경계)" };
                for (int k = 0; k < boards.Length; k++) { var a = boards[k]; d.SetPart(V, cn, names[k]); d.Rect("CARCASS", a[0], Y(a[1]), a[2], Y(a[3])); }
                d.SetPart(V, cn, "이동선반(머릿장 아래)");
                d.Rect("SHELF", il, Y(ys2), ir, Y(yh));
                d.Text((L + Rr) / 2, Y(yh + labDy), R.S("labels.movable_shelf"));
                d.SetPart(V, cn, "머릿장");
                d.Dim(il + 80, Y(yh), il + 80, Y(yt), il + 60, Y((yh + yt) / 2));    // 머릿장 내부
                d.SetPart(V, cn, "상부장 옷봉");
                double cUp = Symbols.Rod(d, il, ir, Y(ys2));
                d.SetPart(V, cn, "하부장 옷봉");
                Symbols.Rod(d, il, ir, Y(ys_a));
                d.SetPart(V, cn, "의류 표현");
                if (gar != null && ci == Sp.I(gar, "cabinet") - 1)
                    foreach (var gx in Sp.Arr(gar, "offsets")) Symbols.Garment(d, il + Convert.ToDouble(gx), cUp);
                if (drw != null && ci == Sp.I(drw, "cabinet") - 1)
                {
                    // 서랍 도어 + 손 넣는 공간 + 몸통 두께 선반 ('고정선반' 메모 없음)
                    double fill = R.N("drawer.side_filler");
                    double dl = il + fill, dr = ir - fill, dt = yb + Sp.D(drw, "h"), st = dt + R.N("drawer.hand_space");
                    d.SetPart(V, cn, "서랍 옆 마감재");
                    d.Rect("FILLER", il, Y(yb), dl, Y(dt)); d.Rect("FILLER", dr, Y(yb), ir, Y(dt));
                    d.SetPart(V, cn, "서랍"); d.Rect("DRAWER", dl, Y(yb), dr, Y(dt));
                    d.SetPart(V, cn, "서랍 위 선반"); d.Rect("SHELF", il, Y(st), ir, Y(st + T));
                    d.SetPart(V, cn, "서랍");
                    double cx = (dl + dr) / 2, vt = R.N("drawer.v_top_inset"), vb = R.N("drawer.v_bottom_inset");
                    d.Line("DRAWER-V", dl, Y(dt - vt), cx, Y(yb + vb)); d.Line("DRAWER-V", dr, Y(dt - vt), cx, Y(yb + vb));
                    d.Text(cx, Y(dt - 60), R.S("drawer.label"));
                    double xd = dr - 30;
                    d.Dim(xd, Y(yb), xd, Y(dt), xd - 20, Y((yb + dt) / 2));
                    d.Dim(xd, Y(dt), xd, Y(st), xd + 60, Y((dt + st) / 2));
                }
            }
            var top2 = new List<double> { ox2 };
            for (int ci = 0; ci <= NCAB; ci++) top2.Add(ox2 + c.CabX[ci]);
            top2.Add(ox2 + W);
            d.ChainTop(top2, Y(H), ox2, ox2 + W);
            d.ChainLeft(ox2 - WALL, new[] { 0, yc0, ys_a + T, y1, H }, 0, H, Y);    // 장 한통 높이 (바닥판·천판 포함)
            d.Title(ox2 + W / 2, Y(-R.N("style.title_offset")), R.S("labels.interior_title"));

            return new Dictionary<string, object>
            {
                { "id", Sp.S(spec, "id") }, { "door_w", WidthInfo(c.DWs) }, { "cab_w", WidthInfo(c.CWs) }, { "lower", LOWER }, { "upper", c.UPPER },
                { "sec_lower", LOWER - 2 * T }, { "sec_upper", c.UPPER - 3 * T - HEAD }, { "door_h", y1 - y0 },
            };
        }

        public Parts Parts(Rules R, Dictionary<string, object> spec)
        {
            var c = Compute(R, spec);
            double T = c.T, DT = R.N("door.thickness");
            double? D = spec.ContainsKey("depth") ? Sp.D(spec, "depth") : (double?)null;   // 없으면 '?'
            var p = new Parts(Sp.S(spec, "id"));
            int n = c.NCAB;
            foreach (var w in c.DWs) p.AddPanel("도어", DT, w, c.y1 - c.y0, 1, "여닫이");
            double fillLen = c.y1 - Math.Min(c.FillerBotFront, c.FillerBotInterior);
            p.AddPanel("마감재", null, c.F, fillLen, 2, "양옆, 두께·깊이 현장 확인");
            p.AddHw("경첩", null, c.NDOOR, "도어 수 기준 — 도어당 경첩 수(높이에 따라 3~4개)를 곱해서 발주");
            var iws = c.CWs.ConvertAll(w => w - 2 * T);   // 통 안쪽 폭 (바닥·천판·선반)
            p.AddPanel("하부장 측판", T, D, c.LOWER, 2 * n);
            foreach (var iw in iws) p.AddPanel("하부장 바닥판·천판", T, iw, D, 2);
            p.AddPanel("상부장 측판", T, D, c.UPPER, 2 * n);
            foreach (var iw in iws) p.AddPanel("상부장 바닥판·천판", T, iw, D, 2);
            foreach (var iw in iws) p.AddPanel("이동선반", T, iw, D, 1, "머릿장 아래, 깊이 조정 가능");
            foreach (var g in iws.GroupBy(x => x)) p.AddHw("옷봉", g.Key, 2 * g.Count(), "통마다 상·하 1개, 길이 = 통 안쪽 폭");
            p.AddHw("옷봉 브라켓", null, 4 * n);
            if (spec.ContainsKey("drawer"))
            {
                var drw = Sp.Obj(spec, "drawer"); double fill = R.N("drawer.side_filler");
                double iw = iws[Sp.I(drw, "cabinet") - 1];
                p.AddPanel("서랍 위 선반", T, iw, D, 1, "손 넣는 공간 위");
                p.AddPanel("서랍 도어", DT, iw - 2 * fill, Sp.D(drw, "h"), 1, "언더레일");
                p.AddPanel("서랍 옆 마감재", null, fill, Sp.D(drw, "h"), 2, "경첩 간섭 회피");
                p.AddHw("서랍 언더레일", null, 1, "세트");
            }
            return p;
        }
    }

    /// <summary>검증된 사양(Dictionary)에서 값 꺼내기</summary>
    internal static class Sp
    {
        public static double D(Dictionary<string, object> s, string k) => Convert.ToDouble(s[k], System.Globalization.CultureInfo.InvariantCulture);
        public static int I(Dictionary<string, object> s, string k) => (int)Math.Round(D(s, k));
        public static string S(Dictionary<string, object> s, string k) => Convert.ToString(s[k], System.Globalization.CultureInfo.InvariantCulture);
        public static Dictionary<string, object> Obj(Dictionary<string, object> s, string k) => (Dictionary<string, object>)s[k];
        public static List<object> Arr(Dictionary<string, object> s, string k) => (List<object>)s[k];
    }
}
