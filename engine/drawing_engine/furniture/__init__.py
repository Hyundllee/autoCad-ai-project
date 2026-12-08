"""가구 종류 등록부. 새 가구를 추가하면 여기에 등록한다.

가구 모듈은 다음을 가진다:
  LABEL, DESCRIPTION   이름과 설명 (AI 도구 설명에도 쓰임)
  PARAMS               입력값 정의 (schema.P)
  check(spec)          (선택) 여러 값을 함께 보는 검사 → 오류 문장 목록
  calc(R, spec)        치수 계산
  build(d, spec, oy)   도면 그리기
  parts(R, spec)       재단표
"""
from . import builtin_wardrobe, hinged_wardrobe

MODULES = {
    "builtin_wardrobe": builtin_wardrobe,   # 붙박이장
    "hinged_wardrobe": hinged_wardrobe,     # 여닫이장
}
TYPES = {k: m.build for k, m in MODULES.items()}
