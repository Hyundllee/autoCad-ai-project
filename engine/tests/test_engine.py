"""엔진 기본 검사: python -m pytest tests  또는  python tests/test_engine.py"""
import copy, sys
from pathlib import Path
HERE = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(HERE))
from drawing_engine import Rules, build_project, load_json

RULES = load_json(HERE / "config/rules.json")
PROJECT = load_json(HERE / "projects/sample.json")


def build(rules=RULES, project=PROJECT):
    return build_project(Rules(rules), project)


def test_sample_values():
    _, (f1, f2) = build()
    assert (f1["lower"], f1["upper"]) == (1000, 1270)
    assert f2["cab_w"] == [974, 974, 975]
    assert f2["door_w"] == [487, 487, 487, 487, 487, 488]
    assert (f2["lower"], f2["upper"]) == (1140, 1135)


def test_heights_are_split_unit():
    _, info = build()
    for i in info:
        assert i["lower"] % 5 == 0 and i["upper"] % 5 == 0


def test_rule_change_is_applied():
    r = copy.deepcopy(RULES); r["clearance"]["carcass_floor"] = 80
    _, (f1, f2) = build(rules=r)
    assert f1["lower"] + f1["upper"] == 2330 - 80
    assert f2["lower"] + f2["upper"] == 2335 - 80


def test_remainder_first():
    r = copy.deepcopy(RULES); r["rounding"]["eq_remainder"] = "first"
    _, (_, f2) = build(rules=r)
    assert f2["cab_w"] == [975, 974, 974]


def test_unknown_type():
    p = {"furniture": [{"id": "x", "type": "없는종류"}]}
    try:
        build(project=p); assert False
    except ValueError as e:
        assert "알 수 없는 가구 종류" in str(e)


if __name__ == "__main__":
    for k, f in list(globals().items()):
        if k.startswith("test_"):
            f(); print("통과:", k)
