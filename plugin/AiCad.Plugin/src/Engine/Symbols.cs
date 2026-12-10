using System.Collections.Generic;

namespace AiCad.Engine
{
    /// <summary>여러 가구에서 같이 쓰는 표현 기호: 옷봉, 의류</summary>
    public static class Symbols
    {
        /// <summary>옷봉: 선반 아랫면 바로 아래 얇은 사각형 + 양끝 브라켓. 옷봉 중심 y를 돌려준다.</summary>
        public static double Rod(Canvas c, double L, double Rr, double shelfBottom)
        {
            var R = c.R;
            double gap = R.N("rod.gap_below_shelf"), h = R.N("rod.height");
            double bw = R.N("rod.bracket_w"), extra = R.N("rod.bracket_extra");
            double rt = shelfBottom - gap;
            c.Rect("ROD", L + bw, rt - h, Rr - bw, rt);
            foreach (var x in new[] { L, Rr - bw })
                c.Rect("ROD-BRKT", x, rt - h - extra, x + bw, shelfBottom);
            return rt - h / 2;
        }

        /// <summary>기본 셔츠의 맨 위(옷걸이 고리)가 옷봉 중심보다 올라온 높이</summary>
        public const double HookTop = 24;

        private static readonly double[][][] Shirt =
        {
            new[] { new double[] { 0, -45 }, new double[] { 0, 0 }, new double[] { -6, 14 }, new double[] { 0, 24 }, new double[] { 10, 22 }, new double[] { 14, 12 } },
            new[] { new double[] { -45, -60 }, new double[] { 0, -45 }, new double[] { 45, -60 } },
            new[] { new double[] { -28, -52 }, new double[] { -58, -72 }, new double[] { -76, -150 }, new double[] { -82, -350 }, new double[] { -88, -600 }, new double[] { -95, -785 }, new double[] { -70, -800 }, new double[] { -35, -792 },
                    new double[] { 0, -800 }, new double[] { 30, -794 }, new double[] { 58, -788 }, new double[] { 68, -600 }, new double[] { 74, -380 }, new double[] { 72, -160 }, new double[] { 56, -76 }, new double[] { 26, -52 }, new double[] { 0, -62 } },
            new[] { new double[] { 26, -52 }, new double[] { 36, -100 }, new double[] { 42, -160 }, new double[] { 46, -300 }, new double[] { 48, -520 } },
            new[] { new double[] { -28, -52 }, new double[] { -22, -90 }, new double[] { -6, -110 }, new double[] { 14, -96 }, new double[] { 26, -52 } },
            new[] { new double[] { 30, -92 }, new double[] { 62, -118 }, new double[] { 70, -300 }, new double[] { 70, -470 }, new double[] { 56, -492 }, new double[] { 34, -488 }, new double[] { 26, -470 }, new double[] { 28, -300 }, new double[] { 26, -130 } },
            new[] { new double[] { 28, -448 }, new double[] { 70, -444 } },
            new[] { new double[] { -48, -180 }, new double[] { -56, -420 }, new double[] { -60, -560 } },
            new[] { new double[] { -18, -540 }, new double[] { -24, -680 }, new double[] { -28, -780 } },
            new[] { new double[] { 44, -560 }, new double[] { 48, -680 }, new double[] { 46, -770 } },
            new[] { new double[] { -62, -500 }, new double[] { -10, -506 } },
        };
        private static readonly bool[] ShirtClosed = { false, false, true, false, false, true, false, false, false, false, false };

        /// <summary>옆에서 본 옷걸이에 걸린 셔츠/자켓 (사용자 샘플 스타일)</summary>
        public static void Garment(Canvas c, double cx, double cy, double length = 800)
        {
            // 사용자가 저장한 의류 모양이 있으면 그것으로 (맨 위 가운데를 옷걸이 고리 위치에 맞춤)
            if (c.R.Shapes.TryGetValue("garment", out Shape mine) && !mine.IsEmpty)
            {
                mine.Draw(c, "SHIRT", cx, cy + HookTop);
                return;
            }
            double k = length / 800;
            for (int i = 0; i < Shirt.Length; i++)
            {
                var pts = new List<Pt>();
                foreach (var p in Shirt[i])
                    pts.Add(new Pt(cx + p[0], cy + (p[1] > -60 ? p[1] : p[1] * k)));
                c.Pline("SHIRT", pts, ShirtClosed[i]);
            }
        }
    }
}
