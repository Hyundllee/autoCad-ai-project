using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static AiCad.Engine.Param;

namespace AiCad.Engine
{
    /// <summary>
    /// 칸 목록으로 그리는 가구 (주방 하부장·상부장, 키큰장·냉장고장, 신발장, 일반 수납장, 범용 모듈형 가구).
    /// 벽과 벽 사이를 왼쪽 휠라 → 칸들(왼쪽부터) → 오른쪽 휠라 순서로 채운다.
    /// 칸 종류: 여닫이 도어, 서랍, 싱크볼장, 식기세척기, 양념장, 오픈장, 가전 공간, 플랩장, 후드장, 휠라.
    /// 도면: 정면도(도어) + 내부도(몸통) + TOP VIEW(평면, 날개벽 깊이).
    ///
    /// 세로 구성 (mode):
    ///   base = 바닥 서는 주방 하부장: 걸레받이 → 몸통(도어 = 몸통 − 목찬넬) → 상판
    ///   wall = 벽에 거는 상부장: 천장 띄움 아래로 몸통 높이, 도어는 아래로 내릴 수 있음
    ///   tall = 바닥~천장 장 (키큰장·신발장·수납장·범용): 붙박이장과 같은 띄움 규칙(몸통 60·도어 20·천장 10), 걸레받이·높이 지정 가능
    /// </summary>
    public sealed class ModularPreset
    {
        public string TypeName, Label, Description, Mode;
        public double Depth, Filler;
        public int Shelves;
        public string[] Kinds;
        public string Example;
    }

    public sealed class ModularCabinet : IFurnitureType
    {
        public static readonly Dictionary<string, string> KindLabels = new Dictionary<string, string>
        {
            { "door", "여닫이장" }, { "drawer", "서랍장" }, { "sink", "싱크볼장" }, { "dishwasher", "식기세척기" },
            { "spice", "양념장" }, { "open", "오픈장" }, { "appliance", "가전 공간" }, { "flap", "플랩장" },
            { "hood", "후드장" }, { "filler", "휠라" },
        };

        public static readonly ModularPreset[] Presets =
        {
            new ModularPreset
            {
                TypeName = "kitchen_lower", Label = "주방 하부장", Mode = "base", Depth = 560, Filler = 20, Shelves = 1,
                Kinds = new[] { "door", "drawer", "sink", "dishwasher", "spice", "open", "appliance", "filler" },
                Description = "주방 하부장. 바닥부터 걸레받이(kick_h) → 몸통(body_h, 도어 높이 = 몸통 − 목찬넬) → 상판(top_t). " +
                              "벽 사이를 왼쪽 휠라 + 칸 목록(modules, 왼쪽부터) + 오른쪽 휠라로 채운다. 칸: 서랍장(drawer, count단, 서랍마다 위 찬넬), " +
                              "싱크볼장(sink), 식기세척기 공간(dishwasher, 몸통 없음), 양념장(spice), 여닫이(door), 오픈(open), 가전(appliance), 휠라(filler). " +
                              "TOP VIEW에 날개벽 깊이(wing_left/right)와 상판 깊이를 그린다.",
            },
            new ModularPreset
            {
                TypeName = "kitchen_upper", Label = "주방 상부장", Mode = "wall", Depth = 330, Filler = 20, Shelves = 2,
                Kinds = new[] { "door", "flap", "open", "hood", "filler" },
                Description = "주방 상부장(벽에 거는 장). 천장에서 top_gap 띄운 아래로 몸통 높이(body_h), 도어는 door_drop만큼 아래로 내릴 수 있다(손잡이 대용). " +
                              "칸: 여닫이(door, shelves 선반), 플랩(flap, 위로 여는 도어), 오픈(open), 후드장(hood, 위쪽 h만 몸통·아래는 후드 공간), 휠라(filler). " +
                              "식기건조대장은 door에 label:'식기건조대'.",
            },
            new ModularPreset
            {
                TypeName = "tall_cabinet", Label = "키큰장·냉장고장", Mode = "tall", Depth = 600, Filler = 20, Shelves = 4,
                Kinds = new[] { "door", "drawer", "open", "appliance", "filler" },
                Description = "바닥~천장 키큰장·냉장고장. 칸: 여닫이(door, shelves, upper_h로 위 머릿장 분절), 서랍(drawer), 오픈(open), " +
                              "가전 공간(appliance: 냉장고·김치냉장고·오븐, h = 가전 높이, 위는 머릿장 도어), 휠라(filler). 띄움은 붙박이장 규칙(몸통 60·도어 20·천장 10).",
            },
            new ModularPreset
            {
                TypeName = "shoe_cabinet", Label = "신발장", Mode = "tall", Depth = 350, Filler = 20, Shelves = 6,
                Kinds = new[] { "door", "drawer", "open", "filler" },
                Description = "현관 신발장. 칸: 여닫이(door, shelves 선반 수, upper_h로 위 머릿장 분절), 서랍(drawer), 오픈(open, 벤치·하부 오픈), 휠라(filler). " +
                              "높이를 정하면(height) 바닥~천장이 아닌 낮은 신발장, bottom으로 하부 띄움(간접조명·신발 놓는 공간).",
            },
            new ModularPreset
            {
                TypeName = "storage_cabinet", Label = "일반 수납장", Mode = "tall", Depth = 400, Filler = 20, Shelves = 3,
                Kinds = new[] { "door", "drawer", "open", "appliance", "filler" },
                Description = "거실·다용도실·팬트리 일반 수납장. 칸: 여닫이(door), 서랍(drawer), 오픈(open), 가전 공간(appliance: 세탁기·건조기 등), 휠라(filler). " +
                              "height로 낮은 장(TV장 등), bottom으로 바닥 띄움, kick_h로 걸레받이.",
            },
            new ModularPreset
            {
                TypeName = "modular_cabinet", Label = "모듈형 가구(범용)", Mode = "tall", Depth = 500, Filler = 20, Shelves = 3,
                Kinds = new[] { "door", "drawer", "sink", "dishwasher", "spice", "open", "appliance", "flap", "hood", "filler" },
                Description = "어떤 장이든 칸 목록으로 그리는 범용 가구 (다른 가구 종류에 맞지 않을 때). 높이(height)·바닥 띄움(bottom)·걸레받이(kick_h)·천장 띄움(top_gap)을 정해 " +
                              "바닥장·벽걸이장·키큰장을 모두 표현. 칸 종류는 모든 종류 사용 가능.",
            },
        };

        private readonly ModularPreset P0;
        public ModularCabinet(ModularPreset p) { P0 = p; Params = MakeParams(p); }

        public string TypeName => P0.TypeName;
        public string Label => P0.Label;
        public string Description => P0.Description;
        public Dictionary<string, Param> Params { get; }

        private static Dictionary<string, Param> MakeParams(ModularPreset p)
        {
            var module = P("object", "칸 하나", fields: new Dictionary<string, Param>
            {
                { "kind", EnumP(P("string", "칸 종류: " + string.Join(", ", p.Kinds.Select(k => $"{k}={KindLabels[k]}"))), p.Kinds) },
                { "w", P("number", "칸 폭", "mm", min: 20, max: 3000, required: false, note: "한 칸만 비우면 남는 폭을 그 칸에 넣는다") },
                { "count", P("int", "도어 짝 수(여닫이·싱크·플랩) 또는 서랍 단 수", min: 1, max: 8, required: false, note: "없으면 도어는 폭 600 이상 2짝·미만 1짝, 서랍은 2단") },
                { "heights", P("array", "서랍 마이다 높이들 (위에서부터)", "mm", required: false, items: P("number", "높이", "mm", min: 50, max: 1500),
                               note: "없으면 찬넬을 뺀 높이를 0/5 단위로 똑같이 나눔") },
                { "shelves", P("int", "내부 선반 수", min: 0, max: 15, required: false, note: $"없으면 {p.Shelves}개 (싱크·서랍·가전은 0)") },
                { "hinge", EnumP(P("string", "1짝 도어 경첩 쪽", required: false), new[] { "left", "right" }) },
                { "h", P("number", "가전 높이(appliance) 또는 후드장 몸통 높이(hood)", "mm", min: 100, max: 2600, required: false) },
                { "upper_h", P("number", "위 머릿장 높이 (상하 분절)", "mm", min: 150, max: 1500, required: false, note: "넣으면 몸통·도어를 위아래로 나눔 (경계 판 2장)") },
                { "panel", P("bool", "앞에 도어 패널 붙이기 (빌트인 식기세척기·가전)", required: false) },
                { "label", P("string", "칸 이름 (예: 식기건조대, 김치냉장고)", required: false) },
                { "inner", P("array", "속서랍 (서랍 안쪽, 점선)", required: false,
                             items: P("object", "속서랍 하나", fields: new Dictionary<string, Param>
                             {
                                 { "drawer", P("int", "몇 번째 서랍 (위에서 1)", min: 1, max: 8) },
                                 { "h", P("number", "속서랍 높이", "mm", min: 40, max: 600) },
                                 { "from_top", P("number", "서랍 앞판 위에서 속서랍 위까지", "mm", def: 30.0, min: 0, max: 600, required: false) },
                             }), note: "예: 첫 번째 서랍에 높이 160 → [{\"drawer\":1,\"h\":160}]") },
                { "cooktop", P("bool", "이 칸 위 상판에 쿡탑(인덕션·가스레인지) — TOP VIEW에 화구 표시, 재단표에 타공", required: false) },
            });
            var d = new Dictionary<string, Param>
            {
                { "wall_w", P("int", "벽 사이 폭", "mm", min: 300, max: 8000, example: 3035.0) },
                { "wall_h", P("int", "바닥~천장 높이", "mm", min: 1500, max: 3500, example: 2300.0) },
                { "depth", P("int", "몸통 깊이 (도어 제외)", "mm", def: p.Depth, min: 150, max: 900) },
                { "filler_left", P("number", "왼쪽 휠라 폭", "mm", def: p.Filler, min: 0, max: 300) },
                { "filler_right", P("number", "오른쪽 휠라 폭", "mm", def: p.Filler, min: 0, max: 300) },
                { "wing_left", P("number", "왼쪽 날개벽 깊이 (TOP VIEW)", "mm", min: 0, max: 3000, required: false, note: "없으면 가구 깊이만큼") },
                { "wing_right", P("number", "오른쪽 날개벽 깊이 (TOP VIEW)", "mm", min: 0, max: 3000, required: false, note: "없으면 가구 깊이만큼") },
                { "handle", EnumP(P("string", "손잡이: none = 없음(찬넬·푸시), bar = 바 손잡이 (도어 여는 쪽 세로, 서랍 위 가운데 가로)", def: "none"), new[] { "none", "bar" }) },
                { "drawer_channel", P("number", "서랍 사이 찬넬 높이 (마이다마다 위 찬넬)", "mm", def: p.Mode == "base" ? 25.0 : 0.0, min: 0, max: 100) },
                { "modules", P("array", "칸 목록 (왼쪽부터, 휠라 안쪽)", items: module,
                               note: "예: [{\"kind\":\"drawer\",\"w\":445,\"count\":2},{\"kind\":\"sink\",\"w\":1000}]") },
            };
            if (p.Mode == "base")
            {
                d["kick_h"] = P("number", "걸레받이 높이", "mm", def: 150.0, min: 0, max: 300);
                d["body_h"] = P("number", "몸통 높이 (걸레받이·상판 제외)", "mm", def: 740.0, min: 300, max: 1200);
                d["top_t"] = P("number", "상판 두께", "mm", def: 12.0, min: 0, max: 100);
                d["top_depth"] = P("number", "상판 깊이", "mm", def: 600.0, min: 200, max: 1200);
                d["neck_channel"] = P("number", "목찬넬 높이 (도어 높이 = 몸통 − 목찬넬)", "mm", def: 25.0, min: 0, max: 100);
            }
            else if (p.Mode == "wall")
            {
                d["body_h"] = P("number", "몸통 높이", "mm", min: 200, max: 1500, example: 720.0);
                d["top_gap"] = P("number", "천장 띄움 (몸통 위)", "mm", def: 0.0, min: 0, max: 1000);
                d["door_drop"] = P("number", "도어 내림 (몸통 아래로 내려오는 길이, 손잡이 대용)", "mm", def: 0.0, min: 0, max: 100);
            }
            else
            {
                d["height"] = P("number", "몸통 높이 (없으면 바닥~천장)", "mm", required: false, min: 200, max: 3500);
                d["bottom"] = P("number", "바닥 띄움 (몸통·도어 같이)", "mm", required: false, min: 0, max: 2500,
                                note: "없으면 붙박이장 규칙(몸통 60·도어 20). 벽걸이장은 여기에 아래 끝 높이");
                d["kick_h"] = P("number", "걸레받이 높이 (넣으면 몸통·도어가 그 위에서 시작)", "mm", def: 0.0, min: 0, max: 300);
                d["top_gap"] = P("number", "천장 띄움", "mm", required: false, min: 0, max: 2500, note: "없으면 규칙(clearance.door_ceiling)");
            }
            return d;
        }

        private static Param EnumP(Param p, IEnumerable<string> values) { p.Enum = values.Cast<object>().ToList(); return p; }

        // ---------------- 계산 ----------------
        private sealed class Mod
        {
            public string Kind, Label, Hinge;
            public double W, X0, X1;
            public int Count, Shelves;
            public bool Panel, Box, Cooktop;  // Box: 몸통이 있는 칸
            public double H, UpperH;
            public List<double> Heights;     // 서랍 마이다 (위에서부터)
            public List<double> FrontX;      // 도어 경계
            public List<double[]> Inner = new List<double[]>();   // 속서랍: [서랍 번호, 높이, 위에서 거리]
        }

        private sealed class Lay
        {
            public string Handle = "none";
            public double W, H, D, DT, T, FL, FR, CB, CT, DB, DTop, Kick, TopT, TopD, Neck, Chan, WingL, WingR;
            public List<Mod> Mods = new List<Mod>();
            public string Mode;
        }

        private static double Opt(Dictionary<string, object> s, string k, double def)
            => s.TryGetValue(k, out object v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def;
        private static string OptS(Dictionary<string, object> s, string k)
            => s.TryGetValue(k, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;

        private Lay Compute(Rules R, Dictionary<string, object> s, List<string> errors)
        {
            var c = new Lay
            {
                Mode = P0.Mode, W = Sp.D(s, "wall_w"), H = Sp.D(s, "wall_h"), D = Sp.D(s, "depth"),
                DT = R.N("door.thickness"), T = R.N("material.panel_t"),
                FL = Sp.D(s, "filler_left"), FR = Sp.D(s, "filler_right"), Chan = Sp.D(s, "drawer_channel"),
                Handle = OptS(s, "handle") ?? "none",
            };
            if (P0.Mode == "base")
            {
                c.Kick = Sp.D(s, "kick_h"); c.TopT = Sp.D(s, "top_t"); c.TopD = Sp.D(s, "top_depth"); c.Neck = Sp.D(s, "neck_channel");
                c.CB = c.Kick; c.CT = c.Kick + Sp.D(s, "body_h");
                c.DB = c.Kick; c.DTop = c.CT - c.Neck;
                if (c.CT + c.TopT > c.H) errors.Add($"걸레받이 + 몸통 + 상판({c.CT + c.TopT})이 천장 높이({c.H})보다 높습니다");
            }
            else if (P0.Mode == "wall")
            {
                c.CT = c.H - Sp.D(s, "top_gap"); c.CB = c.CT - Sp.D(s, "body_h");
                c.DTop = c.CT; c.DB = c.CB - Sp.D(s, "door_drop");
                if (c.DB < 0) errors.Add("상부장이 바닥 아래로 내려갑니다. body_h·top_gap을 확인하세요");
            }
            else
            {
                c.Kick = Sp.D(s, "kick_h");
                if (c.Kick > 0) { c.CB = c.DB = c.Kick; }
                else if (s.ContainsKey("bottom") && s["bottom"] != null) { c.CB = c.DB = Sp.D(s, "bottom"); }
                else { c.CB = R.N("clearance.carcass_floor"); c.DB = R.N("clearance.door_floor"); }
                double topGap = Opt(s, "top_gap", R.N("clearance.door_ceiling"));
                c.CT = s.ContainsKey("height") && s["height"] != null ? c.CB + Sp.D(s, "height") : c.H - topGap;
                c.DTop = c.CT;
                if (c.CT > c.H) errors.Add($"몸통 위 끝({c.CT})이 천장 높이({c.H})보다 높습니다. height·bottom을 확인하세요");
                if (c.CT - c.CB < 200) errors.Add("몸통 높이가 너무 낮습니다 (200 이상)");
            }
            double depthAll = c.D + c.DT;
            c.WingL = Opt(s, "wing_left", Math.Max(depthAll, c.TopD));
            c.WingR = Opt(s, "wing_right", Math.Max(depthAll, c.TopD));

            // 칸 폭: 한 칸만 비우면 남는 폭
            var list = Sp.Arr(s, "modules").Cast<Dictionary<string, object>>().ToList();
            if (list.Count == 0) { errors.Add("modules: 칸을 하나 이상 넣어야 합니다"); return c; }
            double inner = c.W - c.FL - c.FR, known = 0; int missing = 0;
            foreach (var m in list) { if (m.ContainsKey("w") && m["w"] != null) known += Sp.D(m, "w"); else missing++; }
            if (missing > 1) errors.Add("modules: 폭(w)을 비울 수 있는 칸은 하나뿐입니다");
            double rest = inner - known;
            if (missing == 0 && Math.Abs(rest) > 1e-6)
                errors.Add($"modules: 칸 폭 합({Canvas.Fmt(known)}) + 휠라({Canvas.Fmt(c.FL + c.FR)}) = {Canvas.Fmt(known + c.FL + c.FR)}이 벽 사이 폭({Canvas.Fmt(c.W)})과 " +
                           $"{Canvas.Fmt(Math.Abs(rest))} {(rest > 0 ? "모자랍니다" : "넘칩니다")}. 칸 폭이나 휠라를 고치거나 한 칸의 w를 비우세요");
            if (missing == 1 && rest < 20) errors.Add($"modules: 남는 폭이 {Canvas.Fmt(rest)}라서 w를 비운 칸에 넣을 수 없습니다");

            double x = c.FL, unit = R.NOr("rounding.width_split_unit", 0);
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                string kind = OptS(m, "kind") ?? "door";
                if (!P0.Kinds.Contains(kind)) { errors.Add($"modules[{i}].kind: {Label}에는 {string.Join(", ", P0.Kinds)}만 쓸 수 있습니다 (입력: {kind})"); kind = "door"; }
                var md = new Mod
                {
                    Kind = kind, W = m.ContainsKey("w") && m["w"] != null ? Sp.D(m, "w") : Math.Max(rest, 20),
                    Label = OptS(m, "label") ?? KindLabels[kind], Hinge = OptS(m, "hinge") ?? "left",
                    Panel = m.TryGetValue("panel", out object pv) && pv is bool pb && pb,
                    Cooktop = m.TryGetValue("cooktop", out object ck) && ck is bool cb2 && cb2,
                    H = Opt(m, "h", 0), UpperH = Opt(m, "upper_h", 0),
                };
                md.X0 = x; md.X1 = x + md.W; x = md.X1;
                bool doorKind = kind == "door" || kind == "sink" || kind == "flap" || kind == "hood";
                md.Count = m.ContainsKey("count") && m["count"] != null ? Sp.I(m, "count")
                         : kind == "drawer" ? 2 : (kind == "spice" || kind == "flap") ? 1 : doorKind ? (md.W >= 600 ? 2 : 1) : 0;
                md.Shelves = m.ContainsKey("shelves") && m["shelves"] != null ? Sp.I(m, "shelves")
                           : (kind == "door" || kind == "open" || kind == "flap" || kind == "hood") ? P0.Shelves : 0;
                md.Box = kind != "dishwasher" && kind != "filler" && !(kind == "appliance" && P0.Mode == "base");
                string where = $"modules[{i}]({md.Label})";
                if (kind == "appliance" && P0.Mode != "base")
                {
                    if (md.H <= 0) md.H = Math.Min(1850, c.CT - c.CB);
                    if (md.H > c.CT - c.CB + 1e-6) errors.Add($"{where}.h: 가전 높이({md.H})가 몸통 높이({c.CT - c.CB})보다 큽니다");
                }
                if (kind == "hood")
                {
                    if (md.H <= 0) md.H = Math.Min(350, c.CT - c.CB);
                    if (md.H > c.CT - c.CB) errors.Add($"{where}.h: 후드장 몸통 높이({md.H})가 상부장 높이({c.CT - c.CB})보다 큽니다");
                }
                if (md.UpperH > 0 && md.UpperH > c.CT - c.CB - 200) errors.Add($"{where}.upper_h: 머릿장 높이가 너무 큽니다 (몸통 높이 {c.CT - c.CB})");
                // 도어 경계
                // 서랍은 위아래로 쌓이므로 앞판 폭은 칸 폭 하나
                var ws = kind == "drawer" ? new List<double> { md.W } : R.SplitWidth(md.W, Math.Max(1, md.Count), unit);
                md.FrontX = new List<double> { md.X0 };
                foreach (var w in ws) md.FrontX.Add(md.FrontX[md.FrontX.Count - 1] + w);
                if (m.ContainsKey("inner") && m["inner"] != null)
                {
                    foreach (var io in Sp.Arr(m, "inner").Cast<Dictionary<string, object>>())
                    {
                        int k = Sp.I(io, "drawer");
                        md.Inner.Add(new[] { k, Sp.D(io, "h"), Opt(io, "from_top", 30) });
                    }
                    if (kind != "drawer") errors.Add($"{where}.inner: 속서랍은 서랍장(drawer) 칸에만 넣을 수 있습니다");
                }
                // 서랍 마이다: 도어 영역에서 서랍 사이 찬넬을 빼고 나눔 (맨 위 서랍의 찬넬 = 목찬넬)
                if (kind == "drawer")
                {
                    double zoneTop = md.UpperH > 0 ? c.DTop - md.UpperH : c.DTop;
                    double zone = zoneTop - c.DB - (md.Count - 1) * c.Chan;
                    if (m.ContainsKey("heights") && m["heights"] != null)
                    {
                        md.Heights = Sp.Arr(m, "heights").Select(o => Convert.ToDouble(o, CultureInfo.InvariantCulture)).ToList();
                        if (md.Heights.Count != md.Count) errors.Add($"{where}.heights: 서랍 {md.Count}단인데 높이가 {md.Heights.Count}개입니다");
                        else if (Math.Abs(md.Heights.Sum() - zone) > 1e-6)
                            errors.Add($"{where}.heights: 합({Canvas.Fmt(md.Heights.Sum())})이 서랍 영역({Canvas.Fmt(zone)} = 도어 높이 − 찬넬 {md.Count - 1}개)과 다릅니다");
                    }
                    else md.Heights = R.SplitWidth(zone, md.Count, R.N("rounding.height_split_unit"));
                    if (zone < md.Count * 50) errors.Add($"{where}: 서랍 {md.Count}단을 넣기에 높이가 모자랍니다");
                    foreach (var inn in md.Inner)
                    {
                        int k = (int)inn[0];
                        if (k > md.Count) errors.Add($"{where}.inner: {k}번째 서랍이 없습니다 (서랍 {md.Count}단)");
                        else if (md.Heights.Count == md.Count && inn[1] + inn[2] > md.Heights[k - 1] - 10)
                            errors.Add($"{where}.inner: 속서랍 높이 {Canvas.Fmt(inn[1])}(+위 {Canvas.Fmt(inn[2])})가 {k}번째 서랍 앞판 높이 {Canvas.Fmt(md.Heights[k - 1])}보다 큽니다");
                    }
                }
                c.Mods.Add(md);
            }
            return c;
        }

        public List<string> Check(Dictionary<string, object> s)
        {
            var e = new List<string>();
            Compute(Rules.Default(), s, e);
            return e;
        }

        private Lay Calc(Rules R, Dictionary<string, object> s)
        {
            var e = new List<string>();
            var c = Compute(R, s, e);
            if (e.Count > 0) throw new SpecError(e.Select(x => $"[{Sp.S(s, "id")}] {x}").ToList());
            return c;
        }

        // ---------------- 그리기 ----------------
        public Dictionary<string, object> Build(Canvas d, Dictionary<string, object> spec, double oy)
        {
            var R = d.R; var c = Calc(R, spec);
            double W = c.W, H = c.H, T = c.T, WALL = R.N("layout.wall_t");
            Func<double, double> Y = v => oy + v;
            const string FV = "도어 도면", IV = "몸통 도면", TV = "TOP VIEW";
            // 휠라 아래 끝: 하부장은 바닥부터, 바닥~천장 장은 규칙(filler.*_to_floor), 상부장은 도어 아래 끝
            //   (바닥에서 띄운 장 — bottom 100 초과 — 은 휠라도 장 아래 끝까지만)
            bool onFloor = c.Mode == "tall" && c.DB <= 100;
            bool fillFloorFront = c.Mode == "base" || (onFloor && R.NOr("filler.front_to_floor", 0) == 1);
            bool fillFloorInner = c.Mode == "base" || (onFloor && R.NOr("filler.interior_to_floor", 0) == 1);

            void Walls(double wx, string view, bool floorFiller)
            {
                d.SetPart(view, 0, "벽·바닥");
                d.Rect("A-WALL", wx - WALL, Y(0), wx, Y(H)); d.Rect("A-WALL", wx + W, Y(0), wx + W + WALL, Y(H));
                d.Hatch(wx - WALL, Y(0), wx, Y(H)); d.Hatch(wx + W, Y(0), wx + W + WALL, Y(H));
                d.Line("A-FLOOR", wx - WALL, Y(0), wx + W + WALL, Y(0)); d.Line("A-FLOOR", wx, Y(H), wx + W, Y(H));
                double fb = floorFiller ? 0 : c.DB, ft = c.Mode == "base" ? c.CT : c.DTop;
                if (c.FL > 0) { d.SetPart(view, 0, "왼쪽 휠라"); d.Rect("FILLER", wx, Y(fb), wx + c.FL, Y(ft)); }
                if (c.FR > 0) { d.SetPart(view, 0, "오른쪽 휠라"); d.Rect("FILLER", wx + W - c.FR, Y(fb), wx + W, Y(ft)); }
                if (c.Mode == "base")
                {
                    if (c.TopT > 0) { d.SetPart(view, 0, "상판"); d.Rect("COUNTER", wx, Y(c.CT), wx + W, Y(c.CT + c.TopT)); }
                    d.SetPart(view, 0, "걸레받이");
                    foreach (var m in c.Mods)
                        if (c.Kick > 0 && m.Kind != "dishwasher" && !(m.Kind == "appliance" && !m.Panel)) d.Rect("KICK", wx + m.X0, Y(0), wx + m.X1, Y(c.Kick));
                }
            }

            // 여닫이 열림 표시: 경첩 쪽 가운데로 모이는 사선 (플랩은 위 가운데)
            void DoorLines(double a, double b, double y0, double y1, string hingeSide)
            {
                if (hingeSide == "top")
                {
                    double mx = (a + b) / 2;
                    d.Line("DOOR-OPEN", a, Y(y0), mx, Y(y1)); d.Line("DOOR-OPEN", b, Y(y0), mx, Y(y1));
                    return;
                }
                double hx = hingeSide == "left" ? a : b, ex = hingeSide == "left" ? b : a, mid = Y((y0 + y1) / 2);
                d.Line("DOOR-OPEN", ex, Y(y0), hx, mid); d.Line("DOOR-OPEN", ex, Y(y1), hx, mid);
            }

            void Doors(Mod m, int cn, double y0, double y1, string what)
            {
                int n = m.FrontX.Count - 1;
                for (int i = 0; i < n; i++)
                {
                    double a = m.FrontX[i], b = m.FrontX[i + 1];
                    d.SetPart(FV, cn, $"{what} {i + 1}");
                    d.Rect("DOOR", a, Y(y0), b, Y(y1));
                    string side = m.Kind == "flap" ? "top" : n == 1 ? m.Hinge : (i % 2 == 0 ? "left" : "right");
                    DoorLines(a, b, y0, y1, side);
                    if (c.Handle == "bar") DoorHandle(a, b, y0, y1, side, cn);
                }
            }

            // 바 손잡이: 도어는 여는 쪽 끝에 세로 (바닥장은 위, 벽장은 아래, 키큰장은 규칙 높이), 플랩은 아래 가운데 가로
            void DoorHandle(double a, double b, double y0, double y1, string side, int cn)
            {
                var hd = R.O("door.handle");
                double hw = Convert.ToDouble(hd["w"], CultureInfo.InvariantCulture), hh = Convert.ToDouble(hd["h"], CultureInfo.InvariantCulture);
                double edge = Convert.ToDouble(hd["edge"], CultureInfo.InvariantCulture), cy = Convert.ToDouble(hd["center_y"], CultureInfo.InvariantCulture);
                string keep = d.Part; d.Part += " · 손잡이";
                if (side == "top") { double mx = (a + b) / 2; d.Rect("HANDLE", mx - hh / 2, Y(y0 + edge), mx + hh / 2, Y(y0 + edge + hw)); d.Part = keep; return; }
                double x0 = side == "left" ? b - edge - hw : a + edge;
                double yc = c.Mode == "base" ? y1 - edge - hh / 2 : c.Mode == "wall" ? y0 + edge + hh / 2 : Math.Max(y0 + hh, Math.Min(y1 - hh, cy));
                d.Rect("HANDLE", x0, Y(yc - hh / 2), x0 + hw, Y(yc + hh / 2));
                d.Part = keep;
            }

            void SpaceMark(string view, int cn, double x0, double x1, double y0, double y1, string label)
            {
                d.SetPart(view, cn, label);
                d.Rect("APPLIANCE", x0, Y(y0), x1, Y(y1));
                d.Line("APPLIANCE", x0, Y(y0), x1, Y(y1)); d.Line("APPLIANCE", x0, Y(y1), x1, Y(y0));
                d.Text((x0 + x1) / 2, Y((y0 + y1) / 2 + 30), label);
            }

            // ---------- 정면도 (도어) ----------
            d.BeginView("front");
            Walls(0, FV, fillFloorFront);
            var frontXs = new List<double> { 0 };
            if (c.FL > 0) frontXs.Add(c.FL);
            for (int i = 0; i < c.Mods.Count; i++)
            {
                var m = c.Mods[i]; int cn = i + 1;
                switch (m.Kind)
                {
                    case "filler":
                        d.SetPart(FV, cn, "휠라");
                        d.Rect("FILLER", m.X0, Y(c.Mode == "base" ? 0 : c.DB), m.X1, Y(c.Mode == "base" ? c.CT : c.DTop));
                        break;
                    case "dishwasher":
                    case "appliance":
                        double ay1 = m.Kind == "dishwasher" || c.Mode == "base" ? c.CT : c.CB + m.H;
                        double ay0 = c.Mode == "base" ? 0 : c.CB;
                        if (m.Panel)
                        {
                            d.SetPart(FV, cn, m.Label + " 도어 패널");
                            d.Rect("DOOR", m.X0, Y(c.Mode == "base" ? c.Kick : ay0), m.X1, Y(c.Mode == "base" ? c.DTop : ay1));
                            d.Text((m.X0 + m.X1) / 2, Y((c.DB + c.DTop) / 2), m.Label);
                        }
                        else SpaceMark(FV, cn, m.X0, m.X1, ay0, ay1, m.Label);
                        if (m.Kind == "appliance" && c.Mode != "base" && c.DTop - ay1 >= 100)
                        {
                            var top = new Mod { Kind = "door", FrontX = m.FrontX, Hinge = m.Hinge };
                            Doors(top, cn, ay1 + T, c.DTop, m.Label + " 위 머릿장 도어");
                        }
                        break;
                    case "open":
                        d.SetPart(FV, cn, "오픈장");
                        d.Rect("CARCASS", m.X0, Y(c.CB), m.X1, Y(c.CT));
                        Shelves(d, R, m, cn, FV, m.X0 + T, m.X1 - T, c.CB + T, c.CT - T, Y, false);
                        break;
                    case "drawer":
                        {
                            double yTop = m.UpperH > 0 ? c.DTop - m.UpperH : c.DTop;
                            if (m.UpperH > 0) Doors(new Mod { Kind = "door", FrontX = new List<double> { m.X0, m.X1 }, Hinge = m.Hinge }, cn, yTop, c.DTop, "머릿장 도어");
                            double xd = m.X1 - 40;
                            var segs = new List<double[]>();   // 치수 구간 (아래, 위)
                            for (int k = 0; k < m.Heights.Count; k++)
                            {
                                double t1 = yTop, b1 = t1 - m.Heights[k];
                                d.SetPart(FV, cn, $"서랍 {k + 1}");
                                d.Rect("DRAWER", m.X0, Y(b1), m.X1, Y(t1));
                                double vt = R.N("drawer.v_top_inset"), vb = R.N("drawer.v_bottom_inset"), cx = (m.X0 + m.X1) / 2;
                                d.Line("DRAWER-V", m.X0, Y(t1 - vt), cx, Y(b1 + vb)); d.Line("DRAWER-V", m.X1, Y(t1 - vt), cx, Y(b1 + vb));
                                segs.Add(new[] { b1, t1 });
                                foreach (var inn in m.Inner.Where(q => (int)q[0] == k + 1))
                                {
                                    double it = t1 - inn[2], ib = it - inn[1];
                                    d.SetPart(FV, cn, $"서랍 {k + 1} 속서랍");
                                    d.Rect("DRAWER-IN", m.X0 + 40, Y(ib), m.X1 - 40, Y(it));
                                    d.Text((m.X0 + m.X1) / 2 - m.W / 5, Y(ib + 15), $"속서랍 H{Canvas.Fmt(inn[1])}");
                                    d.Dim(m.X0 + 60, Y(ib), m.X0 + 60, Y(it), m.X0 + 80, Y((ib + it) / 2));
                                }
                                if (c.Handle == "bar")
                                {
                                    var hd = R.O("door.handle");
                                    double hw = Convert.ToDouble(hd["w"], CultureInfo.InvariantCulture), hh = Convert.ToDouble(hd["h"], CultureInfo.InvariantCulture);
                                    double mx = (m.X0 + m.X1) / 2, len = Math.Min(Math.Max(hh, m.W / 3), m.W - 60);
                                    d.SetPart(FV, cn, $"서랍 {k + 1} 손잡이");
                                    d.Rect("HANDLE", mx - len / 2, Y(t1 - 40 - hw), mx + len / 2, Y(t1 - 40));
                                }
                                if (k + 1 < m.Heights.Count && c.Chan > 0)
                                {
                                    d.SetPart(FV, cn, $"서랍 {k + 1}·{k + 2} 사이 찬넬");
                                    d.Rect("HANDLE", m.X0, Y(b1 - c.Chan), m.X1, Y(b1));
                                    segs.Add(new[] { b1 - c.Chan, b1 });
                                }
                                yTop = b1 - c.Chan;
                            }
                            d.SetPart(FV, cn, "서랍");
                            int ds0 = d.D.Dims.Count;
                            foreach (var sg in segs.OrderBy(sg => sg[0])) d.Dim(xd, Y(sg[0]), xd, Y(sg[1]), xd - 20, Y((sg[0] + sg[1]) / 2));
                            d.SpreadNarrow(ds0, true);   // 찬넬 25 같은 좁은 치수 글자는 옆으로
                        }
                        break;
                    case "hood":
                        {
                            double hb = c.CT - m.H;
                            Doors(m, cn, hb, c.DTop, "후드장 도어");
                            SpaceMark(FV, cn, m.X0, m.X1, c.CB, hb, "후드");
                        }
                        break;
                    default:   // door, sink, spice, flap
                        {
                            string what = m.Kind == "sink" ? "싱크볼장 도어" : m.Kind == "spice" ? "양념장 도어" : m.Kind == "flap" ? "플랩 도어" : "도어";
                            if (m.UpperH > 0)
                            {
                                Doors(m, cn, c.DB, c.DTop - m.UpperH, what);
                                Doors(m, cn, c.DTop - m.UpperH, c.DTop, "머릿장 " + what);
                            }
                            else Doors(m, cn, c.DB, c.DTop, what);
                            if (m.Kind == "spice" || m.Label != KindLabels[m.Kind])
                            {
                                d.SetPart(FV, cn, m.Label);
                                d.Text((m.X0 + m.X1) / 2, Y(c.DB + 80), m.Label);
                            }
                        }
                        break;
                }
                if (m.Cooktop)
                {
                    d.SetPart(FV, cn, "쿡탑");
                    d.Text((m.X0 + m.X1) / 2, Y(c.CT + c.TopT + 40), "쿡탑");
                }
                // 목찬넬 (도어 위 ~ 몸통 위)
                if (c.Mode == "base" && c.Neck > 0 && m.Kind != "filler" && m.Kind != "dishwasher" && !(m.Kind == "appliance" && !m.Panel))
                {
                    d.SetPart(FV, cn, "목찬넬");
                    d.Rect("HANDLE", m.X0, Y(c.DTop), m.X1, Y(c.CT));
                }
                for (int k = 1; k < m.FrontX.Count; k++) frontXs.Add(m.FrontX[k]);
            }
            if (c.FR > 0) frontXs.Add(W);
            d.ChainTop(frontXs, Y(H), 0, W);
            var leftF = new List<double> { 0 };
            if (c.Mode == "base") { if (c.Kick > 0) leftF.Add(c.Kick); if (c.Neck > 0) leftF.Add(c.DTop); leftF.Add(c.CT); if (c.TopT > 0) leftF.Add(c.CT + c.TopT); }
            else { if (c.DB > 0) leftF.Add(c.DB); if (c.CB > c.DB) leftF.Add(c.CB); leftF.Add(c.DTop); }
            if (H > leftF[leftF.Count - 1] + 1e-6) leftF.Add(H);
            d.ChainLeft(-WALL, leftF, 0, H, Y);
            double titleY = Y(-R.N("style.title_offset") - 100);
            d.Title(W / 2, titleY, $"{Label} {R.S("labels.front_title")}  W{Canvas.Fmt(W)} x H{Canvas.Fmt(H)}");

            // ---------- 내부도 (몸통) ----------
            d.BeginView("interior");
            double ox = R.N("layout.interior_offset_x");
            Walls(ox, IV, fillFloorInner);
            var innerXs = new List<double> { ox };
            if (c.FL > 0) innerXs.Add(ox + c.FL);
            for (int i = 0; i < c.Mods.Count; i++)
            {
                var m = c.Mods[i]; int cn = i + 1;
                double L = ox + m.X0, Rr = ox + m.X1, il = L + T, ir = Rr - T;
                innerXs.Add(Rr);
                d.SetPart(IV, cn, m.Label);
                d.Text((L + Rr) / 2, d.Overlay ? Y(c.DB - 90) : Y(-90), $"{m.Label}{(m.Count > 1 && m.Kind == "drawer" ? $" {m.Count}단" : "")}");
                if (m.Kind == "filler") { d.SetPart(IV, cn, "휠라"); d.Rect("FILLER", L, Y(c.Mode == "base" ? 0 : c.CB), Rr, Y(c.CT)); continue; }
                if (!m.Box) { SpaceMark(IV, cn, L, Rr, c.Mode == "base" ? 0 : c.CB, c.CT, m.Label); continue; }
                double cb = c.CB, ct = c.CT;
                if (m.Kind == "appliance") { SpaceMark(IV, cn, L, Rr, c.CB, c.CB + m.H, m.Label); cb = c.CB + m.H; if (ct - cb < 100) continue; }
                if (m.Kind == "hood") { SpaceMark(IV, cn, L, Rr, c.CB, ct - m.H, "후드"); cb = ct - m.H; }
                d.SetPart(IV, cn, "왼쪽 측판"); d.Rect("CARCASS", L, Y(cb), il, Y(ct));
                d.SetPart(IV, cn, "오른쪽 측판"); d.Rect("CARCASS", ir, Y(cb), Rr, Y(ct));
                d.SetPart(IV, cn, "바닥판"); d.Rect("CARCASS", il, Y(cb), ir, Y(cb + T));
                d.SetPart(IV, cn, "천판"); d.Rect("CARCASS", il, Y(ct - T), ir, Y(ct));
                double secTop = ct - T;
                if (m.UpperH > 0 && m.Kind != "appliance")
                {
                    double ys = ct - m.UpperH;   // 상하 분절: 판 2장
                    d.SetPart(IV, cn, "분절 경계(판 2장)");
                    d.Rect("CARCASS", il, Y(ys - T), ir, Y(ys)); d.Rect("CARCASS", il, Y(ys), ir, Y(ys + T));
                    secTop = ys - T;
                }
                switch (m.Kind)
                {
                    case "drawer":
                        {
                            double yTop = m.UpperH > 0 ? c.DTop - m.UpperH : c.DTop, gap = R.NOr("drawer.rail_gap", 13);
                            for (int k = 0; k < m.Heights.Count; k++)
                            {
                                double t1 = yTop, b1 = t1 - m.Heights[k];
                                double bt = Math.Max(b1 + 20, cb + T + 5), tt = Math.Min(t1 - 40, secTop - 5);
                                if (tt > bt + 30)
                                {
                                    d.SetPart(IV, cn, $"서랍 {k + 1} 몸통");
                                    d.Rect("DRAWER", il + gap, Y(bt), ir - gap, Y(tt));
                                    d.Text((il + ir) / 2, Y((bt + tt) / 2), R.S("drawer.label"));
                                }
                                foreach (var inn in m.Inner.Where(q => (int)q[0] == k + 1))
                                {
                                    double it = t1 - inn[2], ib = it - inn[1];
                                    d.SetPart(IV, cn, $"서랍 {k + 1} 속서랍");
                                    d.Rect("DRAWER-IN", il + gap + 25, Y(ib), ir - gap - 25, Y(it));
                                }
                                yTop = b1 - c.Chan;
                            }
                        }
                        break;
                    case "sink":
                        {
                            double bw = Math.Max(100, (ir - il) - 160), bx = (il + ir) / 2;
                            SpaceMark(IV, cn, bx - bw / 2, bx + bw / 2, ct - 220, ct - T, "싱크볼");
                        }
                        break;
                    case "spice":
                        {
                            d.SetPart(IV, cn, "양념망");
                            double g = (secTop - (cb + T)) / 4;
                            for (int k = 1; k <= 3; k++) d.Rect("SHELF", il + 15, Y(cb + T + k * g - 40), ir - 15, Y(cb + T + k * g));
                            d.Text((il + ir) / 2, Y(cb + T + 3 * g + 40), "양념망");
                        }
                        break;
                    default:
                        Shelves(d, R, m, cn, IV, il, ir, cb + T, secTop, Y, true);
                        break;
                }
            }
            if (c.FR > 0) innerXs.Add(ox + W);
            d.ChainTop(innerXs.Distinct().ToList(), Y(H), ox, ox + W);
            var leftI = new List<double> { 0 };
            if (c.CB > 0) leftI.Add(c.CB);
            leftI.Add(c.CT);
            if (c.Mode == "base" && c.TopT > 0) leftI.Add(c.CT + c.TopT);
            if (H > leftI[leftI.Count - 1] + 1e-6) leftI.Add(H);
            d.ChainLeft(ox - WALL, leftI, 0, H, Y);
            d.Title(ox + W / 2, titleY, $"{Label} {R.S("labels.interior_title")}  몸통 {Canvas.Fmt(T)}T · 깊이 {Canvas.Fmt(c.D)}");

            // ---------- TOP VIEW (도어 도면 아래, 뒷벽이 위) — 겹쳐 그린 가구는 먼저 그린 가구의 TOP VIEW를 쓴다 ----------
            d.BeginView("top");
            if (!d.Overlay) {
            double py = oy - R.N("layout.topview_offset_y") - d.BelowExtra;
            Func<double, double> Pz = v => py - v;
            double dd = c.D + c.DT, wl = c.WingL, wr = c.WingR;
            d.SetPart(TV, 0, "벽");
            d.Rect("A-WALL", -WALL, Pz(-WALL), W + WALL, Pz(0)); d.Hatch(-WALL, Pz(-WALL), W + WALL, Pz(0));
            if (wl > 0) { d.Rect("A-WALL", -WALL, Pz(wl), 0, Pz(0)); d.Hatch(-WALL, Pz(wl), 0, Pz(0)); }
            if (wr > 0) { d.Rect("A-WALL", W, Pz(wr), W + WALL, Pz(0)); d.Hatch(W, Pz(wr), W + WALL, Pz(0)); }
            if (c.Mode == "base" && c.TopD > 0) { d.SetPart(TV, 0, "상판"); d.Rect("COUNTER", 0, Pz(c.TopD), W, Pz(0)); }
            if (c.FL > 0) { d.SetPart(TV, 0, "왼쪽 휠라"); d.Rect("FILLER", 0, Pz(dd), c.FL, Pz(0)); }
            if (c.FR > 0) { d.SetPart(TV, 0, "오른쪽 휠라"); d.Rect("FILLER", W - c.FR, Pz(dd), W, Pz(0)); }
            for (int i = 0; i < c.Mods.Count; i++)
            {
                var m = c.Mods[i]; int cn = i + 1;
                if (m.Kind == "filler") { d.SetPart(TV, cn, "휠라"); d.Rect("FILLER", m.X0, Pz(dd), m.X1, Pz(0)); continue; }
                if (!m.Box && !m.Panel) { SpaceMark(TV, cn, m.X0, m.X1, py - dd - oy, py - oy, m.Label); continue; }
                d.SetPart(TV, cn, "몸통");
                d.Rect("CARCASS", m.X0, Pz(c.D), m.X1, Pz(0));
                d.Rect("CARCASS", m.X0, Pz(c.D), m.X0 + T, Pz(0)); d.Rect("CARCASS", m.X1 - T, Pz(c.D), m.X1, Pz(0));
                if (m.Kind != "open")
                {
                    d.SetPart(TV, cn, "도어");
                    for (int k = 0; k + 1 < m.FrontX.Count; k++) d.Rect("DOOR", m.FrontX[k], Pz(dd), m.FrontX[k + 1], Pz(c.D));
                }
                if (m.Cooktop)
                {
                    // 화구 4개 (폭이 좁으면 2개), 상판 깊이 가운데쯤
                    double cx0 = (m.X0 + m.X1) / 2, cyd = Math.Min(c.D, c.TopD > 0 ? c.TopD : c.D) / 2, r = Math.Min(90, m.W / 6);
                    var xs2 = m.W >= 500 ? new[] { cx0 - m.W / 4.5, cx0 + m.W / 4.5 } : new[] { cx0 };
                    d.SetPart(TV, cn, "쿡탑");
                    foreach (var bx2 in xs2) foreach (var dy in new[] { -cyd / 2.5, cyd / 2.5 }) d.Arc("APPLIANCE", bx2, Pz(cyd + dy), r, 0, 360);
                    d.Text(cx0, Pz(cyd) - 20, "쿡탑");
                }
                if (m.Kind == "sink")
                {
                    double bw = Math.Max(100, m.W - 200), bx = (m.X0 + m.X1) / 2;
                    d.SetPart(TV, cn, "싱크볼");
                    d.Rect("APPLIANCE", bx - bw / 2, Pz(Math.Min(c.D, 500) - 20), bx + bw / 2, Pz(80));
                    d.Text(bx, Pz(c.D / 2), "싱크볼");
                }
            }
            var topXs = new List<double> { 0 };
            if (c.FL > 0) topXs.Add(c.FL);
            foreach (var m in c.Mods) topXs.Add(m.X1);
            if (c.FR > 0) topXs.Add(W);
            d.ChainTop(topXs, Pz(-WALL), 0, W);
            var leftT = new List<double> { 0, c.D, dd };
            if (c.Mode == "base" && c.TopD > 0) leftT.Add(c.TopD);
            leftT.Add(wl);
            leftT = leftT.Where(v => v >= 0).Distinct().OrderBy(v => v).ToList();
            double maxT = leftT[leftT.Count - 1];
            string keep = d.Part; d.Part = null;
            double xl = -WALL - R.N("dimension.left_offset");
            for (int k = 0; k + 1 < leftT.Count; k++) d.Dim(-WALL, Pz(leftT[k]), -WALL, Pz(leftT[k + 1]), xl, Pz((leftT[k] + leftT[k + 1]) / 2));
            if (wr > 0) d.Dim(W + WALL, Pz(0), W + WALL, Pz(wr), W + WALL + R.N("dimension.left_offset"), Pz(wr / 2));   // 오른쪽 날개벽
            d.Part = keep;
            d.Title(W / 2, Pz(Math.Max(maxT, wr)) - 350, $"TOP VIEW  날개벽 왼쪽 {Canvas.Fmt(wl)} · 오른쪽 {Canvas.Fmt(wr)}" +
                    (c.Mode == "base" ? $" · 상판 깊이 {Canvas.Fmt(c.TopD)}" : "") + $" · 몸통 {Canvas.Fmt(c.D)} + 도어 {Canvas.Fmt(c.DT)}T");
            }

            // ---------- 계산 결과 ----------
            var info = new Dictionary<string, object>
            {
                { "id", Sp.S(spec, "id") },
                { "modules", c.Mods.Select(m => (object)$"{m.Label} {Canvas.Fmt(m.W)}{(m.Kind == "drawer" ? $" ({m.Count}단: {string.Join("/", m.Heights.Select(Canvas.Fmt))})" : m.Count > 1 ? $" ({m.Count}짝)" : "")}").ToList() },
                { "door_h", c.DTop - c.DB }, { "carcass_h", c.CT - c.CB },
            };
            if (c.Mode == "base") { info["total_h"] = c.CT + c.TopT; info["kick_h"] = c.Kick; }
            if (c.Mode == "wall") info["bottom"] = c.DB;
            return info;
        }

        /// <summary>선반 EQ (정수/0·5 단위는 높이 단위 규칙으로 간격 계산)</summary>
        private static void Shelves(Canvas d, Rules R, Mod m, int cn, string view, double il, double ir, double ib, double it, Func<double, double> Y, bool label)
        {
            int n = m.Shelves; double T = R.N("material.panel_t");
            if (n <= 0 || it - ib < (n + 1) * 60) return;
            double g = (it - ib - n * T) / (n + 1), y = ib;
            for (int k = 0; k < n; k++)
            {
                double ys = y + g;
                d.SetPart(view, cn, $"선반 {k + 1}");
                d.Rect("SHELF", il, Y(ys), ir, Y(ys + T));
                if (label) d.Text((il + ir) / 2, Y(ys + T + R.N("style.label_above_shelf")), R.S("labels.movable_shelf"));
                y = ys + T;
            }
        }

        // ---------------- 재단표 ----------------
        public Parts Parts(Rules R, Dictionary<string, object> spec)
        {
            var c = Calc(R, spec);
            double T = c.T, DT = c.DT, D = c.D;
            var p = new Parts(Sp.S(spec, "id"));
            int hinges = 0;
            foreach (var m in c.Mods)
            {
                double iw = m.W - 2 * T;
                switch (m.Kind)
                {
                    case "filler": p.AddPanel("휠라(중간)", null, m.W, (c.Mode == "base" ? c.CT : c.DTop - c.DB), 1, "두께·깊이 현장 확인"); continue;
                    case "dishwasher":
                    case "appliance":
                        if (m.Panel) { p.AddPanel("가전 도어 패널", DT, m.W, c.DTop - c.DB, 1, m.Label); }
                        p.AddHw(m.Label + " 공간", m.W, 1, "가전 규격 확인");
                        if (m.Kind == "appliance" && c.Mode != "base" && c.CT - (c.CB + m.H) >= 100)
                        {
                            double bh = c.CT - (c.CB + m.H);
                            p.AddPanel("머릿장 측판", T, D, bh, 2); p.AddPanel("머릿장 바닥판·천판", T, iw, D, 2);
                            for (int k = 0; k + 1 < m.FrontX.Count; k++) p.AddPanel("머릿장 도어", DT, m.FrontX[k + 1] - m.FrontX[k], c.DTop - (c.CB + m.H + T), 1, m.Label + " 위");
                            hinges += m.FrontX.Count - 1;
                        }
                        continue;
                }
                double cb = m.Kind == "hood" ? c.CT - m.H : c.CB;
                p.AddPanel("측판", T, D, c.CT - cb, 2);
                p.AddPanel("바닥판·천판", T, iw, D, 2);
                if (m.UpperH > 0) p.AddPanel("분절 경계판", T, iw, D, 2, "판 2장");
                if (m.Shelves > 0 && m.Kind != "drawer" && m.Kind != "sink" && m.Kind != "spice") p.AddPanel("선반", T, iw, D - 20, m.Shelves, m.Label);
                if (m.Kind == "drawer")
                {
                    foreach (var h in m.Heights) p.AddPanel("서랍 마이다", DT, m.W, h, 1, m.Label);
                    p.AddHw("서랍 레일", null, m.Count, m.Label + " (언더레일 세트)");
                    foreach (var inn in m.Inner) p.AddHw("속서랍", m.W - 2 * T - 50, 1, $"{(int)inn[0]}번째 서랍 안, 높이 {Canvas.Fmt(inn[1])} — 레일 포함");
                    if (m.UpperH > 0) { p.AddPanel("머릿장 도어", DT, m.W, m.UpperH, 1); hinges += 1; }
                    continue;
                }
                if (m.Kind == "open") continue;
                double y0 = m.Kind == "hood" ? c.CT - m.H : c.DB;
                double hDoor = (m.UpperH > 0 ? c.DTop - m.UpperH : c.DTop) - y0;
                string name = m.Kind == "sink" ? "싱크볼장 도어" : m.Kind == "spice" ? "양념장 도어" : m.Kind == "flap" ? "플랩 도어" : "도어";
                for (int k = 0; k + 1 < m.FrontX.Count; k++)
                {
                    double w = m.FrontX[k + 1] - m.FrontX[k];
                    p.AddPanel(name, DT, w, hDoor, 1, m.Kind == "spice" ? "양념망 레일" : "");
                    if (m.UpperH > 0) p.AddPanel("머릿장 " + name, DT, w, m.UpperH, 1);
                }
                int nd = (m.FrontX.Count - 1) * (m.UpperH > 0 ? 2 : 1);
                if (m.Kind == "flap") p.AddHw("플랩 쇼바(상향)", null, nd, m.Label);
                else if (m.Kind == "spice") p.AddHw("양념망", null, 1, "폭 " + Canvas.Fmt(m.W));
                else hinges += nd;
            }
            if (hinges > 0) p.AddHw("경첩", null, hinges, "도어 수 기준 — 도어당 경첩 수(높이에 따라 2~4개)를 곱해서 발주");
            if (c.Handle == "bar")
            {
                int nh = c.Mods.Where(m => m.Box && m.Kind != "open").Sum(m => m.Kind == "drawer" ? m.Count + (m.UpperH > 0 ? 1 : 0) : (m.FrontX.Count - 1) * (m.UpperH > 0 ? 2 : 1));
                if (nh > 0) p.AddHw("바 손잡이", null, nh, "도어·서랍 수");
            }
            foreach (var m in c.Mods.Where(x => x.Cooktop)) p.AddHw("쿡탑 타공", m.W, 1, m.Label + " 위 상판 — 쿡탑 규격 확인");
            if (c.FL > 0) p.AddPanel("휠라", null, c.FL, (c.Mode == "base" ? c.CT : c.DTop - c.DB), 1, "양옆, 두께·깊이 현장 확인");
            if (c.FR > 0) p.AddPanel("휠라", null, c.FR, (c.Mode == "base" ? c.CT : c.DTop - c.DB), 1, "양옆, 두께·깊이 현장 확인");
            if (c.Mode == "base")
            {
                if (c.TopT > 0) p.AddPanel("상판", c.TopT, c.W, c.TopD, 1, "현장 실측 후 재단, 싱크볼 타공");
                double kw = c.Mods.Where(m => m.Kind != "dishwasher" && !(m.Kind == "appliance" && !m.Panel)).Sum(m => m.W);
                if (c.Kick > 0) p.AddPanel("걸레받이", null, kw, c.Kick, 1, "식기세척기·가전 칸 제외 길이 합");
                if (c.Neck > 0 || c.Chan > 0) p.AddHw("찬넬(손잡이 홈)", c.W - c.FL - c.FR, 1, "목찬넬 길이, 서랍 사이 찬넬은 서랍 폭마다");
            }
            return p;
        }
    }
}
