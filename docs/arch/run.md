# 한 판 — 죽음 · 새 판 · 안전 슬롯 · 착지 불가 지역

## 죽음 = 비상탈출

**코어 체력이 0이면 죽습니다.** 컨셉은 비상탈출입니다 — 조종사가 기체를 버리고 나가므로 **장착 파츠(코어·양팔·추진체)와 적재함을 전부 잃습니다.** 안전 슬롯 한 칸만 남습니다 (2026-11-22 결정).

**죽음은 두 단계입니다** (2026-11-25). 땅에서 죽으면 둘이 같은 프레임에 옵니다. **활공 중이면 그 사이에 추락이 끼어듭니다.**

```
Health.OnDeadEvent — 조종을 잃음
  ├─ (로직) 무기 정지(PlayerRangedWeapon — Owner.IsDead), 이동 입력 끊김(CanMove), 수리 중단, 실드 0(ShieldStatus), 판정 None
  ├─ (연출) PlayerAimPoint — 조준점 끔
  └─ (UI) PanelInventory — 열려 있으면 닫고, 죽어 있는 동안 안 열림
        │
        │  떠 있으면 IDeathCrash.TryBeginCrash — 연기를 끌며 그때 속도로 미끄러지듯 날아가고 고도를 잃는다(~1.1초)
        ▼
Health.OnWreckedEvent — 몸이 부서짐(땅에 닿음)
  ├─ (로직) RunController — 새 판 타이머 시작(3초) — 폭발부터 센다
  ├─ (로직) Enemy — 전리품·자기 파괴(HandleWrecked)
  ├─ (연출) DeathCrashFeedback — 폭발(임시 파티클) / PartBreakFeedback — 몸 전체를 어두운 잔해(Wreck)로
  ├─ (연출) DeathCameraShake — 강한 흔들림 / CameraFollowEffector — IsWrecked를 읽어 천천히 줌아웃(×1.5)
  └─ (UI) PanelDeathScreen — RunController.OnPlayerDiedEvent로 "기체 파괴 — 비상 탈출" + 카운트다운
```

**추락은 `IDeathCrash`가 맡습니다.** `Health.Die()`가 Agent에서 찾아 묻고, true면 구현체가 땅에 닿을 때 부서짐을 부릅니다. 지금은 `PlayerMoveController`(활공 중 사망) 하나. 나는 적(드론)은 자기 이동에 구현하면 같은 길을 탑니다.
착지 불가 지역 위에서 땅에 닿으면 `OnFellEvent`를 먼저 쏩니다(떨어진 것). 추락 중 새 판이 오면(`ResetMotion`) 끊고 부서짐은 부르지 않습니다.

**연출은 `OnWreckedEvent`를 듣습니다. 조종을 잃는 일(입력·AI·조준)은 `OnDeadEvent`.** 새 사망 연출을 붙일 때 둘을 헷갈리면 활공 중 사망에서 잔해가 공중에 생깁니다.

**잃는 순간은 새 판이 시작될 때입니다.** 죽은 직후에는 기체가 잔해로 보여야 해서 장비를 바로 걷지 않습니다. 대신 그사이 **인벤토리 화면이 열리지 않습니다** — 죽은 뒤에 안전 슬롯으로 옮겨 담는 걸 막습니다.

실드를 거치지 않는 죽음(추락 즉사 `Health.Kill`)도 있어서, `ShieldStatus`는 주인이 죽으면 0으로 떨어집니다. 안 그러면 실드 원이 잔해를 감싼 채 남습니다.

## 잔해 적재함 — `LootContainer` (2026-11-25)

적이 부서지면 `WreckLoot`가 **적재함**을 만듭니다(게임 쪽, P-3 2026-12-27).

- 생성 = 게임: `WreckLoot`·`PartWreckLoot`가 `IAgentComponent` — `AfterInitialize`(Agent.Awake)에서 `Health.OnWreckedEvent`·`MechaPartHealth.OnPartDestroyedEvent` 직접 구독 → `LootWreckSpawner.Spawn` = 그림 없는 GO + `LootContainer`, 자리 = **멈출 자리** 고정(`RestPoint`: 속도 `GameRandom.World`, 끌림 3·`MapGrid.ClampVelocity` 미리 굴림). 자리 난수는 내용이 비어도 늘 굴린다
- 그림 = 연출: `PartBreakFeedback`이 조각을 만들고 `PartDebris.AnchorTo` — 적재함 자식, 오프셋이 끌림만큼 줄어 그 자리에 멈춤. 조각 속도·회전은 `UnityEngine.Random`, 속도 범위는 `LootWreckSpawner.PartSpeedMin/Max`·`WreckDrift` 공용(한 곳)
- 순서 무관: 게임이 먼저면 `TryTakeSpawned`(같은 프레임만), 연출이 먼저면 조각을 프레임 대기(`_pendingParts`/`_pendingWreck`) → 게임 쪽 `OnSpawnedEvent`에서 붙임. 그림이 끝내 안 붙으면 `LootWreckVisualCheck`(Start 한 번) 경고
- 협동(D-6): 호스트 것이 정본 — 게스트 = 거울(`BecomeMirror`, 비어도 안 사라짐, 칸 바뀌면 Edit 명령), 보는 사람 하나(`RemoteBusy`/`IsViewed`), 출처 적·부위가 오면 `WreckLoot/PartWreckLoot.OfferSpawned`로 파편 붙임. 바닥 `WorldItem` = NetId·`IsMirror`(줍기 = `Net.RequestPick`), `WorldItem.Active`. → [net](net.md)
- `WreckLoot`는 `Enemy.HandleWrecked`(Destroy → `enabled` false)보다 먼저 들어야 한다 — Agent.Awake 안에서 컴포넌트 구독이 Agent 구독보다 앞이라 지금은 성립
- 적재함은 `LockUntil(NowMs + ArriveMs 800)` — 조각이 닿기 전 [E] 안 뜸. 조각은 멈출 자리로 직선이라 벽 굴림(`ClampVelocity`)으로 꺾인 경우 벽을 지나 보일 수 있음(BACKLOG)

| | |
|---|---|
| 내용 | 유닛 데이터 전리품 표(`UnitDataSO._loot`) — **특수 부품**([items](items.md#특수-부품--salvagedataso-2026-12-16)) + **고철** 0~2. 가공재(강철·회로…)는 나오지 않는다(2026-12-16 자원 분리 — 예전의 코어 재료 25~60%는 뺐다) |
| 부위 잔해 | `PartWreckLoot` — **적 부위만**, 그 부위 계열 1등급 50% ×1(팔 = 무기, 추진체 = 추진, 코어 = 코어). 플레이어 부위 잔해는 비어 있다(자기 파츠로 특수 부품을 만드는 길을 막는다) |
| 수명 | **비지 않은 동안 남는다**(`PartDebris.AnchorTo`). 비면 더 열 수 없고(`CanInteract`), **보던 사람이 창을 닫은 뒤** `_emptyLinger`(2초) 있다가 잔해째 흐려져 사라진다(`LootContainer.OnVanishingEvent` → `PartDebris.FadeOut`, GO는 흐려질 시간 뒤 Destroy. 구독 없으면 바로 Destroy — 상자). 다 꺼내는 순간 창을 닫지 않는다 — 무슨 일이 났는지 헷갈린다. 새 판이 `LootContainer.ClearAll()` |
| 열기 | 가까이 가면 `PlayerInteractor`가 가장 가까운 하나를 고르고 `PartInteractPrompt`가 "[E] 탐색"(상자는 "열기"). 창 제목 = `LootContainer.Title`. E → `LootContainer.OnOpenRequestedEvent` → `PanelInventory`가 오른쪽에 `SectionLootingInventory`를 붙여 연다. 활공 중에는 고르지 않는다. 멀어지면 닫힌다 |
| 스캔 (R-2b) | E 한 번 = `LootContainer.InteractAround(고른 것, 사람)` — 고른 것 + 기체 둘레 `ScanRadius` 4 안 `CanInteract` 적재함을 가까운 순 `ScanMax` 4개까지 각자 `Interact`(거울은 각자 호스트 허락 → 오는 대로 창). 프롬프트 "[E] 탐색 ×N"(`CountAround`, `ui.interact.searchAround`). 창은 `PlayerInteractor.IsInScanReach`(4.5) 밖이면 닫힘. `PanelInventory`: Start에서 틀 `_lootingInventory`를 런타임 칸 `LootWindows`(LayoutElement, HLG 자리 그대로)로 감싸고 복제 3 → 열린 것만 늘어놓기 1 = 원래 크기 / 2 = 나란히 / 3~4 = 2×2 ×0.7(간격 35). 이미 열린 적재함 요청은 무시, 창이 꽉 차면 가장 먼 창을 바꿈. Shift+클릭: 적재함 → 내 것 / 내 것 → `ResolveQuickMoveTarget`: 마지막으로 마우스 올린 창(`TrackLootHover`)에 자리 있으면 그것 → 기체에서 가까운 순 자리 있는 창(`HasRoom`) → 다 차면 올린 창/첫 창(실패 깜빡). 적재함끼리(`Inventory.IsLootBox` 둘 다) 옮기기 막음 — `ItemTransfer.CanMove` `ui.inventory.lootToLoot`. ×N 수는 이미 연 적재함(`IsViewed`) 뺌. 자동 흡수 없음(사용자 2026-12-29) |
| 탐색 | 처음 연 사람에게 안의 것이 전부 가려지고(`?`) 앞에서부터 하나씩 드러난다(0.5초 + 등급×0.35초). 진행은 쿨타임 막대를 빌려 보인다. **보는 사람마다** 따로, 상태는 잔해에. 닫았다 열면 이어서 |
| 옮기기 | 드래그, 또는 Shift+클릭(`ItemQuickMove` → `ItemTransfer.QuickMove`) — 반대편 적재함으로. 꽉 차면 사용 칸 표시가 깜빡인다. 가려진 칸은 드래그·툴팁·메뉴·놓기 전부 막힌다 |

전리품 표(임시, 2026-12-16): 드론 — 무기 1등급 30% / 터렛 — 무기 1등급 80% ×1~2, 무기 2등급 15% / 기체형 적(`TestEnemy`) — 코어 1등급 100% ×1~2, 추진 1등급 60%, 코어 2등급 20%, 추진 2등급 15%, 코어 3등급 5% / 부표 — 없음. 굴림은 `GameRandom.World`, 확률은 항상 굴린다.

### 필드 상자 — `FieldCrate` (B-5, 2026-12-26)

- 같은 `LootContainer`(열기·탐색·창·Shift+클릭 그대로). 프리팹 `03.Prefabs/World/FieldCrate.prefab` = `LootContainer`(칸 8, `_vanishWhenEmpty` 끔, 제목 `ui.loot.crate` "상자", 프롬프트 `ui.interact.open` "열기") + `FieldCrate` + Body(SpriteRenderer `Block_Placeholder` 갈색, `ArtSlotSprite` 슬롯 `World_FieldCrate`)
- 자리 = 맵 데이터 `MapDataSO.Crates`(`CrateSpot{cell, crate}`), 맵 파일 `crates[].crate`(카탈로그 키 FieldCrate). `FieldMap.Lay` → `PlaceCrates`: 판마다 새로 놓고 `Roll(Threat)`. 새 판 = `ClearAll`이 옛 것 치움 → `Lay`가 새로
- 내용(`GameRandom.World`, 호출 수 고정 — 표 줄마다 확률·개수 늘 2회, 빈 줄·실패여도): 고철 1~3 · 특수 부품 50%(계열 무작위, 등급 `SalvageTier(1, 위협)`) · 표 `_loot`(지금 수리 키트 30%). 가공재 ✗
- 비어도 남음(더 안 열림). 저장 없음 — 필드를 떠나면 끝
- OuterRuins에 4개: 칸 (48,36)·(80,66)·(110,41)·(96,96)

UI는 적재함을 직접 부르지 않고 적재함도 UI를 부르지 않습니다 — 여는 요청은 정적 이벤트, 탐색 상태는 적재함이 들고 구역이 읽기만 합니다.

## 새 판 — `RunController`

씬의 `Managers/RunController`. 죽고 `_respawnDelay`(3초) 뒤 `StartNewRun()`.

| 순서 | 하는 일 | 왜 이 순서 |
|---|---|---|
| 1 | 적 전부 제거(`EnemyManager.ClearAll` — 시작 지연부터 다시), 바닥 아이템·날아가던 탄 반납 | |
| 2 | 안전 슬롯의 인스턴스 Id를 챙긴다 | 레지스트리를 지우기 전에 |
| 3 | **적재함 비우기 → 장비 전부 해제** | 코어를 먼저 떼면 적재 칸 수가 줄어 넘친 아이템이 발밑에 떨어진다 |
| 4 | 스폰 지점으로 이동, `ResetHealth`(체력·실드·부위, 되살림 이벤트), 상태이상 제거, `ResetMotion`(착륙·정지·고도 0·modifier 제거·판정 분류) | 장비를 입기 **전에** 되살린다 — 장착이 최대치를 올리면 비율(가득)이 유지된다 |
| 5 | `RunSession.ResetWorld(keep)` — 인스턴스 레지스트리(안전 슬롯 제외)·난수 시드 초기화. 다음 `MechaPartController.ReapplyStartLoadout()` | 장비·적재함 비운 뒤 |
| 6 | 전력·연료 가득 (`VitalStatus.ResetAll`), 카메라 순간이동(`Player.NotifyTeleported` → 카메라 구독) | 최대치를 추진체·코어가 정하므로 장착 뒤에 |

- **플레이어 오브젝트는 부수지 않고 재사용합니다.** HUD·카메라·조준점의 구독이 살아 있어서 다시 붙일 필요가 없습니다. 실루엣은 조립 이벤트로 알아서 다시 짓습니다
- **되살림**은 `Health.ResetHealth`가 죽어 있던 경우에만 `OnRevivedEvent`를 쏘고, `Agent`가 이걸 듣고 `IsDead`를 내립니다
- 진입 구성은 지금 기본 로드아웃(`Loadout_Test`)입니다. 격납고가 생기면 `MechaPartController.PendingLoadout`이 대신합니다
- 플레이어별 상태는 `RunController`에 두지 않습니다(RULES). 멀티에서는 플레이어마다 따로 부르면 됩니다
- 카메라 스냅 싱글 동치(P-2): `RunController`·`CameraFollowEffector` 둘 다 `PlayerPilot.OnLocalMechaChangedEvent`로 같은 기체(`LocalMecha`)에 붙음 → 리스폰 기체 = 카메라 기체. 지휘 모드(주둔지, 안 탐)는 `LocalMecha` null → `RunController._player` null, 리스폰 없음. `FieldMap.Teleport`도 `LocalMecha` 기준 — 필드는 `PlayerPilot.EnterScene`이 항상 태움(주둔지만 지휘). null이면 옛 코드도 기체를 안 옮겼다(스냅만 = 카메라 그대로 자리). 차이 날 경로 없음

### 인스턴스 레지스트리 — 안전 슬롯은 남긴다

`ItemInstanceRegistry.ClearExcept(keep)`. 안전 슬롯의 아이템이 무기처럼 개체 상태(개량·내구도·손상)를 가지면 레지스트리에서 지우는 순간 그 상태가 날아갑니다. 남긴 인스턴스 뒤에서 다음 번호를 시작합니다 — 1로 되돌리면 번호가 겹칩니다.

**판 밖 상태가 붙잡은 것도 남깁니다** — `RunSession.ResetWorld`가 `PlayerPilot.CollectPersistentInstances`(모든 조종권의 창고·격납고·건너는 기체)를 keep에 더합니다. 부르는 쪽이 따로 챙길 필요 없습니다.

### 판 리셋 — `RunSession` (GameFlow, 정적)

월드 리셋(레지스트리 `ClearExcept` + `GameRandom.Reseed`)의 한 곳. 기체 수명과 무관(예전 `MechaPartController.ResetWorldState`·`LoadoutSettings.resetWorldState/useFixedSeed/seed` 삭제).

| 언제 | 부르는 곳 | keep |
|---|---|---|
| 씬 진입 — 씬 기체 있음(필드, 기록 있든 없든) 또는 기록 + `MechaSpawner`(주둔지 도착) | `PlayerPilot.EnterScene`, `BeginFromRecord`/`Spawn` **전** | 판 밖 상태만(`Profile.Sortie` 포함) |
| 죽음 → 그 자리 새 판 | `RunController.RespawnPlayer` 3단계 | 안전 슬롯 + 판 밖 |

- 기록 없는 주둔지 진입(새 게임·불러오기)은 리셋 안 함 — 전과 같음
- `MechaSpawner.Spawn`·`BeginFromRecord`는 리셋 안 함(`resetWorld` 인자 삭제) — 기체를 몇 대 세워도 안전. 단 `EnterScene`은 조종권마다 돈다 → 조종권 여럿이면 각자 리셋(멀티: 판 리셋은 서버만, 넷코드 단계)
- 시드 = `RunSession.SeedOverride ?? Environment.TickCount`. 서버 시드·재현 시험은 리셋 전에 `SeedOverride`
- 넷코드 단계: 판 리셋은 서버만, 개인 리스폰은 리셋 없이 분리

## 판 밖 상태 — `PlayerProfile` (2026-11-27)

조종권(`PlayerPilot.Profile`)이 플레이어마다 하나 듭니다. 싱글턴이 아닙니다(RULES).

| | 무엇 |
|---|---|
| `Storage` | 창고 60칸(`Inventory`). **자원은 따로 세지 않습니다** — 재료 아이템이 곧 자원입니다 |
| `Hangar` | 세워 둔 기체 기록(`MechaRecord`) 목록. 격납고 건물이 쓸 자리 |
| `Sortie` | 씬을 건너는 동안의 탄 기체 기록. 씬 분리 단계에서 씁니다 |

**`MechaRecord`** — 기체를 오브젝트 없이 적은 것. 장착(코어 → 팔 → 추진체 순)·적재함·안전 슬롯의 **스택만** 적습니다. 손상·개량은 스택이 가리키는 인스턴스에 이미 있습니다. `Capture(mecha)`는 기체를 건드리지 않고, `ApplyTo(mecha, leftover)`는 **빈 기체**에 입힙니다(적재는 장착 뒤 — 칸 수가 파츠 스탯을 따름). 못 실은 것은 `leftover`로 돌려줍니다. 실드·전력·연료는 적지 않습니다(판마다 가득).

**같은 스택을 두 곳에 두지 마세요.** 기록에 적은 기체를 그대로 굴리면 같은 인스턴스가 둘로 보입니다 — 적은 뒤에는 기체를 비우거나 없앱니다.

지금은 게임을 끄면 사라집니다(저장은 M7). 씬이 바뀌어도 남습니다 — 아래.

## 씬 건너기 — 주둔지 ↔ 필드 (2026-11-27)

| 씬 | 있는 것 |
|---|---|
| `TitleScene` (Build 0) | 타이틀 `PanelTitle`([ui](ui.md#타이틀--paneltitle)). 기체·HUD 없음 |
| `GarrisonScene` (Build 1) | 필드 씬의 사본에서 적·터렛·`EnemyManager`·`RunController`·착지 불가 지역을 뺀 것. 배경색만 다르다. **출격구** `SortieGate` |
| `IngameScene` (Build 2) | 필드. **탈출 지점** `ExtractionZone` (0, 28) |

**바꾸는 곳은 `SceneFlow` 하나.** `Sortie()`(기체 들고 필드로) / `ReturnToGarrison(withMecha)`(탈출 = true, 부서짐 = false) / `GoToTitle()`(주둔지만, 저장 → 조종사 Destroy → `SaveSystem.CloseSession`) / `EnterGarrison()`(타이틀 이어 하기). 문은 `SceneGate`(IInteractable, E).

**순서** —
1. 떠나는 씬: `PlayerPilot.LeaveScene(carry)` — 탄 기체를 `MechaRecord`로 적어 `Profile.Sortie`에 두고 내린다. **기체를 비우지 않는다** — 비우면 적재 칸이 줄며 짐이 바닥에 떨어진다. 기체는 씬과 함께 사라진다
2. `SceneManager.LoadScene`
3. 도착한 씬: 모든 `Awake`가 끝난 뒤, `Start` 전(`sceneLoaded`)에 조종권이 그 씬의 기체에 `MechaPartController.BeginFromRecord`로 기록을 입힌다 — 기본 구성(Start) 대신. 월드 리셋(레지스트리·시드)도 여기서 하고, `Sortie`가 아직 판 밖 상태라 그 인스턴스는 남는다. **입힌 뒤에** `Sortie`를 비운다. 못 실은 것은 창고로
4. 탄다 → HUD·카메라가 `Start`에서 붙는다

**조종권은 씬 밖에 산다.** 처음 뜬 `PlayerPilot`이 루트로 나가 `DontDestroyOnLoad`. 씬마다 조종권을 놓아 둬서 어느 씬에서든 플레이를 시작할 수 있다 — 이미 건너온 것이 있으면 씬의 사본은 자기 `_startMecha`만 넘기고 `Awake`에서 사라진다. 매니저(풀·UI·카메라·사운드)는 씬마다 따로다(`Singleton._dontDestroyOnLoad` 꺼짐).

**헷갈리기 쉬운 것** — 필드에서 죽어 새 판이 되면 레지스트리가 비워지며 인스턴스 번호가 1부터 다시 시작한다(남길 것이 없을 때). 들고 온 코어와 새 코어의 번호가 같아 보여도 다른 개체다.

## 주둔지 — 조립기 · 격납 · 창고 (2026-11-29)

주둔지에는 **씬에 놓인 기체가 없다.** 기체는 기록으로만 선다(`MechaSpawner`, 프리팹 `03.Prefabs/Mecha/PlayerMecha`).

| 들어올 때 | 어떻게 |
|---|---|
| 기체를 들고 왔다(`Sortie`) | 조종권이 `sceneLoaded`에서 도착 지점에 **세우기만 한다**(지휘 모드, 2026-12-14) — 세우기 전에 조종권이 `RunSession.ResetWorld`. 적재함은 창고로 내린다(`StorageRoute.UnloadCargo` — 출격 보급품 `StaysInCargo`(탄약·수리 키트)는 남김) |
| 기체 없이 왔다(파괴·첫 실행) | 아무것도 타지 않는다 — 지휘 모드 그대로 |
| 세워 둔 기체(`Hangar`) | `GarrisonZone.Start`가 기록 자리에 다시 세운다(월드 리셋 없이). 다 세운 뒤 목록을 비운다 |

**떠날 때** — 조종권이 탄 것 말고 서 있는 기체를 전부 `Hangar`에 적는다(`PlayerPilot.ParkMechas`, 주둔지에서만).

**주둔지에서는 아무것도 저절로 타지 않는다**(지휘 모드, 2026-12-14 — [base](base.md#지휘-모드-2026-12-14)). 기체는 눌러서 출격·탑승·수리(`PopupMechaInfo`).

**출격 무장 점검** `SceneFlow.ConfirmLoadout`(창 버튼은 타기 전, 출격구는 `Sortie` 안) — 팔 둘 다 빔 = 막음 / 무기 없음(도구만)·적재함에 맞는 탄 없음 = 경고 토스트, 3초 안에 다시 누르면 나감(같은 기체). `CheckLoadout`이 판정

**조립기** `AssemblyStation`(지휘 모드: 건물 창의 열기 / 타고 있으면 E) → `PanelAssembly`(오른쪽 창. 타고 있을 때만 카메라가 조립기를 봄 — `CameraFollowEffector.Focus`). 줄 = 이름 한 줄. 무료 기본 코어·구성 재료로 코어 제작은 10-3에서 뺌(`OptionKind` Free·Craft 삭제 — 저장 안 됨) — 제작소 레시피(특수 부품)를 건너뛰는 길이었다. 코어는 제작소에서

| 고를 것 | 대가 |
|---|---|
| 창고의 코어 | 창고에서 빠짐 |
| 세워 둔 기체 | 탄다 |
| 보급 기체(맨 위, 조건부) | 무료 — `SupplyMecha` 아래. 기체를 다 잃었을 때 갇히지 않는 길은 이것 하나 |

새 기체는 `BuildPoint`에 **서기만 한다**(다른 기체와 `_clearance` 떨어진 자리를 옆으로 찾음). 창은 ESC로 닫히고 닫히면 없앤다.

**보급 기체** `SupplyMecha`(static, 10-2) — 출격 가능한 기체(코어 + 팔에 `PlayerWeaponDataSO`, `CheckLoadout`과 같은 기준)가 씬·`Profile.Hangar`·`Profile.Sortie` 어디에도 없을 때만 `IsAvailable`. 무기 유무 조건(`HasAnyWeapon`)은 10-4 리뷰에서 뺌 — 창고에 무기만 있고 코어 없으면 막다른 곳. 대신 보급형 3종이 기체에 묶임(`IsSupplyPart` → `EquipmentController.IsSupplyBound`, [items](items.md)) → 빼 두는 반복 자체가 없음. 망가진 보급 기체도 칸이 남아 출격 가능, 수리 0. 탄 채워 주기 셈은 `Owns` = 두 창고 + 씬 기체 적재함·`SafeSlot` + 기록 적재함·`MechaRecord.SafeSlot` + 씬 `WorldItem`(주둔지 바닥). 씬 기체 루프는 멀티 때 주인 거르기 TODO. 주둔지·로딩 아님 조건. `Grant(origin)` = 다시 확인 → `MechaRecord.FromLoadout(SupplyMecha 구성, cargoCount)` — 적재물은 채워 주기(구성 수 − `Owns`, 0 이하면 뺌) → `MechaSpawner.Spawn`(타지 않음), 남는 것은 `StorageRoute.Store`. 입구 둘: `AssemblyStation` `OptionKind.Supply`(조립 지점 근처) · `PopupCenterTower._buttonSupply`(왼쪽 목록 아래, `RenderList`마다 보이기, 도착 지점 근처. 누를 때 Grant가 다시 확인, null이면 토스트 `ui.supply.unavailable` + 목록 갱신). 빈자리 찾기 `SupplyMecha.FindClearPosition` — 조립기도 이걸 씀. 받으면 조건이 거짓 → 두 번 눌러도 하나. 창고에 부품이 있어도 뜸. 횟수 제한 없음

**갈아타기** — 서 있는 기체에 다른 기체로 다가가 E(`MechaBoardable`, 프리팹에 붙음, 주둔지에서만).

**장비 잠금** — 탄 기체마다 `GarrisonZone`이 전체를 풀고 **코어만 잠근다**(`EquipmentController.SetSlotLocked`). 팔·추진체는 인벤토리에서 바로 바꾼다(보조 드론은 연출만 남음). 필드 기체는 기본값 = 전부 잠김.

**창고** — 주둔지에서 인벤토리를 열면 오른쪽에 같이 열린다(`SectionStorageInventory`, `PanelInventory._storage`). Shift+클릭 = 적재함 ↔ 창고. 기체가 없어도 열린다.

## 판의 끝 — 탈출 / 파괴 → 결과 → 주둔지 (2026-11-27)

| | 어떻게 | 기체 | 결과 화면 목록 |
|---|---|---|---|
| **탈출** | `ExtractionZone` 안에서 버틴다 — 반경 3, 8초. **맞아도 끊기지 않는다.** 나가면 멈추고 돌아오면 이어서. 떠 있어도 찬다 | 들고 온다(손상·적재함 그대로) | 들고 나온 적재함 (+ 도중에 부서진 파츠가 있으면 잃은 가치·잃은 것) |
| **파괴** | `RunController` — 부서지고 3초(사망 연출) 뒤 | 잃는다. **안전 슬롯은 창고로** | 잃은 가치(`RunResult.LostValue`, 재료 환산 합 + 재료별) + 잃은 것(파츠·적재함) + 창고로 옮긴 것 |

- 도중에 부서진 파츠 = 탈출해도 잃은 것. `MechaPartHealth.LosePart` → `LostParts`(`LostPart{Stack, Value}`, 가치는 `Release` 전에 `ItemValue.Add` — 모듈이 개체에 있음). 기체마다(협동 각자), `ResetAll`(새 판·풀 재사용)이 비움. `RunResult.Capture` → `CollectLostParts`: `LostParts`에 적고 파괴면 `Items`에도, 가치는 `ItemValue.AddAmount`로 `LostValue`에. 지금 장착·적재함·안전 슬롯에 같은 instanceId면 빼고 셈(되찾음 — 지금은 플레이어 부위 잔해가 비어 있고 개체가 지워져 생길 일 없음, 방어). 표시: `PanelRunResult` 탈출 + `LostParts` 있으면 잃은 가치 줄 + "잃은 것" 목록. `PlayerPilot` 탈출 때 `LostParts` 새것 점 지움 (다듬기 2-1)
- 2-1 리뷰: 기록은 `_owner is Player`만(조립 적은 안 적음 — GC). 파괴 결과 `_lostView`의 잃은 파츠는 개체가 이미 `Release`돼 툴팁에 모듈 없이 맨 이름만 나옴 — 알려진 한계(개체 사본을 레지스트리 밖에 들고 툴팁에 넘기는 길이 없어 미룸; 가치는 잃는 순간 재서 맞음). `RunResult.IsHeld`는 instanceId 비교 — 판 중간 `ItemInstanceRegistry.ClearExcept`가 생기면 Id 재사용으로 오판 가능(지금은 판 사이에만 돎, 코드 주석)
- 결과는 떠나는 순간 `PlayerPilot.LeaveScene(carry, recordResult)`가 `Profile.LastResult`(`RunResult`)에 적는다 — 필드 → 주둔지 이동일 때만(`SceneFlow`가 판단). 스택을 복사한 표시용이다
- 주둔지에 들어오면 `GarrisonUILoader`가 결과가 있을 때만 `PanelRunResult`를 만들어 띄운다([ui](ui.md#주둔지-창은-처음-쓸-때-만든다--garrisonuiloader-2026-12-06)). 클릭·ESC로 닫으면 결과를 비우고 창도 없앤다. 게임플레이 입력을 막는다
- HUD `PartExtractionStatus`(필드 GameCanvas 위쪽) — 안이면 "탈출 중 N% — M초", 나갔으면 "탈출 중단 N%"
- `RunController._returnToGarrisonOnDeath` 끄면 예전처럼 필드 새 판(필드 씬만 시험할 때). 주둔지 씬이 빌드에 없어도 새 판
- 지점은 이 화면의 기체 하나만 본다 — 협동도 각자 탈출. 합류 판이 끝나면(호스트 떠남·끊김) `RunController.TickJoinLost`가 탈출로 처리([net](net.md#죽음탈출-d-7b))

## 안전 슬롯

`InventoryController.SafeSlot` — 칸 수 1짜리 `Inventory`. **아무 아이템이나 한 칸 분량(최대 스택)까지** 들어갑니다. 적재함과 같은 타입이라 드래그·스왑이 그대로 됩니다. 칸 수는 적재 스탯과 무관하게 고정입니다.

UI는 인벤토리 화면 장비 칸 옆의 `CellSafeSlot`(`SectionPlayerInventory._safeSlot`)입니다.

## 착지 불가 지역 — `NoLandingZone`

구렁·심연·물 같은 곳. **활공 중에만 의미가 있습니다.**

- 이 위에서는 **Space로 착륙할 수 없습니다** (`OnLandingRejectedEvent`). HUD 활공 표시가 "착륙 불가 지역"으로 바뀝니다
- 이 위에서 **강제로 내려앉으면(연료 고갈·추진체 파괴) 추락해 즉사**합니다 (`OnFellEvent` → `Health.Kill`)
- 판정 기준점은 **그림자 = 실제 위치**입니다. 떠 있는 몸체가 아닙니다

**판정은 물리 레이어가 아니라 콜라이더 모양**(`Collider2D.OverlapPoint`)으로 합니다. 레이어를 쓰면 충돌 매트릭스·캐스터 규칙에 걸리는데, 여기는 "이 점이 영역 안인가"만 알면 됩니다. 콜라이더는 트리거로 강제됩니다.

### 지상에서 — 걸으면 멈추고, 미끄러지면 빠진다 (2026-11-23)

| 어떻게 들어가나 | 결과 |
|---|---|
| 걸어서 | **가장자리에서 멈춘다** (`NoLandingZone.ClampWalk` — 들어가는 속도 성분만 지움, `_edgeMargin` 0.3 앞에서). 적도 같다(지상 판정일 때만) |
| 미끄러져서(고속 착륙의 관성) · 밀려서 | 뜰 수 있으면(연료·추진체·행동 가능) **착륙 잠금을 무시하고 자동으로 뜬다**(`OnAutoGlideEvent`). 못 뜨면 **추락**(`OnFellEvent` → `Health.Kill`) |

**가장자리는 벽 콜라이더가 아닙니다.** 벽이면 미끄러짐도 막혀서 "착륙 위치를 잘못 고르면 빠진다"가 성립하지 않습니다. 걷기만 이동 코드가 막습니다. 축별로 시험해서 상자 모양 영역에서는 가장자리를 따라 걸을 수 있고, 비스듬한 가장자리에서는 조금 일찍 멈춥니다.

지금 테스트 영역은 씬의 `NoLandingZone_Test`(14, 0, 8×8, 붉은 반투명) 하나입니다.
