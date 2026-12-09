# 변경 기록

## 2026-12-09 — 3단계 코드 완료: AI 채팅 패널 (Claude + OpenAI)

**한 일**
- **도면 엔진을 C#으로 이전** (`plugin/AiCad.Plugin/src/Engine`) — 사용자 PC에 Python 불필요
  - 작도 규칙(`rules.json`)은 DLL에 내장, `%APPDATA%\AiCadAssistant\rules.json`이 있으면 그것을 우선
  - 입력 검사·기본값·한글 오류, 붙박이장·여닫이장, 재단표 전부 이전
- **AI 연결 두 가지**: Claude(Messages API), OpenAI(Responses API — 최신 모델 도구 호출용). 설정에서 선택, 모델 이름 변경 가능
- **AI 도구 7개**: 가구 목록, 붙박이장·여닫이장 추가, 수정, 삭제, 재단표, 선택한 가구 확인
  - 복사본에 적용 → 검사·계산 통과 시에만 도면·목록 반영 (잘못된 값은 한글 오류를 AI에게 돌려줌)
- **채팅 패널** (`AICHAT`): 오른쪽 도킹, Enter 보내기, [설정]·[되돌리기]·[재단표]·[새 대화]·[중지]
- **API 키 암호화 저장** (Windows DPAPI)
- **가구 목록을 DWG 안에 저장** → 다시 열어도 이어서 수정, AutoCAD `U`와도 연동
- AI 객체마다 소유 가구 id 표시 → 도면에서 선택한 가구를 AI가 알아봄 ("이거 고쳐줘")
- 새 명령: `AICHAT`, `AIIMPORT`(가구 목록 불러오기), `AICUTLIST`(재단표 CSV·MD 저장)
- 검사 도구 저장소에 추가: `plugin/tests/run-checks.sh`
- 문서: [docs/ai-assistant.md](docs/ai-assistant.md)

**검증 (클라우드 작업 환경)**
- C# 엔진 = Python 엔진: 샘플 + 무작위 사양 25개 + 잘못된 입력 5종 전부 일치
- AI 연결: Claude·OpenAI 가짜 서버로 요청 형식·도구 호출 흐름·오류 안내 확인 (문제 0건)
- 플러그인 전체 .NET Framework 4.x 기준 컴파일 경고 0

**PC에서 확인할 것**
- `build-bundle.ps1` 다시 실행 → `NETLOAD`(R26) → `AICHAT` → [설정]에서 API 키 → 대화
- `AIIMPORT`로 sample.json 불러와서 "가구2 선반 4개로" 같은 수정 요청

**다음 (4단계)**
- 서버: 회원·구독 결제·라이선스, ChatGPT 로그인 연동 검토

## 2026-12-09 — 2단계 PC 확인: AutoCAD 2027에서 동작

- .NET 10 SDK로 PC 빌드 성공 (2023·2024 / 2025·2026 / 2027용 DLL 세 개)
- AutoCAD 2027: `NETLOAD` → `AIDRAW` → `wardrobe_master.json`으로 기존 작업 도면(가구1·가구2) 그리기 성공
- 남은 문제: 번들(`%APPDATA%\Autodesk\ApplicationPlugins`)이 시작 시 자동 로드되지 않음 → 원인 확인 중
- 할 일 추가: 판매 전 AutoCAD 2023·2024·2025·2026 실행 확인

## 2026-12-09 — 플러그인 빌드 오류 수정

- 증상: `NU1102 AutoCAD.NET.Core (= 25.0.0-V058)을 찾을 수 없습니다`
- 원인: NuGet 패키지 버전을 범위로 지정해서, 의존성이 깨진 `AutoCAD.NET 25.0.1`이 골라짐
- 수정: 버전 고정 — 2023·2024용 `24.2.0`, 2025·2026용 `25.0.1`, 2027용 `26.0.0`
- 참고: `25.0.2`는 2025의 .NET 10 업데이트용 패키지라 .NET 8 빌드에 쓸 수 없음 (`NU1202`)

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
