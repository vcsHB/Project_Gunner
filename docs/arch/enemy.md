# 적

[아키텍처 목차](../ARCHITECTURE.md)로 돌아가기. 구현 현황은 [STATUS.md](../STATUS.md)에 있습니다.

## 적

- 협동 비춤(D-6): 게스트 적 = `Enemy.CreateRemote` + `NetEnemyView` — `Enemy.IsRemoteView`, AI·이동 꺼짐(`BecomeRemoteView`/`RemoteDriven`), DropLoot·OnAnyDeadEvent 없음, `UnitWeapon.FireRemote`·`UnitDetonator` VisualOnly. `Enemy.All` 목록. → [net](net.md#적월드--networldtransportpartial-4파일--netenemyview-gameflownet)

플레이어와 **같은 부품**을 쓴다. `Agent` 컴포지션, `Health`, `TargetBase`, `HitBox`,
캐스터, `Status<T>` — 적만 다른 길을 쓰면 같은 지형·상태이상·방어력에 서로 다르게 반응한다.

| 컴포넌트 | 하는 일 |
|---|---|
| `Enemy : Agent` | 데이터 주입과 죽음·드랍 |
| `EnemyMoveController` | Rigidbody2D 이동과 바라보기. **어디로 갈지는 안 정한다** |
| `EnemyAIController` | 상태 전환과 대상 선택 |
| `EnemyManager` | 스폰 |

### 머리와 다리를 나눈다

`EnemyAIController`는 **방향만 넘기고**, 실제 이동은 `EnemyMoveController`가 한다.
AI가 Rigidbody를 직접 만지면 둔화·기절·넉백이 걸릴 때마다 AI 쪽에도 같은 조건이 생긴다.
"못 움직이는 상태"의 판단은 이동 컴포넌트 한 곳에만 있다.

### 상태는 클래스다

`EnemyState` 파생이 상태 하나씩 맡는다(Idle / Chase / Attack). **MonoBehaviour가 아니다** —
상태가 컴포넌트면 적 하나에 컴포넌트가 상태 수만큼 붙는다.

지금은 셋뿐이라 `if`로도 되지만, 원거리 적과 보스가 들어오면 반드시 갈아엎게 된다.
상태를 나누는 비용은 지금이 가장 싸다.

**전환 경계마다 여유(hysteresis)를 둔다.** 쫓기 시작하는 거리(`DetectRange`)보다
놓아주는 거리(`LoseRange`)가 넓고, 사정권에 드는 거리보다 벗어나는 거리가 넓다.
같은 값이면 경계에서 상태가 매 프레임 뒤집히며 떨린다. (하체 회전과 같은 문제다)

### 공격은 선딜을 거친다

쿨타임만 두고 즉시 때리면 반응할 구간이 없어서 "붙으면 무조건 맞는" 적이 된다.
`AttackWindup` 동안 대상을 바라보며 기다리고, 그 시점의 자리에서 판정을 낸다 —
그 사이에 빠져나갔으면 안 맞는다. **회피가 성립해야 한다.**

판정은 `CasterBase`가 한다. 적이 직접 데미지를 계산하면 방어력·치명타·상태이상이
플레이어 무기와 다르게 걸린다.

### 거리는 프리팹에, 능력치는 데이터에

탐지·사정권은 `EnemyAIController`(프리팹)에, 체력·공격력·이동속도는 `UnitDataSO`에 있다.
앞은 몸집과 무기 길이가 정하는 값이라 비주얼과 같이 움직여야 하고,
뒤는 밸런스로 조정되는 값이라 아트를 건드리지 않고 바뀌어야 한다.

### 풀링하지 않는다

`Agent`와 `PoolableMono`가 둘 다 MonoBehaviour 직계라 `Enemy`가 양쪽을 상속할 수 없다.
`Instantiate`/`Destroy`로 가고, `Agent.OnDestroy`가 컴포넌트 `Dispose()`를 부르므로 상태가 새지 않는다.
스폰이 잦아지는 시점에 다시 본다. ([MILESTONE.md](../MILESTONE.md))

**역할 `EnemyRole`**(`UnitDataSO._role`, 표시 전용 — 판정에 쓰지 않음): None 0·Rusher 1·Ranged 2·Support 3·Drone 4·Elite 5, 뒤에만 추가. 테두리 색 → `HostileLook`/`EnemyRoleLookSO`([feedback](feedback.md))

### 적도 메카다

기본 적은 플레이어와 **같은 조립 경로**를 쓴다 — `EquipmentController` + `MechaPartController` +
`MechaAssembler` + 무장. 적만 다른 길로 만들면 모듈·탄종·과열·방어력이 한쪽에만 적용된다.

```
UnitDataSO.LoadoutTable         슬롯별 후보 (코어 / 좌팔 / 우팔 / 추진체)
      │ Roll()  ← GameRandom.World
      ▼
MechaPartController.ApplyEntries
      ├──▶ EquipmentController    슬롯에 끼운다
      │        ├──▶ MechaAssembler   코어 프리팹 생성, 소켓 마련
      │        └──▶ HandController   소켓에 무장 생성
      └──▶ Inventory              적재품(탄약)
```

**구성은 매번 굴린다.** 같은 종류라도 다른 조합으로 나온다. 손으로 만든 로드아웃 여러 개를
두고 고르는 방식도 있지만, 그러면 파츠가 늘어날 때마다 조합을 사람이 적어줘야 한다.

**`MechaLoadoutSO`를 런타임에 만들지 않는다.** ScriptableObject는 참조가 끊겨도 바로
사라지지 않아서, 적이 스폰될 때마다 하나씩 만들면 조용히 쌓인다. 굴린 결과는 재사용 리스트에
담아 `ApplyEntries`로 넘긴다.

**메카가 아닌 적도 있다.** `LoadoutTable`을 비워두면 조립하지 않는다 — 아래 [단일 기체](#단일-기체).

### 단일 기체

조립되지 않는 적(터렛·드론·부표·보스). **1기체 1무기** — 팔(`HandController`)을 쓰지 않고 `UnitWeapon` 하나를 총구 소켓에 단다.

**플레이어 무기와 섞지 않는다.** 같은 것은 탄(`Projectile`, `ProjectileLaunchData`)뿐이다. 플레이어 무기는 개량·과열·탄종·내구도가 핵심이고,
적 무기는 "언제 쏘는지 읽히는가"가 핵심이다. 플레이어 무기를 꽂으면 탄 무한·내구도 예외가 플레이어 코드에 섞이고,
적만 쓸 무기가 아이템 DB(루팅)에 들어간다. (처음엔 그렇게 했다가 2026-11-24에 걷어냈다.)

| 빠졌던 것 | 어떻게 |
|---|---|
| 무기 | `UnitWeapon`(소켓에) + `UnitWeaponSO`(**아이템 아님** — Id·루팅·인벤토리 없음). SO에는 **한 발**(투사체·위력·탄속·사거리·관통·폭발·맞히는 대상·반응 시간)만 |
| 공격 방식 | **SO 파생 타입**이 정한다(`CreatePattern()` → 기체마다 진행 상태 하나). `UnitBurstWeaponSO` 연발 → 쉼(단발·기관포·산탄이 수치 차이) / `UnitPrecisionWeaponSO` 조준선 → 고정 → 한 발, 또는 `_shots` > 1이면 **고정된 채 조준선을 따라 긋는 연발**(드론 — 연발 동안 조준선이 남고 쉼에 꺼진다). 새 방식 = 파생 하나 |
| 총구 | `UnitWeapon._muzzle` 하나, 또는 `_muzzles`(좌우 발사관) — 한 발마다 번갈아 |
| 박자 | AI는 "대상 쪽을 보고 있고 맞힐 수 있나"만 넘긴다(`UnitWeapon.Tick`). 단계(`UnitWeaponPhase`)는 이벤트로 나가 연출이 예고를 그린다. **쉼은 시각으로 잰다** — 사정권 밖에서도 흘러야 경계를 들락거려 쉼 없이 쏘지 못한다 |
| 정밀 사격의 회피 | 고정(`Locked`) 동안 포탑이 돌지 않고(`EnemyAIController.IsAimLocked`) 사정권을 벗어나도 상태를 놓지 않는다 — 예고한 한 발은 제 시간에 나간다. 죽으면 `Stop(cancel: true)`로 안 나간다 |
| 맞히는 대상 | `UnitWeaponSO._hitTargets`(지상/공중/둘 다). 탄 판정에 걸리고(`ProjectileLaunchData.targetTypes` → `CasterBase.OverrideTargetTypes`, 풀에서 나올 때 되돌림) AI도 못 맞힐 대상엔 안 쏜다(`CanHitTarget`). 범위 표시도 이걸 본다 |
| 거리 | 사격 거리 = **무기 사거리**(AI `_fireRange` 무시). 탐지 거리는 사거리보다 좁아지지 않는다 |
| 다리 | `EnemyMoveController._locomotion` — 걷기(구렁 가장자리에서 멈춤) / 비행(넘음) / 제자리(몸은 안 움직이고 바라보기만 돈다) |
| 포탑 | `_visualRoot`를 포탑 머리로 두고 `_turnSpeed`를 느리게. 무기는 머리의 소켓에 단다 |
| 피할 틈 | `EnemyAIController._aimFollowsFacing` — 대상이 아니라 **포탑이 보는 쪽으로** 쏜다. 보는 쪽과 대상 사이가 `_fireAngleTolerance` 안일 때만 방아쇠를 당긴다. 메카는 끈다(몸이 덜 돌았어도 대상 쪽으로) |
| 잔해 | `PartBreakFeedback._bodyRoot` — 그 아래 스프라이트가 잔해가 된다. 그림자·실드 원은 뺀다 |

판정 분류(지상/공중)는 다리와 따로 `TargetBase._defaultTargetType`이 정한다. 비행 다리를 달고 지상 판정일 수도 있다.

**공격 범위 표시** — `UnitRangeIndicator`(기체 `Root/RangeIndicator`). 지상 = 바닥 실선 원 + 옅은 채움, 공중 = 활공 높이(`_airLift`, 플레이어 `_glideHeight`와 맞출 것)만큼 띄운 점선 원. 색도 분류별. 공격 상태면 진해진다. 메시는 시작 때 한 번 만든다.

테스트 터렛 — 제자리 다리, 머리 60°/s, 체력 600. 무기는 `08.SO/UnitWeapon/`.

| 프리팹 | 무기 | 대상 |
|---|---|---|
| `Enemy_Turret_Test` | 기관포(연발 5, 쉼 1.4초) | 지상 |
| `Enemy_Turret_Sniper_Test` | 정밀(노림 1.2 → 고정 0.45 → 35 피해) | 둘 다 |
| `Enemy_Turret_Flak_Test` | 산탄 5발 × 2(대공) | 공중 |
| `Enemy_Turret_Cannon` | 대포 — 정밀(노림 1.0 → 고정 0.4 → 40 피해, 사거리 11) | 둘 다 |
| `Enemy_Turret_Missile` | 미사일 — 좌우 발사관 번갈아 4연발 → 쉼 3.5초, [유도 미사일](#미사일--맞는-탄-2026-11-26) | 둘 다 |

대포·미사일 포탑은 사용자 아트(`Unit_Turret_1.png` 시트, 정면 위). 포탑 머리(`Head`) 아래 몸·포신·발사관 스프라이트, 총구는 포신 끝.

### 떠 있는 적 — 드론·부표 (2026-11-25)

| | 사격 드론 | 자폭 드론 | 부표 |
|---|---|---|---|
| 프리팹 | `Enemy_Drone_Gun` | `Enemy_Drone_Bomb` | `Enemy_Buoy` |
| 다리 · 고도 | 비행 · 0.8 | 비행 · 0.7 | 제자리 · 0.35 |
| 판정 · 편 | 공중 · 적 | 공중 · 적 | 공중 · **중립** |
| 공격 | 조준 연발(`UnitWeapon_Precision_DroneGun`, 지상+공중, 사거리 6.5) — **편대 → 산개 → 조준선 → 6연발 → 자리 옮김**(아래 [편대](#편대--드론-2026-11-26)) | 몸이 무기 — 0.9 안이면 0.6초 멈춰 깜빡이고 폭발(반경 1.6, 60, 플레이어·중립) | 누구든 0.75 안 → 즉시 폭발(반경 2, 80, **전부**) |
| 죽으면 | 추락 → 잔해(회로 기판 1 + 고철 1) | 추락 → 땅에서 폭발 → 잔해 | 그 자리에서 폭발(0.12초 뒤 — 연쇄가 한 프레임에 안 몰리게) |
| 무리 | 4~6 | 3~5 | 배치(맵) |

**고도는 이동이 갖고(`EnemyMoveController._altitude`), 띄워 그리는 건 `UnitHoverFeedback`** — 플레이어 활공(`PlayerMoveController.Altitude` / `GlideFeedback`)과 같은 나눔. 띄우는 대상에 히트박스·총구가 같이 있다(보이는 곳에서 맞고 쏜다). 그림자는 제자리.

**폭발은 `UnitDetonator` 하나.** 자식에 폭발 캐스터(`CircleCaster` + `DamageCastEffector`)를 두고, 터질 때 떼어 내 고정 위력으로 쏜다(`DelayedCast`) — 몸은 부서지는 프레임 끝에 사라지므로 붙어 있으면 늦게 터질 수 없다. AI는 이 캐스터를 근접 공격으로 집지 않는다.

**적의 탄은 적을 맞히지 않는다** — `UnitWeaponSO._hitFactions`(기본 플레이어·중립)가 탄에 실린다(`ProjectileLaunchData.hitFactions` → `CasterBase.OverrideHitFactions`). 떼로 도는 드론이 서로 쏘지 않게. 중립은 맞히므로 **드론의 탄이 부표를 터뜨린다** — 유인 플레이가 된다.

**몰이 적(R-2)** — 체력 사격 드론 60 → 35 · 자폭 30 → 20 · 버즈 14(무리 5~7 → 5~8) · 호위 80 → 55. 정예(엘리트) 120 그대로(헌터 한 팔 ≈3~5초). 헌터 = 9×3점사, 열 11/100/냉각 30 → 첫 1초 ≈80, 지속 ≈34 dps

**진입 직후 고요(R-2)** — `EnemyIdleState.ShouldEngage`: `FieldMap.Current` 있고 판 시계 `HiveAlert.ElapsedMs` < `EntryCalmSeconds` 15s(경계 `Suppressed`면 고요 없음 — 훈련 중 시계 멈춤이 고요를 늘리지 않게. HiveAlert 없는 씬만 `Time.timeSinceLevelLoad`)면 먼저 안 덤빔. 예외 = 체력 깎임(맞음)·몸 거리 `EntryCalmCloseRange` 4 안·편대 경보. Director(습격·전초기지) 경로는 Idle 앞에서 갈려 상관없음. 훈련조(10단계)는 15초 뒤라 상관없음

**간격 유지** — `_separationRadius` 안의 같은 다리 동료를 서로 민다. 길찾기가 아니다.

### 편대 — 드론 (2026-11-26)

`EnemySquad` — MonoBehaviour가 아닌 무리 하나. `EnemyManager.Spawn`이 무리를 찍을 때 프리팹이 편대를 쓰면(`EnemyAIController._formationSpacing` > 0) 묶는다. 씬에 직접 놓은 것은 편대가 없다.

| | 평시(Idle) | 목표를 보면 |
|---|---|---|
| 대장 = 살아 있는 첫 멤버 | 집(스폰 자리) 반경 `_patrolRadius` 안을 느리게(`_patrolSpeed`) 순찰, 지점에서 잠깐 쉼 | **경보**(`Alert`) — 쫓는 멤버가 매 틱 갱신, 1.5초 끊기면 풀림 |
| 나머지 | 대장 뒤 V자 자리(대장이 보는 쪽 기준). 대장 속도 + 거리 비례로 따라잡는다 | 경보 중이면 놓치는 거리 안에서 같이 쫓는다 |

자리 번호는 **살아 있는 순서** — 대장이 죽으면 다음이 대장, 빈자리는 당겨진다.

**공격 중 이동 `_attackMove`** — 서서(`Stand`) / 돌기(`Strafe`, 옛 사격 드론) / **옮기기(`Reposition`)**. 옮기기는 대상 둘레 `사거리 × _strafeDistance` 위의 각도 하나를 자리로 잡는다. 처음 각도 = 지금 있는 쪽 + 편대 자리 번호 × `_scatterStep`(산개). 자리에 닿아야 방아쇠를 당기고, 노리고 쏘는 동안은 선다(조준선이 흔들리면 못 피한다). **쉼이 시작되면** 각도를 35~80° 굴려(`GameRandom.Combat`) 다음 자리로 간다.

**물러나기 `_kiteDistance`**(0 = 끔, 롱샷 8·멘더 3.5·사격 드론 4 — 옮기기 자리 `HoldDistance`보다 kite + 1이 1.1 이상 짧게, 아니면 Chase/자리↔물러나기 왕복) — `EnemyAttackState.TickKite`, 이동 종류보다 먼저(호위 막기는 예외). d(`DistanceToTarget`, 몸 가장자리) < kite → 켜짐, d ≥ kite + 1 → 끝. 충전·고정·쏘기 중·`IsAimLocked`이면 선다(막힘 측정도 멈춤). 한 번 최대 `KiteMax` 2.5초(움직인 시간), 끝나면 이유 무관 `KiteRest` 3초 서서 쏨. 막힘 = `StuckWindow` 0.5초에 `StuckDistance` 0.3 미만 이동 → 끝. 방향 = `KiteDirection`: 뒤 0·±40·±80°, 한 걸음(1.2) 앞과 그 가운데(0.6)가 `Move.CanStepTo(me, 점)` 거짓(벽, 걷기면 `NoLandingZone.Contains`(구렁 포함)를 그 점 + 가는 쪽 `_edgeMargin` 앞 2점 — ClampWalk와 같은 여유, 옆·뒤 안 봄(가장자리에 붙어도 떨어지는 쪽 고름)·`BuildingBody.Overlaps`)이거나 거기서 대상 `IsSightBlocked`면 다음, 다 막히면 zero → 끝. 물러나는 틱은 `ready = false`(새로 안 노림). 끝날 때 자리 각도 = 지금 쪽, 옮기기면 `ClaimSpot`(레지스트리). 물러나는 틱·`EndKite`에서 `_lastPhase` 갱신(같은 틱 `TickReposition`이 쉬기 시작으로 보고 자리를 또 굴리지 않게). `Enter`에서 `_kiteRestLeft = 0`. 옮기기: `PullOffWall`된 자리의 `DistanceToTargetFrom` < kite면 `_spotLeft = 0`(지금 자리에서 쏨).

**자리 예약** — `AttackSpotRegistry`(대상별 표). 자리를 잡을 때 같은 대상을 노리는 다른 적(편대가 달라도)의 자리와 `_spotSpacing`(2.2) 이상 떨어진 각도를 원하는 쪽에서 가까운 것부터 찾는다. 공격 상태를 나가면 내놓는다. 이동 중 겹침은 간격 유지(`_separationRadius` 1.8)가 맡는다.

**탄 거리와 사거리는 따로** — `UnitWeaponSO._travelRange`(0이면 사거리). 사거리 끝에서 탄이 뚝 끊기지 않게 드론은 9 / 14.

### 소대 — 엘리트 + 호위 (단계 7-1)

`SquadDataSO`(`08.SO/Squad/Squad_*`) = 편성. 맵 파일 `enemies[].squad`(카탈로그 키, `MapRefCatalogSO`) → `EnemySpot.squad` → `FieldEnemySpawner.Spawn` → `EnemyManager.SpawnSquad`. 규모는 편성 표, `RegionThreat.EnemyCount` 배율 안 씀(`EnemySpot.CountAt`).

| 위협 | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| 대장 위협 | 1 | 2 | 4 | 5 | 5 (`LeaderThreat` = +1, 3부터) |
| 호위 | 1 | 2 | 2 | 3 | 3 (`EscortsAt` — 위협 1 = 편성 −1, 최소 1) |
| 피해(대장·호위) | −25% | - | - | - | - (`RegionThreat.FirstThreatSquadDamage`, `EnemyManager.SoftenFirstThreat` — 소대만. 위협 Percent에 더해짐) |
| 드론 편대(따로 `SpawnGroup`, 위 `_droneOffset`) | 0 | 3 | 3 | 3 | 3 (`DronesAt`) |
| 소대 수 | 1 | 1 | 1 | 1 | 2 (`CopiesAt`, 둘째는 옆 `간격×3`) |

`EnemySquad(members, home, data)` — data 있으면 소대:
- 대장 고정 = 첫 멤버. `Leader`는 대장 죽으면 null(편대처럼 승계 안 함)
- 대열 간격 = 편성 값(`SpacingFor`). 순찰 = **자동 고리** `SquadPatrolRoute`(답 A, 경로 타일 없음):
  - 맵 `MapDataSO._squadPatrolShape`(`PatrolShapeType` Ring 0 8점 / Square 1 모서리+변 가운데 8점 / FigureEight 2 렘니스케이트 10점) · `_squadPatrolRadius`(칸, 기본 12, 0 = 고리 없음 → 옛 방식 `PatrolRadiusFor` 안 아무 데나). 맵 파일 속성
  - `EnemyManager.SpawnSquad(…, map, seedCell)` → `EnemySquad.SetRoute`. 회전·방향 = 소대 자리 칸 정수 해시(난수 X). 위협 5 둘째 소대 = 같은 seedCell, 옆 집 → 나란한 고리
  - 지점 스냅: 벽(`OverlapsWall` 몸 반경)·구렁(걷기) → 집 쪽으로 최대 반까지 당김 → 둘레 3칸 빈 칸. 집에서 `FieldPathMap` 거리 없음(45칸 상한) = 뺌. 2점 미만 = 고리 없음
  - 대장 Idle `TickRoute`: `RouteIndex`(소대에 남음) 차례로, 닿거나 구간 시간 초과 → 다음. 구간 시간 = `RouteLegTimeout` 거리 / (MaxSpeed × PatrolSpeed) × 2 + 2, 최소 8초(엘리트 1.2/s, 9.2칸 → 17.3초). 편대 고정 8초를 쓰면 한 변을 못 가 점을 건너뜀. `PauseEvery`(4, 8자 5)마다 `RollPatrolPause`. 곧장 막히면 고리 전용 `FieldPathMap`. Idle `Enter` = `NearestIndex`(곧장 갈 수 있는 것 먼저) → 놓친 뒤 가까운 지점 복귀. 호위 대열·교전은 그대로
  - 확인(플레이): 외곽 폐허 소대 8점 모두 살아남음(일부 안쪽으로 당김), 지점 차례로 진행, 다른 자리로 옮기고 Idle 재진입 → 가장 가까운 지점
- 싸울 때 호위 `Screens` → `ScreenSpot` = 대장 + (대상 방향 × min(`_screenDistance`, 거리/2)) + 옆 × 슬롯 × `_screenSpread`. Attack `ScreenTick`(대장→자리 `ClipLine`, 자리 닿으면 `StandAndFace`), Chase는 곧장 갈 수 있으면 자리로, 막히면 길 지도
- 대장 `AgentHealth.OnDeadEvent` → `Disband`: 호위 `LeaveSquad`(혼자 싸움). `SquadLeaderLostType` Scatter/Berserk/Mixed(홀수 번째만) — 광폭 = `UnitWeapon.RestScale` = `_berserkRestScale`(0.5). 버스트 `BeginRest`·정밀 `Rest`가 곱함

기체: `Item_Unit_Elite`(9011, `Enemy_Elite` = `Enemy_Test` 변형 프리팹(R-4, 그림 슬롯 `Unit_Elite` 따로), 체력 120) · `Item_Unit_Escort`(9012, `Enemy_Escort` = `Enemy_Drone_Gun` 복제 → Walk·고도 0·Ground·추락 끔·호버 끔, 체력 80). 엘리트 드롭 = `UnitDataSO._guaranteedSalvageTier`(1) — `RollLoot(results, threat)`가 계열 굴림 + `RegionThreat.SalvageTier`로 특수 부품 하나 확정. `WreckLoot`·`Enemy`가 `Threat`을 넘긴다.

배치: `OuterRuins.gmap` (-28,-12) 셀 소대 Scout(옛 TestEnemy_x1 자리).

### 시험 상대 (단계 11-4)

| 유닛 | Id | 프리팹 (복제 원본) | 값 | 상대 |
|---|---|---|---|---|
| 셸백 `Item_Unit_Pillbug` | 9014 | `Enemy_Hive_Pillbug` (`Enemy_Escort`) | 체력 420·속도 1.8·Heavy + `deflective`. 몸 반경 0.88, 무기 `UnitWeapon_Burst_MachineGun`, `_attackMove` Stand, 회전 140. 갈색 틴트 | 일반 탄 ≈34%(도탄 52%·×0.7), 랜스 ≈115%, 토치 직격 50% + 작열(장갑 무시), 시커 90%(폭발 −1 = 도탄 없음) |
| 버즈 `Item_Unit_Gnat` | 9015 | `Enemy_Hive_Gnat` (`Enemy_Drone_Bomb`) | 체력 14·속도 9·무리 5~7, 가속 40, 탐지 22, 자폭 22/반경 1.1/퓨즈 0.35/발동 0.7. VisualGroup ×0.45 연두 + Head 밑 `Wing_L/R`(임시 날개, 탄처럼 안 보이게) · Base 콜라이더 반경 0.355(월드 0.16 유지) | 시커 락온(Active·Enemy 편), 토치 원뿔 |

- 드롭 = 복제 원본 표(장갑병 0.6·최대 2, 버즈 0.15)
- 배치 지역 셀 장갑병 (40,30)·(110,90), 버즈 (35,59)·(85,84)
- 치트 "전투 > 시험 상대 소환 (갑각·떼)" (`EnemyCheats.SpawnTestFoes`)
- 아트 슬롯 `Unit_Pillbug`·`Unit_Gnat`(`ArtSlotSprite` 연결)

### 적 넓히기 (단계 11-5)

| 유닛 | Id | 프리팹 (복제 원본 Pillbug) | 값 | 상대 |
|---|---|---|---|---|
| 버클러 `Item_Unit_Shieldbug` | 9019 | `Enemy_Hive_Shieldbug` + `UnitFrontGuard`(반각 60) + Head/Plate 판 | 체력 380·속도 1.5·Heavy(갑각 아님), 기관총, Stand, 회전 80, 탐지 14. 청회색 ×1.0 | 정면 탄 직격 0, 옆·뒤 정상. 폭발(−1)·작열은 막지 않음 → 시커·토치, 돌아 들어가기 |
| 롱샷 `Item_Unit_Bombardier` | 9018 | `Enemy_Hive_Bombardier` | 체력 200·속도 1.9·Light. `UnitWeapon_Precision_Bombardier`(저격 복제: 45, 사거리 16, 차지 1.4 + 잠금 0.5 조준선, 쿨 3.2, 탄속 26), Reposition, 탐지 18. 주황 ×0.8 | 조준선 보고 피하기, 빠른 접근 |
| 멘더 `Item_Unit_Aphid` | 9017 | `Enemy_Hive_Aphid` + `UnitRepairAura` + `UnitRepairAuraFeedback`(Root/AuraRing LR) | 체력 220·속도 2.1·Light. 반경 6·1초마다 14·가까운 4기(자기 제외), 약한 기관총 `UnitWeapon_Burst_Aphid`(4×3), Reposition. 연두 ×0.65 | 먼저 잡기. 고리 = 펄스 이벤트 구독 |
| 트랩도어 `Item_Unit_Antlion` | 9016 | `Enemy_Hive_Antlion` + `UnitBurrow`(`_body` VisualGroup, `_mound` Mound) | 체력 300·속도 3.0·Heavy. 숨음 = TargetType None(미니맵·조준 안 잡힘)·몸 끔·흙더미. 기체 5 안 또는 Director 받으면 0.45s 솟음(사격 안 함) → Out, 다시 안 숨음. `UnitWeapon_Burst_Antlion`(6×6발 부채 40, 사거리 6.5, 지상만), Strafe, 회전 220. 모래 ×0.9 | 매복 — 좁은 길 조심, 산탄 맞대응 |

- AI: `EnemyAIController`가 `UnitBurrow.Holds`(Hidden·Emerging)면 사격 취소·정지·return (Director보다 먼저)
- 순서: `TargetBase.SetTargetType`이 먼저 `EnsureInitialized` → 다른 컴포넌트 AfterInitialize가 먼저 None을 걸어도 기본값으로 안 덮임. 콜라이더는 `Base` 하나(VisualGroup 아래 HitBox) → 숨으면 꺼짐(런타임 확인)
- `MapBlocks.CanPlace`는 숨은 트랩도어도 막는다(일부러 그대로) — 무시하면 블록 안에서 솟아 끼임. 대신 숨은 자리에 블록이 안 놓여 위치가 드러난다
- 드롭·구성 = Pillbug 복제
- 소대 `Squad_ShieldLine`(대장 Bombardier, 호위 Shieldbug ×2, screen 3.5, 대장 잃으면 Scatter, 드론 = Bombardier ×1 offset −4) · `Squad_Nurse`(대장 Aphid, 호위 Pillbug ×2, screen 2.5, Berserk, 드론 Gnat ×4). 순찰 10. 위협 2부터 드론 줄
- 맵 에디터 팔레트 = `UnitDataSO`마다 적 + 카탈로그 소대(ShieldLine·Nurse·Scout)
- 배치 지역 셀: 방패 (30,22) · 포병 (60,38) · 트랩도어 (50,70)·(103,50) · 멘더 (113,90)(장갑병 옆) · Nurse (130,30) · ShieldLine (128,88). 적 자리 34
- 하이브 경계 증원 `_units`(IngameScene)에 방패·포병·트랩도어 더함(멘더·소대 아님)
- 치트 "전투 > 새 적 소환 (방패·포병·수선·매복)" (`EnemyCheats.SpawnRoleFoes`)
- 아트 슬롯 `Unit_Shieldbug`·`Unit_Shieldbug_Plate`·`Unit_Bombardier`·`Unit_Aphid`·`Unit_Antlion`·`Unit_Antlion_Mound`
- 테스트 `DamageTests.FrontGuard_BlocksFrontShotOnly`

### 보스 — 다부위 (단계 7-2)

`Combat/Enemy/Boss/`. 보스 = 보통 `Enemy` 프리팹 + `BossController`(IAgentComponent) + 자식 `BossPart`들. 몸 구성은 프리팹마다.

- 맵: 파일 `enemies[].boss` true(unit = 보스 유닛 Id) → `EnemySpot.boss` → `FieldEnemySpawner.Spawn` → `EnemyManager.SpawnAt` 1기(위협 배율 없음)
- 피해 경로: `HitBox.BossPart`(GetComponentInParent, 지연) → `DamageCastEffector`가 `DamageData.bossPart`(실드 HitBox면 null) → `Health.ApplyDamage`가 `_parts.TryAbsorb` 앞에서 `bossPart.TryAbsorb` → 흡수하면 몸 피해 없음. 부서진 부위는 흡수 안 함 → 몸으로 감
- `BossPart`: 자기 체력, 부서지면 자식 Collider2D 끔 + `_visuals` 색 `_brokenTint`. `OnBrokenEvent`. 인스턴스화라 풀 리셋 없음(`ResetPart`만)
- 부위·약점 콜라이더 = 트리거(E-1): `AfterInitialize` → `MakePartCollidersPassThrough` — BossPart 밑·`_weakPoints` 밑·`HitBox.DamageMultiplier > 1`이고 중심 밖이면 `isTrigger = true`(프리팹은 그대로). 딱딱한 게 하나도 안 남으면 안 바꾸고 경고. 확인: 거미·공성자·선회자 다 Base만 딱딱. 다리(몸+3칸)가 보이지 않는 벽이던 것. Caster는 트리거도 맞힘(ShieldHitArea와 같음). 몸통 Base만 딱딱
- 부위 번호: `IndexOfPart`/`PartAt` — 넷 Hits `bp`, 맞은 부위만 번쩍임(`HitFlashFeedback`)
- 부위 파괴 → 이동속도 Percent modifier(origin = 부위, `_slowPerBrokenPart` -0.12) + `FX_Explosion_Small` + `PartBreakFeedback.RaiseBroken`(멈칫). `_collapseEvery`(2)개마다 주저앉음: Stun(`_collapseDuration` 3) + 무기 `FireGate` 닫힘·`Stop` + `_weakPoints` 켜짐 + 몸 `_bodyVisual` y × `_collapseSquash`
- 페이즈: 체력 비율 `_phaseThresholds`(0.667/0.333) 이하 → 오르기만. 마지막 페이즈 = 모든 무기 `RestScale` × `_lastPhaseRestScale`(0.75). `OnPhaseChangedEvent`
- 무기: 첫 `UnitWeapon`(Agent TryAdd) = 주무기, AI가 쏨. `_weapons[]`의 나머지는 컨트롤러가 `Initialize`·`Tick` — AI Attack + 대상 + 안 주저앉음 + `fromPhase` + `mount` 부위 안 부서짐 + 사거리
- 소환: `_summonFromPhase`(2)부터 `_summonInterval`(9)마다 `_summonCount`(2), 살아 있는 것 `_summonMaxAlive`(4)까지. 자리 = `EnemyManager.ScatterAround(보스, 3, 3)`
- 부른 적(소환·증원) = `SpawnCalled` → `EnemyManager.SpawnAt`(`_alive` → `ClearAll`이 지움) + `GrantsExclusiveReward`·`DropsPartSalvage`·`CountsForContracts` false(`ContractTracker`가 처치 수에서 뺌). 매니저 없으면 `Enemy.Create`
- 끝내기 일격: `HandleHealthChanged`는 `current <= 0`이면 무시(`SetHealth`가 `Die`보다 먼저 이벤트) — 죽는 타격에 페이즈·증원 없음
- 싸움터 `BossArena`(`_closeEntrance`, `_arenaRadius` 14): 로컬 메카가 반경-2.5 안, 또는 `IsTargeting(mecha)`(AI 대상 Owner = 로컬 메카)면 반경-1 안 → 닫힘(빨간 LineRenderer 고리). 보스 죽음 = `Release`(영구 열림), 메카 없음/죽음 = 열림. 벽 타일 아님 — `PlayerMoveController.SetVelocity` → `BossArena.ClampVelocity`(가장자리 바깥 성분 제거, 반경+1 밖 몸은 무시). 적·탄은 안 막음
- `BossController.Current`(static, SubsystemRegistration 리셋) — `HudBoss`용(`IsEngaged` = 싸움터 닫힘 또는 AI 대상). 협동 때는 보스마다 다시
- `BossPart` 부서짐: `_brokenTint` 0.16 + 불씨 깜빡임(`_emberColor`, 1.2초, Update) + `_smokeEffect`(None, ART FX_Smoke)
- 처치 알림: `DecideReward` → static `BossController.OnBossKilledEvent(name, first)` → `HudBoss`(OnEnable 구독)가 `Toast`("직조자 격파", 처음이면 첫 처치 문구). `BaseState.RunBossKillLog`(BossKillEntry name·first, 저장 X) → `PlayerPilot.LeaveScene`이 `RunResult.BossKills`로 복사 후 `EndRunBossKills`가 비움 → `PanelRunResult.AppendBossKills`
- 보상(답 D·J): `HandleDead` → `DecideReward` — `GameRandom.World.Value`(늘 한 번) < `_repeatRewardChance`(0.25) 또는 `BaseState.Current.MarkBossKill(Data.Id)`가 처음 → `Enemy.GrantsExclusiveReward`. 부서짐(뒤)에서 `RollLoot(results, threat, exclusive)` — 확정 칸 = `UnitDataSO._exclusiveReward`(거미 = 신경핵 7012; 비면 특수 부품 `_guaranteedSalvageTier` 2). 나머지 `_loot` 표는 그대로
- 기록(J): `MarkBossKill` → `PendingBossKills`(안 저장). 처음 = BossKills·Pending 둘 다 없음(한 판 두 번 = 두 번째는 처음 아님). `EndRunBossKills(extracted)` — `PlayerPilot.LeaveScene`(recordResult, 로컬만, `carried`) · 출격 시작(`startsRun`) · `RunController.StartNewRun`에서 false. 탈출 = BossKills로, 파괴 = 버림 → 다음 판 다시 처음. 출격 중 종료 = 버림
- 다리 보상: `HandlePartBroken` → `DropPartReward` — `GameRandom.World.Value`(늘 한 번) < `_partDropChance`(0.35) → `_partDrop`(자이로 7011) `WorldItemSpawner.Spawn` 다리 자리. 6개 기대 ≈ 2.1

거미 `Enemy_Boss_Spider`(`Item_Unit_Boss_Spider` 9013, 표시 이름 "직조자", 체력 1500, 속도 2.2) = `Enemy_Escort` 복제. 몸 `Base` HitBox ×0.35(반경 1.6), 다리 `Legs/Leg_0~5`(BoxCollider2D + HitBox + BossPart 160, 그림 없음 — 판정만), 약점 `WeakPoint` HitBox ×2(꺼져 있음). 주무기 기관총(`GunSocket`), 포(`CannonSocket`, 앞다리 Leg_0 달림), 미사일(`MissileSocket`, 페이즈 1부터). 소환 = 사격 드론. 배치 = 하이브 경계 투하(R-3, 외곽 폐허 고정 자리 (120,48) 지움).
- 그림(다듬기 2-4) = 사용자 배치(GarrisonScene `Boss_Spider_Visual`, 기준)를 그대로 옮김. 스프라이트 `Unit_SpiderType_*`, 재질 `Unit_Common`
  - `VisualGroup/LegRoot`(`SpiderLegRig`) → `Leg_Right/Left_Front/Middle/Back`(엉덩이, s0.8, 회전 = 다리 방향) → `Leg_0_1`(윗마디 `Leg_1_0`, o2) → `Leg_0_1 (1)`(아랫마디 `Leg_1_2`, o1, (0,3.1)) → `Foot`(`Leg_1_1`, o1, (0,0.91), s2, rz45). 다리 길이 ≈3.21(월드)
  - Base 그림 = `Base/Visual`(s1.7, o4, 안 돎 — 판정 `Base` 밑). 몸 = `Head/Visual`(Body, s1.3, rz34.7, o5, Head와 같이 돎). 약점 o7. 몸·다리 ArtSlotSprite 없음(슬롯은 카탈로그에 남음)
  - `_legs` 순서 = RF·RM·RB·LB·LM·LF = `Legs/Leg_0~5`(BossPart·콜라이더). 이웃 비트(`BuildNeighbors`: 같은 쪽 y순 앞뒤 + 맞은편 같은 순번) → 삼각 보행 {RF,RB,LM}·{RM,LB,LF}가 저절로. Leg_0 = 오른 앞(포 달림). bend {1,1,-1,1,-1,-1}
  - 쉼 자세 = 놓인 자세(Awake에서 발 자리·마디 길이·회전 오프셋 읽음). 발 쉼 자리 = 엉덩이(`HipPoint` = 몸 틀 `_frame`=rig.parent 기준, 처짐 안 섞임) + 놓인 거리 × `_restReach`
  - 걸음: 발은 월드에 박힘. 듦 = 집에서 문턱(`_stepDistance` 0.4 → 빠를 때 0.65, `_speedRef` 3.5) / 몸 회전 > `_turnAngle` 20 / 닿는 범위 비율 밖 `_reachSoft` 0.85(이웃 지킴)·`_reachLimit` 0.97(이웃 무시) / 멈춤(< `_idleSpeed` 0.2) `_settleDelay` 0.25 지나 > `_settleDistance` 0.12. 이웃이 들려 있으면 대기, 같은 쪽 마지막 디딘 발이면 대기(`LastFootOnSide`), 동시 min(`_maxLifted` 3, 산 다리/2). 목표 = 집 + 진행 방향 × 문턱 × `_stepAhead` 0.7 × 속도 비. 걸음 시간 0.28 → 0.15. 발 그림 = 몸 방향 + 놓인 각 ± `_footSwing` 8. 주저앉음 = 발이 쉼 자리로
  - 다리 파괴(E-3): `leg.part.OnBrokenEvent` → `Detach(i, debris)` — 렌더러 복사(`PartBreakFeedback.IsBodyPiece` 거름 — 꺼짐·sprite 없음·Shadow·ShieldHitArea·`PartShield.VisualName` 뺌, 색 = `BossPart.OriginalColor` × `_debrisTint` 한 번, 재질 `FactionGlow.SourceOf`) → `PartDebris.Create("SpiderLegDebris")`(판 잔해 부모 `RunDebris` 밑 — 새 판 `ClearWorld` → `PartDebris.ClearRun`) + `PartDebris`(엉덩이→발 방향 × `_debrisSpeed` 2.4 + 몸 속도×0.5, 회전 `_debrisSpin` 140, `_debrisLifetime` 90초, 바닥에 남음) → 켜져 있던 원본 렌더러만 끄고 `_hidden`에 적음 → `RebuildGait`(산 다리·쪽별 잃은 수 `_lostSide`, 이웃 비트에서 뗀 다리 뺌). 늦은 접속(`BossController.IsBreakingQuietly`) = 숨김만, 파편 없음. Tick이 부서졌는데 안 뗀 다리 보면 숨김만(게스트 비트 재현)
  - 절뚝임: 잃은 쪽 `_hobble` 0.4 × 잃은 수 → 문턱 ×(1+0.5h)·걸음 시간 ×(1+h). 난수 없음 → 게스트도 같은 비트면 같은 걸음
  - 속도 = 걸음 결과: `FixedUpdate` → `TickDrive(fixedDeltaTime)` → `EnemyMoveController.GaitScale`(고정 틱 — 프레임레이트 무관, 디딤 `_stepT`는 LateUpdate 그림 쪽이 움직이고 여기선 표본만). `DriveTarget(collapsed, allPlanted)` — 잃음 = `Lost(i)` = 뗌 ∨ hip 없음 ∨ `part.IsBroken`(RebuildGait·이웃·LastFootOnSide·처짐도 같은 규칙). 주저앉음이면 1. 다 살면 1. 아니면 min(0.2 + `_drivePerPlanted` 0.27 × 디딘 발, 쪽별 지지) — 쪽 다 잃음 `_crawlDrive` 0.5 / 디딘 발 0 `_noFootDrive` 0.35 / 그 밖 1 − `_weakLiftPenalty` 0.15 × 든 발 쪽 잃은 수. 내림 14·오름 4로 부드럽게. `BossController.HandlePartBroken`은 다리(`_legRig.Owns`)면 `_slowPerBrokenPart` 안 검. 값 확인: 성함 2.19/s, 한 다리 1.93, 오른쪽 셋 다 1.10(drive 0.5)
  - 처짐: 목표 = Σ 뗀 다리 엉덩이 방향 × `_sagPerLostLeg` 0.13 + 약한 쪽 든 발 × `_sagLifted` 0.5 × … , `_sagMax` 0.42, 용수철(`_sagStiffness` 55, `_sagDamping` 6). 적용 = rig localPosition + `_sagBodies`(Base/Visual·Head/Visual — `UnitHoverFeedback`이 Base·Head를 쓰니 자식에). 한쪽 다 잃음 ≈ 0.29
  - 한계: 이웃 비트 int → 다리 32개까지. 빈 다리 슬롯도 이웃 순위에 (0,0)으로 들어감(지금 6다리 다 참). OnDisable = `_hidden` 렌더러만 다시 켬·뗌·처짐 되돌림, GaitScale = 하한 `DriveTarget(false, allPlanted)`(쪽 다 잃음 0.5 — 1로 안 돌림). OnEnable `_driveSnap` + 그 자리에서 GaitScale = `DriveTarget`(첫 이동이 고정 틱보다 먼저 돌아도). 처짐(`ApplySag`) 대상 = LegRoot·Base/Visual·Head/Visual — 뜨기(`UnitHoverFeedback._liftTargets` = Base·Head, 거미는 꺼져 있음)와 안 겹침, 자식이라 그 위에 더해짐
  - 판정 상자 `Leg_i` = 엉덩이 + 방향×1.8, 회전 = 다리 방향, 크기 (2.4, 0.6) — 다리 위로 맞춤. 발 끝(≈3.0~3.2)은 거의 밖

공성자 `Enemy_Boss_Siege`(11-6, `Item_Unit_Boss_Siege` 9020 "공성자", 체력 1800, 속도 0.8, `_turnSpeed` 40, AI `_detectRange` 26 `_fireRange` 12 `_attackMove` Stand) = 거미 프리팹 복제 후 수정. 거의 안 움직이는 포격 기체.
- 몸 `Head/Visual` ×2.4. 부위 = 포신 `Head/Barrel_L·R`(BossPart 260, 자식 `Muzzle`). `_weapons`·`_summon`·`_partDrop`·`_weakPoints` 비움. `_collapseEvery` 2(둘 다 부서지면 주저앉음 4초)
- 약점 = `Head/Radiator`(등 뒤 (0,-1.75), HitBox ×2.5, **늘 켜짐** — 뒤로 돌아가면 보상). 몸 앞 ×0.35 → 뒤 ×2.5 (값 확인 100 → 35 / 250)
- `HasCollapseWeakPoints`(=`_weakPoints` 있나) → `HudBoss` 주저앉음 문구 `ui.boss.collapsedPlain`
- 포격 `BossBarrage`(IAgentComponent, `BossController.TickBarrage` → `Tick(target, phase, canFire)`): `_interval` 5초마다 `_shellsByPhase` {3,5,7}발 — 대상 주변 `_spread` 4.5 안(셸당 `GameRandom.World` 2회), 발마다 `_stagger` 0.12. 표시(바깥·안 원 마커, 풀) → `_telegraph` 1.5초 → `_blastPrefab`(`Boss_Barrage_Blast` CircleCaster r 1.8 + DamageCastEffector, 보스 **밖**에 생성 — 안에 두면 `EnemyAIController`가 근접 캐스터로 집는다) 피해 70 Explosive. 발 수 = 포신 남은 비율 올림, 다 부서지면 0. 마지막 페이즈 `RestScale` 0.75. 이벤트 `OnShellMarkedEvent`·`OnShellImpactEvent`. 죽음 `Clear`
- 증원 `PhaseCall[] _phaseCalls`(phase, unit, count) — 페이즈 오를 때 `_calledUpTo+1..phase` 한 번씩 `SpawnCalled`(보스 위협), 자리 = `ScatterAround(보스, 4×0.6, 4)`(벽·낭떠러지·막힘 검사, 실패 = 보스 자리). 공성자 = 1: 버즈 6, 2: 버클러 2 + 버즈 4. `PhaseCalledCount`
- 보상 `_exclusiveReward` = 공성자 탄도계 7013(거미와 같은 규칙). 배치 = 하이브 경계 투하(R-3, 고정 자리 (20,111) 지움)

선회자 `Enemy_Boss_Circler`(다듬기 2-5, `Item_Unit_Boss_Circler` 9021 "선회자", 체력 1500, 속도 2.4) = 공성자 프리팹 복제 후 수정. 공중 보스.
- 그림 = 주둔지 `Boss_Sky_Visual`(사용자 배치) 그대로 `Head/Visual` 아래로 복사(`EditorUtility.CopySerialized`, `FX_GroundSmoke` 4개는 프리팹 인스턴스, `WepaonGroup` → `WeaponGroup`). 몸 `Body`, 날개 4(+연기), `WeaponGroup/Left·Right`(포대), `Booster/FX_Booster_1`(Spark 파티클). 정렬 Unit, 재질 Unit_Common
- 이동 `_locomotion` Fly, `_altitude` 1.2, `_turnSpeed` 90, `_crashOnDeath`(1.2초), 분리 2.5. 벽은 막힘(`MapGrid.ClampVelocity`), 낭떠러지·건물 통과. `TargetBase` Air. AI Strafe `_strafeDistance` 0.9(× 기관총 사거리 9 ≈ 8칸), `_detectRange` 22
- 부위 = 포대 `Left·Right`(CircleCollider2D r 0.6 + HitBox + BossPart 240, 자식 `Muzzle` (0,0.6)) + 날개 4 `Wing_Front_Left·Right·Back_Left·Right`(BoxCollider2D 1.8×1.3 그림 중심 + HitBox ×1 + BossPart 400, 레이어 GroundUnit). `_parts` = [L, R, FL, FR, BL, BR] — 날개도 Boss 신호 부위 비트(늦은 합류 포함). 원형 약점 `Booster/WeakPoint` 삭제(E-2), `_weakPoints` 빔, `_collapseEvery` 99(착륙 안 함 — 착륙 코드·`_collapseHover`는 남음)
- 날개 = `WingFlight`(E-2, IAgentComponent): 날개마다 추력 1. r = 남은/전체. `TurnScale` r², 속도 Percent -min(0.9, 1.2(1-r)) (origin this), `HoverTarget` r(호스트), `LocalDrift` = `Lean`(잃은 날개 쪽 단위, 몸 기준) × 0.6. 남은 추력 < 3 → `EnemyMoveController.BeginFall(2.6, drift, speed, spin, onImpact)`: 대각(잃은 둘 x·y 부호 다 반대) = 0.6칸/초·±300°/초, 아니면 Lean 쪽 2.2칸/초·120°/초(부호 -sign(Lean.x)). 고도 1-t², 회전·흐름 × (0.6+0.8f)·(0.5+f)로 점점 커짐. 호스트 = 추락 중 `IsInvincible`, 닿으면 `Kill(false)` → 그 자리 파괴·`DecideReward`. 게스트 = 같은 Recalculate(부위 비트로 날개 부숨) → 추락 표시, 콜백 없음(죽음 = 호스트 Dead), `BossWire.f`(추락 0~100)로 `SyncFall01` 앞당김. 무작위 없음
- 판정 자리 = `_wingLocal[]`(VisualRoot 로컬, 편집 시 `OnValidate`가 프리팹 배치에서 채움 — 실행 중 호버·흔들림 안 섞임. 비면 실시간 위치 폴백). `OnValidate`가 `_fallBelow ≤ TotalThrust`로 묶음. 프리팹 확인: 날개 4 = `_parts` 2~5, FL(-1.71,.36) FR(1.71,.36) BL(-1.33,-1) BR(1.33,-1)
- 추락 중 `Kill()`·직접 피해로 죽으면 `TryBeginCrash`가 `_onCrashImpact`에 Wreck을 이어 붙임(날개 Impact 다음) — 잔해·보상 그대로
- 처치 반응: 날개 `OnBrokenEvent`에서 `BossPart.BrokenBy`(= `TryAbsorb(damage, origin)`의 origin, Health가 넘김. 원격 재현은 null) 기억 → 닿아서 죽으면 `_lastBreaker.NotifyKill`. 이미 죽어 있었으면(Kill) 안 냄
- 게스트 바라보기: `EnemyMoveController.ApplyRemote`가 목표만 받고 Update에서 각도 보간(18/초 지수), 스폰 때 snap
- `BossController` 날개 구분: `IsWing` — 느려짐 modifier·주저앉기 셈·`AllPartsBroken`(기관총 열림)에서 뺌(`_nonWingParts`·`_brokenNonWing`). `_brokenCount`(HUD 부위 x/6)는 다 셈. `IsFalling` 중 `CanFire`·`CanFirePrimary`·포격·소환 멈춤
- 몸통 체력 0 길 그대로(`_crashOnDeath` 1.2초). 값 확인: 같은 쪽 FL+BL → spin 120, 2.6초 나선(반지름 ≈1칸), alt 1.2→0, 무적, 닿을 때 파괴 / 대각 FL+BR → 300°/초 제자리, KILLED·DEAD·WRECK 같은 프레임 / FL 하나 → 속도 2.4→1.68, alt 0.9, 기울기·찌그러짐, 그 날개 불꽃 꺼짐
- 포격 `BossBarrage._alternateMounts` — `_mounts[i]` ↔ `_muzzles[i]` 같은 번호 짝(`OnValidate` 길이 경고). 시차 발은 원을 그릴 때 포신 자리에서 탄 그림이 난다(`Shell.mount`). 볼리마다 포신 하나(`_nextMount` 차례, 부서진 쪽 차례는 쉼, 발 수 = 페이즈 값 그대로). 2.6초, {2,3,4}발, 퍼짐 3.5, r 1.5, 피해 45, 예고 1.2. `_missileSprite`(탄 그림) — 마커마다 루트 밖 `BarrageMissile` 하나, 원이 차는 동안 포신 → 착탄 포물선(`_missileArc` 0.25 × 거리, 화면 위로). 연출만
- 대체 공격 `_primaryAfterAllParts` — 주무기(GunSocket 기관총)는 날개 아닌 부위(포대 둘)가 다 부서진 뒤에만(`CanFirePrimary`)
- 증원 1: 버즈 4 · 2: 다트 2 + 버즈 4. 싸움터 반경 13. 보상 = 선회자 유도칩 7014 → 연구 36 → 제작 39 다연장 랙 2009(냉각 칸, 유탄·로켓, 탄 수 +1·열 +40%·퍼짐 +6° — 지속 ≈1.43×). 배치 = 하이브 경계 투하(R-3, 고정 자리 (114,110) 지움)

### 미사일 — 맞는 탄 (2026-11-26)

`Missile_0`은 `Projectile` 그대로다. 두 가지가 붙었다 — 판정은 [combat-core](combat-core.md#agent-없이-맞는-것)에.

- **유도** — `Projectile._turnRate`(초당 110°), 0.2초 곧게 난 뒤 꺾는다. 대상은 쏜 쪽이 `ProjectileLaunchData.homingTarget`으로 실어 보낸다(`UnitWeapon` ← `IAimTargetProvider` ← AI의 대상). 꺾는 힘이 한정이라 옆으로 빠지면 피한다
- **맞는 몸** — 총에 맞으면(체력 6) 그 자리에서 터지고, 그 폭발은 **편을 가리지 않는다**. 쏜 포탑 근처에서 떨어뜨리면 포탑이 맞는다
- 직격 캐스터에는 피해 이펙터가 없다 — 닿으면 터지기만 하고 피해는 폭발이 준다(이중 피해 방지)

### 방아쇠는 AI가 민다

`HandController`가 만들고 붙이는 일을 하고, 파생이 **누가 당기는가**만 다르게 한다.

| | 당기는 쪽 |
|---|---|
| `PlayerHandController` | 입력 (좌클릭 = 왼팔, 우클릭 = 오른팔) |
| `EnemyHandController` | `EnemyAttackState`가 매 틱 `Tick(firing, dt)` |

**"쏴라"와 "방아쇠를 당겨라"는 다르다.** 연사는 잡고 있으면 되지만 **단발·점사는 눌렀다 떼야**
다음 발이 나가고, 차지는 떼는 순간 나간다. 잡고만 있으면 단발 무기는 한 발 쏘고 영영 멈춘다.
무기가 `HandActionBase.HoldsTrigger` / `TriggerHoldTime`으로 알려주고,
`EnemyHandController`가 그에 맞춰 누르고 뗀다.

**발사 속도는 AI가 재지 않는다.** 무기의 쿨타임과 과열이 정한다 — 같은 무기가 플레이어 손에서와
적 손에서 다른 속도로 나가면 안 된다.

`EnemyHandController`는 **스스로 Update를 돌지 않는다.** "쏘기로 정한 쪽"과 "방아쇠를 당기는 쪽"이
다른 타이밍에 돌면 한 프레임씩 어긋나고, 어디서 끊겼는지 밖에서 볼 수 없다.

### 겨누는 방향은 인터페이스로 묻는다

무기가 `PlayerAimController`를 직접 찾으면 **적은 무기를 쓸 수 없다.** 플레이어는 커서로,
적은 AI가 고른 대상으로 정하지만 무기 입장에서는 같은 질문이다 — `IAimDirectionProvider`.

겨누는 쪽이 아예 없으면(씬에 놓아둔 더미 무기) **무기가 보고 있는 쪽**(`transform.up`)으로 나간다.
팔에 달린 것은 아트 공간에 살아서 +Y가 앞이다.

### 무기와 탄의 구경이 맞는지 표에서 걸러낸다

구경이 안 맞는 무기를 달면 **조용히 한 발도 못 쏜다.** 조립도 되고 에러도 안 나고
적이 가만히 서서 방아쇠만 당긴다. `MechaLoadoutTableSO.HasAmmoFor`가 그걸 판정하고,
`OnValidate`가 표를 짤 때 경고한다.

### 바깥이 대상과 길을 준다 — `IEnemyDirector`

습격·전초기지 적은 `SetDirector`로 대상·이동 방향을 받는다. 구조는 [defense](defense.md#적이-지시를-따른다--ienemydirector).
