# 변경 기록

## 2026-12-08 — 0단계 완료: 저장소 구조 · 작도 규칙 분리

**한 일**
- 저장소 구조 생성: `engine/`, `plugin/`, `panel/`, `server/`, `docs/`
- 기존 `wardrobe_generator.py`를 도면 엔진(`engine/drawing_engine/`)으로 재구성
- 작도 규칙·도면 스타일을 `engine/config/rules.json`으로 분리
  (판 두께, 바닥·천장 띄움, 0/5 단위 분절, EQ 나머지 몰기, 서랍 손공간, 옷봉, 손잡이, 레이어·색상, 치수 변수)
- 가구 사양을 `engine/projects/sample.json`으로 분리 (가구1 붙박이장, 가구2 여닫이장)
- 가구 종류별 모듈 분리: `builtin_wardrobe.py`, `hinged_wardrobe.py`
- 출력기 분리: SCR(UPD용), DXF + 미리보기, JSON(플러그인용 초안)
- 자동 검사 `engine/tests/test_engine.py` 5개

**검증**
- 기존 생성기와 SCR 출력이 바이트 단위로 완전히 같음
- 규칙 변경(몸통 띄움 80, EQ 나머지 첫 칸) 시 도면에 반영됨

**다음 (1단계)**
- 가구 입력 형식 정리, 재단표(판재 목록) 출력 추가
