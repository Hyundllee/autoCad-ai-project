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
| `get_selection` | 도면에서 사용자가 선택한 AI 가구 ("이거 고쳐줘") |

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
  - `claude -p --output-format json --model sonnet --system-prompt-file <안내문> --tools "" --strict-mcp-config --disable-slash-commands --no-session-persistence --max-turns 1`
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
| `src/Ai/ClaudeCodeProvider.cs` | Claude 구독(개인용): `claude -p` 실행, JSON 답 → 도구 호출 |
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
