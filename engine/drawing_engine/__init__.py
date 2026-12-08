"""가구 도면 엔진.

사용법:
    from drawing_engine import Rules, build_project
    rules = Rules.load("config/rules.json")
    drawing, info = build_project(rules, load_json("projects/sample.json"))
"""
from .core import Rules, Drawing, load_json
from .furniture import TYPES


def build_project(rules, project):
    """프로젝트(가구 목록)를 한 도면에 위에서 아래로 배치해서 그린다."""
    d = Drawing(rules)
    gap = rules("layout.furniture_spacing_y")
    info = []
    for i, spec in enumerate(project["furniture"]):
        if spec["type"] not in TYPES:
            raise ValueError(f"알 수 없는 가구 종류: {spec['type']} (등록된 종류: {', '.join(TYPES)})")
        info.append(TYPES[spec["type"]](d, spec, oy=-i * gap))
    return d, info
