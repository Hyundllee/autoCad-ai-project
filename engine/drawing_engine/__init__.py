"""가구 도면 엔진.

사용법:
    from drawing_engine import Rules, build_project, load_json
    rules = Rules.load("config/rules.json")
    result = build_project(rules, load_json("projects/sample.json"))
    result.drawing, result.info, result.parts, result.specs
"""
from dataclasses import dataclass, field
from .core import Rules, Drawing, load_json
from .furniture import MODULES, TYPES
from .schema import SpecError, validate


@dataclass
class Result:
    drawing: Drawing
    info: list = field(default_factory=list)
    parts: list = field(default_factory=list)
    specs: list = field(default_factory=list)

    # 예전 코드 호환: d, info = build_project(...)
    def __iter__(self):
        return iter((self.drawing, self.info))


def validate_project(project):
    """모든 가구 사양을 검사하고 기본값을 채운 목록을 돌려준다. 오류는 한꺼번에 모아서 SpecError."""
    errors, specs = [], []
    if not isinstance(project.get("furniture"), list) or not project["furniture"]:
        raise SpecError(["furniture: 가구 목록이 비어 있습니다"])
    ids = [s.get("id") for s in project["furniture"]]
    for dup in {i for i in ids if ids.count(i) > 1}:
        errors.append(f"id '{dup}'가 여러 번 쓰였습니다. 가구마다 다른 이름을 쓰세요")
    for i, spec in enumerate(project["furniture"]):
        t = spec.get("type")
        if t not in MODULES:
            errors.append(f"[{spec.get('id', i + 1)}] 알 수 없는 가구 종류: {t} (가능: {', '.join(MODULES)})"); continue
        if not spec.get("id"):
            errors.append(f"[{i + 1}번째 가구] id(가구 이름)를 입력해야 합니다"); continue
        try:
            specs.append(validate(spec, MODULES[t]))
        except SpecError as e:
            errors += e.errors
    if errors:
        raise SpecError(errors)
    return specs


def build_project(rules, project):
    """프로젝트(가구 목록)를 검사한 뒤 한 도면에 위에서 아래로 배치해서 그리고, 재단표도 만든다."""
    specs = validate_project(project)
    d = Drawing(rules)
    gap = rules("layout.furniture_spacing_y")
    res = Result(d, specs=specs)
    for i, spec in enumerate(specs):
        m = MODULES[spec["type"]]
        res.info.append(m.build(d, spec, oy=-i * gap))
        res.parts.append(m.parts(rules, spec))
    return res
