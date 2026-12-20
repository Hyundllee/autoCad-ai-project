# MOA CAD AI 도우미

오토캐드 기본 화면 옆에 붙는 가구 도면 AI 도우미.

<img src="docs/images/panel-chat.png" width="300" alt="MOA CAD AI 도우미 패널">
사용자는 본인 AI를 연결해서 말로 요청하고, 도면은 **도면 엔진의 규칙대로** 그려진다.

그릴 수 있는 가구: 붙박이장 · 여닫이장 · **주방 하부장 · 주방 상부장 · 키큰장·냉장고장 · 신발장 · 일반 수납장 · 범용 모듈형 가구** ([칸 목록 가구](docs/modular-furniture.md))

전체 계획: [docs/process.md](docs/process.md) · 변경 기록: [CHANGELOG.md](CHANGELOG.md) · **다른 PC에서 쓰기: [docs/install-other-pc.md](docs/install-other-pc.md)**

## 폴더 구조

| 폴더 | 내용 | 단계 |
|---|---|---|
| `engine/` | 도면 엔진 (Python). 가구 사양 검사 → 선·치수·문자 계산 → SCR / DXF / JSON / 재단표 | 0~1단계 ✅ |
| `plugin/` | 오토캐드 플러그인 (C#, AutoCAD 2023~2027): AI 채팅 패널, Claude·OpenAI 연결, 도면 엔진(C#) | 2단계 ✅ · 3단계 🔧 |
| `panel/` | (예정) 웹 기술 채팅 화면 — 3단계는 플러그인 안 WinForms 패널로 구현 | - |
| `server/` | 엔진 API, 로그인, 구독 결제 | 4단계 |
| `docs/` | 프로세스, 작도 규칙 문서 | - |

## 도면 엔진 빠른 시작

```bash
cd engine
pip install ezdxf matplotlib
python build.py                 # projects/sample.json → out/wardrobe_master.* (도면 + 재단표)
python build.py --check         # 입력값 검사만
python build.py --schemas       # 입력 형식 문서·AI 도구용 스키마 다시 만들기
python tests/test_engine.py     # 자동 검사
```

- 작도 규칙·스타일 바꾸기: `engine/config/rules.json`
- 가구 추가·수정: `engine/projects/sample.json` (입력 형식: [docs/input-format.md](docs/input-format.md))
- 재단표 표기·계산 방식: [docs/cutlist.md](docs/cutlist.md)
- 새 가구 종류 추가: `engine/drawing_engine/furniture/`에 파일(PARAMS, calc, build, parts)을 만들고 `__init__.py`의 `MODULES`에 등록

## 오토캐드에서 보기

- **AI 채팅 (3단계)**: `AICHAT` → [설정]에서 AI·API 키 → 말로 요청. 사용법: [plugin/README.md](plugin/README.md)
- **플러그인 직접 그리기 (2단계)**: `AIDRAW` → `engine\out\wardrobe_master.json`
- **스크립트 (이전 방식)**: `out/wardrobe_master.scr` + `UPD`

문서: [AI 어시스턴트 구조](docs/ai-assistant.md) · [도면 JSON 형식](docs/drawing-json.md) · [입력 형식](docs/input-format.md) · [재단표](docs/cutlist.md)
