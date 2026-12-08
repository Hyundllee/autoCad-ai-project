"""붙박이장: 통마다 하부장 + 상부장(이동선반 + 머릿장), 옷봉, 선택적으로 서랍·의류 표현.

입력 (projects/*.json):
  wall_w, wall_h     벽 사이 폭, 바닥~천장 높이
  cabinets, doors    통 수, 문짝 수
  head_h             머릿장 내부 높이
  garments           {"cabinet": 1-기준 통 번호, "offsets": [통 안쪽에서 x 위치들]}  (선택)
  drawer             {"cabinet": 1-기준 통 번호, "h": 서랍 도어 높이}            (선택)
"""
from ..symbols import rod, garment


def build(d, spec, oy=0):
    R = d.R
    W, H = spec["wall_w"], spec["wall_h"]
    F = R("clearance.filler_w")
    BOT, TOP, CBOT = R("clearance.door_floor"), R("clearance.door_ceiling"), R("clearance.carcass_floor")
    WALL, T = R("layout.wall_t"), R("material.panel_t")
    HEAD, NCAB, NDOOR = spec["head_h"], spec["cabinets"], spec["doors"]

    INNER = W - 2 * F
    DW, CW = INNER / NDOOR, INNER / NCAB
    y0, y1, yc0 = BOT, H - TOP, CBOT
    CARC = y1 - yc0                         # 몸통 전체 높이
    SEC_TOT = CARC - (5 * T + HEAD)         # 판 5장 + 머릿장 제외한 옷칸 합
    LOWER = R.round_height(2 * T + SEC_TOT / 2)   # 하부장 높이 (0/5 단위)
    UPPER = CARC - LOWER
    Y = lambda v: oy + v

    def walls(ox):
        d.rect("A-WALL", ox - WALL, Y(0), ox, Y(H)); d.rect("A-WALL", ox + W, Y(0), ox + W + WALL, Y(H))
        d.hatch(ox - WALL, Y(0), ox, Y(H)); d.hatch(ox + W, Y(0), ox + W + WALL, Y(H))
        d.line("A-FLOOR", (ox - WALL, Y(0)), (ox + W + WALL, Y(0))); d.line("A-FLOOR", (ox, Y(H)), (ox + W, Y(H)))
        d.rect("FILLER", ox, Y(y0), ox + F, Y(y1)); d.rect("FILLER", ox + W - F, Y(y0), ox + W, Y(y1))

    # ---------- 정면도 (도어) ----------
    walls(0)
    xs = [F + i * DW for i in range(NDOOR + 1)]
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
    walls(ox)
    yb = yc0 + T; ys_a = yc0 + LOWER - T; ys_b = yc0 + LOWER + T
    yt = y1 - T; yh = yt - HEAD; ys2 = yh - T
    gar = spec.get("garments"); drw = spec.get("drawer")
    lab_dy = R("style.label_above_shelf")
    for c in range(NCAB):
        L = ox + F + c * CW; Rr = L + CW; il, ir = L + T, Rr - T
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
    d.chain_top([ox] + [ox + F + c * CW for c in range(NCAB + 1)] + [ox + W], Y(H), (ox, ox + W))
    # 왼쪽: 장 한통 높이 (바닥판·천판 포함)
    d.chain_left(ox - WALL, [0, yc0, ys_a + T, y1, H], (0, H), Y)
    d.title((ox + W / 2, Y(-R("style.title_offset"))), R("labels.interior_title"))

    return dict(id=spec["id"], door_w=DW, cab_w=CW, lower=LOWER, upper=UPPER,
                sec_lower=LOWER - 2 * T, sec_upper=UPPER - 3 * T - HEAD, door_h=y1 - y0)
