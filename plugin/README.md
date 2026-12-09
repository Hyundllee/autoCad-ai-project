# 오토캐드 플러그인 (2단계)

도면 엔진이 만든 `engine/out/*.json`을 읽어 **현재 열린 도면에 바로 그리는** AutoCAD 플러그인.
`.scr` + `UPD` 방식을 대체한다.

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
| `AIDRAW` | 도면 JSON 파일을 골라서 그린다. 이전에 AI가 그린 객체는 지우고 새로 그린다 |
| `AIREDRAW` | 마지막 파일을 다시 그린다 (엔진을 다시 실행한 뒤 사용) |
| `AICLEAR` | AI가 그린 객체만 지운다 |
| `AIINFO` | 플러그인 버전, .NET 버전, 마지막 파일 |

- **사용자가 직접 그린 객체는 건드리지 않는다.** AI가 만든 객체에만 표시(XData `AICAD`)를 붙여서 구분한다. 같은 레이어에 직접 그린 선도 안전하다.
- 한 번 그리기 = 되돌리기 한 번. `U` 또는 `Ctrl+Z` 한 번이면 그리기 전으로 돌아간다.
- 그리다가 오류가 나면 아무것도 바꾸지 않고 멈춘다.
- 치수는 전용 치수 스타일 `AI-DIM`을 만들어 쓴다. 도면의 `Standard` 스타일은 바꾸지 않는다.

## 빌드와 설치 (Windows)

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

## 소스 구조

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
- [ ] AutoCAD 2027: 번들 자동 로드 (설치했지만 시작 시 로드되지 않음 → 원인 확인 중)
- [ ] AutoCAD 2023·2024·2025·2026 실행 확인 (테스트 배포 전 필수)
