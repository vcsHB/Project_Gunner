# 기지 — 시간 · 격자 · 건물

주둔지를 **SLG 쪽으로 무겁게** 간다(2026-11-30): 꺼도 흐르는 실제 시간, 격자 위 자유 배치, 습격, 공유 기지. 이 파일은 그 바닥이다.

## 절대 시각 — `WorldClock` (`Core/Time/`)

`GameTime`(timeScale·멈춤)과 별개. **실제 UTC 밀리초(`long`, 정수)** 이고 멈추지 않는다(2026-12-06 — 그 전에는 `double` 초).

- **규칙: 절대 시각은 `WorldClock.NowMs`로만.** `DateTime.Now/UtcNow` 직접 금지 — 멀티에서 기준이 호스트·서버 시각으로 바뀔 때 `SetSource` 한 줄로 끝나게
- **정수다** — 같은 기록이면 모든 클라이언트가 같은 끝 시각을 계산해야 한다(RULES). SO의 실수 초(짓는 시간·제작 시간)는 들어오는 경계에서 `SecondsToMs`로 한 번만 바꾸고 기록에는 정수만. 진행률·남은 초(`Progress`·`RemainingSeconds`)는 표시용
- **끝 시각을 데이터에 적는다.** 타이머 객체를 저장하지 않는다. 저장·불러오기·꺼진 시간 모두 "끝 시각 ≤ 지금"이면 끝난 것
- `Schedule(endMs, cb)` — 깨우기만. 힙 하나, 프레임마다 맨 앞만 본다(끝난 것만큼만 비용). 거두기는 지연 삭제(O(1)). 이미 지난 시각이면 다음 프레임에 — **따라잡기 코드가 따로 없다**
- **쌓이는 생산은 타이머를 쓰지 않는다** — "마지막으로 거둔 시각"만 적고 거둘 때 (지금 − 그때) × 속도. 꺼진 동안도 같은 식
- 꺼진 시간 = `BaseState.LastSeenMs`(끌 때·내려갈 때 `OnSuspendingEvent`로 찍음) vs 다시 켠 시각. 끄고 켜는 경우는 저장(M7)이 이 값을 넘겨줘야 한다
- 한 실행 안에서는 단조(뒤로 안 감). 실행 사이 시계 조작은 못 막는다 → 서버 시각(M8)
- `Skip(밀리초)` — 개발용 감기
- 드라이버(`WorldClockDriver`)는 씬에 두지 않는다. 플레이 시작 시 숨은 DDOL 오브젝트로 자동 생성

## 기지 상태 — `BaseState` (`GameFlow/Base/`)

**플레이어 것이 아니라 기지 것.** `PlayerProfile`에서 `GarrisonSeed`·`GarrisonNodes`를 떼어 왔다(→ `Seed`·`Nodes`). 창고·격납고·탄 기체는 플레이어 쪽에 남는다.

| | |
|---|---|
| `Seed` | 기지 맵 시드 — 자원 블록, 나중에 적 전초기지 자리 |
| `Nodes` | 캔 블록(순번 → 남은 개수) |
| `Buildings` | `BuildingRecord` 목록 — `id`·`dataId`·`cell`(왼쪽 아래)·`level`·공사(`job`·`jobMs`·`jobPlanned/Start/EndMs`·`jobOrder`) — 시각은 전부 UTC 밀리초 |
| `DroneCount` | 건설 드론 수 = 동시에 할 수 있는 공사 수(처음 2, 임시) |
| `LastSeenMs` | 마지막으로 본 시각 |

- 지금은 `BaseState.Current` 하나(정적 — 플레이어별 상태가 아니라 RULES 위반 아님). 멀티에서는 호스트가 든다
- 협동 게스트 = 호스트 기지 비춤(`BaseAuthority.IsMirror` — 타이머·정산·자동 계획·습격 안 돎, `BaseState.Mirror.cs` `ApplyMirror`로 덮음). 기지 조작은 전부 `BaseCommands.Run`(혼자·호스트 = 바로 실행, 게스트 = 호스트로). 새 조작 UI도 명령으로 — [net](net.md#기지-명령--basecommands-gameflowbasecommand)
- 불러온 뒤(M7)에는 `ResumeTimers()` 한 번

### 터 — `SiteState` (C-1, 2026-12-29)

- `BaseState.Sites`(키 = `RegionDataSO.Id`, 주둔지 `SiteState.GarrisonId`=0, 늘 있음) + `ActiveSite`. 터별 = Storage(120칸)·Nodes·Buildings·Fabricators·Workshops·Outputs·Repairs·TowerExtracts·Miners·BeltLines·Drones·Raid·Outpost·DroneOverride·`Blocks`(`MapBlockDiff` 정수 줄)·타이머(`timers`·`repairTimers`)
- 기존 멤버(`Buildings`·`Storage`·`Raid`·`_timers`·`_droneOverride`…)는 `ActiveSite` 것을 넘기는 속성 → 부르는 곳 그대로
- 전역(BaseState) = Seed·_nextBuildingId(건물 번호 터 사이에도 안 겹침)·_nextOrder·LastSeenMs·MinedDelivered·Research·Regions·Contracts·Projects·BossKills
- `SetActiveSite(id)` = 지금 터 타이머 거둠(`CancelSiteTimers`, 연구 빼고) → 바꿈 → `ResumeSiteTimers`(지난 끝 시각은 다음 프레임 — 불러오기와 같은 길). 꺼진 터 = 타이머 없음, 켤 때 시각으로 따라잡음. 씬 바꾸기 전에 부른다
- `AddSite`·`RemoveSite`(주둔지·켜진 터 불가, 수리 비우고 그 터 개체 `ItemInstanceRegistry.Release`)·`FindSite`·`HasSite`·`SiteSeed(id)` = 주둔지 Seed, 지역 `Seed ^ (id * 0x9E3779B1)`
- 저장 = [save](save.md#터-c-1)

### 필드 확보 지역 기지 (C-2)

- IngameScene `FieldSite`(`FieldSiteHost`, order -150) + 꺼진 자식 `Base`(BaseGrid `_fromFieldMap`·BaseBuilder(주둔지 카탈로그 복사, `_preplaced` 없음)·ConveyorNetwork·DroneDock·Buildings·BuildPlacementController). 습격(`Defense`)은 아직 없음(C-5)
- Awake: 지역 Id ≠ 0 && `HasSite` && !IsMirror → `SetActiveSite(id)` → `Base` 켬. 판 도중 = `Enable()`(AddSite + 켬 + `ResourceFieldGenerator.Field.BindSite()`) → `OnEnabledEvent`(GarrisonUILoader가 배치 컨트롤러·HudBaseResources 붙임)
- `SceneFlow.IsInCapturedRegion` = 필드 && Region.Id ≠ 0 && ActiveSiteId == Region.Id. `IsInBase` = 주둔지 || 확보 지역. 로드 직전 늘 `ActivateGarrisonSite()`(Go·ReloadGarrison·EnterGarrison)
- 격자 = `MapGrid.Current` 크기·원점, 칸 1. 걷지 못함(벽·Empty·Chasm) = `BuildGrid.Wall`. `OnCellChangedEvent` 따라감, `MapGrid.OnCurrentChangedEvent`(판 다시 시작) = 같은 크기면 벽만 다시
- 광석: `PlaceFromMap`이 확보 지역이면 양 = `SiteSeed` 난수, 남은 양 = `Nodes[i]`, 1칸 `NodeOccupant(i)`, `Base = this`(자동 채굴기), `OnNodeChangedEvent` 구독
- 배치: 필드는 B = `SetActive(!IsActive)`(기체 탄 채), 기체 null → 끔, ESC(고른 것 없음) → 끔
- 치트 `BaseCheats.CaptureRegion` "지역 확보(디버그)" = Enable + 기체 앞 거점 핵심(`CaptureQuest.CoreDataId`=14) `AddBuilt` — 드론 집
- 필드 BaseBuilder 카탈로그 = 주둔지 것에서 센터타워(5) → 거점 핵심(14). `FieldSiteHost.Builder` = 꺼진 자식에서도 찾음

### 확보 지역 도착 (C-7)

- `FieldSiteHost.Start` → 켜져 있으면 `ArriveNextFrame`: `TryArrival`(타워 기록 발자국 가운데 + 아래 size/2+1.5) → `FieldMap.Teleport` + `StorageRoute.UnloadCargo`(그 터 창고) + 토스트 `ui.site.unloaded`. 판 도중 확보(`Enable`)는 안 탐
- 행성 지도 `PanelPlanetMap` — 목록 상태 "확보"(`palette.good`), 정보 끝 `SiteText(site)` = 창고 `Inventory.UsedSlots`/Capacity·건물 수·`RaidDirector.IntervalMs - site.Raid.clockMs`

### 거점 핵심 + 확보 퀘스트 (C-3)

- 건물 Id 14 `08.SO/Base/Building_StrongholdCore`(4×4, 레벨 1뿐: 구리 300·강철 100, HP 4000, 드론 2, unique, 철거 불가), 프리팹 `03.Prefabs/World/Building_StrongholdCore`(센터타워 복사, 비주얼 ×4/6, 아트 슬롯 `Building_StrongholdCore`)
- `BaseBuilder.IsTower(d)` = 레벨 1 드론 > 0. `MeetsRequirement` 거절(`ui.base.tower`), `PanelBuild.Shows` = 타워는 이미 있을 때만 줄·탭
- `SiteState.Pending` — 방어 중 터. `Capture`가 sites[]에서 뺌·activeSite 주둔지로. `SceneFlow.IsInCapturedRegion` = !Pending. `ActivateGarrisonSite`가 떠난 Pending 터 `RemoveSite`. `FieldSiteHost.Enable(pending)`(새 터만 표시)
- `CaptureQuest`(GameFlow/Contract, 런타임 생성, IInteractable + IEnemyDirector) — 페이즈 Strongholds → Ready(추적기가 거점 다 깸 알림, 상호작용 등록) → Defending → Done/Failed. 설치 = 로컬 기체 적재함 `CostWallet.Single` → `Place`(Enable pending + `AddBuilt(CoreSite)`) → 비용. `HoldsClock`(Defending) → `HiveAlert.IsSuppressed`
- 방어: 0초·45초 물결 6·9 = `HiveAlert.SpawnAround(core, n, ThreatFor(map), this, _attackers)`(LiveCap 무시, `_reinforcements`에 넣음). 목표 = 10칸(또는 사거리) 안 위협 → 핵심 TargetBase. 90초 → Done: Pending false, `BindSite()`, 공격자 하이브에 돌려줌. 핵심 없음·health ≤ 0 → Failed(터는 Pending 그대로 → 떠날 때 버림)

### 폐허 — `FieldRuins` (C-6)

- 기록 `RegionState.ruins[]` = `RuinsRecord{regionId, lostMs, pieces[RuinPiece{dataId,cell,size,dir,level}], crate[], crateCell}` — `BaseState.RecordRuins`(핵심 빼고 IsBuilt 전부 + `LoseStorage(‰, crate)`). `FindRuins/SetRuins`(옛 상자 남은 것 새 기록으로)`/RemoveRuins`(상자 개체 Release)`/CollectIds`(→ `BaseSnapshot.CollectBaseIds` — 저장·비춤 instances). 불러오기 `Remap`(지워진 아이템 버림)
- `FieldRuins`(FieldSiteHost가 AddComponent) — 터 없는 지역 Awake·`FieldMap.OnLoadedEvent`에 `Apply()`: 조각 칸 중 Floor만 `MapGrid.Set(WeakWall)`(`_walls`), 맵 Enemies·Spawns·Extractions·Crates·Interacts·상자 칸 ±`KeepClear`=3·광석 칸은 뺌. 비춤·`NetWorldTransport.IsJoined` 건너뜀. 상자 = 맵 첫 CrateSpot 프리팹(없으면 맨 LootContainer) + 칸 모자라면 `Resize`, 슬롯 변경 → 기록 `crate` 동기
- 재확보: `ContractTracker.Setup` 끝 — 터 없음 + ruins 있음 + 확보 트랙 없음 → `CaptureContractOf(regionId)`로 `Track{recapture=true}` + `CaptureQuest.Create(..., recapture:true)`. Update는 Measure만(완료 없음, 끝나면 트랙 뺌). 안내 = 받은 의뢰 없을 때
- `CaptureQuest.Place`: `HasRoomFor(size)`(맵 땅, 둘레 16, 폐허 벽 = 바닥) → `ClearWalls()` → `Enable(pending)` → 핵심(AddBuilt 실패 = `FieldSiteHost.Abort()` + `FieldRuins.Apply()` 다시) → `FieldRuins.RestoreBuildings` = `BaseBuilder.RestoreRuin`(정확한 칸 CanPlace, 타워 거절 → AddBuilt + dir + `ruin=true` → Spawn → `SetBuildingHealth(0)`). `Succeed`: `AbsorbCrate(site.Storage)` 다 들어가면 `RemoveRuins`, 남으면 상자·기록(pieces 비움) 유지 — 터 있음 + ruins = 남은 상자뿐(`HasSite`로 구분, FieldSiteHost 비춤 끄기도), Recapture면 `SaveGarrison`
- `BuildingRecord.ruin` → `RepairCostOf` ×`RuinRepairPermille`=250(올림), `CompleteBuildingRepair`에서 false

### 확보 지역 불러오기 (C-4)

- 블럭 차이 `SiteState.Blocks` — `FieldSiteHost.CaptureBlocks()`(`MapBlockDiff.CaptureFull`, 처음 `.gmap` 기준) = `SceneFlow.Go` 직전·`SaveGarrison` 직전·`FieldMap.OnLayingEvent`(판 다시 시작·맵 다시 깔기 전). `ApplyBlocks()`(full=false) = Awake에서 `Base` 켜기 전(BaseGrid가 벽 읽기 전) + `FieldMap.OnLoadedEvent`
- 건물 = BaseBuilder Start가 기록 그대로 스폰, 광맥 = `PlaceFromMap`이 `Nodes[i]` — C-2 그대로
- `HiveAlert.IsSuppressed` += `IsInCapturedRegion` → 시계·물결·투하 멈춤. `ApplyExits` 확보 지역 = 전부 염(판 도중 확보 포함)
- `FieldEnemySpawner.Rebuild` 확보 지역 = 보스 자리·거점(`Strongholds`) 반경 `StrongholdRadius`=8 안 자리 빼고, 남은 자리 짝수 번째만. 거점 둘레 자리는 `spawned=true`로 넣음 = 이미 정리(의뢰·진행), `PreClearedCount`. `CapturedSkipped`(확인용). Start 때 정해짐 — 판 도중 확보는 안 줄어듦. 협동: `Site.mapIndex`(맵 표식 순번)로 보냄·찾음(`MapIndexOf`), `ProgressWire.c` = 호스트 확보 지역 → 손님 `HostCaptured`(하이브 억제·탈출구)
- 저장: `SaveGarrison`·`HandleQuitting` 조건 `IsInBase`. `CaptureParked` 확보 지역 = 탄 기체 하나(격납고엔 출격 때 세워 둔 것이 이미). inSortie=false. `SaveDriver`는 필드 씬에도 1초 뒤·1분마다 부르고 `SaveGarrison`이 거름. 게스트는 확보 지역 아님(터 안 켬)
- 타이틀로: `PanelGamePause.CanGoToTitle`·`SceneFlow.GoToTitle` = `IsInBase`
- 출발: `PopupCenterTower` `_buttonPlanet` — 확보 지역이면 글 "출발" + `ReturnToGarrison(true)`(탈출과 같은 결과), 목적지 줄 "주둔지로 출발"

## 공사 = 계획 → 건설 드론 (2026-11-30)

짓기·업그레이드·헐기 **모두 계획**으로 줄을 서고, 빈 드론이 계획 순서(`jobOrder`)대로 맡는다.

- 시간은 **상태가 잰다**(`WorldClock.Schedule`). 기지 씬이 없어도(필드에 있어도) 끝난다. 씬 쪽은 `OnBuildingChangedEvent`/`OnBuildingRemovedEvent`만 듣는다
- **드론이 빈 그 시각에 다음 공사를 시작한다**(지금이 아니라, `Dispatch(끝난 공사의 끝 시각)`). 꺼져 있던 동안 여러 공사가 줄줄이 끝나도 시각만으로 정확히 따라잡는다. 다만 계획한 시각보다 먼저 시작하지는 않는다(`jobPlannedMs`)
- **드론 비행 = 상태(2026-12-16)** — `BaseState.Drones`(`DroneState`: x·y 반 칸 정수, freeMs, jobId, from·depart·arrive). 맡기기 = 계획 순서대로 **가장 먼저 빈 드론**. depart = max(freeMs, plannedMs), arrive = depart + 거리 ÷ 16반칸/s(`DroneTravelMs`), **record.jobStartMs = arrive**(공사는 도착부터), end = arrive + jobMs. `record.jobDepartMs`, `IsDroneFlying`
- 위치 = `record.CenterHalf`(2·cell + size, `record.size`는 계획·AddBuilt·Spawn에서 적음). 새 드론 = 코어(drones>0 건물) 가운데, 코어 적히기 전엔 안 만듦. 끝나면 그 자리. 취소·RemoveRecord 중 비행이면 from으로 되돌림(`FreeDrone`)
- `ConstructionDrone` = 상태 그림 — Setup(builder, index). 비행 중 from→to 선형, 도착 후 `WorkPoint` 궤도+광선, 쉬면 제자리. 광선(U-3) = 자식 `Beam`(Awake에서 만듦) 꼭짓점 3 메시(드론마다 하나, `MarkDynamic`) + 공유 재질 `FX/DroneBeam`(`Gunner/BeamFan`, 가산, SRPDefaultUnlit). 끝 선 = 건물 발자국(`record.size`) 폭, `_sweepSeconds` 0.8마다 위로→아래로→오른쪽→왼쪽. 시간 = `_orbitTime`(멈춤 중 안 흐름), 멈춤이면 끔. 정렬 = 드론 몸 −1(Effect_Front 4). LineRenderer 지움 튐은 지수 추종(`_follow`). 방향(U-1): 짓는 중이면 건물 중심, 아니면 비행 방향을 본다(그림 앞 = +Y, `_turn` 10 지수 회전, Snap은 즉시). `BaseBuilder.SyncDrones` = 개수만 맞춤, `HalfCellToWorld`, `FindSpawned`
- 건물 창: 비행 중 "드론 이동 중 n초"
- 헐기는 끝나면 기록째 사라지고 칸이 빈다

| 계획 (`BaseBuilder`) | 비용 | 취소(`CancelPlan`) |
|---|---|---|
| `PlanBuild` | 계획할 때 레벨 1 비용, 칸도 그때 잡는다 | 돌려받고 기록·칸이 사라진다 |
| `PlanUpgrade` | 계획할 때 다음 레벨 비용 | 돌려받는다 |
| `PlanDemolish` | 없음(`_demolishSeconds`) | 그대로 남는다 |

돌려받을 창고가 차면 건물 자리에 떨어뜨린다. 헐 때 되돌려 받는 것은 아직 없다.

## 격자 — `BuildGrid` / `BaseGrid`

**칸마다 int 하나**(주인 번호). 칸마다 오브젝트·충돌체·타일을 만들지 않는다 — 성능 걱정의 답.

| 주인 값 | 뜻 |
|---|---|
| 0 | 빈 칸 |
| 양수 | 건물 `BuildingRecord.id` |
| `int.MinValue` (`Reserved`) | 비워 둘 자리(출격구·도착 지점·조립기 둘레) |
| `int.MinValue + 1` (`Wall`) | 맵 벽(필드 확보 지역, `SetWall`). 흐름장 Blocked, `IsNode` 아님. `_wallMask`가 기억 — `Clear`는 벽으로 되돌림, `Fill`은 벽 칸 건너뜀. 확보 지역 `MapBlocks.CanPlace`는 주인 있는 칸 거절 |
| 그 밖의 음수 | 자원 블록 `NodeOccupant(순번)` |

- 건물은 **정사각형**(2×2, 3×3 …). 확인·채우기 비용 = size². 주둔지 512×512 = int 26만(옛 50×36 = 1800)
- `_fromFieldMap` — 격자 = `MapGrid.Current` 원점·크기, 벽 = `Wall`. 확보 지역·**주둔지**(U-7) 둘 다. `_reserved` 원은 두 모드 다(BindMap 뒤). `FromFieldMap` = 맵으로 실제 만들어졌나(맵 못 읽으면 50×36 대체 → false)
- 블록 설치(M6)도 같은 배열에 1×1로. 넓은 필드에서 칸이 수십만이 되면 청크로 나눈다
- `BaseGrid`(씬 컴포넌트) — 오브젝트 위치가 격자 가운데. 처음 접근할 때 격자를 만든다(Awake 순서 무관)
- `BuildGrid.Area`(RectInt)·`OpenCells`·`AreaCenter` — 쓰는 땅 상자(U-7b). 기본 = 격자 전체. 맵 모드는 `BaseGrid.SetPlayArea`(BindMap 끝): 주둔지 = `BaseGrid` 오브젝트 칸에서 `MapGrid.FloodWalkable` 닿는 칸의 상자, 필드 확보 지역 = 걸을 수 있는 칸 전부의 상자. BaseCamp_0 = (5,25) 467×484, 열린 칸 129360. 쓰는 곳: 건설 시점 카메라 범위(`BuildPlacementController` + `_panMarginCells` 6), `OutpostSite` 구석(상자 모서리, 탐색 = max(10, 짧은 변/4)), `SpawnRing` 안쪽 방향, 광석 흩기
- (U-7c 리뷰) `IsPlayable(cell[,size])` = 상자 안 + 주둔지 flood 마스크(떨어진 주머니 뺌, 필드 = null) — 광석 후보·전초기지 `CanSit`. 맵 칸 막힘이 바뀌면 `MarkAreaDirty` → 다음 `Area`/`OpenCells`/`IsPlayable` 읽기에 `AreaRefresh`(=SetPlayArea, 512 = ~60ms) 한 번. `InitialOpenCells` = 첫 SetArea 값 → 광석 개수(다시 읽어도 같음). 광석 보장 중심 = `BaseGrid.SpawnPoint`(이 오브젝트, = 센터타워 가운데 (76,145)), 타워 기록 안 봄. `OnCellsChangedEvent(RectInt)` = SetWall 바뀜·ReserveRect·ReserveCircle → 미니맵 `MarkCells`
- 기즈모: 칸 선은 줄 수만큼, 플레이 중에는 주인 있는 칸을 색칠

**차지 순서가 중요하다** — 예약 칸 → 자원 블록(`ResourceFieldGenerator`, `_grid`가 있으면 칸에 맞춰 `_nodeCells`×`_nodeCells`) → 건물(`BaseBuilder`, `DefaultExecutionOrder(100)`). 블록이 시드로 늘 같은 칸을 먼저 잡아야 저장된 순번이 맞는다. **잔해도 칸을 차지한다.**

## 건물 — `BuildingDataSO` / `Building` / `BaseBuilder`

- `BuildingDataSO` — `Id`(**재사용 금지**, 아이템 Id와 따로), 크기, 프리팹, 레벨별 비용(`ItemAmount`)·짓는 초. 레벨 1 = 처음 짓기
- `Building` — 씬 표현. 상태는 기록에 있다. 짓는 중/완성 비주얼 전환. 기능 컴포넌트(수리 시설 등)는 `IsOperational`·`Level`·`OnChangedEvent`를 본다. 업그레이드 중에는 이전 레벨로 계속 돈다
- `Building` 비주얼 세 칸: 짓기 전(`_constructionVisual`) / 다 지음(`_builtVisual`) / 드론 기다림(`_planMark`). 빔 받는 곳 `_workPoint`
- 건설 디졸브(U-3): `_builtVisual` 렌더러가 전부 `_BuildRemaining` 있는 재질(`World_Block`)이면 레벨 0에도 `_builtVisual`을 켜고 `_constructionVisual`은 끔. 진행률 = 짓기 `Progress`(기다림 0 = 청사진) / 헐기 `1 − Progress` / 업그레이드 = 디졸브 없음. 렌더러별 MPB(`_BuildRemaining` = 1 − 진행률·`_BuildRect` = 발자국을 렌더러 오브젝트 공간으로), 도는 동안만 `enabled`(Update), 끝나면 `SetPropertyBlock(null)`(SpriteExtrusion 있으면 남은 양 0만). SpriteExtrusion·HitFlash는 블록을 비울 때 디졸브 값을 살린다. `Work`(BuildingWorkAnim, 런타임 칸 스프라이트) = `World_Overlay`(두께 0, 올림 0.4375) — `_SpriteRect` 없어 입체가 틀어진다. 정렬 = `StructureSort`(스폰 때, Object 층 아래 끝 기준 — [rendering](rendering.md#땅-물체-정렬--structuresort-v-2a)). 포탑(Sprite-Lit-Default)은 옛 짓는 중 그림. 확인 값 `BuildDissolve`
- 그림: BuiltVisual = 아트 슬롯 `Building_*`(칸 크기 Sliced) + 자식 `Work` 작동 시트 — `IBuildingActivity.IsBusy`(Fabricator·Workshop·ResearchLab·RepairBay·AutoMiner·CenterTower·AssemblyStation, 표현 전용)일 때만 돈다 ([rendering](rendering.md#아트-슬롯--artslottableso-결정-i))
- `BaseBuilder` — 기지 씬에 하나. 계획의 확인·지불(계획하는 사람의 창고에서), 기록 → 오브젝트, 드론 수 맞추기·배정. 카탈로그는 컴포넌트의 목록(전역 조회 SO를 만들지 않았다)

### 씬 구성 (주둔지)

`GarrisonMap`(0,0, U-7, order -200) + `MapChunkView`(`TileSet_Temp`) — `StreamingAssets/Maps/BaseCamp_0.gmap`(512×512)을 `SortieMap.LoadChecked`로 직접 읽어 소유(내장 캐시 X — 주둔지 로딩 `PreloadRegions`가 캐시를 버린다), **첫 스폰 칸 왼쪽 아래 모서리 = 오브젝트 자리(내림 정수)**로 `MapDataSO.SetOrigin`(원점 (-76,-145)) → `MapGrid.SetCurrent`·뷰 Bind. OnDestroy 해제·Discard. `FieldMap`은 안 둔다(`FieldMap.Current` = 필드 판정에 쓰임). MapBlocks 없음(블록 설치·드릴 X). 씬 `Environment/Background` 꺼짐.
`Base` 오브젝트(0,0) — `BaseGrid`(`_fromFieldMap` 켬, 예약: SortieGate·AssemblyStation·BuildPoint·ArrivalPoint 반지름 3) + `BaseBuilder`. 자식 `DroneDock`(-9,4)·`Buildings`. 센터타워(6×6) 칸 (73,142) = 월드 (-3,-3)~(3,3) — 짝수 크기라 가운데 = 스폰 칸 왼쪽 아래 모서리(0,0). 조립기(3×3) `AssemblerSpot` (-8.5,0.5) = 칸 가운데(칸 (66,144)) — 홀수 크기는 자리가 칸 가운데여야 `FootprintAt` 반올림(.5 → 짝수)으로 반 칸 밀리지 않는다(U-7b, 옛 (-9,0) → 그림이 (-8.5,0.5)). 출격구 (0,7) = 2칸 모서리. `ResourceField._grid` = 이 격자.
드론 프리팹 `03.Prefabs/World/ConstructionDrone`(드론 그림 `Unit_Drone_2_0` 0.9유닛 — 2026-12-08). 수리 드론은 `Unit_Drone_2_1`. 시험 건물(Id 1)은 지웠다(2026-12-16) — Id 1은 다시 쓰지 않는다.

### 건물 표 (2026-12-16)

카탈로그 순서 = 주둔지 `BaseBuilder._catalog`. 비용·시간·내구도는 전부 임시. 특수 부품이 드는 칸은 **굵게**.

| 건물 | Id | 크기 | Lv1 | Lv2 | 업그레이드가 여는 것 | 조건 |
|---|---|---|---|---|---|---|
| 파츠 제작소 | 2 | 3×3 | 구리 60·납 40 / 30초 | 구리 80·티타늄 30·**코어 1등급 2** / 90초 | 동시 제작 2. **연구 "기지 2차" 필요**(강한 제작법은 연구로 옮김, 2026-12-17) | |
| 작업장 | 9 | 3×3 | 구리 80·납 40·강철 20 / 40초 | 강철 60·회로 30·**무기 1등급 3** / 90초 | 동시 개량 2. **연구 "작업장 증설" 필요**(3단계는 연구 "개량 심화") | |
| 연구소 | 10 | 3×3 | 구리 80·납 40·회로 10 / 40초 | 강철 60·회로 40·**코어 2등급 2** / 120초 | 동시 연구 +1(연구소 레벨 합) + 2줄 이후 노드 — [research](research.md) | |
| 가공소 | 8 | 3×3 | 구리 60·납 40 / 30초 | 구리 80·티타늄 40·**코어 1등급 2** / 60초 | 동시 가공 2 | |
| 조립기 | 3 | 3×3 | 처음부터 | 구리 120·납 80·티타늄 40 / 60초 | 수리 시설 건설 | 하나만·철거 불가 |
| 수리 시설 | 4 | 3×3 | 구리 80·납 40 / 30초 | — | | 조립기 Lv2 |
| 센터타워 | 5 | 6×6 | 처음부터(드론 2) | Lv2 구리 200·강철 40·회로 20 / 90초(드론 3) · Lv3 강철 100·회로 50·고분자 30·**코어 2등급 2** / 180초(드론 4) | 건설 드론 수 | 하나만·철거 불가 |
| 자동 채굴기 | 6 | 2×2 | 구리 30·납 15 / 15초 | 구리 60·주석 30 / 30초 | 채굴 6초 → 4초에 하나 | 블록 옆 |
| 벨트 | 7 | 1×1 | 구리 2 / 1초 | — | | 돌림·예약 칸 위 |
| 기관포 포탑·유탄 포탑·방벽 | 11·12·13 | 2×2·2×2·1×1 | [defense](defense.md) 표 | | | |

내구도 500(코어 1000/1500/2000, 벨트 100). 2026-12-16 보강: 채굴 10배 → 비용 ×3~4, 시간 ½.

### 건설 드론 수 = 센터타워 레벨 (2026-12-16)
- `BuildingDataSO.Level.drones` → 계획 때 `record.jobDrones` → `Complete`에서 `record.drones`(maxHealth와 같은 길, 상태가 SO 없이 끝냄)
- `BaseState.DroneCount` = Σ `record.drones`, 0이면 `StartDroneCount`(2). 치트/시작 구성 `SetDroneCount(n)` = 덮어쓰기, -1 = 해제
- 업그레이드 끝 → `Dispatch(freedAt)` → 새 드론이 끝난 시각부터 맡음(꺼진 동안도)
- `BaseBuilder.AddBuilt`·시작 구성 = SO 값으로 다시 맞춤(`DronesOf`)
- 업그레이드 UI = 센터타워 창(`PopupCenterTower` 아래 줄)

## 치트 — `Tools > Cheats`

`[Cheat("묶음", "이름")]`을 **정적 메서드에 붙이면** 버튼이 생긴다(`Core/Cheat/`). 인자는 int·float·double·bool·string — 창이 입력 칸을 만들고 값은 EditorPrefs에 남는다. `[CheatInfo("묶음")]`(string 반환)은 묶음 머리의 상태 글(플레이 중 갱신). 목록은 `CheatRegistry`(런타임 — 나중의 게임 안 콘솔도 같이 쓴다).

| 묶음 | 있는 것 |
|---|---|
| 시간 (`TimeCheats`) | 지금·감은 시간·타이머 수 / 1분·10분·1시간·1일 감기, N초 감기, 오프라인 흉내 |
| 기지 (`BaseCheats`) | 드론·공사 목록(진행률·남은 시간) / 공사 전부 끝내기, 드론 수, 기체 앞에 짓기 계획(무료 선택), 전부 업그레이드·헐기 계획, 기다리는 계획 취소 |
| 아이템 | 창고에 모든 재료 N개 |
| 습격 (`RaidCheats`) | 습격 지금·예고로·끝내기, 전초기지 부수기·재건, 모든 건물 고치기 |
| 기체 (`MechaCheats`, `Combat/Mecha/`) | 대상 기체·좌우 무기 / 시험 무기 장착(부위 파괴) — 탑승 기체, 없으면 화면 가운데 가까운 내 기체(주둔지 세워 둔 것). 좌·우 → `PartBreaker` 1010, 뺀 무기 → 개인 창고(보급형은 버림) |

치트는 **정식 경로만** 부른다(무료 짓기도 비용만큼 든 임시 창고를 건네 같은 확인·지불을 탄다) — 치트로 본 결과가 실제와 같게.

## 건설 계획 UI (2026-12-01)

- **B** — 건설 모드(`BuildPlacementController`, 주둔지 씬에 하나). 켜져 있는 동안 조준·발사를 막는다(`UIInputBlocker`), 걷기는 된다. 기체가 없으면 안 켜진다
- 건설 창(`PanelBuild`)에서 건물을 고르면 마우스 칸에 미리보기(건물 그림, U-2) → **좌클릭 = 계획**(같은 건물을 계속 놓을 수 있다), 우클릭 = 고른 것 해제 → 한 번 더 = 건설 모드 끄기. ESC로 창이 닫혀도 꺼진다
- 모자라도 고를 수는 있다 — 놓을 때 까닭을 알린다(자리를 먼저 보고 재료를 모으러 갈 수 있게)
- 아무것도 안 고르고 선 건물을 클릭 → 건물 창(`PopupBuildingInfo`): 레벨·공사 진행률·다음 레벨 비용, 업그레이드·철거·계획 취소
- 미리보기(U-2) — `BuildingDataSO.PreviewSprite(out color)` = 프리팹 `Building.PreviewSprite`(`_builtVisual` 밑 그림 있는 첫 `ArtSlotSprite` → 없으면 첫 SpriteRenderer). 캐시 = `BuildingPreviewCache`(static Dictionary, SubsystemRegistration 비움 — SO 런타임 상태 금지). 칸 그림 `BuildingPreviewCache.Icon` = `_icon` → 미리보기. 비율 유지 맞춤(`PlaceGhost`). 색 = 그림색 × `_ghostTint`(흰 .55) / 못 놓음 `_ghostBlockedTint`(붉게 .65). 옛 `_validColor/_invalidColor` 이름 바꿔 씬 값 무시. 포탑은 받침 그림만
- **건설 창(U-2)** — 왼쪽 아래 좁은 창 368×620: 제목 → `TextInfo`(호버 > 고른 것: 이름 22·크기·시간) → `CostStrip`(창 하나, 줄마다 ✗) → `TextReason`(붉게 — 요구 까닭 > "재료가 모자랍니다") → 분류 탭(그림만 52칸, 호버 `TabTooltip`) → `GridLayoutGroup` 4열 76칸(`RowTemplate` = Icon + Blocked 덮개) → `TextStatus`(대기 N·공사 멈춤). 호버 = `UIHover`(EventTrigger ✗ — 휠·끌기 삼킴). `_hovered`가 보이는 목록에 없으면 Render가 비움
  - 순서 = `BuildingDataSO.Order` 안정 정렬(같으면 카탈로그 순). 기술 미해금(`TechEffects.IsLocked(data,1)`) = 숨김. 재료 부족 = 아이콘 α×`_dimAlpha` .35, 고를 수 있음. 다른 조건 막힘 = 덮개 + 클릭 토스트(안 고름)
  - 탭 그림 = 슬롯 `UI_BuildCat_{분류}` → 없으면 그 분류 첫 건물 `IconSprite`(`_icon` ?? 미리보기)
  - 조작 안내 `Hint`(바탕 + `TextHint`) — Awake에 창 부모(WindowLayer)로 옮겨 화면 아래 가운데. 창 숨김·인벤토리 숨김 따라감, OnDestroy에 지움. 키: 고른 것 없음 "클릭 정보 / 우클릭(끌기) 철거", 고름 "좌클릭(끌기) 깔기 / R 돌리기 / 우클릭 취소" + "P 공사 멈춤/잇기"
- **공사 멈춤(U-2)** — `BaseState.WorkPause.cs`. P(`BuildPlacementController.Update`, 입력 중 ✗) → `ToggleWorkPause` → `BaseCommand WorkPause`(21, arg 1/0) → `SetWorkPaused`. 터마다 `SiteState.WorkPausedMs`(멈춘 시각, 0 = 진행)
  - 멈춤: 타이머 다 끊음. `Arm`·`Dispatch`가 멈춘 동안 아무것도 안 함(`EnsureDrones`만). `FinishAll`도 일하던 것 없으면 끝
  - 표시 시계 `BaseState.WorkNowMs`(멈춤 = 멈춘 시각) — `BuildingRecord.Progress`·`IsDroneFlying`·`JobRemainingSeconds`·`ConstructionDrone`. 남은 시간 표시는 `WorldClock.RemainingSeconds` 대신 `BuildingRecord.JobRemainingSeconds`(작업 목록 건물 줄 `PanelBaseTasks.BuildProgress`도). 드론: 멈춤 중 `_orbitTime` 안 흐름(궤도 정지)·빔 끔. 다른 터 기록엔 WorkNowMs가 안 맞음(그 경로 없음). 손님 토스트 = `Run(cmd, done, out)` 답 성공 때만
  - 잇기: shift = 지금 − 멈춘 시각 → 일하던 기록의 jobDepart/Start/End + 나는 드론 depart/arrive에 더함, 쉬던 드론 freeMs ≥ 지금 → Arm + Dispatch. 모든 일 기록에 OnBuildingChangedEvent
  - 드론 일 전부(짓기·업그레이드·철거·`BuildJobType.Repair`). 재료 수리 `Repairs`·제작기·작업장은 별개
- 입력: `Controls.inputactions`에 `Build`(B) 추가 → `PlayerInput.OnBuildToggleEvent`. **`Controls.cs`는 유니티가 다시 만든다**

### 건설 시점 (2026-12-06)

건설 모드에 들어가면 **기체를 놓는다** — 카메라가 회전 없이(격자가 화면 축에 맞게) 돌아가고 넓게(× `_buildViewScale` 1.5) 보며, **WASD는 카메라를 옮긴다**(`CameraFollowEffector.EnterBuildView`/`PanBuildView`, 속도 = 화면 반높이 × 1.6/초). 기체는 선다(`UIInputBlocker.PushMove` → `PlayerMoveController`가 이동 입력을 0으로). 나오면 지금 자리에서 기체로 미끄러져 돌아가고 시점 각도로 부드럽게 돈다.

## 지휘 모드 (2026-12-14)

주둔지의 **기본 시점 = 건설 시점**. 기체에 타 있지 않으면 `BuildPlacementController`가 늘 켜져 있다(`HandleMechaChanged` → `SetActive(mecha == null)`, 첫 상태는 `Start`). 카메라는 대상 없이도 건설 시점을 돈다(`CameraFollowEffector.LateUpdate`).

| 누른 것 | 창 | 할 수 있는 것 |
|---|---|---|
| 건물 | `PopupBuildingInfo` | 업그레이드·철거·계획 취소·수리 중단 + **열기**(제작소·가공소 → `PanelFabricator`, 조립기 → `PanelAssembly`) · **출고함 받기**(`OutputBin.TakeInto`) |
| 센터타워 | `PopupCenterTower`(2026-12-16) | 격납고 목록 → 고른 기체의 출격·탑승·수리 + 센터타워 출고함 받기. [ui](ui.md#커맨더-코어-창--popupcommandercore-2026-12-16) |
| 세워 둔 기체(반경 `_mechaPickRadius`, 건물보다 먼저) | `PopupMechaInfo`(`Resources/UI/Base`, 처음 고를 때 `GarrisonUILoader`가 만든다) | 본문·버튼은 `MechaDetailView`(센터타워 창과 같은 부품): **출격**(탄 뒤 `SceneFlow.Sortie`, 수리 중이면 막힘) · **탑승**(시험 운전) · **수리**(가장 가까운 빈 `RepairBay.NearestFree`에 건다 — 주인은 누른 사람 `TryStart(…, ownerId)`) · **장비**(탑승 버튼을 실행 중 복제 — 타지 않고 `PanelInventory.OpenFor` → `InventoryOwner.Inspect`, 이 창은 닫음) · **탄종**(본문 줄 링크, 팔마다 맞는 탄 ≥2일 때만 — `TextLinkClick` → `CycleAmmo`, 칸 순서로 순환, 무기 개체 `LoadedAmmoId`에 남아 출격에 따라감) |

- **가장자리 스크롤**(2026-12-16) — 기체를 안 탔을 때 커서가 화면 가장자리 `_edgeScrollPixels`(12px) 안이면 그쪽으로(WASD와 같은 속도, 합쳐서 정규화). 창 포커스가 없거나 끌기·영역 헐기 중이거나 커서가 화면 밖이면 끈다. 에디터: `EditorWindow.mouseOverWindow`가 GameView일 때만(다른 창 위에서도 포커스가 남고 커서 자리가 가장자리에 남아 끝없이 흐르던 것 — 다듬기 1)
- **시점 범위** — `CameraFollowEffector.SetBuildBounds`(격자 + `_panMarginCells` 6칸). `PanBuildView`·`CenterBuildView` 둘 다 자른다. 지휘 시점 켤 때 `BuildPlacementController.SetActive`가 넣는다
- **센터타워로** — 입력 `CenterView`(Home·Space) → `HandleCenterView`. 탔으면(Space=활공) 무시, TMP 입력 칸 선택 중이면 무시
- 이름표 없음(U-1에서 뺌). `Resources/World/BuildingLabel` 프리팹은 안 씀(지우기 보류). 센터타워·조립기 `BuiltVisual` = `World_Block`(돌출)·`Work` = `World_Overlay`, `ConstructionVisual`은 Sprite-Lit-Default. 거점 핵심(`Building_StrongholdCore`)은 그림 슬롯 비어 그대로

- 탑승하면 지휘 모드가 꺼지고(입력 막기·건설 시점 해제) **B = 내려서 지휘로**(`Toggle`)
- 아무것도 저절로 타지 않는다 — 귀환 기체·시작 구성·조립기의 새 기체 모두 세우기만(`PlayerPilot.EnterScene`의 주둔지 분기, `GarrisonBootstrap.ApplyMecha`, `AssemblyStation.Execute`)
- 제작 창은 지휘 모드(기체 없음)에서는 거리로 닫지 않는다
- E 상호작용(`IInteractable`)은 탔을 때만 쓰인다 — 지휘 모드의 길은 전부 창 버튼

### 건설 모드 조작 더 (2026-12-08)

**나가기는 B로만**(2026-12-08 오후). 우클릭·ESC로는 안 꺼진다 — 건설 창 `_closesOnCancel` 끔. ESC는 끄는 중 헐기 취소 → 고른 건물 내려놓기 → (둘 다 없으면) 일시정지. **우클릭 한 번 = 그 칸의 건물 헐기**(끌면 영역). 헐 수 없는 건물이면 토스트, 빈 칸이면 고른 것 내려놓기.


- **휠 = 줌** — `CameraFollowEffector.ZoomBuildView`(한 칸 ×1.15, 건설 배율의 0.4~2.5배). 건설 모드에 들어갈 때마다 1로
- **우클릭 끌기 = 영역 헐기** — 끄는 동안 사각형(붉은 반투명)과 그 안에 걸친 헐 수 있는 건물(붉게)을 보여 주고, 떼면 다 지은 것은 헐기 계획·덜 지은 계획은 취소(돌려받음). 이미 헐기·업그레이드가 걸린 것은 뺀다. 못 헌 것(출고함이 남음 등)은 개수와 까닭을 알린다. 칸을 벗어나지 않고 떼면 예전 우클릭(고른 것 해제 → 건설 모드 끄기)
- **끄는 중 ESC = 취소** — `EscapeInterceptor`(UI/Common)가 창 닫기·일시정지보다 먼저 묻는다. 끄는 중이 아니면 ESC는 그대로 창을 닫는다
- **바닥 격자** — 주둔지 바닥은 `Gunner/GridBackground`(`Garrison_Grid.mat`, 원점·칸 크기 = 기지 격자, 선 굵기는 화면 픽셀 — 줌을 바꿔도 선이 끊기지 않는다, 5칸마다 굵은 선). 예전 셰이더 그래프는 선이 반 칸 밀려 있었고 가는 선이 픽셀에 따라 사라졌다. 필드는 그대로 `DummyGridMaterial`
- **자원 블록 크기** — 격자 위에서는 차지한 2×2칸의 0.92로 맞춘다(`ResourceFieldGenerator._nodeFill`). 전에는 프리팹 크기 1.4라 칸과 어긋나 보였다

## 건물 조건 (2026-12-06)

`BuildingDataSO`: `_removable`(끄면 철거 계획 거절 — 조립기), `_unique`(기지에 하나), `_requires` + `_requiresLevel`(먼저 있어야 하는 건물·레벨 — 수리 시설 ← 조립기 Lv2). `BaseBuilder.MeetsRequirement`가 확인하고 건설 창 줄에 까닭을 붙인다.

## 조립기 = 건물 (2026-12-06)

`Building_Assembler`(Id 3, 3×3, 철거 불가·하나만, Lv2 = 구리 30·납 20·티타늄 10 / 120초 — 임시). 프리팹은 씬의 조립기를 그대로 옮기고 `Building`·앞쪽 `InteractPoint`를 붙였다(`AssemblyStation._interactPoint`).

- **처음부터 서 있는 건물** — `BaseBuilder._preplaced`(데이터 + 씬의 자리 표시 `AssemblerSpot`). 기록에 없으면 다 지은 레벨 1로 적는다(`BaseState.AddBuilt`)
- **`BaseBuilder.Awake`에서 세운다** — 주둔지 규칙(`GarrisonZone.Start`)이 기체가 없을 때 조립기를 찾으므로 그보다 먼저. 자원 블록(Start)보다도 먼저 칸을 잡는다(늘 같은 자리라 블록 배치는 시드대로)
- 새 기체 자리(`AssemblerSpot/BuildPointReserve`)는 격자 예약·블록 비움 목록에 남겼다

## 주둔지 시작 구성 — `GarrisonLoadoutSO` / `GarrisonBootstrap` (2026-12-06, 새 게임 2026-12-24)

**판 밖 상태가 새것일 때 한 번만** 입힌다(창고·격납고 비었고, 건너온 기체 없고, 이 실행에서 처음, `SaveSystem.Continued` 아님). 필드에서 돌아왔을 때·이어 하기는 안 건드림.

- 기본 = **새 게임 구성 하나** `Resources/Base/GarrisonLoadout_NewGame`(`GarrisonLoadoutSO.NewGame`, `NewGamePath`). 씬 필드 없음(GarrisonScene에 옛 `_loadout` 값이 남아 있으나 안 읽음)
- 개발 구성 `08.SO/Base/GarrisonLoadout_Test` = 메뉴 `Tools/Save/새 게임 (개발 구성)`만 — `GarrisonBootstrap.UseOnce(so)` 다음 한 번
- 새 게임 구성(9-1): 탄 기체 `08.SO/Mecha/Loadout_NewGame` = 코어 TestCore · 왼팔 Hunter(1001) · 부스터 Booster1 · **오른팔 빔**, 적재 NormalSmall ×60. 개인 창고 Scatter ×1(오른팔용, 파츠라 개인 창고로). 공용 창고 NormalSmall ×120 · Copper 60 · Lead 30. 건물·드론 없음(센터타워·조립기는 `_preplaced`)

| 칸 | 개발 구성(`GarrisonLoadout_Test`) |
|---|---|
| 창고 | 재료 전부 ×100, 탄 ×300, 무기 4·드릴·부스터·기본 코어 ×1(파츠는 하나씩 새 인스턴스) |
| 탄 기체 | `Loadout_Test`(코어·Scatter·드릴·부스터 + 적재) |
| 건물 | 파츠 제작소 Lv1 (6, -4) — 막혔으면 둘레로 비켜 선다(`BaseBuilder.AddBuilt`) |
| 드론 | 3 |

주둔지 `Managers/GarrisonBootstrap`(실행 순서 -100 — 조립기(BaseBuilder.Awake) 뒤, 자원 블록·주둔지 규칙(Start) 앞). `_enabled`를 끄면 빈 손으로 시작. 탄 기체는 `MechaRecord.FromLoadout` → `MechaSpawner.Spawn`(도착 지점). 파츠는 `StorageRoute.Store` → 개인 창고, 수량 아이템 → 공용.

## 생산·물류 시설

파츠 제작소 · 수리 시설 · 출고함 · 센터타워 · 자동 채굴기 · 벨트는 [production.md](production.md)에 있다.

## 건물 내구도 (2026-12-06)

`BuildingDataSO.Level.maxHealth`(정수, 레벨별) → 기록 `BuildingRecord.health`·`maxHealth`. 최대는 **기록에 적는다** — 기지 상태가 데이터 없이도 레벨업을 끝내야 해서(씬 밖). 계획할 때 끝나면 될 최대를 `jobMaxHealth`로 같이 적고, 끝나는 순간 최대가 는 만큼 지금 내구도도 는다(처음 짓기 0 → 가득). `Complete`는 `ClearJob`이 `jobMaxHealth`를 지우기 **전에** 받아 둔다(2026-12-08 고침 — 그전엔 지은 건물이 0/0이었다). 처음부터 선 건물·시작 구성은 가득.

건물 창에 막대(`SimpleGauge`)와 "현재 / 최대", 다음 레벨 줄에 그 레벨의 최대. 깎기·부서짐·고치기는 [defense](defense.md).

## 건물 창 — `PopupBuildingInfo` (2026-12-06 정리)

머리(이름·레벨) · 내구도 · 공사 · **시설 상태**(수리 시설: 진행률·남은 시간·파츠 수·남의 기체인지 / 비었음, 제작소: 대기열·동시 제작, 건물 공통: 출고함 N·남의 건물인지) · 다음 레벨(시간·내구도 + 비용 칸) · 버튼(아래 격자 3열 — 열기·받기 = 주, 업그레이드 = 보조, 철거·계획 취소·수리 중단 = 위험. 수리 중단은 수리 중일 때만 보임·건 사람만 누름 · 열기는 기능 창이 있는 건물만 · 출고함 받기는 비어 있지 않을 때만). 센터타워는 이 창 대신 센터타워 창. 기능 창이 늘면 `HasFacility`·`OpenFacility`에 더한다. 시설 상태는 `AppendFacility`에 줄을 더한다.

**시설 게이지**(2026-12-08) — 내구도 아래 두 번째 막대(`_facilityGauge`). 채굴기 = 다음 하나까지(제목 "채굴 1/m" — `FormatRate`: /s·/m·/h), 수리 = 진행률, 제작소 = 첫 제작 진행률. 해당 없으면 숨긴다.

## 아직 없는 것

- 건설 모드의 실제 마우스 클릭 흐름(미리보기·좌클릭·우클릭)은 손으로 확인 전 — 같은 경로(`PlanBuild`)는 코드로 확인
- 헐 때 되돌려 받기, 잔해 치우기
