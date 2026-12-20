"""엔진 기본 검사: python -m pytest tests  또는  python tests/test_engine.py"""
import copy, sys
from pathlib import Path
HERE = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(HERE))
from drawing_engine import Rules, build_project, load_json, SpecError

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
    except SpecError as e:
        assert "알 수 없는 가구 종류" in str(e)


def bad(spec_changes, expect):
    p = copy.deepcopy(PROJECT); p["furniture"][1].update(spec_changes)
    try:
        build(project=p); assert False, "오류가 나야 함"
    except SpecError as e:
        assert expect in str(e), str(e)


def test_validation_messages():
    bad({"wall_w": 100}, "400mm 이상")
    bad({"cabinets": "3"}, "정수여야")
    bad({"depth": None}, "꼭 입력해야")
    bad({"color": "white"}, "알 수 없는 항목")


def test_cross_check_and_defaults():
    p = copy.deepcopy(PROJECT); p["furniture"][0]["drawer"]["cabinet"] = 5
    try:
        build(project=p); assert False
    except SpecError as e:
        assert "통 번호는 1~2" in str(e)
    p = copy.deepcopy(PROJECT); del p["furniture"][1]["shelves_per_section"]
    res = build_project(Rules(RULES), p)
    assert res.specs[1]["shelves_per_section"] == 3   # 기본값


def find(parts, name, a=None):
    return [r for r in parts.rows if r["name"] == name and (a is None or r["a"] == a)]


def test_cutlist_hinged():
    res = build_project(Rules(RULES), PROJECT)
    p = res.parts[1]
    assert sum(r["qty"] for r in find(p, "도어")) == 6
    assert find(p, "도어", 488)[0]["qty"] == 1
    side = find(p, "하부장 측판")[0]
    assert (side["a"], side["b"], side["qty"]) == (355, 1140, 6)       # 몸통 깊이 375-20
    assert {r["a"] for r in find(p, "이동선반")} == {938, 939}         # 통 안쪽 폭 974-36, 975-36
    assert sum(r["qty"] for r in find(p, "이동선반")) == 18
    assert not p.missing


def test_cutlist_builtin_depth():
    res = build_project(Rules(RULES), PROJECT)
    assert res.parts[0].missing                                         # 깊이 없음 → '?'
    p = copy.deepcopy(PROJECT); p["furniture"][0]["depth"] = 580
    res = build_project(Rules(RULES), p)
    b = res.parts[0]
    assert not b.missing
    assert find(b, "서랍 도어")[0]["a"] == 784
    assert find(b, "상부장 측판")[0]["b"] == 1270


if __name__ == "__main__":
    for k, f in list(globals().items()):
        if k.startswith("test_"):
            f(); print("통과:", k)


def _builtin(w=2400, cabinets=3, doors=6):
    return {"furniture": [{"id": "a", "type": "builtin_wardrobe", "wall_w": w, "wall_h": 2340,
                           "depth": 600, "cabinets": cabinets, "doors": doors}]}


def test_width_split_unit_5():
    res = build(project=_builtin())
    doors = [r[3] - r[1] for r in res.drawing.G["rects"] if r[0] == "DOOR"]
    assert len(doors) == 6 and all(w % 5 == 0 for w in doors) and sum(doors) == 2360
    assert max(doors) - min(doors) <= 5
    assert all(w % 5 == 0 for w in res.info[0]["cab_w"])


def test_width_split_unit_off_and_residue():
    r = copy.deepcopy(RULES); r["rounding"]["width_split_unit"] = 0
    assert abs(build(rules=r, project=_builtin()).info[0]["door_w"] - 393.333333) < 1e-3
    # 5로 안 나누어떨어지는 폭: 나머지는 마지막 칸에
    info = build(project=_builtin(w=2403)).info[0]
    assert sum(info["door_w"]) == 2363 and info["door_w"][-1] % 5 == 3


def test_filler_to_floor():
    res = build(project=_builtin())
    fill = [r for r in res.drawing.G["rects"] if r[0] == "FILLER"]
    assert [f[2] for f in fill] == [20, 20, 0, 0]          # 정면도: 도어 높이, 내부도: 바닥까지
    r = copy.deepcopy(RULES); r["filler"]["interior_to_floor"] = 0; r["filler"]["front_to_floor"] = 1
    fill = [f for f in build(rules=r, project=_builtin()).drawing.G["rects"] if f[0] == "FILLER"]
    assert [f[2] for f in fill] == [0, 0, 20, 20]


def test_eq_width_unit_for_hinged():
    r = copy.deepcopy(RULES); r["rounding"]["eq_width_unit"] = 5
    _, (_, f2) = build(rules=r)
    assert sum(f2["cab_w"]) == 2923 and all(w % 5 == 0 for w in f2["cab_w"][:-1])
