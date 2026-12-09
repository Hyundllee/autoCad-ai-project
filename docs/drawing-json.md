# 도면 JSON 형식 (`aicad-drawing` v2)

도면 엔진(`engine/build.py`)이 만들고 오토캐드 플러그인(`AIDRAW`)이 읽는 파일.
단위 mm, 좌표는 모형 공간 기준.

```json
{
  "format": "aicad-drawing",
  "version": 2,
  "name": "가구 도면 샘플",
  "units": "mm",
  "style": { ... },
  "entities": { ... },
  "info": [ ... ],
  "cutlist": [ ... ]
}
```

## style — 도면 스타일

| 항목 | 뜻 | 예 |
|---|---|---|
| `layers` | 레이어 이름 → 색상 번호(ACI) | `{"DIM": 8, "ROD": 3}` |
| `hidden_layers` | 점선(HIDDEN)으로 그릴 레이어 | `["DRAWER-V", "DOOR-SWING"]` |
| `hidden_ltscale` | 점선 객체의 선종류 축척 | `3` |
| `text_style`, `font` | 문자 스타일 이름과 글꼴 | `"KOR"`, `"malgun.ttf"` |
| `dim_style` | 플러그인이 만드는 치수 스타일 이름 | `"AI-DIM"` |
| `dimvars` | 치수 변수 | `{"DIMSCALE": 20, "DIMLFAC": 1, ...}` |
| `hatch` | 해치 패턴·축척·색 | `{"pattern": "ANSI31", "scale": 10, "color": 8}` |

## entities — 그릴 객체

| 종류 | 필드 | 오토캐드 객체 |
|---|---|---|
| `rects` | `layer, x0, y0, x1, y1` | 닫힌 폴리선 |
| `lines` | `layer, p[x,y], q[x,y]` | 선 |
| `plines` | `layer, pts[[x,y]...], closed` | 폴리선 |
| `arcs` | `layer, c[x,y], r, a1, a2` (도, 반시계) | 호 |
| `hatches` | `layer, x0, y0, x1, y1` | 사각 경계 해치 |
| `dims` | `layer, p, q, loc, text` | 회전 치수 (p·q의 x가 같으면 세로) — `text`가 null이면 측정값, 아니면 지정 문자 (예: `"1,840"`) |
| `texts` | `layer, pt, h, s` | 문자 (가운데 정렬) |

## info, cutlist

- `info`: 가구별 계산 결과 (통 폭, 하부장·상부장 높이 등) — 확인용
- `cutlist`: 재단표 ([cutlist.md](cutlist.md))

## 버전 기록

- v2 (2026-12-09): `format`, `name`, `style` 추가, 치수·문자에 `layer` 추가. 플러그인은 v2 이상만 읽는다
- v1 (2026-12-08): 첫 형식
