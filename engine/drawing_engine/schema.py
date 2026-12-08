"""가구 입력 형식: 입력값 정의, 검증(한글 오류), 기본값 채우기, AI 도구용 JSON Schema 생성.

가구 모듈은 PARAMS를 이렇게 정의한다:
    PARAMS = {
        "wall_w": P("int", "벽 사이 폭", unit="mm", min=300, max=6000),
        "head_h": P("int", "머릿장 내부 높이", unit="mm", default=250, min=0, max=600),
        "drawer": P("object", "서랍", required=False, fields={...}),
    }
"""
import copy

COMMON = {}   # 모든 가구 공통 필드 (id, type)는 아래 validate에서 처리


def P(type_, label, unit=None, default=None, min=None, max=None, required=None, fields=None,
      items=None, enum=None, example=None, note=None):
    """입력값 하나의 정의."""
    return dict(type=type_, label=label, unit=unit, default=default, min=min, max=max,
                required=(default is None) if required is None else required,
                fields=fields, items=items, enum=enum, example=example, note=note)


class SpecError(ValueError):
    def __init__(self, errors):
        self.errors = errors
        super().__init__("입력값 오류:\n- " + "\n- ".join(errors))


_PY = {"int": int, "number": (int, float), "string": str, "bool": bool, "object": dict, "array": list}
_KO = {"int": "정수", "number": "숫자", "string": "문자", "bool": "참/거짓", "object": "묶음", "array": "목록"}


def _check(value, p, path, errors):
    t = p["type"]
    if t == "int" and isinstance(value, float) and value.is_integer():
        value = int(value)
    if isinstance(value, bool) and t in ("int", "number"):
        errors.append(f"{path}({p['label']}): {_KO[t]}여야 합니다 (입력: {value!r})"); return value
    if not isinstance(value, _PY[t]):
        errors.append(f"{path}({p['label']}): {_KO[t]}여야 합니다 (입력: {value!r})"); return value
    if p.get("enum") and value not in p["enum"]:
        errors.append(f"{path}({p['label']}): {', '.join(map(str, p['enum']))} 중 하나여야 합니다 (입력: {value!r})")
    if t in ("int", "number"):
        u = p.get("unit") or ""
        if p.get("min") is not None and value < p["min"]:
            errors.append(f"{path}({p['label']}): {p['min']}{u} 이상이어야 합니다 (입력: {value}{u})")
        if p.get("max") is not None and value > p["max"]:
            errors.append(f"{path}({p['label']}): {p['max']}{u} 이하여야 합니다 (입력: {value}{u})")
    if t == "object" and p.get("fields"):
        value = _fill(value, p["fields"], path, errors)
    if t == "array" and p.get("items"):
        value = [_check(v, p["items"], f"{path}[{i}]", errors) for i, v in enumerate(value)]
    return value


def _fill(spec, params, path, errors):
    out = dict(spec)
    for k, p in params.items():
        where = f"{path}.{k}" if path else k
        if k not in spec or spec[k] is None:
            if p["required"]:
                errors.append(f"{where}({p['label']}): 꼭 입력해야 합니다")
            elif p["default"] is not None:
                out[k] = copy.deepcopy(p["default"])
            continue
        out[k] = _check(spec[k], p, where, errors)
    unknown = [k for k in spec if k not in params and not k.startswith("_") and k not in ("id", "type")]
    for k in unknown:
        errors.append(f"{(path + '.') if path else ''}{k}: 알 수 없는 항목입니다 (가능: {', '.join(params)})")
    return out


def validate(spec, module):
    """가구 사양을 검사하고 기본값을 채운 새 사양을 돌려준다. 문제가 있으면 SpecError."""
    errors = []
    sid = spec.get("id") or "(id 없음)"
    out = _fill(spec, module.PARAMS, "", errors)
    if hasattr(module, "check"):
        errors += module.check(out) if not errors else []
    if errors:
        raise SpecError([f"[{sid}] {e}" for e in errors])
    return out


# ---------- AI 도구용 JSON Schema ----------
_JS = {"int": "integer", "number": "number", "string": "string", "bool": "boolean", "object": "object", "array": "array"}


def _js(p):
    s = {"type": _JS[p["type"]]}
    desc = p["label"] + (f" ({p['unit']})" if p.get("unit") else "")
    if p.get("note"): desc += f". {p['note']}"
    s["description"] = desc
    for a, b in (("min", "minimum"), ("max", "maximum"), ("default", "default"), ("enum", "enum")):
        if p.get(a) is not None: s[b] = p[a]
    if p["type"] == "object" and p.get("fields"):
        s["properties"] = {k: _js(v) for k, v in p["fields"].items()}
        s["required"] = [k for k, v in p["fields"].items() if v["required"]]
    if p["type"] == "array" and p.get("items"):
        s["items"] = _js(p["items"])
    return s


def json_schema(type_name, module):
    props = {"id": {"type": "string", "description": "가구 이름 (예: 가구1, 안방 붙박이장)"},
             "type": {"type": "string", "const": type_name}}
    props.update({k: _js(p) for k, p in module.PARAMS.items()})
    return {"title": module.LABEL, "description": module.DESCRIPTION, "type": "object",
            "properties": props,
            "required": ["id", "type"] + [k for k, p in module.PARAMS.items() if p["required"]]}


def markdown_table(module):
    rows = ["| 항목 | 설명 | 단위 | 필수 | 기본값 | 범위 |", "|---|---|---|---|---|---|"]

    def add(k, p, pre=""):
        rng = "" if p.get("min") is None and p.get("max") is None else f"{p.get('min', '')} ~ {p.get('max', '')}"
        desc = p["label"] + (f" — {p['note']}" if p.get("note") else "")
        rows.append(f"| `{pre}{k}` | {desc} | {p.get('unit') or ''} | {'예' if p['required'] else ''} | "
                    f"{'' if p.get('default') is None else p['default']} | {rng} |")
        for fk, fp in (p.get("fields") or {}).items():
            add(fk, fp, pre + k + ".")
    for k, p in module.PARAMS.items():
        add(k, p)
    return "\n".join(rows)
