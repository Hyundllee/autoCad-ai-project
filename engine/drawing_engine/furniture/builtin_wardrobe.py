"""붙박이장: 통마다 하부장 + 상부장(이동선반 + 머릿장), 옷봉, 선택적으로 서랍·의류 표현."""
from ..schema import P
from ..symbols import rod, garment
from ..cutlist import Parts

LABEL = "붙박이장"
DESCRIPTION = ("벽과 벽 사이를 채우는 붙박이장. 통마다 하부장(옷봉) + 상부장(옷봉, 이동선반, 머릿장)으로 "
               "상하 분절된다. 양옆 마감재, 여닫이 도어. 정면도(도어)와 내부도(몸통)를 그린다.")

PARAMS = {
    "wall_w": P("int", "벽 사이 폭", "mm", min=400, max=6000, example=1840),
    "wall_h": P("int", "바닥~천장 높이", "mm", min=1500, max=3000, example=2340),
    "depth": P("int", "몸통 깊이", "mm", min=200, max=800, required=False,
               note="재단표의 측판·선반 깊이에 쓰인다. 없으면 재단표에 '?'로 표시"),
    "cabinets": P("int", "통 수", min=1, max=8, example=2),
    "doors": P("int", "문짝 수", min=1, max=16, example=4, note="통 수의 배수 권장"),
    "head_h": P("int", "머릿장 내부 높이", "mm", default=250, min=0, max=800),
    "garments": P("object", "의류 표현", required=False, fields={
        "cabinet": P("int", "의류를 그릴 통 번호(1부터)", min=1, max=8),
        "offsets": P("array", "통 안쪽에서 옷 위치들", "mm", items=P("number", "x 위치", "mm", min=0)),
    }),
    "drawer": P("object", "하부 서랍", required=False, fields={
        "cabinet": P("int", "서랍을 넣을 통 번호(1부터)", min=1, max=8),
        "h": P("int", "서랍 도어 높이", "mm", default=200, min=80, max=600),
    }),
}


def check(s):
    e = []
    for k in ("garments", "drawer"):
        if k in s and s[k]["cabinet"] > s["cabinets"]:
            e.append(f"{k}.cabinet: 통 번호는 1~{s['cabinets']} 사이여야 합니다 (입력: {s[k]['cabinet']})")
    return e


def calc(R, spec):
    """도면과 재단표가 같이 쓰는 치수 계산."""
    W, H = spec["wall_w"], spec["wall_h"]
    F = R("clearance.filler_w")
    BOT, TOP, CBOT = R("clearance.door_floor"), R("clearance.door_ceiling"), R("clearance.carcass_floor")
    T, HEAD = R("material.panel_t"), spec["head_h"]
    NCAB, NDOOR = spec["cabinets"], spec["doors"]
    INNER = W - 2 * F
    # 통 폭 → 도어 폭 (rounding.width_split_unit 단위): 도어 수가 통 수의 배수면 통마다 나눠서 경계를 맞춤
    unit = R.get("rounding.width_split_unit", 0)
    CWS = R.split_width(INNER, NCAB, unit)
    if unit > 0 and NDOOR % NCAB == 0:
        DWS = [w for cw in CWS for w in R.split_width(cw, NDOOR // NCAB, unit)]
    else:
        DWS = R.split_width(INNER, NDOOR, unit)
    y0, y1, yc0 = BOT, H - TOP, CBOT
    CARC = y1 - yc0                               # 몸통 전체 높이
    SEC_TOT = CARC - (5 * T + HEAD)               # 판 5장 + 머릿장 제외한 옷칸 합
    LOWER = R.round_height(2 * T + SEC_TOT / 2)   # 하부장 높이 (0/5 단위)
    fb_front = 0 if R.get("filler.front_to_floor", 0) == 1 else y0          # 마감재 아래 끝
    fb_inner = 0 if R.get("filler.interior_to_floor", 0) == 1 else y0
    return dict(W=W, H=H, F=F, BOT=BOT, TOP=TOP, CBOT=CBOT, T=T, HEAD=HEAD, NCAB=NCAB, NDOOR=NDOOR,
                INNER=INNER, DWS=DWS, CWS=CWS, DOOR_X=_edges(F, DWS, unit), CAB_X=_edges(F, CWS, unit),
                y0=y0, y1=y1, yc0=yc0, CARC=CARC, LOWER=LOWER, UPPER=CARC - LOWER,
                FB_FRONT=fb_front, FB_INNER=fb_inner)


def _edges(start, widths, unit):
    """폭 목록 → 경계 위치 (단위가 0이면 예전과 같은 F + i × 폭)"""
    xs = [start]
    for i, w in enumerate(widths):
        xs.append(xs[i] + w if unit > 0 else start + (i + 1) * w)
    return xs


def _width_info(ws):
    """계산 결과에 넣을 폭: 모두 같으면 숫자 하나, 다르면 목록"""
    return ws if any(abs(w - ws[0]) > 1e-9 for w in ws) else ws[0]


def build(d, spec, oy=0):
    R = d.R
    c_ = calc(R, spec)
    W, H, F, BOT, T, HEAD = c_["W"], c_["H"], c_["F"], c_["BOT"], c_["T"], c_["HEAD"]
    NCAB, NDOOR = c_["NCAB"], c_["NDOOR"]
    y0, y1, yc0, LOWER, UPPER = c_["y0"], c_["y1"], c_["yc0"], c_["LOWER"], c_["UPPER"]
    WALL = R("layout.wall_t")
    Y = lambda v: oy + v

    def walls(ox, fb):
        d.rect("A-WALL", ox - WALL, Y(0), ox, Y(H)); d.rect("A-WALL", ox + W, Y(0), ox + W + WALL, Y(H))
        d.hatch(ox - WALL, Y(0), ox, Y(H)); d.hatch(ox + W, Y(0), ox + W + WALL, Y(H))
        d.line("A-FLOOR", (ox - WALL, Y(0)), (ox + W + WALL, Y(0))); d.line("A-FLOOR", (ox, Y(H)), (ox + W, Y(H)))
        d.rect("FILLER", ox, Y(fb), ox + F, Y(y1)); d.rect("FILLER", ox + W - F, Y(fb), ox + W, Y(y1))

    # ---------- 정면도 (도어) ----------
    walls(0, c_["FB_FRONT"])
    xs = c_["DOOR_X"]
    for i in range(NDOOR):
        a, b = xs[i], xs[i + 1]
        d.rect("DOOR", a, Y(y0), b, Y(y1))
        hx, ex = (a, b) if i % 2 == 0 else (b, a)          # 쌍문: 왼쪽 문 좌힌지 / 오른쪽 문 우힌지
        mid = Y((y0 + y1) / 2)
        d.line("DOOR-OPEN", (ex, Y(y0)), (hx, mid)); d.line("DOOR-OPEN", (ex, Y(y1)), (hx, mid))
    d.chain_top([0] + xs + [W], Y(H), (0, W))
    d.chain_left(-WALL, [0, BOT, y1, H], (0, H), Y)
    d.title((W / 2, Y(-R("style.title_offset"))), R("labels.front_title"))

    # ---------- 내부도 (몸통) ----------
    ox = R("layout.interior_offset_x")
    walls(ox, c_["FB_INNER"])
    yb = yc0 + T; ys_a = yc0 + LOWER - T; ys_b = yc0 + LOWER + T
    yt = y1 - T; yh = yt - HEAD; ys2 = yh - T
    gar = spec.get("garments"); drw = spec.get("drawer")
    lab_dy = R("style.label_above_shelf")
    for c in range(NCAB):
        L = ox + c_["CAB_X"][c]; Rr = ox + c_["CAB_X"][c + 1]; il, ir = L + T, Rr - T
        for args in [(L, yc0, il, y1), (ir, yc0, Rr, y1), (il, yc0, ir, yb), (il, yt, ir, y1),
                     (il, ys_a, ir, ys_a + T), (il, ys_a + T, ir, ys_b)]:   # 분절 경계: 판 2장
            d.rect("CARCASS", args[0], Y(args[1]), args[2], Y(args[3]))
        d.rect("SHELF", il, Y(ys2), ir, Y(yh))
        d.text(((L + Rr) / 2, Y(yh + lab_dy)), R("labels.movable_shelf"))
        d.dim((il + 80, Y(yh)), (il + 80, Y(yt)), (il + 60, Y((yh + yt) / 2)))   # 머릿장 내부
        c_up = rod(d, il, ir, Y(ys2))
        rod(d, il, ir, Y(ys_a))
        if gar and c == gar["cabinet"] - 1:
            for gx in gar["offsets"]:
                garment(d, il + gx, c_up)
        if drw and c == drw["cabinet"] - 1:
            # 서랍 도어 + 손 넣는 공간 + 몸통 두께 선반 ('고정선반' 메모 없음)
            fill = R("drawer.side_filler")
            dl, dr = il + fill, ir - fill; dt = yb + drw["h"]; st = dt + R("drawer.hand_space")
            d.rect("FILLER", il, Y(yb), dl, Y(dt)); d.rect("FILLER", dr, Y(yb), ir, Y(dt))
            d.rect("DRAWER", dl, Y(yb), dr, Y(dt)); d.rect("SHELF", il, Y(st), ir, Y(st + T))
            cx = (dl + dr) / 2
            vt, vb = R("drawer.v_top_inset"), R("drawer.v_bottom_inset")
            d.line("DRAWER-V", (dl, Y(dt - vt)), (cx, Y(yb + vb))); d.line("DRAWER-V", (dr, Y(dt - vt)), (cx, Y(yb + vb)))
            d.text((cx, Y(dt - 60)), R("drawer.label"))
            xd = dr - 30
            d.dim((xd, Y(yb)), (xd, Y(dt)), (xd - 20, Y((yb + dt) / 2)))
            d.dim((xd, Y(dt)), (xd, Y(st)), (xd + 60, Y((dt + st) / 2)))
    d.chain_top([ox] + [ox + x for x in c_["CAB_X"]] + [ox + W], Y(H), (ox, ox + W))
    # 왼쪽: 장 한통 높이 (바닥판·천판 포함)
    d.chain_left(ox - WALL, [0, yc0, ys_a + T, y1, H], (0, H), Y)
    d.title((ox + W / 2, Y(-R("style.title_offset"))), R("labels.interior_title"))

    return dict(id=spec["id"], door_w=_width_info(c_["DWS"]), cab_w=_width_info(c_["CWS"]), lower=LOWER, upper=UPPER,
                sec_lower=LOWER - 2 * T, sec_upper=UPPER - 3 * T - HEAD, door_h=y1 - y0)


def parts(R, spec):
    """재단표: 판재 + 철물."""
    c = calc(R, spec)
    T, DT = c["T"], R("door.thickness")
    D = spec.get("depth")                      # 없으면 None → 재단표에 '?'
    p = Parts(spec["id"])
    n = c["NCAB"]
    # 도어·마감재
    for w in c["DWS"]:
        p.panel("도어", DT, w, c["y1"] - c["y0"], 1, "여닫이")
    p.panel("마감재", None, c["F"], c["y1"] - min(c["FB_FRONT"], c["FB_INNER"]), 2, "양옆, 두께·깊이 현장 확인")
    p.hw("경첩", None, c["NDOOR"], "도어 수 기준 — 도어당 경첩 수(높이에 따라 3~4개)를 곱해서 발주")
    # 몸통: 통마다 하부장 / 상부장 (분절)
    iws = [w - 2 * T for w in c["CWS"]]       # 통 안쪽 폭 (바닥·천판·선반)
    p.panel("하부장 측판", T, D, c["LOWER"], 2 * n)
    for iw in iws: p.panel("하부장 바닥판·천판", T, iw, D, 2)
    p.panel("상부장 측판", T, D, c["UPPER"], 2 * n)
    for iw in iws: p.panel("상부장 바닥판·천판", T, iw, D, 2)
    for iw in iws: p.panel("이동선반", T, iw, D, 1, "머릿장 아래, 깊이 조정 가능")
    for iw in dict.fromkeys(iws):
        p.hw("옷봉", iw, 2 * iws.count(iw), "통마다 상·하 1개, 길이 = 통 안쪽 폭")
    p.hw("옷봉 브라켓", None, 4 * n)
    drw = spec.get("drawer")
    if drw:
        fill = R("drawer.side_filler")
        iw = iws[drw["cabinet"] - 1]
        p.panel("서랍 위 선반", T, iw, D, 1, "손 넣는 공간 위")
        p.panel("서랍 도어", DT, iw - 2 * fill, drw["h"], 1, "언더레일")
        p.panel("서랍 옆 마감재", None, fill, drw["h"], 2, "경첩 간섭 회피")
        p.hw("서랍 언더레일", None, 1, "세트")
    return p
