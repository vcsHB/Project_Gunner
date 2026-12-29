# 샌드박스 — 도구 · 자원 블록

## 도구 — `ToolDataSO` / `ToolHandAction` (2026-11-29)

팔 슬롯에 무기 대신 다는 것. 지금은 **채굴 드릴**(`Item_Tool_Drill`, Id 5000, 프리팹 `03.Prefabs/Mecha/Part_Tool_Drill`, 그림 `Unit_Drill_1`).

- **판정은 무기와 따로**(CLAUDE.md) — 캐스터·투사체·편 가르기를 쓰지 않는다. 자원 블록 목록에서 도구 끝(`Tip`)으로부터 `_reach` 안의 가장 가까운 것을 고른다(블록 크기의 절반만큼 더 닿는다). 물리 질의·레이어 없음
- **누르고 있는 동안** 캔다(`HandActionBase.OnUsePressed/Released`). 팔 배분은 무기와 같다 — 좌클릭 = 왼팔
- 죽음·팔 파괴·활공 중에는 안 캔다
- 수치는 아이템에: `_mineRate`(초당 캐는 양), `_reach`. 부위 체력·장착 슬롯은 무기(Scatter)와 같게 시작
- Id 대역 5000~5999 "도구"에 `ToolDataSO`를 채웠다(DB 에셋과 `ItemDatabaseSO.DefaultRanges` 둘 다)

## 자원 블록 — `ResourceNode` (2026-11-29)

- 남은 개수만큼 자원(재료 아이템)이 나온다. 하나 = 단단함만큼 캐기. 캔 것은 **캔 기체의 적재함**, 차면 발밑에 떨어진다
- **다 캐면 잔해로 남는다** — 어둡고 작아지고, 목록에서 빠져 더는 캐지지 않는다
- 충돌체 없음(지나갈 수 있다). 탄은 블록을 보지 않는다. 지형 충돌은 맵(M6)과 같이
- 캐는 동안 시간 기반으로 떤다(판정 난수 아님). 다른 연출(불꽃·소리)은 `ToolHandAction.OnTargetChangedEvent`에 붙일 자리
- 프리팹 `03.Prefabs/World/ResourceNode`(임시 사각형 `02.Sprites/Block_Placeholder`, 색은 종류별)

### 자원 6종 (재료, `MaterialDataSO`)

| 자원 | Id | 비율(무게) | 블록당 | 단단함 |
|---|---|---|---|---|
| 구리 Copper | 7005 | 30 | 5~9 | 1.0 |
| 금 Gold | 7006 | 8 | 2~4 | 1.5 |
| 납 Lead | 7007 | 22 | 4~8 | 1.0 |
| 주석 Tin | 7008 | 22 | 4~8 | 0.8 |
| 티타늄 Titanium | 7009 | 12 | 3~6 | 1.8 |
| 우라늄 Uranium | 7010 | 6 | 2~3 | 2.5 |

아이콘 없음. 수치는 전부 임시(씬의 `ResourceField` 생성기 항목).

## 흩어 놓기 — `ResourceFieldGenerator`

씬마다 `ResourceField` 하나. **시드로 정한다** — 개수는 `_baseCount ± _countVariance`, 종류별 개수는 무게 비율대로 나눈다(큰 나머지부터 하나씩 — 합이 정확하고 비율이 일정). 자리는 영역 안 무작위, 서로 `_minSpacing`, `_keepClear`(건물·출격구·도착 지점·스폰 자리) 둘레는 비움.

| | 시드 | 캔 상태 | 지금 값 |
|---|---|---|---|
| 주둔지(`_persistInBase`) | `BaseState.Seed`(기지가 생길 때 한 번) — 늘 같은 배치 | `BaseState.Nodes`(생성 순번 → 남은 개수). 돌아와도 캔 블록은 잔해 | **꺼짐**(U-7) — `GarrisonMap`이 있으면 맵 광석 자리(`PlaceFromMap`, 확보 지역 규칙·`BindNodes`). **맵에 광석을 안 칠했으면 흩기**(U-7b, BaseCamp_0 지금 이 길): 개수 = `OpenCells / _mapCellsPerNode`(400) 상한 `_mapMaxNodes` 400 ± 4, 2×2, 자리 = `Area` 안. 앞 순번 `_nearCount` 4개 = 센터타워 가운데 `_nearRange` 7~14칸 고리(목록 앞 `_nearKinds` 3종 돌아가며 — 구리·납·주석·구리), 그 종류 몫에서 뺌. BaseCamp_0 = 325개. 맵 못 읽으면 옛 흩기(18±4, 50×36) |
| 필드 | 그 판의 `GameRandom.World` — 기체가 씬에 들어올 때 다시 정해진 뒤(`Start`) | 판과 함께 사라짐 | 24±6개, 60×60 |

격자(`_grid`, [base](base.md#격자--buildgrid--basegrid))가 있으면 칸에 맞춰 놓고 칸을 차지한다(2026-11-30). 주둔지는 격자 있음, 필드는 없음.

주둔지 블록은 **다시 차지 않는다** — 다 캐면 끝. 재생·자동화(채굴기)는 주둔지 기획([MILESTONE](../MILESTONE.md))이 정한다. 맵 생성(M6)이 생기면 같은 시드 규칙으로 이 자리를 대신한다.
