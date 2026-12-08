"""오토캐드 스크립트(.scr) 출력. 관리 레이어만 지우고 다시 그린다. (2단계 플러그인이 나오기 전까지 UPD 방식용)"""
import math


def write_scr(d, path):
    R, G = d.R, d.G
    layers = R("style.layers"); hidden = R("style.hidden_layers"); lts = str(R("style.hidden_ltscale"))
    font, sty = R("style.font"), R("style.text_style")
    hp = R("style.hatch")
    f = lambda p: f"{p[0]:g},{p[1]:g}"
    s = ["_.UNDO", "_BEGIN",
         f'(if (setq ss (ssget "_X" \'((8 . "{",".join(layers)}")))) (command "_.ERASE" ss ""))',
         "OSMODE", "0", "INSUNITS", "4", "-DIMSTYLE", "R", "Standard", "-STYLE", sty, font, "0", "1", "0", "N", "N"]
    for k, v in R("style.dimvars").items():
        s += [k, str(v)]
    s += ["DIMTXSTY", sty]
    s += ['(if (not (tblsearch "LTYPE" "HIDDEN")) (command "_.-LINETYPE" "_L" "HIDDEN" (if (findfile "acadiso.lin") "acadiso.lin" "acad.lin") ""))']
    for n, c in layers.items():
        s += ["-LAYER", "M", n, "C", str(c), n] + (["L", "HIDDEN", n] if n in hidden else []) + [""]
    for L, a, b, c, e in G["rects"]:
        s += ["CLAYER", L, "RECTANG", f((a, b)), f((c, e))]
    for L, pts, cl in G["plines"]:
        s += ["CLAYER", L, "PLINE"] + [f(p) for p in pts] + (["C"] if cl else [""])
    for L, p, q in G["lines"]:
        s += ["CLAYER", L, "CELTSCALE", lts if L in hidden else "1", "LINE", f(p), f(q), ""]
    s += ["CELTSCALE", "1"]
    for L, c, r, a1, a2 in G["arcs"]:
        pt = lambda a: (c[0] + r * math.cos(math.radians(a)), c[1] + r * math.sin(math.radians(a)))
        s += ["CLAYER", L, "CELTSCALE", lts if L in hidden else "1", "ARC", "C", f(c), f(pt(a1)), f(pt(a2))]
    s += ["CELTSCALE", "1"]
    s += ["ZOOM", "E", "CLAYER", "A-WALL"]
    for a, b, c, e in G["hatch"]:
        s += ["-HATCH", "P", hp["pattern"], str(hp["scale"]), "0", f(((a + c) / 2, (b + e) / 2)), ""]
    s += ["CLAYER", "DIM"]
    for p, q, loc, t in G["dims"]:
        s += ["DIMLINEAR", f(p), f(q), "V" if p[0] == q[0] else "H"] + (["T", t] if t else []) + [f(loc)]
    s += ["CLAYER", "TEXT"]
    for pt, h, t in G["texts"]:
        s += ["-TEXT", "S", sty, "J", "MC", f(pt), str(h), "0", t]
    s += ["CLAYER", "0", "ZOOM", "E", "_.UNDO", "_END", ""]
    open(path, "w", encoding="cp949", newline="\r\n").write("\n".join(s) + "\n")
