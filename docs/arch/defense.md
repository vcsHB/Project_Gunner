# 방어 — 건물 피격 · 포탑 · 습격 · 전초기지

파일: `GameFlow/Base/Defense/`, `BaseState.Defense.cs`, `Combat/Enemy/AI/IEnemyDirector.cs`, `UI/GameUI/Base/HudRaid.cs`.

## 건물이 맞는다 — `BuildingBody`

- 다 지은 건물 + `!IsWalkable`(벨트 제외)만 몸. `Building`이 만든다. `Health` ↔ `BuildingRecord.health`(정수) 다리, 저장 원본 = 기록
- 몸은 적·탄·**플레이어 기체도** 막는다. 비행은 통과. 아군 탄은 막히되 피해 없음
- 기체·적 Kinematic → 콜라이더로 안 막힘. `BuildingBody.ClampVelocity`(사각형 = 켜진 콜라이더 bounds, 부서지면 꺼져 통과) — `PlayerMoveController.SetVelocity`(활공 아닐 때)·`EnemyMoveController`(Walk만)
- `StructureBody.Build(parent,size,faction,max,health)` = 콜라이더+Health+TargetBase 공용 조립(전초기지도 씀). 거리 = 가장자리 기준(`TargetBase.DistanceFrom`)
- 부서짐 = `BuildingRecord.brokenMs`. 기능 판정은 전부 `IsOperational`(level>0 && !broken) — 새 시설도 이걸 본다
- 시간 작업 = `Pause`/`Resume(shift)`(제작·작업장·연구). 시설 추가 시 여기 연결

## 고치기

- `BuildJobType.Repair=4`. `BaseBuilder.PlanRepairs`가 1초마다(습격 중 X). 비용 `RepairCostOf` = 누적 건설비 × 잃은 비율 올림, **기지 창고 재료만**(특수 부품 제외). 시간 0초 건물 = 60초 기준
- 재료 부족 → 건너뜀(`IsRepairStalled`, 작업 현황·건물 창 표시). 수리 중 업그레이드·헐기 걸면 수리 취소·환불 먼저
- 습격 시작 → 수리 전부 취소·환불

## 포탑 — `DefenseTurret`

- 프리팹의 **BuiltVisual**에 `Agent`와 함께(공사 중엔 꺼져 있게). 무기 = 적 터렛의 `UnitWeapon`
- 탄 = `UnitWeapon.FireGate`에서 `BaseState.Storage` 한 발 하나. 피해 배율 `DamageScale`(레벨당 +30%)
- 처치 = `BuildingRecord.kills`

| 건물 | Id | Lv1 | Lv2 | 무기 |
|---|---|---|---|---|
| 기관포 포탑 | 11 | 구리40·강철15 / 20초 / 600 | 구리60·강철30 / 40초 / 780 | 14 × 6연발, 쉼 0.4초, 사거리 10, 지상·공중, 탄 3001 |
| 유탄 포탑 | 12 | 강철40·회로10 / 40초 / 800 | 강철60·회로20 / 60초 / 1040 | 45 폭발 반경 2, 사거리 12, 지상만, 탄 3007. 연구 22 "기지 방어" |
| 방벽 | 13 | 구리6 / 2초 / 400 | 강철4 / 4초 / 1000 | `_dragPlace` |

## 길 — `RaidFlowField`

- 센터타워에서 거꾸로 까는 가중치 거리장. 빈 칸 1, 블록·전초기지 못 지남, 건물 = 큰 값 + 내구도. 건물 변화 때만 다시(`_flowDirty`)
- 앞/뒤 버퍼(U-7c). `Begin` = `BuildGrid.CopyCells` → `_grid.Area` 안만 비용(밖 Blocked) + 타워 씨앗, `Advance(budget)` = 유효 pop budget개, 힙 비면 swap(`IsBuilding`·`IsReady`·`LastVisited`). `Build` = Begin + Advance(max). 질의는 앞 버퍼만 → 까는 중 = 이전 지도. 결과 = Begin 시점 칸 상태만(결정적)
- `RaidDirector`: `FlowStepBudget`=8000/프레임, 까는 중이면 새 Begin 안 함(dirty는 남음). `Begin()`→`StartFlowRebuild`+`_awaitFlow` → 다 깔리면 `FindSpawnCells`·`NextWave`. `RebuildFlow()` = 동기(치트·측정). BaseCamp_0: 동기 54ms(옛 280ms), Begin 5ms + 17프레임 최대 3ms, 도달 128058칸
- 걷는 적만. 비행은 직진·최근접
- 가장 싼 **경로 전체**를 고른다 → 약한 방벽이 멀면 가까운 멀쩡한 방벽을 뚫을 수 있다

## 습격 — `RaidDirector` (씬 "Defense")

- `RaidState{clockMs,count,held,scripted,firstRaidDone}`(뒤 셋 9-6, 옛 저장 = false = 평소). 주둔지 씬에서만 흐름. 점수 < 6 또는 센터타워 부서짐 = 정지
- 점수 `Score` = 센터타워 Lv×3 + Σ 나머지 레벨(벨트·방벽 제외). 시작 구성 = 5. **센터타워 이중 계산 금지** — 하면 6이 되어 새 게임부터 시계가 돈다
- 간격 20분·예고 60초. 파도 2(점수 20+ → 3), 파도당 3 + 점수/4, 다음 파도 = 전멸 또는 90초
- F1로 많이 감아도 예고에서 멈춘다
- 방향·구성 = `Seed`+`count` 시드. 표 = `Assets/08.SO/Base/RaidTable.asset`
- 마지막 파도 300초 넘으면 남은 적 물러남 = 성공
- 끝은 피해 콜백이 아니라 다음 `Update`에서(`_towerFell`)
- 파도 타이머(P-3) = 습격 시계 `_raidMs`(정수 ms, 저장 안 함)의 끝 시각: `_nextSpawnMs`(0.5초 간격, 첫 적 바로) · `_waveEndMs`(마지막 적이 나온 순간 + 90/300초, 0 = 아직). `_raidMs`는 `TakeMs`(Time.deltaTime 누적)로만 흐름 → 멈춤 0, 히트스톱 ×0.15, 얼어붙은 프레임은 `maximumDeltaTime`(0.333초) 상한, 감기(F1)·앱 내려감 = 안 흐름. 전의 float 누적과 같은 박자. 멈춤 중엔 `TickRaid` 타이머 부분 건너뜀
- 저장: 진행 중 금지. `Begin`에서 예고 직전 시계로 저장 → 끄면 없던 일
- 출격 차단 `SceneFlow.CanSortie`(습격 중·센터타워 부서짐)
- 실패 = `LoseStorage(200‰)` 칸마다 내림

### 확보 지역 습격 (C-5)

- IngameScene `FieldSite/Base/Defense`(RaidDirector만, 표 같음) — `Base`가 켜질 때만 `Current`. 상태 = `ActiveSite.Raid`(터별), 시계는 그 씬에 있을 때만
- `InField`(= !IsInGarrison): `Side` = `FieldSide` — `FieldAnchor(count)` = 맵 `Strongholds` 중 핵심 가운데서 ≥20칸, 시드(`SeedOf ^ 0x2c1b3c6d`)로 하나(캐시 키 seed·tower.id·map). 없으면 `SideOf`
- `FindFieldSpawnCells` = 앵커(없으면 가운데 + Side×40, 격자 안으로) 둘레 정사각 3·6·12…, `IsFree && IsReachable`, 핵심 15칸 안 제외. 못 찾으면 주둔지 변 규칙. 주둔지 고정 맵(`BaseGrid.FromFieldMap`, U-7)도 필드 규칙 먼저(변 규칙이면 열린 가장자리 ~250칸 밖에서 옴). 512칸 `RebuildFlow` ≈ 0.3초(에디터)
- `ActiveSite.Pending` → Phase None·시계 정지(`TakeMs` 버림). `HudRaid`도 숨김. `GarrisonUILoader`: 확보 지역 시작·`FieldSiteHost.OnEnabledEvent`에 `HudRaid`
- `PopupCenterTower.OpenPlanet`(확보 지역 = 출발) 습격 중 막음
- `RaidFlowField` 힙 키 `distance << 24 | index`(칸 16M까지 — 160×120 = 19200). 다시 깔기 ≈ 19ms(외곽 폐허). `_flowDirty` = 부서짐·지움·`FootprintOf`(cell·size·IsBuilt·IsBroken) 바뀜만(계획·취소·드론 X), `FlowRebuildMs`=250 간격(`_raidMs`)
- `SeedOf` = `SiteSeed(ActiveSiteId)` 기반(주둔지 = Seed 그대로). 정적 캐시 `ResetStatics`(SubsystemRegistration)
- 떠남(탈출·파괴·끄기): `Begin`이 `Raid.unfinished = InField` 저장 → `Finish`가 false. `TickClock`: unfinished && InField → 바로 `Begin` + 토스트 `ui.raid.resume`. 건물 내구도 안 고침
- `LoseStorage(‰, lost)`: 일반 = 아이템별 합계 내림 → `Storage.Remove`. 개체 칸 = 누적 ‰ 번갈아(첫 칸부터), 스택 그대로 `lost`에. 주둔지 짐은 lost 개체 `Release`
- 짐 = `Finish(won:false)` + InField → `LoseSite()`: `RecordRuins(CoreDataId, SiteCratePermille=500, crateCell=TryArrival 칸)` → `Pending=true`(이 판부터 적 지역, 떠날 때 버림) → `FieldRuins.SpawnCrate` → 토스트 `ui.raid.siteLost` → `SaveSystem.SaveSiteLost()`(inSortie=true, `SaveGarrison`은 Pending이라 안 됨). 폐허는 [base](base.md#폐허--fieldruins-c-6)

### 정해진 첫 습격 (9-6)

- 새 게임 안내(`GarrisonBootstrap`, `StartsTutorial`) → `held = true` = 평소 시계 멈춤(Phase None)
- `TickClock`: `held && !scripted`면 `TutorialDirector.ReleasesRaidHold`(안내 끝·꺼짐)일 때 풀고 평소대로, 아니면 None. TODO(멀티) 공유 held를 로컬 안내가 푼다 — 호스트 쪽 결정 필요
- `CallFirstRaid()`(안내 19 `_startsFirstRaid`, 매 판정): `!firstRaidDone`·!Active·아직 안 걸림이면 → `held = scripted = true`(풀렸어도 다시 세움), `clockMs = warnAt` → 평소 예고 60초 → `Begin`
- `IsFirstRaid = held && scripted` — 점수 < 6 무시(새 기지도 옴). `Begin`이 `_first` 기억, 적 `RaidTableSO._firstRaidUnits`(=DroneGun, 비면 점수 0 표) `PickFirstRaid`, 파도 `_firstRaidCounts`({2,3} → 2파도), 적마다 `Weaken`(체력 -30%·피해 -50% Percent, 정적 origin, ResetHealth). 적은 풀링 X(Destroy)라 리셋 불필요
- 건물 피해 ×`_firstRaidStructureScale`(0.5, 센터타워 포함): `RaidDirector.StructureDamageScale`(Active && _first일 때만, 매번 구함 — 끝나는 길 무관 저절로 1) → `BuildingBody`가 `Health.IncomingScale`로 실드·장갑 전 곱. 기록은 여전히 올림 정수. 값: 드론 2기 ≈ 2.4 dps(한 발 2 → 장갑 후 0.7) → 안 지켜도 센터타워 ~5분. 조립 적(Scatter+IronSpear)이면 ×0.5여도 27 dps·36초에 무너져서 첫 습격 적을 드론으로 한정
- `Finish`(이기든 지든): `_first`면 held·scripted 해제 + `firstRaidDone = true` → 평소 시계 0부터. 실패 규칙(LoseStorage) 그대로
- 예고 중 저장·끄기 = scripted 저장됨 → 다시 켜면 예고 이어감
- 재 본 값: 드론 2 → 센터타워(1000) 약 7/초 — 안 막으면 파도 2와 합쳐 떨어짐(직접 타거나 포탑)

## 적이 지시를 따른다 — `IEnemyDirector`

- `EnemyAIController.SetDirector` → 대상(`PickTarget`)·방향(`MarchDirection`)을 바깥이 준다. 없으면 필드 AI 그대로
- 구현 = `RaidDirector`, `OutpostSite`(사거리 안 포탑·탄 기체만)
- 협동(D-6): 습격은 호스트만, 적은 `NetWorldTransport`로 게스트에 비춤. `Nearest`가 `NetMechaView.All`도 노림. 게스트 `OutpostSite` = 거울(체력 무시, MirrorTick)
- 세워 둔 기체는 안 노린다(빗나간 탄은 맞음)

## 주둔지 기체 대파 — `MechaSpawner.Protect`

`Health.DeathGuard` → 부위 전부 0(장착 유지), 체력 1, 내림. `MechaPartHealth.KeepBrokenParts`. 필드 규칙은 그대로.

## 전초기지 — `OutpostSite`

- `OutpostState{placed,cell,stage,destroyed,health,clockMs}`. 자리 = 시드 구석, 자원 블록을 깐 **뒤에** 정함(기존 시드 배치 불변)
- 본체 내구도만 저장. 터렛·지키는 적은 씬 들어올 때 새로
- 파괴 → `LootContainer`(1등급 2~3, 단계 오르면 2등급 확률) + 60분 → 단계 +1(최대 5)
- 잔해는 **마지막 한 방이 `Player`일 때만**(`_lastHitByPlayer`, `Health.OnDamagedEvent`의 `origin is Player`). 포탑이 부수면 잔해 없음 + 토스트 `ui.outpost.destroyedNoLoot`. 치트 `DestroyNow`는 기체로 침(10-3, 출격 없는 농사 막기)
- 본체 4×4, 중장갑, 2000(단계마다 +25%), 둘레 3칸 건설 금지. 터렛 2(+1/단계, 최대 4), 지키는 적 2(+1/단계)

## 치트 "습격" — `RaidCheats`

## 없는 것

- 습격 보상 표·보스, 포탑 모듈·탄 고르기, 전투 중 수리
- 포탑·전초기지 전용 아트(적 터렛·자리표시 블록 재사용)
