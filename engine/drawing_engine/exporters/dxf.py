"""DXF 출력 + PNG 미리보기.
주의: ezdxf 기본 치수스타일(EZDXF)은 DIMLFAC 100이라 치수가 100배로 나온다 → 항상 Standard + DIMLFAC 1 사용.
"""
import ezdxf


def write_dxf(d, path, png=None, preview_font="NanumGothic.ttf"):
    R, G = d.R, d.G
    hidden = R("style.hidden_layers"); lts = R("style.hidden_ltscale")
    sty = R("style.text_style"); hp = R("style.hatch")
    doc = ezdxf.new("R2013", setup=["linetypes"]); doc.units = ezdxf.units.MM; msp = doc.modelspace()
    doc.styles.add(sty, font=R("style.font"))
    ds = doc.dimstyles.get("Standard"); ds.dxf.dimlfac = 1; ds.dxf.dimscale = 1
    for n, c in R("style.layers").items():
        doc.layers.add(n, color=c, linetype="HIDDEN" if n in hidden else "Continuous")
    for L, a, b, c, e in G["rects"]:
        msp.add_lwpolyline([(a, b), (c, b), (c, e), (a, e)], close=True, dxfattribs={"layer": L})
    for L, pts, cl in G["plines"]:
        msp.add_lwpolyline(pts, close=cl, dxfattribs={"layer": L})
    for L, c, r, a1, a2 in G["arcs"]:
        msp.add_arc(c, r, a1, a2, dxfattribs={"layer": L, "ltscale": lts if L in hidden else 1})
    for L, p, q in G["lines"]:
        msp.add_line(p, q, dxfattribs={"layer": L, "ltscale": lts if L in hidden else 1})
    for a, b, c, e in G["hatch"]:
        h = msp.add_hatch(color=hp["color"], dxfattribs={"layer": "A-WALL"}); h.set_pattern_fill(hp["pattern"], scale=hp["scale"])
        h.paths.add_polyline_path([(a, b), (c, b), (c, e), (a, e)])
    dv = R("style.dimvars"); k = dv["DIMSCALE"]
    # 모형 공간 실제 크기 = 치수변수 × DIMSCALE
    ov = {"dimtxt": dv["DIMTXT"] * k, "dimasz": dv["DIMASZ"] * k, "dimexo": dv["DIMEXO"] * k, "dimexe": dv["DIMEXE"] * k,
          "dimgap": dv["DIMGAP"] * k, "dimtad": dv["DIMTAD"], "dimtih": dv["DIMTIH"], "dimtoh": dv["DIMTOH"],
          "dimclrt": dv["DIMCLRT"], "dimclrd": dv["DIMCLRD"], "dimclre": dv["DIMCLRE"], "dimlfac": 1,
          "dimdec": dv["DIMDEC"], "dimzin": dv["DIMZIN"], "dimtxsty": sty}
    for p, q, loc, t in G["dims"]:
        kw = dict(base=loc, p1=p, p2=q, angle=90 if p[0] == q[0] else 0, dimstyle="Standard", override=ov,
                  dxfattribs={"layer": "DIM"})
        if t:
            kw["text"] = t
        msp.add_linear_dim(**kw).render()
    for pt, h, s in G["texts"]:
        msp.add_text(s, height=h, dxfattribs={"layer": "TEXT", "style": sty}).set_placement(
            pt, align=ezdxf.enums.TextEntityAlignment.MIDDLE_CENTER)
    doc.saveas(path)
    if png:
        _preview(doc, msp, png, sty, preview_font)
    return not ezdxf.readfile(path).audit().has_errors


def _preview(doc, msp, png, sty, font):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    from ezdxf.addons.drawing import RenderContext, Frontend
    from ezdxf.addons.drawing.matplotlib import MatplotlibBackend
    doc.styles.get(sty).dxf.font = font          # 미리보기용 한글 폰트
    bg = "#212830"
    fig = plt.figure(figsize=(22, 20)); ax = fig.add_axes([0, 0, 1, 1]); ax.set_facecolor(bg); fig.patch.set_facecolor(bg)
    Frontend(RenderContext(doc), MatplotlibBackend(ax)).draw_layout(msp, finalize=True)
    ax.set_aspect("equal"); ax.autoscale(); fig.set_size_inches(26, 20)
    fig.savefig(png, dpi=80, facecolor=bg); plt.close(fig)
