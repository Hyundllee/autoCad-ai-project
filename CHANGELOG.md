# 변경 기록

## 2026-12-09 — 2단계 코드 완료: 오토캐드 플러그인 (AutoCAD 2023~2027)

**한 일**
- C# 플러그인 `plugin/AiCad.Plugin` — 한 번 빌드로 세 가지 DLL
  - 2023·2024 → .NET Framework 4.8 / 2025·2026 → .NET 8 / 2027 → .NET 10
- 명령어: `AIDRAW`(파일 골라 그리기), `AIREDRAW`(마지막 파일 다시 그리기), `AICLEAR`(AI 객체 지우기), `AIINFO`
- AI가 그린 객체에만 표시(XData `AICAD`)를 붙여서, 다시 그릴 때 **그 객체만** 지움 → 같은 레이어에 사용자가 그린 선은 안전
  (이전 SCR 방식은 관리 레이어 전체를 지웠음)
- 한 번 그리기 = Undo 한 번, 오류 시 아무것도 바꾸지 않음
- 전용 치수 스타일 `AI-DIM` 사용 (도면의 Standard 스타일을 바꾸지 않음), DIMLFAC 1 강제
- 자동 로드 번들(`PackageContents.xml`) + 빌드·설치 스크립트(`build-bundle.ps1 -Install`)
- 엔진 JSON 형식 v2: `format`, `name`, `style`(레이어 색, 점선 레이어, 글꼴, 치수 변수, 해치) 추가 → [docs/drawing-json.md](docs/drawing-json.md)

**검증 (클라우드 작업 환경)**
- 플러그인 코드 C# 7.3(.NET Framework 4.8 수준) 컴파일 확인 (대체 API 타입으로 점검)
- 엔진 JSON 읽기: 객체 277개 전부, 한글 문자, 치수 지정 문자, 잘못된 파일 오류 메시지 확인
- 엔진 자동 검사 9개 통과, 도면 내용 변화 없음

**PC에서 확인할 것**
- .NET 10 SDK 설치 → `plugin\build-bundle.ps1 -Install` → AutoCAD 2027에서 `AIDRAW`
- `UPD`로 그린 도면과 같은지 비교 (치수 크기·색, 점선, 해치, 한글)

**다음 (3단계)**
- 오토캐드 안 AI 채팅 패널 (WebView2) + AI 도구 호출

## 2026-12-08 — 1단계 완료: 입력 형식 · 재단표

**한 일**
- 가구 입력 형식 정의 (`schema.py`): 항목마다 설명·단위·필수 여부·기본값·범위
  - 잘못된 입력은 한글 오류로 한꺼번에 알려줌 (예: `[가구2] wall_w(벽 사이 폭): 400mm 이상이어야 합니다`)
  - 통 번호가 통 수를 넘는 등 여러 값을 함께 보는 검사
  - 빠진 값은 기본값으로 채움 (머릿장 250, 이동선반 3개, 벽 여유 0 등)
- AI 도구용 JSON Schema 자동 생성 (`engine/schemas/*.json`) → 3단계에서 AI 도구 정의로 그대로 사용
- 입력 형식 문서 자동 생성 (`docs/input-format.md`)
- 재단표 출력 (`cutlist.py`): 판재(부재·두께·가로·세로·수량) + 철물(옷봉·경첩·손잡이·레일)
  - CSV(엑셀용), MD, JSON 세 가지 형식
  - 도면과 같은 치수 계산(`calc`)을 공유해서 도면과 재단표가 어긋나지 않음
- 붙박이장에 `depth`(몸통 깊이) 입력 추가 (선택). 없으면 재단표에 `?` 표시
- `build.py --check`, `--schemas` 옵션
- 자동 검사 9개로 확대

**검증**
- 도면 출력(SCR)은 0단계와 바이트 단위로 같음 (기능만 추가, 도면 변화 없음)
- 가구2 재단표 수동 계산과 일치: 측판 355×1140 6장, 이동선반 938/939 폭 총 18장 등

**확인이 필요한 것**
- 가구1(붙박이장) 몸통 깊이 — 입력되면 재단표의 `?`가 채워짐
- 재단표 가정: 이동선반 깊이 = 몸통 깊이, 뒷판 미포함, 마감재 두께 미정 → [docs/cutlist.md](docs/cutlist.md)

**다음 (2단계)**
- C# 오토캐드 플러그인: `out/*.json`을 읽어 도면 그리기 (Windows + AutoCAD 필요)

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
