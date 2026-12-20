"""도면 엔진 공통 부분: 규칙 로드, 도형 모음(Drawing), 치수·문자 헬퍼."""
import json
import math
from pathlib import Path


def load_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


class Rules:
    """rules.json을 감싸서 점(.) 경로로 꺼내 쓰기 쉽게 한다. 예: R("clearance.door_floor")"""

    def __init__(self, data):
        self.data = data

    @classmethod
    def load(cls, path):
        return cls(load_json(path))

    def __call__(self, key):
        v = self.data
        for k in key.split("."):
            v = v[k]
        return v

    def get(self, key, default=None):
        """없으면 기본값 (예전 규칙 파일·시험용 규칙)"""
        try:
            return self(key)
        except (KeyError, TypeError):
            return default

    # ---- 작도 규칙 헬퍼 ----
    def round_height(self, v):
        """장 높이 분절: 0 또는 5 단위 (rounding.height_split_unit)"""
        u = self("rounding.height_split_unit")
        return u * round(v / u)

    def split_width(self, total, n, unit):
        """가로 분할 (도어·통 폭): unit 단위로 나눈다. 단위 묶음은 고르게(칸끼리 차이 최대 1단위),
        단위보다 작은 나머지는 한 칸에 (rounding.eq_remainder). unit이 0 이하면 소수점 그대로 똑같이.
        예: 2360을 6칸, 5단위 → 390, 390, 395, 395, 395, 395"""
        if unit <= 0:
            return [total / n] * n
        steps = math.floor(total / unit + 1e-9)
        base, extra = steps // n, steps - (steps // n) * n
        residue = total - steps * unit
        last = self("rounding.eq_remainder") == "last"
        parts = [float((base + (1 if (i >= n - extra if last else i < extra) else 0)) * unit) for i in range(n)]
        parts[-1 if last else 0] += residue
        return parts

    def eq_split(self, total, n):
        """EQ 가로 분할: 정수로 나누고 나머지는 한 칸에 몰기 (rounding.eq_remainder: last | first).
        rounding.eq_width_unit이 2 이상이면 그 단위로 나눈다 (split_width)."""
        unit = self.get("rounding.eq_width_unit", 1)
        if unit > 1:
            return [int(round(v)) for v in self.split_width(total, n, unit)]
        parts = [total // n] * n
        rest = total - sum(parts)
        parts[-1 if self("rounding.eq_remainder") == "last" else 0] += rest
        return parts


class Drawing:
    """레이어가 붙은 도형 목록. 출력기(DXF/SCR/JSON)는 이것만 보고 그린다."""

    KEYS = ("rects", "lines", "plines", "hatch", "dims", "texts", "arcs")

    def __init__(self, rules):
        self.R = rules
        self.G = {k: [] for k in self.KEYS}

    # 치수 문자: 1,000 이상 또는 소수면 직접 문자 지정(천단위 콤마), 아니면 오토캐드 측정값
    @staticmethod
    def fmt(v):
        v = round(v + 1e-9, 2)
        return f"{v:,.0f}" if float(v).is_integer() else f"{v:,.2f}".rstrip("0").rstrip(".")

    def dim(self, p, q, loc):
        v = abs(q[1] - p[1]) if p[0] == q[0] else abs(q[0] - p[0])
        need = v >= self.R("dimension.comma_from") or not float(v).is_integer()
        self.G["dims"].append((p, q, loc, self.fmt(v) if need else None))

    def text(self, pt, s, h=None):
        self.G["texts"].append((pt, h if h is not None else self.R("style.text_h"), s))

    def title(self, pt, s):
        self.text(pt, s, self.R("style.title_h"))

    def rect(self, layer, x0, y0, x1, y1):
        self.G["rects"].append((layer, x0, y0, x1, y1))

    def line(self, layer, p, q):
        self.G["lines"].append((layer, p, q))

    def pline(self, layer, pts, closed=False):
        self.G["plines"].append((layer, pts, closed))

    def hatch(self, x0, y0, x1, y1):
        self.G["hatch"].append((x0, y0, x1, y1))

    def arc(self, layer, c, r, a1, a2):
        self.G["arcs"].append((layer, c, r, a1, a2))

    # ---- 자주 쓰는 치수 묶음 ----
    def chain_top(self, xs, y, x_total):
        """위쪽: 칸별 폭 치수 체인 + 전체폭"""
        R = self.R
        for a, b in zip(xs, xs[1:]):
            self.dim((a, y), (b, y), ((a + b) / 2, y + R("dimension.chain_offset")))
        x0, x1 = x_total
        self.dim((x0, y), (x1, y), ((x0 + x1) / 2, y + R("dimension.total_offset")))

    def chain_left(self, x, ys, y_total, Y=lambda v: v):
        """왼쪽: 높이 치수 체인 + 전체높이 (Y: 세로 좌표 변환)"""
        R = self.R
        xl = x - R("dimension.left_offset")
        for a, b in zip(ys, ys[1:]):
            self.dim((x, Y(a)), (x, Y(b)), (xl, Y((a + b) / 2)))
        y0, y1 = y_total
        self.dim((x, Y(y0)), (x, Y(y1)), (xl - R("dimension.left_total_extra"), Y((y0 + y1) / 2)))
