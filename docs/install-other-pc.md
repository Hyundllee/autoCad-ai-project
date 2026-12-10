# 다른 PC에서 쓰는 방법

MOA CAD AI 도우미를 다른 PC에서 쓰는 절차예요. 버전 0.6.0 기준.

GitHub에는 **소스 코드만** 있어요. 받은 PC에서 한 번 빌드하면 AutoCAD에서 쓸 수 있어요.

## 먼저 확인: 빌드 없이 쓸 수 있는 경우

- **같은 Microsoft 계정의 OneDrive가 연결된 PC**라면 바탕화면 `오토캐드 자동화` 폴더가 이미 동기화돼 있어요.
  - 이때는 1~3단계를 건너뛰고, `autoCad-ai-project\plugin\out\AiCadAssistant.bundle`을 바로 쓰면 돼요 (4단계부터).
- 지금 PC의 `plugin\out\AiCadAssistant.bundle` 폴더를 zip으로 묶어서 메일·메신저·클라우드로 옮겨도 돼요.
  - 받은 zip은 오른쪽 클릭 → 속성 → **차단 해제**를 체크한 뒤 압축을 푸세요.
  - 이때도 4단계부터 하면 돼요.

## 1. 소스 받기

1. 브라우저에서 `github.com/Hyundllee/autoCad-ai-project`에 들어가요. 비공개 저장소면 내 GitHub 계정으로 로그인하세요.
2. 초록색 **Code** 버튼 → **Download ZIP**을 눌러요.
3. zip 파일 오른쪽 클릭 → 속성 → **차단 해제** 체크 → 확인 → 압축을 풀어요.
   - 차단 해제를 안 하면 AutoCAD가 DLL을 불러오지 않을 수 있어요.

## 2. .NET SDK 설치 (그 PC에서 처음 한 번)

.NET SDK는 C# 소스 코드를 AutoCAD가 읽는 DLL로 바꿔 주는 마이크로소프트 무료 개발 도구예요. **직접 빌드하는 PC에만** 필요해요.

1. 브라우저에서 `dotnet.microsoft.com/download`에 들어가요.
2. **.NET 10.0 SDK** → Windows **x64** 설치 파일을 받아요.
3. 실행해서 설치해요.
4. 확인: PowerShell 창을 새로 열고 `dotnet --version`을 입력해서 `10.`으로 시작하는 숫자가 나오면 돼요.

10 버전 하나로 AutoCAD 2023~2027용 세 개를 모두 빌드해요.

## 3. 빌드

1. **AutoCAD를 끄세요.**
2. Windows 키 → `powershell` 입력 → Enter. 창 앞에 `PS`가 보이면 PowerShell이에요.
3. 아래 두 줄을 한 줄씩 입력해요.
   ```
   cd "압축 푼 폴더 경로\plugin"
   .\build-bundle.ps1
   ```
   - `.\build-bundle.ps1`은 이 폴더의 빌드 스크립트를 실행하는 명령이에요. 소스를 DLL로 만들고(빌드), 버전별 폴더에 정리해요(묶기).
   - 빌드할 때 인터넷이 필요해요(AutoCAD 라이브러리를 받아요). 회사 폐쇄망 PC에서는 막힐 수 있어요.
4. 세 개(net48 · net8.0-windows · net10.0-windows) 모두 **성공**이 나오면 `plugin\out\AiCadAssistant.bundle`이 만들어져요.

## 4. AutoCAD에서 불러오기

1. AutoCAD를 켜고 명령줄에 `NETLOAD`를 입력해요.
2. 버전에 맞는 폴더의 `AiCad.Plugin.dll`을 골라요.

   | AutoCAD 버전 | 폴더 |
   |---|---|
   | 2023, 2024 | `AiCadAssistant.bundle\Contents\R24` |
   | 2025, 2026 | `AiCadAssistant.bundle\Contents\R25` |
   | 2027 | `AiCadAssistant.bundle\Contents\R26` |

3. `AIINFO`를 입력해서 버전(0.6.0)이 나오는지 확인해요.
4. 매번 NETLOAD하기 싫으면 `APPLOAD` → 아래 **시작하기 세트** → **내용** → 위 DLL을 추가해요. AutoCAD를 켤 때마다 자동으로 불러와요.

명령줄이 안 보이면 `Ctrl + 9`를 누르세요.

## 5. AI 연결

`AICHAT` → 패널의 **⚙ 설정**에서 연결 방식을 골라요.

### Claude 구독 (개인용, API 키 없이 내 Pro·Max 요금제로)

1. PowerShell에서 Claude Code를 설치해요.
   ```
   irm https://claude.ai/install.ps1 | iex
   ```
   명령 프롬프트(CMD)라면 아래를 쓰세요.
   ```
   curl -fsSL https://claude.ai/install.cmd -o install.cmd && install.cmd && del install.cmd
   ```
2. **창을 닫고 새로 연 뒤** `claude`를 입력하면 브라우저가 열려요. 내 Claude 계정으로 로그인하고 `/exit`로 나와요.
3. 확인: `claude -p "안녕"`을 입력해서 답이 나오면 준비 끝이에요.
   - "명령을 찾을 수 없다"고 나오면 `& "$env:USERPROFILE\.local\bin\claude.exe" -p "안녕"`으로 확인하세요.
   - 이게 되면 설치는 된 거예요. 플러그인은 이 위치를 알아서 찾아요.
4. 플러그인 설정에서 **Claude 구독** 카드를 골라 **✓ 찾음**을 확인하고 → [연결 테스트] → 저장해요.

내 계정으로 쓰는 내 PC에서만 쓰세요. Anthropic은 다른 사람의 구독 로그인으로 쓰는 것을 허용하지 않아요.

### Claude API / OpenAI API (API 키)

- 설정에서 카드를 고르고 → 키를 넣고 → [연결 테스트] → 저장해요.
- 키는 PC마다 암호화해서 저장해요. 그래서 다른 PC로 옮겨지지 않으니 새 PC에서 다시 넣어야 해요.
- 키 발급: Claude는 console.anthropic.com → API Keys, OpenAI는 platform.openai.com → API keys

## 6. 기억한 규칙·내 셔츠 옮기기 (필요할 때만)

"기억해"로 저장한 규칙과 내 셔츠 모양은 PC에만 있어요(GitHub에는 없음).

1. 원래 PC에서 탐색기 주소창에 `%APPDATA%\AiCadAssistant`를 입력해 열어요.
2. **memory.json**을 새 PC의 같은 위치(`%APPDATA%\AiCadAssistant`)에 넣어요.
3. 같은 폴더의 `settings.txt`(AI 설정·암호화된 키)는 옮기지 말고, 새 PC에서 다시 설정하세요.

## 7. 동구리(음성 호출)를 쓸 때

Windows 설정에서 아래 두 가지를 켜요.

- 개인 정보 및 보안 > **음성** → **온라인 음성 인식** 켜기
- 개인 정보 및 보안 > **마이크** → **데스크톱 앱이 마이크에 액세스하도록 허용** 켜기

한국어 음성 인식이 없다고 나오면, 시간 및 언어 > 언어 및 지역 > 한국어 > 언어 옵션에서 음성 인식을 설치하세요.

## 8. 도면 이어서 작업하기

- 가구 목록은 **DWG 파일 안에** 저장돼요. 도면 파일만 옮겨서 열면 그대로 이어서 고칠 수 있어요.
- 0.5.0 이전에 그린 도면이면 `AIREDRAW`를 한 번 해 주세요. 그래야 선반·도어 같은 부분 이름이 생겨요.

## 무엇이 어디에 있나

| 내용 | 위치 | 다른 PC로 |
|---|---|---|
| 소스 코드·문서·작도 규칙 | GitHub | 받아서 빌드 |
| 빌드된 플러그인 | `plugin\out\AiCadAssistant.bundle` | 빌드하거나 폴더 복사 |
| AI 설정·API 키 | `%APPDATA%\AiCadAssistant\settings.txt` | 옮기지 말고 다시 설정 |
| 기억한 규칙·내 셔츠 | `%APPDATA%\AiCadAssistant\memory.json` | 파일 복사 |
| 가구 목록 | 각 DWG 파일 안 | 도면 파일과 함께 |

## 잘 안 될 때

| 증상 | 해결 |
|---|---|
| `.\build-bundle.ps1` 실행이 막힘 (보안 정책) | `powershell -ExecutionPolicy Bypass -File .\build-bundle.ps1` |
| 빌드 중 패키지를 못 받음 | 인터넷 연결 확인 (회사망이면 집 PC에서 빌드해서 `out` 폴더 복사) |
| NETLOAD 후 아무 반응 없음 | `AICHAT` 입력. 그래도 안 되면 zip **차단 해제** 후 다시 풀기 |
| 설정 창에 카드가 2개뿐 | 예전 버전이 불러와진 것. AutoCAD를 완전히 끄고 다시 NETLOAD |
| Claude 구독 "못 찾음" | 5단계 3번 확인, 또는 설정 칸에 `C:\Users\이름\.local\bin\claude.exe` 입력 |
| 👂 동구리 오류 | 7단계 Windows 설정 확인 (패널에 무엇을 켤지 안내가 나옴) |
