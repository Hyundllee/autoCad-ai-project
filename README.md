# AutoCAD AI 어시스턴트 (가칭)

오토캐드 기본 화면 옆에 붙는 가구 도면 AI 어시스턴트.
사용자는 본인 AI를 연결해서 말로 요청하고, 도면은 **도면 엔진의 규칙대로** 그려진다.

전체 계획: [docs/process.md](docs/process.md) · 변경 기록: [CHANGELOG.md](CHANGELOG.md)

## 폴더 구조

| 폴더 | 내용 | 단계 |
|---|---|---|
| `engine/` | 도면 엔진 (Python). 가구 사양 → 선·치수·문자 계산 → SCR / DXF / JSON 출력 | 0~1단계 ✅ 진행 중 |
| `plugin/` | 오토캐드 플러그인 (C# .NET). JSON을 받아 도면에 그리기 | 2단계 |
| `panel/` | 오토캐드 안 채팅 패널 (WebView2 + HTML/JS) | 3단계 |
| `server/` | 엔진 API, 로그인, 구독 결제 | 4단계 |
| `docs/` | 프로세스, 작도 규칙 문서 | - |

## 도면 엔진 빠른 시작

```bash
cd engine
pip install ezdxf matplotlib
python build.py                 # projects/sample.json → out/wardrobe_master.*
python tests/test_engine.py     # 기본 검사
```

- 작도 규칙·스타일 바꾸기: `engine/config/rules.json`
- 가구 추가·수정: `engine/projects/sample.json`
- 새 가구 종류 추가: `engine/drawing_engine/furniture/`에 파일을 만들고 `__init__.py`의 `TYPES`에 등록

## 오토캐드에서 보기 (현재 방식)

1. `out/wardrobe_master.scr`을 오토캐드 작업 폴더로 복사
2. 오토캐드에서 `UPD` 입력 (UPD.lsp가 SCR 실행)
3. 2단계 플러그인이 완성되면 이 과정이 필요 없어진다
