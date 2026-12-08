"""여닫이장: 통마다 도어 2짝, 몸통은 상하 절반 분절, 장마다 이동선반 EQ. 도어 도면 + 몸통 도면 + TOP VIEW."""
import math
from ..schema import P
from ..cutlist import Parts

LABEL = "여닫이장"
DESCRIPTION = ("벽과 벽 사이에 들어가는 여닫이장. 통마다 여닫이 도어 2짝(쌍문), 몸통은 하부장/상부장 절반 분절, "
               "장마다 이동선반을 같은 간격(EQ)으로 넣는다. 도어 도면, 몸통 도면, TOP VIEW를 그린다.")

PARAMS = {
    "wall_w": P("int", "벽 사이 폭", "mm", min=400, max=6000, example=2928),
    "wall_h": P("int", "바닥~천장 높이", "mm", min=1500, max=3000, example=2345),
    "depth": P("int", "전체 깊이 (몸통 + 도어)", "mm", min=200, max=800, example=375),
    "clear_left": P("int", "왼쪽 벽 여유", "mm", default=0, min=0, max=100),
    "clear_right": P("int", "오른쪽 벽 여유", "mm", default=0, min=0, max=100),
    "cabinets": P("int", "통 수", min=1, max=8, example=3),
    "shelves_per_section": P("int", "하부장·상부장 각각의 이동선반 개수", default=3, min=0, max=10),
}


def calc(R, spec):
    """도면과 재단표가 같이 쓰는 치수 계산."""
    B_W, B_H, B_D = spec["wall_w"], spec["wall_h"], spec["depth"]
    NCAB, NSH = spec["cabinets"], spec["shelves_per_section"]
    T = R("material.panel_t")
    DBOT, DTOP, CBOT = R("clearance.door_floor"), R("clearance.door_ceiling"), R("clearance.carcass_floor")
    DT = R("door.thickness")
    xL, xR = spec["clear_left"], B_W - spec["clear_right"]
    FW = xR - xL
    cw = R.eq_split(FW, NCAB)                    # 정수 EQ 분할, 나머지는 한 칸에 몰기
    dw = []
    for w in cw:
        dw += R.eq_split(w, 2)                   # 통마다 여닫이 2짝
    cab_x = [xL]
    for w in cw: cab_x.append(cab_x[-1] + w)
    door_x = [xL]
    for w in dw: door_x.append(door_x[-1] + w)

    dy0, dy1 = DBOT, B_H - DTOP
    cy0 = CBOT
    CARC = dy1 - cy0                             # 몸통 상단 = 도어 상단
    LOW = R.round_height(CARC / 2); UP = CARC - LOW   # 절반 분절 (0/5 단위)
    return dict(B_W=B_W, B_H=B_H, B_D=B_D, NCAB=NCAB, NSH=NSH, T=T, DBOT=DBOT, DTOP=DTOP, CBOT=CBOT, DT=DT,
                cw=cw, dw=dw, cab_x=cab_x, door_x=door_x, dy0=dy0, dy1=dy1, cy0=cy0, CARC=CARC, LOW=LOW, UP=UP,
                CD=B_D - DT)


def build(d, spec, oy=0):
    R = d.R
    c_ = calc(R, spec)
    B_W, B_H, B_D, NCAB, NSH, T = (c_[k] for k in ("B_W", "B_H", "B_D", "NCAB", "NSH", "T"))
    DT = c_["DT"]
    cw, dw, cab_x, door_x = c_["cw"], c_["dw"], c_["cab_x"], c_["door_x"]
    dy0, dy1, cy0, LOW, UP = c_["dy0"], c_["dy1"], c_["cy0"], c_["LOW"], c_["UP"]
    WALL = R("layout.wall_t")
    HW, HH, HY, HEDGE = (R("door.handle")[k] for k in ("w", "h", "center_y", "edge"))
    SWING = R("door.topview_swing_angle")
    Y = lambda y: oy + y

    def walls(ox):
        d.rect("A-WALL", ox - WALL, Y(0), ox, Y(B_H)); d.rect("A-WALL", ox + B_W, Y(0), ox + B_W + WALL, Y(B_H))
        d.hatch(ox - WALL, Y(0), ox, Y(B_H)); d.hatch(ox + B_W, Y(0), ox + B_W + WALL, Y(B_H))
        d.line("A-FLOOR", (ox - WALL, Y(0)), (ox + B_W + WALL, Y(0))); d.line("A-FLOOR", (ox, Y(B_H)), (ox + B_W, Y(B_H)))

    # ---------- 도어 도면 ----------
    ox = 0; walls(ox); xs = [ox + x for x in door_x]
    for i in range(2 * NCAB):
        a, b = xs[i], xs[i + 1]
        d.rect("DOOR", a, Y(dy0), b, Y(dy1))
        hx, ex = (a, b) if i % 2 == 0 else (b, a)
        mid = Y((dy0 + dy1) / 2)
        d.line("DOOR-OPEN", (ex, Y(dy0)), (hx, mid)); d.line("DOOR-OPEN", (ex, Y(dy1)), (hx, mid))
        if i % 2 == 1:   # 통마다 오른쪽 도어: 여는 쪽(왼쪽 끝)에 손잡이
            hx1 = a + HEDGE
            d.rect("HANDLE", hx1, Y(HY - HH / 2), hx1 + HW, Y(HY + HH / 2))
    hx1 = xs[-2] + HEDGE + HW
    d.dim((hx1, Y(0)), (hx1, Y(HY)), (hx1 + 120, Y(HY / 2)))          # 손잡이 센터 높이
    d.chain_top([ox] + xs + [ox + B_W], Y(B_H), (ox, ox + B_W))
    d.chain_left(ox - WALL, [0, dy0, dy1, B_H], (0, B_H), Y)
    d.title((ox + B_W / 2, Y(-R("style.title_offset"))), f"도어 도면  W{B_W} x H{B_H} x D{B_D}")

    # ---------- 몸통 도면 ----------
    ox = R("layout.interior_offset_x"); walls(ox)
    lab_dy, inner = R("style.label_above_shelf"), R("dimension.inner_offset")

    def shelves(il, ir, ib, it, dim_x=None):
        g = (it - ib - NSH * T) / (NSH + 1); y = ib
        for _ in range(NSH):
            ys = y + g
            d.rect("SHELF", il, Y(ys), ir, Y(ys + T))
            d.text(((il + ir) / 2, Y(ys + T + lab_dy)), R("labels.movable_shelf"))
            if dim_x: d.dim((dim_x, Y(y)), (dim_x, Y(ys)), (dim_x - inner, Y((y + ys) / 2)))
            y = ys + T
        if dim_x: d.dim((dim_x, Y(y)), (dim_x, Y(it)), (dim_x - inner, Y((y + it) / 2)))

    for c in range(NCAB):
        L = ox + cab_x[c]; Rr = ox + cab_x[c + 1]; il, ir = L + T, Rr - T; ym = cy0 + LOW
        for a, b, e, f in [(L, cy0, il, dy1), (ir, cy0, Rr, dy1),
                           (il, cy0, ir, cy0 + T), (il, ym - T, ir, ym),      # 하부장 바닥/천판
                           (il, ym, ir, ym + T), (il, dy1 - T, ir, dy1)]:     # 상부장 바닥/천판
            d.rect("CARCASS", a, Y(b), e, Y(f))
        dx = il + 80 if c == NCAB - 1 else None
        shelves(il, ir, cy0 + T, ym - T, dx); shelves(il, ir, ym + T, dy1 - T, dx)
    d.chain_top([ox] + [ox + x for x in cab_x] + [ox + B_W], Y(B_H), (ox, ox + B_W))
    d.chain_left(ox - WALL, [0, cy0, cy0 + LOW, dy1, B_H], (0, B_H), Y)
    d.title((ox + B_W / 2, Y(-R("style.title_offset"))), f"몸통 도면  {T}T / 이동선반 장마다 {NSH}개 EQ")

    # ---------- TOP VIEW (도어 도면 아래, 뒷벽이 위) ----------
    ox = 0; PY = oy - R("layout.topview_offset_y"); P = lambda v: PY - v
    CD = B_D - DT                                   # 몸통 깊이 + 도어 두께 = 전체 깊이
    for a, b, e, f in [(ox - WALL, P(0), ox + B_W + WALL, P(-WALL)),
                       (ox - WALL, P(B_D), ox, P(0)), (ox + B_W, P(B_D), ox + B_W + WALL, P(0))]:
        d.rect("A-WALL", a, b, e, f)
    for a, b, e, f in [(ox - WALL, P(0), ox + B_W + WALL, P(-WALL)),
                       (ox - WALL, P(B_D), ox, P(0)), (ox + B_W, P(B_D), ox + B_W + WALL, P(0))]:
        d.hatch(a, b, e, f)
    for c in range(NCAB):
        L = ox + cab_x[c]; Rr = ox + cab_x[c + 1]
        d.rect("CARCASS", L, P(CD), Rr, P(0)); d.rect("CARCASS", L, P(CD), L + T, P(0)); d.rect("CARCASS", Rr - T, P(CD), Rr, P(0))
    ca, sa = math.cos(math.radians(SWING)), math.sin(math.radians(SWING))
    for i in range(2 * NCAB):
        a, b = ox + door_x[i], ox + door_x[i + 1]; w = b - a
        d.rect("DOOR", a, P(B_D), b, P(CD))
        yf = P(B_D)
        # 열림 표시: 힌지에서 살짝 열린 점선 + 끝 짧은 원호
        if i % 2 == 0:   # 좌힌지
            d.line("DOOR-SWING", (a, yf), (a + w * ca, yf - w * sa)); d.arc("DOOR-SWING", (a, yf), w, 360 - SWING, 0)
        else:            # 우힌지
            d.line("DOOR-SWING", (b, yf), (b - w * ca, yf - w * sa)); d.arc("DOOR-SWING", (b, yf), w, 180, 180 + SWING)
    d.chain_top([ox] + [ox + x for x in cab_x] + [ox + B_W], P(-WALL), (ox, ox + B_W))
    d.chain_left(ox - WALL, [0, CD, B_D], (0, B_D), P)
    d.title((ox + B_W / 2, P(B_D) - 350), f"TOP VIEW  D{B_D} (몸통 {CD} + 도어 {DT}T)")

    return dict(id=spec["id"], door_w=dw, cab_w=cw, lower=LOW, upper=UP,
                gap_lower=(LOW - 2 * T - NSH * T) / (NSH + 1), gap_upper=(UP - 2 * T - NSH * T) / (NSH + 1))


def parts(R, spec):
    """재단표: 판재 + 철물. 몸통 깊이 = 전체 깊이 - 도어 두께."""
    c = calc(R, spec)
    T, DT, CD, n = c["T"], c["DT"], c["CD"], c["NCAB"]
    p = Parts(spec["id"])
    for w in c["dw"]:
        p.panel("도어", DT, w, c["dy1"] - c["dy0"], 1, "여닫이")
    for w in c["cw"]:
        iw = w - 2 * T
        p.panel("하부장 측판", T, CD, c["LOW"], 2)
        p.panel("하부장 바닥판·천판", T, iw, CD, 2)
        p.panel("상부장 측판", T, CD, c["UP"], 2)
        p.panel("상부장 바닥판·천판", T, iw, CD, 2)
        if c["NSH"]:
            p.panel("이동선반", T, iw, CD, 2 * c["NSH"], "깊이 조정 가능")
    p.hw("손잡이", R("door.handle")["h"], n, f"통마다 1개, 센터 바닥에서 {R('door.handle')['center_y']}")
    p.hw("경첩", None, 2 * n, "도어 수 기준 — 도어당 경첩 수(높이에 따라 3~4개)를 곱해서 발주")
    return p
