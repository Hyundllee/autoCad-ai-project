# MOA CAD AI 도우미 — 오토캐드 플러그인 (2~3단계)

<img src="../docs/images/panel-welcome.png" width="260"> <img src="../docs/images/panel-chat.png" width="260">

AutoCAD 오른쪽에 붙는 **MOA CAD AI 도우미 패널**에서 말로 요청하면 가구 도면을 그리고 고치는 플러그인.
도면 엔진(치수 계산·작도 규칙)이 플러그인 안(C#)에 들어 있어서 Python 없이 동작한다.
구조와 원리: [docs/ai-assistant.md](../docs/ai-assistant.md)

## 지원 버전

| AutoCAD | .NET | 번들 폴더 |
|---|---|---|
| 2023, 2024 | .NET Framework 4.8 | `Contents/R24` |
| 2025, 2026 | .NET 8 | `Contents/R25` |
| 2027 | .NET 10 | `Contents/R26` |

한 번 빌드하면 세 가지 DLL이 나오고, AutoCAD가 시작할 때 자기 버전에 맞는 것만 로드한다.

## 명령어

| 명령 | 하는 일 |
|---|---|
| `AICHAT` | **MOA CAD AI 도우미 패널 열기/닫기** |
| `AIIMPORT` | 가구 목록 JSON(`engine/projects/*.json`)을 이 도면으로 불러와 그리기 → 이어서 AI로 수정 |
| `AICUTLIST` | 이 도면 가구들의 재단표를 CSV(엑셀)·MD로 저장 |
| `AIDRAW` | 엔진이 만든 도면 JSON(`engine/out/*.json`)을 그리기 (개발용) |
| `AIREDRAW` | 마지막 도면 JSON 다시 그리기 (개발용) |
| `AICLEAR` | AI가 그린 객체만 지우기 |
| `AIINFO` | 플러그인 버전, AI 설정, 이 도면의 AI 가구 수, 작도 규칙 파일 |

## AI 채팅 사용법

1. `AICHAT` → 오른쪽에 패널이 열린다
2. 처음 한 번 **[⚙ 설정]** → AI 카드 선택 → API 키 붙여넣기 → **[연결 테스트]** → 저장
   - **Claude 구독(개인용)**: API 키 대신 내 Claude 요금제로 쓰기. PC에 Claude Code를 설치하고 PowerShell에서 `claude`를 한 번 실행해 로그인 → 설정에서 [Claude 구독] 카드 → [연결 테스트] → 저장. 판매·배포 버전에는 넣지 않음 ([자세히](../docs/ai-assistant.md#claude-구독-개인용-040))
   <img src="../docs/images/settings.png" width="300">
3. 기존 가구가 있으면 `AIIMPORT` → `engine\projects\sample.json` (가구1·가구2)
4. 패널에 요청을 쓰고 Enter (줄바꿈은 Shift+Enter)
   - "벽 사이 2928, 높이 2345, 깊이 375에 3통 여닫이장 그려줘"
   - "가구2 이동선반 장마다 4개로 바꿔줘"
   - "가구1 깊이는 580이야" → 재단표의 `?`가 채워진다
   - (도면에서 가구를 선택한 뒤) "이거 통 3개로 바꿔줘"
   - "재단표 보여줘"
   - (도면에서 선반 하나를 선택한 뒤) "이거 뭐야?" → "가구2 2번 통 하부장 선반 1"처럼 부분까지 알아봄
   - "Drawing2라는 이름으로 새 도면 만들고 가구1 옮겨줘"
   - "앞으로 손잡이 센터는 1000으로 기억해" / "기억한 것 2번 지워줘"
   - (직접 그린 셔츠를 선택한 뒤) "이 셔츠 모양 기억해" → 다음부터 의류를 이 모양으로
   - **🎤 말하기**: 누르고 말하면 입력창에 글자가 들어옴 (Windows 음성 입력 Win+H)
   - **👂 동구리**: 켜 두고, 마우스를 선반 위에 둔 채 "동구리, 여기 선반 하나 더 넣어줘" → 마우스 아래 부분을 '여기'로 알아듣고 자동 전송 (Windows '온라인 음성 인식' 켜야 함)
5. 마음에 안 들면 **[↶ 되돌리기]** (AI 요청 하나 단위) 또는 AutoCAD `U`
6. **[▦ 재단표]**: 표로 보고 엑셀(CSV) 저장·복사 (AI를 부르지 않아 요금 없음)
7. **[＋ 새 대화]**: 대화만 지우고 도면·가구 목록은 그대로

패널 구성: 상태 줄(초록 = 준비됨, 주황 = API 키 없음, 파랑 = 작업 중), 남은 사용량 줄(누르면 사용량 페이지), 처음 화면의 예시 요청 버튼, 입력창 위 빠른 요청 버튼(가구 목록·선택한 가구 수정·깊이 입력), 말풍선 오른쪽 클릭 → 복사

- 가구 목록은 **DWG 안에 저장**된다. 도면을 저장하고 나중에 열어도 이어서 고칠 수 있다
- 작도 규칙을 바꾸려면 `engine\config\rules.json`을 `%APPDATA%\AiCadAssistant\rules.json`으로 복사해서 고친다 (없으면 기본 규칙)
- AI 요금은 각 회사 계정으로 청구된다. 요청 한 번에 보통 수십 원 수준 (모델·대화 길이에 따라 다름)

- **사용자가 직접 그린 객체는 건드리지 않는다.** AI가 만든 객체에만 표시(XData `AICAD`)를 붙여서 구분한다. 같은 레이어에 직접 그린 선도 안전하다.
- 한 번 그리기 = 되돌리기 한 번. `U` 또는 `Ctrl+Z` 한 번이면 그리기 전으로 돌아간다.
- 그리다가 오류가 나면 아무것도 바꾸지 않고 멈춘다.
- 치수는 전용 치수 스타일 `AI-DIM`을 만들어 쓴다. 도면의 `Standard` 스타일은 바꾸지 않는다.

## 빌드와 설치 (Windows)

> 다른 PC에서 처음부터 설치하는 순서(소스 받기 → .NET SDK → 빌드 → NETLOAD → AI 연결 → 기억 옮기기)는 [다른 PC에서 쓰는 방법](../docs/install-other-pc.md)에 정리돼 있어요.

### 처음 한 번: .NET 10 SDK 설치
- https://dotnet.microsoft.com/download/dotnet/10.0 → **SDK** (x64) 설치
- Visual Studio는 없어도 된다 (코드를 고치거나 디버깅할 때만 Visual Studio 2026 권장)
- 확인: PowerShell에서 `dotnet --version` → `10.`으로 시작

### 빌드 + 설치
```powershell
cd "<이 저장소>\plugin"
powershell -ExecutionPolicy Bypass -File .\build-bundle.ps1 -Install
```
- 처음 빌드할 때 Autodesk 공식 NuGet 패키지(`AutoCAD.NET`)를 내려받는다 (인터넷 필요)
- 번들이 `%APPDATA%\Autodesk\ApplicationPlugins\AiCadAssistant.bundle`에 복사된다
- `-Install` 없이 실행하면 `plugin\out\AiCadAssistant.bundle`만 만든다 (다른 PC에 복사해서 배포할 때)

### AutoCAD에서 확인
1. AutoCAD를 껐다 켠다
2. 보안 경고가 뜨면 **항상 로드** 선택
3. 명령줄에 `[AI CAD] 플러그인 0.2.0 로드됨` 메시지 확인
4. `AIDRAW` → `engine\out\wardrobe_master.json` 선택
5. `UPD`로 그린 도면과 같은지 비교

### 번들 없이 빠르게 시험하기
`NETLOAD` → `plugin\AiCad.Plugin\bin\...\Release\<버전 폴더>\AiCad.Plugin.dll` 직접 선택
(2027은 `net10.0-windows`, 2025·2026은 `net8.0-windows`, 2023·2024는 `net48`)

## 작업 흐름 (2단계 기준)

```
engine/projects/sample.json  (가구 사양)
        │  python build.py
        ▼
engine/out/wardrobe_master.json  (도면 데이터)
        │  AutoCAD: AIDRAW / AIREDRAW
        ▼
현재 도면에 그려짐
```

3단계에서 AI 채팅 패널이 붙으면 "사양 수정 → 엔진 실행 → 그리기"가 대화 한 번으로 이어진다.

## 검사 다시 돌리기 (AutoCAD 없이)

```bash
cd plugin/tests && ./run-checks.sh    # C# 엔진 = Python 엔진, AI 연결 가짜 서버 시험
```

## 소스 구조

AI·엔진 부분은 [docs/ai-assistant.md](../docs/ai-assistant.md) 참고.

| 파일 | 내용 | AutoCAD 의존 |
|---|---|---|
| `src/MiniJson.cs` | JSON 파서 (.NET 4.8~10 공통, 외부 라이브러리 없음) | 없음 |
| `src/DrawingData.cs` | 도면 JSON → 객체, 형식 검사와 한글 오류 | 없음 |
| `src/Drawer.cs` | 레이어·선종류·글꼴·치수 스타일 준비, 객체 그리기, AI 객체 지우기 | 있음 |
| `src/Commands.cs` | 명령어 | 있음 |
| `src/Settings.cs` | 마지막 파일 경로 저장 (`%APPDATA%\AiCadAssistant`) | 없음 |
| `bundle/PackageContents.xml` | 버전별 자동 로드 설정 | - |
| `build-bundle.ps1` | 빌드 + 번들 + 설치 | - |

## 검증 상태

- [x] C# 7.3(.NET Framework 4.8 수준) 문법으로 컴파일 확인 — 대체 API 타입으로 점검
- [x] 엔진 JSON 읽기: 객체 277개, 한글 문자, 치수 문자 지정, 잘못된 파일 오류 메시지 확인
- [x] PC 빌드 성공 (.NET 10 SDK, 세 버전 DLL 모두 생성) — 2026-12-09
- [x] AutoCAD 2027: `NETLOAD` 후 `AIDRAW`로 샘플 도면 그리기 성공 — 2026-12-09
- [ ] AutoCAD 2027: 번들 자동 로드 (설치했지만 시작 시 로드되지 않음 → 원인 확인 중, 그동안 `NETLOAD`)
- [x] 3단계: C# 엔진 = Python 엔진 (샘플 + 무작위 25개 + 오류 5종), AI 연결 가짜 서버 시험, .NET 4.x 기준 전체 컴파일 — 2026-12-09
- [ ] 3단계: 실제 AutoCAD + 실제 API 키로 대화 (PC에서 확인 필요)
- [ ] 0.4.0: Claude 구독(claude -p)으로 실제 대화 (PC에서 확인 필요)
- [ ] AutoCAD 2023·2024·2025·2026 실행 확인 (테스트 배포 전 필수)
