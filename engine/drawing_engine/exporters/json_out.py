"""JSON 출력: 오토캐드 플러그인이 읽는 도면 데이터 (형식 설명: docs/drawing-json.md)."""
import json

FORMAT = "aicad-drawing"
VERSION = 2


def style_block(R):
    """플러그인이 레이어·점선·글꼴·치수 스타일·해치를 그대로 재현하는 데 필요한 정보."""
    return {
        "layers": R("style.layers"),
        "hidden_layers": R("style.hidden_layers"),
        "hidden_ltscale": R("style.hidden_ltscale"),
        "text_style": R("style.text_style"),
        "font": R("style.font"),
        "dim_style": "AI-DIM",
        "dimvars": R("style.dimvars"),
        "hatch": R("style.hatch"),
    }


def to_dict(d, info=None, parts=None, name=""):
    G = d.G
    return {
        "format": FORMAT,
        "version": VERSION,
        "name": name,
        "units": "mm",
        "style": style_block(d.R),
        "entities": {
            "rects": [dict(layer=L, x0=a, y0=b, x1=c, y1=e) for L, a, b, c, e in G["rects"]],
            "lines": [dict(layer=L, p=list(p), q=list(q)) for L, p, q in G["lines"]],
            "plines": [dict(layer=L, pts=[list(p) for p in pts], closed=cl) for L, pts, cl in G["plines"]],
            "arcs": [dict(layer=L, c=list(c), r=r, a1=a1, a2=a2) for L, c, r, a1, a2 in G["arcs"]],
            "hatches": [dict(layer="A-WALL", x0=a, y0=b, x1=c, y1=e) for a, b, c, e in G["hatch"]],
            "dims": [dict(layer="DIM", p=list(p), q=list(q), loc=list(loc), text=t) for p, q, loc, t in G["dims"]],
            "texts": [dict(layer="TEXT", pt=list(pt), h=h, s=s) for pt, h, s in G["texts"]],
        },
        "info": info or [],
        "cutlist": [p.to_dict() for p in (parts or [])],
    }


def write_json(d, path, info=None, parts=None, name=""):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(to_dict(d, info, parts, name), f, ensure_ascii=False, indent=1)
