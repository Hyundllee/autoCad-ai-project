"""도면 만들기.

    python build.py                                  # projects/sample.json → out/
    python build.py projects/sample.json -o out --name wardrobe_master
    python build.py --rules config/my_rules.json     # 다른 작도 규칙으로

출력: <name>.scr (오토캐드 UPD용), <name>.dxf, <name>_preview.png, <name>.json (플러그인용)
"""
import argparse
import json
from pathlib import Path

from drawing_engine import Rules, build_project, load_json
from drawing_engine.exporters import write_dxf, write_scr, write_json

HERE = Path(__file__).parent


def main():
    ap = argparse.ArgumentParser(description="가구 도면 엔진")
    ap.add_argument("project", nargs="?", default=HERE / "projects/sample.json")
    ap.add_argument("--rules", default=HERE / "config/rules.json")
    ap.add_argument("-o", "--out", default=HERE / "out")
    ap.add_argument("--name", default="wardrobe_master")
    ap.add_argument("--no-preview", action="store_true")
    a = ap.parse_args()

    out = Path(a.out); out.mkdir(parents=True, exist_ok=True)
    rules = Rules.load(a.rules)
    d, info = build_project(rules, load_json(a.project))

    write_scr(d, out / f"{a.name}.scr")
    write_json(d, out / f"{a.name}.json", info)
    try:
        ok = write_dxf(d, out / f"{a.name}.dxf", None if a.no_preview else out / f"{a.name}_preview.png")
        print("DXF 검사:", "이상 없음" if ok else "오류 있음")
    except PermissionError:
        print("DXF가 오토캐드에서 열려 있어 덮어쓰지 못했습니다. SCR만 갱신했습니다.")
    for i in info:
        print(json.dumps(i, ensure_ascii=False))
    print(f"출력: {out.resolve()}")


if __name__ == "__main__":
    main()
