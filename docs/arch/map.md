# 맵 (필드, 단계 8)

필드 = 손으로 그린 고정 맵. 저장 없음 — 출격마다 `MapDataSO`에서 처음 상태로.

## 데이터 흐름

```
03.Prefabs/Map/<맵>.prefab (MapAuthoring, Tilemap 층 셋: 지형·자원·표시)
  └─ 굽기(인스펙터 버튼 / Tools/Map/Bake → MapBaker, MapValidator 검사·오류면 안 구움)
       → 08.SO/Map/Map_<이름>.asset (MapDataSO: 크기·Origin·byte[] terrain·출격·탈출·EnemySpot·OreSpot)
FieldMap.Load(map) → Lay(): MapGrid 새로 + MapBlocks 새로 + MapChunkView.Bind + OnLoadedEvent
  구독: FieldEnemySpawner(적 자리), ResourceFieldGenerator.PlaceFromMap(광석), HudFieldMinimap(안개)
```

- 타일: `08.SO/Map/Tiles/Tile_Terrain_*`·`Tile_Marker_*`·`Tile_Ore_*`·`Tile_Enemy_<유닛>_x<수>` (`TerrainTile`·`MarkerTile`·`ResourceTile`·`EnemyTile`). 팔레트 `08.SO/Map/Palette/MapPalette.prefab`(줄: 지형/표시/광석/적)
- 그림: `MapTileSetSO`(`TileSet_Temp`) — 지형별 스프라이트 묶음·mapColor(미니맵)
- 시험 맵 `Map_OuterRuins`(외곽 폐허, 160×120). 실제 맵은 사용자가 그림

## TerrainType (byte, Id 재사용 금지)

| 값 | 이름 | 이동 | 탄·조준 | 적 시야 | 부서짐 |
|---|---|---|---|---|---|
| 0 | Empty | 막힘 | 막힘 | 막힘 | - |
| 1 | Floor | ○ | ○ | ○ | - |
| 2 | OuterWall | 막힘(활공도) | 막힘 | 막힘 | ✗ |
| 3 | WeakWall | 막힘 | 막힘 | 막힘 | 드릴만 |
| 4 | Chasm | 걷기 ✗(착지 불가 규칙), 활공 ○ | ○ | ○ | - |
| 5 | Block | 막힘 | 막힘 | **보임** | 적 공격·드릴 |

`IsWall()` = 2·3·5(+0).

## MapGrid — 판정은 전부 여기

- 충돌체 없음. 기체·적·미사일 Rigidbody2D가 Kinematic → `ClampVelocity`/`PushOut`/`OverlapsWall`(플레이어 반지름 0.9, 적 0.6)
- `Raycast(from,to,[throughBlocks],out Hit{Point,Normal,Cell})` — DDA. `IsBlocked`(탄·조준·폭발), `IsSightBlocked`(적 `SeesTarget`, 블록 통과), `IsBodyHidden`(CircleCaster `CanAffect`), `ClipLine`
- `Set(cell,type)` → `Version++`, `OnCellChangedEvent(cell,전,후)` → 청크 다시 그림, 길 지도 다시 깖, 미니맵
- 정수 격자. `WorldToCell`/`CellCenter`/`Origin`

## 그림 — MapChunkView

16×16 청크당 메시 하나, 카메라 둘레만 켬, 처음 켤 때 생성. 칸 변경 시 그 청크(+그림자 걸치는 옆)만.

## 적 — FieldEnemySpawner / FieldPaths

- `EnemySpot{cell,unit,count}` → 기체가 가까워지면 채움, 멀면 끔(상태 유지). 출격마다 다시. `SpawnAll()` = 치트
- 잠재움 `SetHold(center, radius)`/`ReleaseHold()` — 원 안 자리 안 나옴·나온 무리 SetActive(false), 풀면 다음 검사부터 평소. `HeldSiteCount`. 안내 훈련용(`TutorialFieldSession`)
- 길: `FieldPaths` → 대상별 `FieldPathMap`(정수 거리장) 걷기·비행 한 장씩, 대상 칸 이동·`Version` 변경 시만. 맵 없으면 직진. 습격 `RaidFlowField`와 같은 방식
- 시야: `EnemyAIController.SeesTarget` → `MapGrid.IsSightBlocked`. 블록 너머는 보고 쏨 → 탄이 블록을 깎음

## 탄·폭발

- `Projectile` Update: 이동 선분 `Raycast` → 벽이면 멈춤·`OnWallHitEvent`. 폭발 캐스터 없으면 직격 몫 `MapBlocks.Damage(wall.Cell)`
- `CircleCaster.CanAffect` = 벽 뒤 안 맞음. `AfterCast` → `MapBlocks.DamageCircle`(위력 = `Power.damage` 없으면 주인 `AgentStatus.Damage.TotalValue`)
- 플레이어 조준 보정도 벽에 막힘

## MapBlocks — 부수고 쌓기

- `FieldMap.Lay`에서 생성, `MapBlocks.Current`. 칸별 {int health, ItemStack refund}. 내구도 `FieldMap._blockHealth`(150)
- `CanPlace`(Floor, 살아 있는 TargetBase 원(≥0.6)과 안 겹침, 광석 칸 아님) / `Place(cell, refund)` / `Damage(cell, amount, attacker)` — 플레이어 편 attacker면 무시(건물과 같음), 주인 없음은 깎음 / `DamageCircle` / `Dig(cell)` → refund
- `OnBlockHealthChangedEvent(cell,hp,max)` → `MapBlockView`(`DurabilityBar`, 부서지면 FX_DefaultHit)
- 단단함 상수 `WeakWallHardness` 2.25 · `BlockHardness` 1.2 (드릴 MineRate 1.5 → 1.5초·0.8초)

## 도구

- 드릴 `ToolHandAction`: 닿는 `ResourceNode` 먼저 → 없으면 몸→끝→+Reach 선이 처음 막힌 칸이 3·5면 진행(도구가 보유, 칸 바뀌면 0). 블록 refund는 적재함, 넘치면 `WorldItemSpawner`
- 설치기 `PlacerHandAction`(아이템 5001 `Item_Tool_Placer`, 프리팹 `Part_Tool_Placer`, 제작법 24 구리40·강철10 파츠 제작소): `PlayerAimController.PointerPosition` 쪽 `PlaceRange`(5) 안, 벽이면 앞 칸. `PlaceInterval` 0.25. 비용 `BlockCostItem`(구리)×2 적재함, refund ×1. 미리보기 = 로컬 기체만 런타임 사각형. 활공·팔 파손 시 불가
- `ToolDataSO._handPrefab` 타입 = `HandActionBase`(드릴·설치기 공용)

## 미니맵·광석

- `HudFieldMinimap`(필드, `GarrisonUILoader`), `PanelFieldMap`(M), 안개 반경 20칸, `RevealAll()`. 점 = `MapDots`
- 광석: `ResourceFieldGenerator.Field.PlaceFromMap` — OreSpot에만, 양 ×1/3(`_mapAmountScale`)

## 치트 "맵" (`Core/Cheat/MapCheats.cs`)

맵 전부 밝히기 · 탈출 지점으로 이동(index) · 적 자리 전부 깨우기 · 조준점 칸의 지형 바꾸기(0~5) · 랜덤 시험 맵(seed, 80×60, `SeededRandomSource`, 적·광석 없음)
