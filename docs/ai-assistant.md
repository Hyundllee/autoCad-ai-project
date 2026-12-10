# MOA CAD AI 도우미 구조 (3단계)

오토캐드 오른쪽 패널에서 말로 요청하면, 사용자 본인의 AI(Claude 또는 OpenAI)가 요청을 해석하고
플러그인 안의 **도면 엔진**이 규칙대로 계산해서 도면에 그린다.

```
사용자 ─ "가구2 선반 4개로" ─▶ [채팅 패널]
                                   │
                                   ▼
                      [AI: Claude / OpenAI]  ← 사용자 본인의 API 키
                                   │  도구 호출: update_furniture(가구2, {shelves_per_section: 4})
                                   ▼
                      [도구] 복사본에 적용 → 입력 검사 → 엔진 계산
                                   │  통과했을 때만
                                   ▼
                [도면 다시 그리기 + 가구 목록을 DWG에 저장]
```

## 핵심 원칙

- **AI는 값만 정하고, 계산은 엔진이 한다.** 좌표·치수·분절·EQ 분할은 전부 도면 엔진(C#)이 `rules.json` 규칙대로 계산한다. 어떤 AI를 연결해도 같은 도면이 나온다.
- **검사를 통과해야 반영된다.** AI가 잘못된 값(예: 벽 폭 100mm)을 넣으면 도구가 한글 오류를 돌려주고, 도면은 바뀌지 않는다. AI는 오류를 읽고 고치거나 사용자에게 물어본다.
- **되돌릴 수 있다.** AI 요청 하나로 바뀐 내용은 패널의 [되돌리기]로 통째로 취소된다. AutoCAD의 `U`도 도면과 가구 목록을 같이 되돌린다.
- **사용자가 그린 객체는 안전하다.** AI가 그린 객체에만 표시(XData `AICAD` + 가구 id)가 붙고, 다시 그릴 때 그 객체만 바뀐다.

## AI 도구

| 도구 | 하는 일 |
|---|---|
| `list_furniture` | 현재 가구 목록과 계산 결과(통 폭, 하부장·상부장 높이 등) |
| `add_builtin_wardrobe` | 붙박이장 추가 (입력 형식: [input-format.md](input-format.md)) |
| `add_hinged_wardrobe` | 여닫이장 추가 |
| `update_furniture` | 기존 가구의 일부 값 수정 (`changes`에 바꿀 항목만) |
| `remove_furniture` | 가구 삭제 (사용자가 분명히 원할 때만) |
| `get_cutlist` | 재단표 |
| `get_selection` | 도면에서 선택한 가구와 **부분** (도어 n, n번 통, 하부장 선반 n, 측판 …) |
| `new_drawing` | 새 도면(DWG) 만들기 — 지금 도면과 같은 폴더에 저장, 가구 복사 가능, 요청이 끝나면 열림 |
| `remember` / `forget` | 내 규칙 기억·지우기 ("앞으로 손잡이 센터는 1000") |
| `save_symbol` / `reset_symbol` | 도면에 그린 모양을 내 기호로 저장 ("이 셔츠 기억해") / 기본 모양으로 |

### 선택한 부분 알아보기 (0.5.0)

AI가 그린 객체마다 XData에 **부분 이름**을 붙인다: `AICAD` + 도면 이름 + 가구 id + 부분 (예: `몸통 도면 · 2번 통 · 하부장 선반 1`, `도어 도면 · 도어 3`, `TOP VIEW · 1번 통 · 도어 2`, `치수`).
도면에서 고른 것이 있으면 요청할 때 안내문의 바뀌는 부분에 `## 지금 선택`으로 같이 보낸다 → AI가 `get_selection`을 따로 부르지 않아도 된다(왕복 절약).
사양이 가구 전체 값(예: 장마다 선반 수)인 항목은 한 판만 바꿀 수 없으므로, AI가 "가구 전체에 적용된다"고 알리고 묻는다.
0.5.0 전에 그린 도면은 부분 이름이 없으니 `AIREDRAW`로 한 번 다시 그린다.

### 기억 (0.5.0)

AI 모델을 학습시키는 것이 아니라, 플러그인이 `%APPDATA%\AiCadAssistant\memory.json`에 저장했다가 매번 적용한다. 다른 도면·다음 실행·다른 AI에도 그대로.

- **규칙 문장**: "서랍 높이는 항상 250" → 안내문(고정 부분)에 들어가 AI가 따른다
- **작도 규칙 숫자**: "손잡이 센터는 1000으로 기억해" → `door.handle.center_y = 1000`을 기본 규칙 위에 덮어써서 바로 다시 그림. 같은 규칙을 다시 정하면 새 값으로 바뀜, 잊으면 기본값으로
- **내 기호**: 도면에 셔츠를 그리고 선택 → "이 셔츠 기억해" → 선·폴리선·호·원·스플라인을 모양으로 저장(곡선은 점으로 나눔). 다음부터 의류를 그 모양으로 그림. 모양의 맨 위 가운데가 옷걸이 고리 위치(옷봉 위 24)에 오고, 그린 크기 그대로 쓴다
- 확인: `AIINFO`에 기억 목록이 나온다

### 남은 사용량 (0.5.0)

- Claude 구독: `claude -p --output-format stream-json --verbose`로 받아서 `rate_limit_event`(한도 종류·사용 %·초기화 시각)를 패널에 표시 (예: `⚠ 5시간 한도 거의 다 씀 · 82% 사용 (남은 18%) · 19:53 초기화`). 정보가 오지 않으면 claude.ai 사용량 페이지 링크
- API 키 방식: 잔액은 API로 알 수 없어서 콘솔(결제·사용량) 링크 + 지금까지처럼 쓴 금액 추정

### '동구리' — 부르면 마우스 위치까지 알아듣기 (0.6.0)

패널의 **👂 동구리**를 켜 두면 마이크가 계속 듣다가 부르는 말을 들으면 동작한다.

1. 마우스를 바꿀 곳(예: 선반) 위에 둔 채 "동구리, 여기 선반 하나 더 넣어줘"
2. 부른 순간 마우스 아래 객체와 좌표를 기억 (`Editor.PointMonitor`로 마우스 위치·마우스 아래 객체를 계속 기록) → 도면에서 2초 강조, 입력창 위 `📍 여기 = 가구2 · 몸통 도면 · 2번 통 · 하부장 선반 1 (x 5230, y 1180)`
3. 요청 글이 입력창에 들어가고 1.3초 뒤 자동 전송 (그 사이 고치면 보내지 않음)
4. AI 안내문(바뀌는 부분) 맨 앞에 `## 가리킨 곳`으로 전달 → '여기', '이거', '이 칸'을 그 부분으로 해석

- 음성 인식: Windows에 들어 있는 `Windows.Media.SpeechRecognition`(Microsoft, 한국어)을 Windows PowerShell 5.1 스크립트(`%TEMP%\AiCadAssistant\listen.ps1`)로 실행해 문장을 한 줄씩 받는다. 플러그인 DLL에 WinRT 참조를 넣지 않아 2023~2027 같은 방식
- 필요: Windows 설정 > 개인 정보 및 보안 > 음성 > **온라인 음성 인식 켜기** (소리가 Microsoft 서버로 가서 글자로 바뀜), 마이크 > 데스크톱 앱 허용, 한국어 음성 인식 언어 팩
- 켜 둔 동안 마이크가 계속 켜져 있음. 버튼을 다시 누르면 바로 멈춤
- 부르는 말 찾기(`src/Ai/WakeWord.cs`): 띄어쓰기 무시, 비슷한 소리(동그리·동굴이·똥구리 …), "동구리야/아/님" 꼬리 떼기, 맨 앞(또는 "야·저기·어" 뒤)에 있을 때만
- AI가 그린 객체는 부분 이름까지, 사용자가 그린 객체는 종류·레이어·좌표만 안다

### 말로 입력 (0.5.0)

입력창 아래 **🎤 말하기** → 입력창에 커서를 두고 Windows 음성 입력(Win+H)을 켠다. 한국어 가능, 무료, 별도 프로그램 없음. 말한 내용이 입력창에 들어오면 Enter.

도구 입력 형식은 가구 종류의 입력값 정의(PARAMS)에서 자동으로 만들어진다. 새 가구 종류를 추가하면 `add_<종류>` 도구가 자동으로 생긴다.

## AI 연결

| | Claude | OpenAI |
|---|---|---|
| API | Messages API `/v1/messages` | Responses API `/v1/responses` (최신 모델의 도구 호출은 Responses API 필요) |
| 기본 모델 | `claude-sonnet-5-5` | `gpt-5.5` |
| 모델 변경 | 설정에서 모델 이름 입력 | 설정에서 모델 이름 입력 |
| 키 발급 | console.anthropic.com | platform.openai.com |

- API 키는 Windows DPAPI로 암호화해서 `%APPDATA%\AiCadAssistant\settings.txt`에 저장 (이 PC의 이 Windows 사용자만 풀 수 있음)
- 요금은 각 AI 회사 계정으로 청구된다
- 구독(ChatGPT Plus 등) 로그인은 아직 없음 → 4~5단계 (Claude는 외부 앱의 구독 로그인을 허용하지 않아 API 키만 가능)

### Claude 구독 (개인용, 0.4.0)

내 PC에 설치·로그인된 **Claude Code**(`claude -p`)를 플러그인이 대신 실행해서, 이미 결제한 Claude 요금제(Pro·Max 등) 한도 안에서 쓴다. API 키·추가 요금 없음.

- **개인 사용 전용.** Anthropic은 다른 회사 제품이 고객의 Claude 구독(Free·Pro·Max) 로그인으로 요청을 대신 보내는 것을 허용하지 않는다. 판매·배포 버전에서는 이 연결을 빼고 API 키 방식만 둔다.
- 준비: Claude Code 설치 → PowerShell에서 `claude` 실행해 내 Claude 계정으로 로그인 → `claude -p "안녕"`이 답하면 끝
- 실행 방식 (`src/Ai/ClaudeCodeProvider.cs`)
  - `claude -p --output-format stream-json --verbose --model sonnet --system-prompt-file <안내문> --tools "" --strict-mcp-config --disable-slash-commands --no-session-persistence --max-turns 1`
  - `--tools ""`: 파일 읽기·명령 실행 같은 Claude Code 기본 도구를 모두 끔. 도면은 플러그인 도구로만 바뀐다
  - `--system-prompt-file`: Claude Code 기본 안내문 대신 우리 안내문(작도 규칙 + 도면 도구 목록 + 답 형식)
  - `--bare`는 쓰지 않음 (bare는 구독 로그인을 쓰지 않고 API 키가 필요)
  - 지금 도면 + 최근 대화는 표준 입력으로 보냄
  - 빈 작업 폴더(`%TEMP%\AiCadAssistant\claude`)에서 실행 → 다른 폴더의 CLAUDE.md·hook이 끼어들지 않음
  - `ANTHROPIC_API_KEY` 환경 변수는 빼고 실행 (있으면 구독 대신 API 요금으로 나감)
- 도구 호출: AI가 `{"text":"…","calls":[{"name":"update_furniture","args":{…}}]}` JSON 글로 답 → 플러그인이 읽어서 기존 도구 실행 흐름(검사·되돌리기·한 번에 끝내기)에 그대로 태움. JSON이 아니면 글 전체를 답으로 표시
- claude 실행 파일: 설정 칸이 비면 `%USERPROFILE%\.local\bin\claude.exe` → `%APPDATA%\npm\claude.cmd` → PATH 순서로 찾음
- 비용 표시: 상태 줄에 "구독 사용량에서 차감" (원 단위 계산 안 함). 사용 한도는 claude.ai 계정 기준
- 오류 안내: 설치 안 됨 / 로그인 필요 / 한도 초과 / 모델 이름 / 시간 초과(180초)를 한글로
- 한계: 요청마다 claude 프로그램을 새로 띄우므로 API 방식보다 몇 초 느림

## AI 비용 줄이기

| 방법 | 내용 |
|---|---|
| 프롬프트 캐싱 (Claude) | 도구 설명·고정 안내문은 **1시간**, 대화는 5분 캐시. 다시 읽을 때 기본 입력 가격의 0.05배(Sonnet·Opus), 0.1배(Haiku). 1시간 캐시 저장은 2배, 5분은 1.25배 |
| 안내문 분리 | 고정 부분(역할·작도 규칙)과 바뀌는 부분(지금 도면 가구 목록)을 나눔. OpenAI는 앞부분이 같으면 자동 캐싱 |
| 왕복 줄이기 | 가구 사양·계산 결과를 안내문에 같이 넣어서 AI가 `list_furniture`를 따로 부르지 않음 |
| **한 번에 끝내기** | AI가 도구를 부르면서 설명도 같이 쓰게 하고, 도면 수정이 모두 성공하면 결과를 다시 보내지 않음 → 왕복 2번 → 1번. 계산된 치수는 플러그인이 직접 표시 |
| 짧은 답 | 답 1~2줄, 출력 한도 1,024 토큰 (출력은 입력보다 5배 비쌈) |
| 도구 설명 다이어트 | 중복 설명 제거 |
| 최근 대화만 | 최근 6개 요청까지만 보냄 (도구 호출·결과 짝은 유지) |
| 모델 선택 | 설정의 빠른 버튼: Haiku(아주 저렴) · Sonnet(기본) · Opus(고급, 2배) |
| AI 안 쓰는 버튼 | [재단표], [되돌리기]는 요금 없음 |

패널 상태 줄에 **이번 요청·누적 예상 비용**이 보인다 (Claude 가격표 기준, 1달러 = 1,400원으로 대략 환산. 실제 청구는 콘솔 사용 내역 기준).
도구 설명·안내문 캐시는 1시간 유지된다. 1시간 넘게 쉬었다가 보내는 첫 요청만 캐시 저장 비용이 든다.

예상 (Sonnet, 가구 하나 수정): 그날 첫 요청 약 15원 → 이어지는 요청 약 2원 · Haiku는 1원 미만 (가짜 서버 시험의 토큰 수 기준 추정)

## 가구 목록 저장 위치

- **DWG 파일 안** (Named Objects Dictionary → `AICAD_PROJECT` Xrecord, JSON)
- 도면을 저장하고 다시 열면 AI가 가구 사양을 그대로 이어서 고칠 수 있다
- 기존 가구 목록 파일(`engine/projects/*.json`)은 `AIIMPORT`로 불러온다

## 소스

| 파일 | 내용 |
|---|---|
| `src/Engine/*` | 도면 엔진 C# (Python 엔진과 결과 동일 — `plugin/tests/run-checks.sh`로 확인) |
| `src/Ai/AiTypes.cs` | 공통 대화 형식, HTTP, 한글 오류 |
| `src/Ai/ClaudeProvider.cs`, `OpenAiProvider.cs` | 회사별 요청·응답 변환 |
| `src/Ai/ClaudeCodeProvider.cs` | Claude 구독(개인용): `claude -p` 실행, JSON 답 → 도구 호출, 한도 정보 |
| `src/Ai/WakeWord.cs`, `src/Ui/VoiceListener.cs` | '동구리' 부르는 말 찾기, Windows 음성 인식 실행 |
| `src/Engine/UserMemory.cs` | 기억(규칙 문장·규칙 숫자·내 기호) 저장·적용 |
| `src/Ai/DrawingTools.cs` | AI 도구 정의와 실행 (검사 통과 시에만 반영) |
| `src/Ai/Assistant.cs` | 대화 진행 (AI ↔ 도구 반복, 최대 12번), 시스템 안내문 |
| `src/AiSession.cs` | 도면별 상태: 가구 목록, 대화, 되돌리기 |
| `src/ProjectStore.cs` | 가구 목록 DWG 저장·읽기 |
| `src/Ui/ChatPanel.cs`, `Controls.cs` | 패널 (말풍선, 환영 카드, 알약 버튼, 둥근 입력창) |
| `src/Ui/CutlistForm.cs` | 재단표 표 창 (엑셀 저장·복사) |
| `src/Ui/SettingsForm.cs`, `SecretStore.cs` | 설정 창, API 키 암호화 |

## 검증 (2026-12-09, 클라우드 작업 환경)

- C# 엔진 vs Python 엔진: 샘플 + 무작위 사양 25개 전부 도형·치수 문자·재단표 완전 일치, 잘못된 입력 5종의 한글 오류 메시지도 동일
- AI 연결: Claude·OpenAI 가짜 서버로 도구 호출 흐름 확인 (요청 형식 검사 문제 0건)
  - 여러 도구 연속 호출, 잘못된 값 거절, 삭제, 401 오류 안내, 연결 실패 안내, 실패한 요청은 대화 기록에서 제거
- 플러그인 전체(채팅 패널 포함) .NET Framework 4.x 기준 컴파일 경고 0
- **아직 못 한 것**: 실제 AutoCAD + 실제 API 키로 대화 (PC에서 확인)
