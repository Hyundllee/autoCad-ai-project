"""JSON 출력: 1단계부터 플러그인이 읽을 표준 형식의 초안."""
import json


def to_dict(d, info=None, parts=None):
    G = d.G
    return {
        "version": 1,
        "units": "mm",
        "layers": d.R("style.layers"),
        "entities": {
            "rects": [dict(layer=L, x0=a, y0=b, x1=c, y1=e) for L, a, b, c, e in G["rects"]],
            "lines": [dict(layer=L, p=list(p), q=list(q)) for L, p, q in G["lines"]],
            "plines": [dict(layer=L, pts=[list(p) for p in pts], closed=cl) for L, pts, cl in G["plines"]],
            "arcs": [dict(layer=L, c=list(c), r=r, a1=a1, a2=a2) for L, c, r, a1, a2 in G["arcs"]],
            "hatches": [dict(layer="A-WALL", x0=a, y0=b, x1=c, y1=e) for a, b, c, e in G["hatch"]],
            "dims": [dict(p=list(p), q=list(q), loc=list(loc), text=t) for p, q, loc, t in G["dims"]],
            "texts": [dict(pt=list(pt), h=h, s=s) for pt, h, s in G["texts"]],
        },
        "info": info or [],
        "cutlist": [p.to_dict() for p in (parts or [])],
    }


def write_json(d, path, info=None, parts=None):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(to_dict(d, info, parts), f, ensure_ascii=False, indent=1)
