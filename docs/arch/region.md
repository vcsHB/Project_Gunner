# 지역·행성 지도 (단계 6-1, 게이트 잠금 6-3)

맵 하나 = 지역 하나. 지역마다 위협 등급이 주기로 바뀐다. 탐사(안개 걷힌 칸)는 기지 저장에 남는다.

## 데이터

| 것 | 위치 | 메모 |
|---|---|---|
| `RegionDataSO` | `08.SO/Map/Regions/Region_*.asset` | `_id`(1부터, 재사용 금지) · nameKey · map(`HasMap`) · `IsOpen` = HasMap && `ProjectService.IsReachable`(게이트 — [project](project.md)) · latLon(행성 위 중심) · size(면 예산 배수) · color · maxThreat · salvageFamilies |
| `RegionDatabaseSO` | `Resources/Map/RegionDatabase` | `Instance` · `Find(id)` · `FirstOpen()` · `ShapeSeed`(행성 윤곽 시드 7) |
| 지역 1~6 | 외곽 폐허(맵 있음)·주조창·함대 잔해·지각 광맥·옛 사령부·네스트 심부 | 이름·설명·좌표는 자리표시 |

## 위협 (`RegionThreat`, 정적)

- 등급 1~5(`Max`). 지역 데이터 상한 1~3(`RegionMax`), 전진 게이트가 +2까지. 주기 `PeriodMs` = 1시간(`WorldClock.NowMs / PeriodMs`)
- `Of(seed, regionId, period, maxThreat)` — `SeededRandomSource`로 45/40/15(/10/6)%, maxThreat로 자름. 상한 3 이하면 예전 굴림 그대로. 저장 없음(시각으로 다시 굴림). `Of(region, now)` 상한 = MaxThreat + `ProjectService.ThreatCapBonus`
- 출격 때 `FieldMap.PickRegion()`이 한 번 굴려 `FieldMap.Threat`에 고정 — 판 도중 안 바뀐다. 새로 나오는 적의 위협은 그 위에 하이브 경계 보너스(`HiveAlert.ThreatFor`, 판 시간 0/0/+1/+1/+2, 상한 MaxThreat+게이트) — [map](map.md#하이브-경계--hivealert)
- 효과(t = 등급):

| 함수 | 값 | 쓰는 곳 |
|---|---|---|
| `EnemyCount(base,t)` | base + (base·(t−1)+1)/2 | `FieldEnemySpawner` |
| `HealthBonus` / `DamageBonus` | 0.25·(t−1) / 0.1·(t−1) Percent | `Enemy.ApplyThreat` (origin `s_threatOrigin`). 피해는 `Enemy.WeaponDamageScale`(Damage의 Percent 합만)을 적의 **모든 무기** 탄 위력에 곱함 — `UnitWeapon`·조립 적 `PlayerRangedWeapon`(주인이 `Enemy`일 때만, 플레이어 1). 보스·UnitWeapon 적 포함 위협 1당 +10% |
| `UpgradeLevels` | t−1 (팔마다, AllowedUpgrades에서 `GameRandom.World`로 고름) | `Enemy.ApplyThreat` |
| `SalvageTier(base,t)` | clamp(base+t−1, 1, 3) | `PartWreckLoot` |

위협 4 = 적 수 ×2.5·체력 +75%·피해 +30%·개량 3 · 위협 5 = ×3·+100%·+40%·개량 4 (같은 식).

- `Enemy.Create/Setup(data, threat)` → `ApplyLoadout()` 뒤 `ApplyThreat()`. 풀 재사용 시 modifier는 Setup에서 다시 건다
- 새 적·보스 등장은 아직 없음(위협 3 전용 적 자리 = 맵 표시 추가 때)

## 탐사 기록 (`BaseState.Regions`, 저장됨)

- `RegionState { selectedId, records }` · `SelectedRegion` = 열린 selected, 아니면 `FirstOpen`
- `RegionRecord { regionId, width, height, mapHash, List<int> seen(비트셋), seenCount, totalCount }` — `Prepare(regionId, map)`이 `Matches(map)`(크기 + `mapHash == MapDataSO.LayoutHash`, FNV-1a 크기·지형) 아니면 새로 만든다(맵을 고치면 기록 초기화). 옛 기록 mapHash 0 = 크기만 맞으면 채택하고 해시 기록. PanelPlanetMap도 `Matches`
- `Mark(i, counts)` — `InRange` = 워드 범위 + width·height 안. `counts`(빈 칸 아님)만 퍼밀에 셈
- `HudFieldMinimap` 시작 시 기록으로 `_seen`을 채우고, 새로 걷힌 칸마다 `Mark` → 안개가 판을 넘어 남는다
- `ExplorePermille(id)` = seenCount·1000/totalCount

## 행성 지도

```
PopupCenterTower "행성 지도" → PanelPlanetMap(Work 슬롯)
  PlanetView(WorldOrigin 10000,10000 — 자식 카메라 → RT sRGB 768, AA4) → RawImage
  PlanetViewport: 드래그 → Drag, 클릭 → Pick(viewport) → 면 → 소유 지역
```

- `PlanetGeometry` — 아이코스피어(분할 3, 1280면), 감김 바깥으로 맞춤, `Neighbors[f*3+k]`, `NearestFace(dir)`
- `PlanetRegionLayout.Build(geo, regions, seed)` → `int[]` 면별 소유(−1 바다). latLon에서 시드 성장, 예산 size×55면, 다른 지역과 한 면 띄움, `FillPinholes`
- `PlanetView.Rebuild` — 면 색(바다·열림·잠김·선택) + 경계 안쪽 리본. **선형 색공간이면 정점 색 `.linear`**(INCIDENTS)
- 셰이더 `Gunner/PlanetUnlit` — 정점 색 + 고정 월드 빛 Lambert + 림. 2D 조명과 안 섞임
- `PanelPlanetMap` — 왼쪽 목록 · 가운데 행성 · 오른쪽 탭(정보·의뢰·지원·게이트) · "목적지로 정하기"(`selectedId` 바꿈, 정보 탭만). 정보: 위협·"n분 뒤 변동"·효과·특수 부품 계열·탐사 %·미리보기(기록 비트 × `MapTileSetSO.mapColor`). 1초마다 갱신
- 출격은 격납고 그대로(`MechaDetailView.Sortie`), 지도는 목적지만 정한다

## 테스트

`RegionTests` — 위협 결정성·범위·분포·주기 경계, EnemyCount, SalvageTier, 기록 Mark·비트 31. `SaveTests`가 regions 필드 왕복.
