# 의뢰·평판 (단계 6-2)

의뢰 SO 하나 = Id 하나(1부터, 재사용 금지). 상태는 기지 저장(`BaseState.Contracts`). 필드에서 `ContractTracker`가 재고, 끝나면 `ContractService.Complete`.

## 데이터

| 것 | 위치 | 메모 |
|---|---|---|
| `ContractDataSO` | `08.SO/Contracts/Contract_NN_*.asset` | id · nameKey/displayName/description · kind · faction · anonymous · revealOnComplete · requiresId(선행) · branchGroup(0 = 없음) · regionId(0 = 열린 지역 중 시드) · objective · amount · points(맵 칸) · requiresExtraction · rewards(`ItemAmount`) · reputation · rivalPenalty |
| `ContractDatabaseSO` | `Resources/Contracts/ContractDatabase` | `Instance` · `Find(id)`. OnValidate로 Id 중복 경고 |
| enum | `ContractTypes.cs` | `ContractFactionType` None0·Frontier1·Consortium2 (`Rival()`, `DisplayName()`) · `ContractKindType` Main0·Branch1·Misc2 · `ContractObjectiveType` None0·DestroyStrongholds1·Explore2·Interact3·KillRatio4·Salvage5 — 뒤에만 추가 |
| 지금 에셋 | 13개 | 13 `Contract_13_FirstSalvage` 첫 회수(분기·묶음 0·익명, 외곽 폐허 뒤지기 2 + 탈출, 강철 30) — 안내 2단계(출격)가 자동으로 받음 · 메인 1~3(익명·faction None, 사슬: 탐사15% → 거점2 → 통신3+탈출) · 분기 묶음1(4 프론티어 거점 / 5 컨소 통신, 1 뒤) · 묶음2 익명(6 블랙박스 통신+탈출 / 7 처치50%, 2 뒤, 완료 때 공개) · 잡다한 것 8~12(지역 0) |

amount 뜻: Explore·KillRatio = permille, 거점·통신 = 개수(0 = points 전부, points 없으면 맵 표시 전부), Salvage = 다 뒤진 보관함 수(최소 1).

## 상태 (`ContractState`, `BaseState.Contracts.cs`, 저장 `BaseSnapshot.contracts`)

| 필드 | |
|---|---|
| `active` | `ActiveContract{contractId, regionId, progress, met}` — 최대 `MaxActive`=3. 메인은 칸 차지, 다 차도 끼어든다(잠깐 4) |
| `completed` | 메인·분기 완료 + 분기 묶음에서 닫힌 것 |
| `reputation` | faction 값 인덱스. −100..100 clamp(`AddReputation`은 실제 변화량 반환) |
| `miscPeriod`/`miscDone` | 잡다한 것은 영구 완료 없음 — 이번 주기에 끝낸 것만 숨김. 주기 = `RegionThreat.PeriodOf`(1시간) |

- `Sync` — 주기 바뀌면 miscDone 비움 + 열린(선행 완료) 메인 하나를 active[0]에
- `Offers` — 분기(열림·묶음 안 잡힘) + `RollMisc`(misc 틀 시드 셔플 앞 `MiscOffers`=3자리, 받은 것·끝낸 것은 자리째 빈다 → 주기 안에서 안정)
- `ResolveRegion` — regionId 0이면 열린 지역 중 (seed, period, id) 시드
- `Complete` → (giver, rival) 평판 변화. 같은 묶음 나머지는 active에서 빼고 completed로
- 메인은 받기·포기 불가(`AcceptBlockReason`, `Abandon`)

## 서비스 (`ContractService`, 정적)

`State`·`All`·`Period`·`OpenRegions()` · `Sync`/`Offers`/`Accept`/`Abandon`(UI용 래퍼) · `AcceptById(id)`(안내용 — 받았거나 끝냈으면 무시, 토스트 "의뢰 받음") · `BeginRun`(진행·met 리셋, 로그 비움) · `EndRun(extracted)`(met 중 탈출 요구 → 탈출이면 완료, 아니면 met 해제) · `Complete`(상태 + 보상 `StorageRoute.Store` — 넘치면 경고 토스트 + 로그 `ContractOutcome`) · `TakeRunLog` · 글: `KindName`, `ObjectiveText(c, active, extractSuffix)`

진행은 판마다 0부터(탐사는 지역 기록이라 남는다).

## 필드 (`ContractTracker`, IngameScene FieldMap 오브젝트)

- 배선: `_map`(FieldMap) · `_spawner`(FieldEnemySpawner) · `_uplinkPrefab`(`03.Prefabs/World/ContractUplink`)
- Start: BeginRun, `Enemy.OnAnyDeadEvent` 구독(처치 수), `FieldMap.OnLoadedEvent` → `Setup` — 이 지역 active만 트랙
- 점: SO points, 없으면 맵 표시(`MapDataSO.Strongholds`/`Interacts`, .gmap 표시 층 마커 Stronghold·Interact)
- 0.5초마다 Measure: Explore = 메인·분기는 누적 `ExplorePermille`, **잡일(Misc)은 이 판에 훑은 ‰**(`ContractTracker.RunScan` = `FieldRunScan` — UI와 무관, 로컬 기체 반경 20, 맵 교체에서 0, `EndRun`이 잡일 탐사 진행을 0으로. TODO 협동: 조종사별. 10-3, 다 밝힌 지역에서 들어가자마자 완료되던 농사 막기) · KillRatio = 처치×1000/`TotalEnemies`(깬 자리는 실제 나온 수, 안 깬 자리는 `HiveAlert.ThreatFor` 기준. 하이브 경계 증원 처치는 안 셈) · 거점 = `FieldEnemySpawner.IsCleared(점, 8칸)` 개수 · Interact = 연결된 uplink 수
- 합류 게스트(D-7c, `NetWorldTransport.IsJoined`): KillRatio = 호스트 `KillPermille`(Progress 34, 모르면 0) · 거점 = `IsCleared`가 `HostSiteCleared` · 탐사·통신 로컬. `ContractTracker.Current`·`KillPermille` = 호스트가 보낼 값
- Salvage: `LootContainer.OnAnySearchedEvent`(가려진 칸이 다 드러난 순간, 보는 사람당 한 번) 중 viewer = 로컬 기체 → `_searched` HashSet, `SearchedCount`. Setup에서 비움. TODO 협동 조종사별
- 목표 줄(`HudObjective`): `FirstOpen` = 못 채운 것 중 자리 있는 목표(뒤지기·거점·통신)를 탐사·처치율보다 먼저 · `AnyAwaitingExtraction`
- 안내 화살표: 0.5초마다 `UpdateGuide` → `FieldGuide.Set(this, 가장 가까운 남은 자리, Objective)` — 안 깬 거점 / 안 이은 uplink / 안 뒤진 `CanInteract` 보관함. 없으면 Clear(OnDestroy도)
- 확보(`Capture`=6, C-3): 이미 `HasSite(region)`면 트랙 안 함. 점 = SO points → 맵 거점. 핵심 자리 = `MapDataSO.TryGetCoreSite`(CoreSite 표식 → 첫 거점) → 트랙 첫 칸. `CaptureQuest.Create` → Measure: Strongholds 페이즈에서 다 깨면 `SetStrongholdsCleared`, 진행 = `HeldSeconds`, met = Done. Id 14 "외곽 폐허 확보"(Branch, requires 2, 2·4번 자리 넷)
- 다 채우면: 탈출 요구 → `met` + 토스트, 아니면 즉시 `Complete`
- `PlayerPilot.LeaveScene`(로컬, 결과 기록 때) → `EndRun(carried)` → `RunResult.Contracts`

`ContractUplink` — `IInteractable`. E → `_reach` 3 안에 `_holdSeconds` 2.5초 머물면 연결. 벗어나면 끊김 토스트.

## UI

- `PanelPlanetMap` 의뢰 탭: 목록(`ContractList` ScrollRect, 받은 것 위 → 제안) · 상세(평판 둘·주는 곳·목표/진행·보상·평판 변화·칸 수) · 받기/포기 버튼(메인은 숨김). 줄 고르면 그 지역으로 행성 회전
- 익명: 주는 곳 "익명", 평판 줄 "알 수 없음". `revealOnComplete`면 결과 화면에서 실제 세력
- `PanelRunResult` "완료한 의뢰" — 이름 · 주는 곳 · 평판 ±(색)

## 함정

- 목록 칸이 모자라면 VerticalLayoutGroup이 줄 높이를 깎아 제목 TMP가 세로 넘침 → Ellipsis로 글자 0개. 목록은 ScrollRect + ContentSizeFitter
