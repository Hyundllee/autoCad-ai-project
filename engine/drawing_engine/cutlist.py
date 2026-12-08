"""재단표(판재 목록) + 철물 목록. 같은 치수의 부재는 수량을 합친다.

판재 치수 표기: 가로 × 세로 (mm)
  - 측판: 가로 = 깊이, 세로 = 높이
  - 바닥판·천판·선반: 가로 = 폭, 세로 = 깊이
  - 도어·마감재: 가로 = 폭, 세로 = 높이
값을 모르는 칸(예: 깊이 미입력)은 None → 출력에서 '?'
"""
import csv


def _n(v):
    if v is None:
        return "?"
    v = round(v, 1)
    return f"{v:,.0f}" if float(v).is_integer() else f"{v:,.1f}"


class Parts:
    def __init__(self, furniture_id):
        self.id = furniture_id
        self.panels = []     # dict(name, t, a, b, qty, note)
        self.hardware = []   # dict(name, length, qty, note)

    def panel(self, name, t, a, b, qty, note=""):
        for r in self.panels:
            if (r["name"], r["t"], r["a"], r["b"]) == (name, t, a, b):
                r["qty"] += qty; return
        self.panels.append(dict(name=name, t=t, a=a, b=b, qty=qty, note=note))

    def hw(self, name, length, qty, note=""):
        self.hardware.append(dict(name=name, length=length, qty=qty, note=note))

    @property
    def rows(self):
        """같은 부재끼리 모아서 (처음 나온 순서), 그 안에서는 치수 순."""
        order = {}
        for r in self.panels:
            order.setdefault(r["name"], len(order))
        return sorted(self.panels, key=lambda r: (order[r["name"]], r["a"] or 0, r["b"] or 0))

    @property
    def missing(self):
        return any(r["a"] is None or r["b"] is None for r in self.panels)

    def to_dict(self):
        return dict(id=self.id, panels=self.rows, hardware=self.hardware, missing_values=self.missing)


# ---------- 출력 ----------
def write_csv(parts_list, path):
    """엑셀에서 바로 열리도록 UTF-8 BOM."""
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["가구", "구분", "부재", "두께(T)", "가로", "세로", "수량", "비고"])
        for p in parts_list:
            for r in p.rows:
                w.writerow([p.id, "판재", r["name"], r["t"] if r["t"] is not None else "?",
                            "?" if r["a"] is None else round(r["a"], 1), "?" if r["b"] is None else round(r["b"], 1),
                            r["qty"], r["note"]])
            for r in p.hardware:
                w.writerow([p.id, "철물", r["name"], "", "" if r["length"] is None else round(r["length"], 1), "",
                            r["qty"], r["note"]])


def to_markdown(parts_list, title="재단표"):
    out = [f"# {title}", "", "치수 단위 mm · 가로 × 세로 (측판은 깊이 × 높이) · `?` = 입력되지 않은 값", ""]
    for p in parts_list:
        out += [f"## {p.id}", "", "| 부재 | 두께 | 가로 | 세로 | 수량 | 비고 |", "|---|---|---|---|---|---|"]
        for r in p.rows:
            t = f"{r['t']}T" if r["t"] is not None else "?"
            out.append(f"| {r['name']} | {t} | {_n(r['a'])} | {_n(r['b'])} | {r['qty']} | {r['note']} |")
        if p.hardware:
            out += ["", "| 철물 | 길이 | 수량 | 비고 |", "|---|---|---|---|"]
            for r in p.hardware:
                ln = "" if r["length"] is None else _n(r["length"])
                out.append(f"| {r['name']} | {ln} | {r['qty']} | {r['note']} |")
        if p.missing:
            out += ["", "> ⚠ 입력되지 않은 값(`?`)이 있습니다. 가구 사양에 `depth`(몸통 깊이)를 넣으면 채워집니다."]
        out.append("")
    return "\n".join(out)


def write_markdown(parts_list, path, title="재단표"):
    with open(path, "w", encoding="utf-8") as f:
        f.write(to_markdown(parts_list, title))
