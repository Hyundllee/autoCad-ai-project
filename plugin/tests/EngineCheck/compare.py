import json, sys, math
import os; ROOT=os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "engine"))
from drawing_engine import Rules, build_project, load_json
proj = sys.argv[1]
res = build_project(Rules.load(os.path.join(ROOT, "engine", "config", "rules.json")), load_json(proj))
G = res.drawing.G
py = {
 "rects": [[L,a,b,c,e] for L,a,b,c,e in G["rects"]],
 "lines": [[L,p[0],p[1],q[0],q[1]] for L,p,q in G["lines"]],
 "plines": [[L,cl,[list(p) for p in pts]] for L,pts,cl in G["plines"]],
 "arcs": [[L,c[0],c[1],r,a1,a2] for L,c,r,a1,a2 in G["arcs"]],
 "hatches": [[a,b,c,e] for a,b,c,e in G["hatch"]],
 "dims": [[p[0],p[1],q[0],q[1],l[0],l[1],t] for p,q,l,t in G["dims"]],
 "texts": [[pt[0],pt[1],h,s] for pt,h,s in G["texts"]],
}
cs = json.load(open(sys.argv[2]))
def same(a,b):
    if isinstance(a,(int,float)) and isinstance(b,(int,float)) and not isinstance(a,bool): return math.isclose(a,b,abs_tol=1e-6)
    if isinstance(a,list) and isinstance(b,list): return len(a)==len(b) and all(same(x,y) for x,y in zip(a,b))
    if isinstance(a,dict) and isinstance(b,dict): return a.keys()==b.keys() and all(same(a[k],b[k]) for k in a)
    return a==b
ok=True
for k in py:
    a,b=py[k],cs["entities"][k]
    if len(a)!=len(b): print(k,"개수 다름",len(a),len(b)); ok=False; continue
    bad=[i for i,(x,y) in enumerate(zip(a,b)) if not same(x,y)]
    print(f"{k:8s} {len(a):4d}개", "일치" if not bad else f"다름 {len(bad)}개, 첫 번째: {a[bad[0]]} vs {b[bad[0]]}")
    ok &= not bad
pc=[p.to_dict() for p in res.parts]
print("재단표", "일치" if same(pc, cs["cutlist"]) else f"다름\n{pc}\n{cs['cutlist']}"); ok &= same(pc, cs["cutlist"])
print("info  ", "일치" if same(res.info, cs["info"]) else f"다름\n{res.info}\n{cs['info']}"); ok &= same(res.info, cs["info"])
from drawing_engine.cutlist import to_markdown
mdp = to_markdown(res.parts, "재단표 — "+load_json(proj).get("name",""))
mdc = open(sys.argv[2]+".md",encoding="utf-8").read()
print("재단표MD", "일치" if mdp.strip()==mdc.strip() else "다름"); ok &= mdp.strip()==mdc.strip()
if mdp.strip()!=mdc.strip():
    import difflib; print("\n".join(list(difflib.unified_diff(mdp.splitlines(), mdc.splitlines(), lineterm=""))[:20]))
print("전체:", "완전히 같음 ✅" if ok else "차이 있음 ❌")
