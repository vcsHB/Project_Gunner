# UI — 강조(Highlight) · 결과 화면

## 강조 — `Highlight` (2026-11-29)

플레이어의 눈길을 끌 곳(새 아이템, 받을 퀘스트…)을 한곳에 모으고, 표시는 따로 둡니다. 코드: `UI/Common/Highlighter/`.

| 조각 | 하는 일 |
|---|---|
| `HighlightType` | 종류. **비트 플래그**(None=0, Quest=1, NewItem=2). 값 재사용 금지, 뒤에만 추가 |
| `HighlightKey` | 대상. `None`(늘 0) · `Any`(종류 전체 합계) · `ForItem(stack)`(개체면 그 개체, 겹치는 것이면 그 Id 전부) · `Of(band, id)`(그 밖 — 대역은 2부터 종류마다 하나) |
| `Highlight` (정적) | 상태. 값 = **찍은 수** + **관측 소스가 답한 수** |
| `IHighlightSource` | 관측되는 데이터 모델. 값을 물어보면 답하고, 바뀌면 알린다 |
| `HighlighterBase` | 표시의 바탕. 볼 종류(`_highlightType`) − 뺄 종류(`_ignoreHighlightType`). `_aggregate`면 전체 합계(탭 배지), 아니면 주인이 `SetKey`. `Acknowledge()`로 지운다(`_clearOnAcknowledge`) |
| `YellowDot` / `CountHighlighter` | 점(수 없음) / 숫자 배지(99+). 그림은 자식 — 컴포넌트가 붙은 오브젝트는 꺼지면 안 된다(알림을 못 듣는다) |

**강조가 생기는 두 길**

| 길 | 어떻게 | 맞는 경우 |
|---|---|---|
| 찍기 | `Highlight.Mark` / `Clear` / `ClearAll` | 한 번 일어난 일 — "탈출해서 이걸 얻었다" |
| 관측 | `Highlight.Register(type, source)` / `Unregister` | 늘 참인 상태 — "받을 수 있는 퀘스트가 3개". 소스가 사라질 때 꼭 푼다 |

**씬을 건너도 남고**(정적) 플레이 시작 때 비웁니다. **이 화면의 표시 상태**입니다 — 판정·저장에 쓰지 않습니다. 그래서 싱글턴이어도 RULES(싱글턴에 플레이어별 상태 금지)에 걸리지 않습니다. 찍는 쪽도 로컬 조종권만 찍습니다.

### 아이템 칸의 새것 점

- `CellInventorySlot._highlighter`(프리팹 우상단 `YellowDot`, NewItem) — 칸이 내용이 바뀔 때마다 `SetKey(ForItem(stack))`
- 커서를 올리면(`OnPointerEnter`) `Acknowledge` → 그 대상의 점이 꺼진다
- 찍는 곳: 탈출할 때 `PlayerPilot.LeaveScene`이 `RunResult.Gained`(출격 때 적재함 `Profile.DepartureCargo`와 비교 — 새 개체, 늘어난 수량)를 찍는다. 파괴면 잃은 것의 점을 지운다
- 겹치는 아이템은 Id로 찍으므로 같은 Id의 다른 칸에도 점이 뜬다(의도 — "새 종류")
- **프리팹 인스턴스가 아닌 칸**(씬에 풀어 둔 잔해 칸 `LootGrid`의 12칸, `CellSafeSlot`)과 `CellEquipmentSlot` 프리팹에는 점·덮개가 없다

## 결과 화면 — `PanelRunResult`

주둔지 GameCanvas 맨 위. 판의 끝([run](run.md#판의-끝--탈출--파괴--결과--주둔지-2026-11-27))에서 적은 `Profile.LastResult`를 `Start`에서 보고 뜬다.

| | 왼쪽 글 | 가운데 칸 (`ResultGrid`, 인벤토리와 같은 칸) |
|---|---|---|
| 탈출 | 작전 시간 · 들고 나온 것 | **기체 적재함 그 자체**(만질 수 있다). 얻은 것에 노란 점 |
| 파괴 | 작전 시간 · 잃은 것 · 창고로 옮긴 안전 슬롯 | 잃은 것을 늘어놓은 **읽기 전용** 칸(`Inventory.IsReadOnly`). 전부 붉은 덮개(`CellInventorySlot.SetLost`) — 덮인 칸은 점을 보지 않는다 |

- `Inventory.IsReadOnly` — `IItemSlotContainer` 경로(드래그·놓기·꺼내기·메뉴의 사용/분할/분해/버리기)만 막는다. 코드에서 채우는 `AddStack`/`SetAt`은 통한다
- 빈 곳 클릭·ESC로 닫으면 결과를 비운다
- 잃은 개체는 주둔지에 오면서 레지스트리에서 지워진다 — 칸은 Id로 그리므로 보이지만, 개체 정보(개량)는 툴팁에 안 나온다
