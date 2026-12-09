"""도면 만들기.

    python build.py                                  # projects/sample.json → out/
    python build.py projects/sample.json -o out --name wardrobe_master
    python build.py --rules config/my_rules.json     # 다른 작도 규칙으로
    python build.py --check                          # 입력값 검사만
    python build.py --schemas                        # 입력 형식 문서·JSON Schema 다시 만들기

출력: <name>.scr (오토캐드 UPD용), <name>.dxf, <name>_preview.png, <name>.json (플러그인용),
      <name>_cutlist.csv / .md (재단표)
"""
import argparse
import json
import sys
from pathlib import Path

from drawing_engine import Rules, build_project, load_json, validate_project, SpecError, MODULES
from drawing_engine.exporters import write_dxf, write_scr, write_json
from drawing_engine.cutlist import write_csv, write_markdown
from drawing_engine.schema import json_schema, markdown_table

HERE = Path(__file__).parent


def make_schemas():
    out = HERE / "schemas"; out.mkdir(exist_ok=True)
    doc = ["# 가구 입력 형식", "",
           "가구 사양은 `engine/projects/*.json`의 `furniture` 목록에 넣는다. 모든 가구는 `id`(이름)와 `type`(종류)이 필요하다.",
           "이 문서는 `python build.py --schemas`로 자동 생성된다. AI 도구 정의는 `engine/schemas/*.json`.", ""]
    for name, m in MODULES.items():
        (out / f"{name}.json").write_text(json.dumps(json_schema(name, m), ensure_ascii=False, indent=2), encoding="utf-8")
        ex = {"id": "예시", "type": name}
        ex.update({k: p["example"] for k, p in m.PARAMS.items() if p.get("example") is not None})
        doc += [f"## {m.LABEL} — `{name}`", "", m.DESCRIPTION, "", markdown_table(m), "",
                "최소 입력 예:", "", "```json", json.dumps(ex, ensure_ascii=False, indent=2), "```", ""]
    (HERE.parent / "docs/input-format.md").write_text("\n".join(doc), encoding="utf-8")
    print(f"스키마 {len(MODULES)}개, docs/input-format.md 생성")


def main():
    ap = argparse.ArgumentParser(description="가구 도면 엔진")
    ap.add_argument("project", nargs="?", default=HERE / "projects/sample.json")
    ap.add_argument("--rules", default=HERE / "config/rules.json")
    ap.add_argument("-o", "--out", default=HERE / "out")
    ap.add_argument("--name", default="wardrobe_master")
    ap.add_argument("--no-preview", action="store_true")
    ap.add_argument("--check", action="store_true", help="입력값 검사만")
    ap.add_argument("--schemas", action="store_true", help="입력 형식 문서·스키마 생성")
    a = ap.parse_args()

    if a.schemas:
        return make_schemas()
    project = load_json(a.project)
    try:
        if a.check:
            specs = validate_project(project)
            print(f"입력값 이상 없음 (가구 {len(specs)}개)"); return
        res = build_project(Rules.load(a.rules), project)
    except SpecError as e:
        print(e); sys.exit(1)

    out = Path(a.out); out.mkdir(parents=True, exist_ok=True)
    d = res.drawing
    write_scr(d, out / f"{a.name}.scr")
    write_json(d, out / f"{a.name}.json", res.info, res.parts, project.get("name", a.name))
    write_csv(res.parts, out / f"{a.name}_cutlist.csv")
    write_markdown(res.parts, out / f"{a.name}_cutlist.md", f"재단표 — {project.get('name', a.name)}")
    try:
        ok = write_dxf(d, out / f"{a.name}.dxf", None if a.no_preview else out / f"{a.name}_preview.png")
        print("DXF 검사:", "이상 없음" if ok else "오류 있음")
    except PermissionError:
        print("DXF가 오토캐드에서 열려 있어 덮어쓰지 못했습니다. SCR만 갱신했습니다.")
    for i in res.info:
        print(json.dumps(i, ensure_ascii=False))
    if any(p.missing for p in res.parts):
        print("⚠ 재단표에 입력되지 않은 값(?)이 있습니다:", ", ".join(p.id for p in res.parts if p.missing))
    print(f"출력: {out.resolve()}")


if __name__ == "__main__":
    main()
