# 기체 — 파츠와 자원

[아키텍처 목차](../ARCHITECTURE.md)로 돌아가기. 구현 현황은 [STATUS.md](../STATUS.md)에 있습니다.

## 기체 파츠

기체는 **코어 / 좌팔 / 우팔 / 추진체** 네 슬롯입니다(`EquipSlotType`). 더 세분된 것(적재 용량, 전력량)은 슬롯을 늘리지 않고 **파츠의 하위 모듈로 내려갑니다.**

팔에 들어가는 것은 `PlayerWeaponDataSO`(또는 도구)이고, 코어·추진체는 `PartDataSO` 파생입니다. 무기를 `PartDataSO`로 묶지 않은 이유는 **스탯 체계가 다르기 때문**입니다 — 무기는 `WeaponStatus`를 따로 갖습니다.

### 장착이 스탯이 되는 지점

`EquipmentController`는 "어느 슬롯에 무엇이 끼워져 있는가"만 압니다. 그게 무슨 의미인지는 구독자가 정하고, **`MechaPartController`가 그 유일한 구독자**입니다.

```
EquipmentController.OnEquipChangedEvent
        │
        ▼
MechaPartController  ← PartDataSO.Deltas 를 AgentStatus modifier 로
```

**origin은 슬롯마다 다른 객체입니다**(`SlotOrigin`). `PartDataSO` 자신을 origin으로 쓰면 같은 파츠를 두 슬롯에 달았을 때 한쪽을 빼는 순간 양쪽이 같이 걷힙니다 — origin은 참조 동일성으로 비교되기 때문입니다.

교체든 해제든 **먼저 걷어내고 다시 겁니다.** 교체에서 제거를 빼먹으면 조용히 중첩됩니다.

**`Status<int>`에는 Percent를 걸 수 없습니다.** modifier 값이 int라서 0.2가 0으로 잘립니다(`StatusCombiner.CombineInt`). `MechaPartController`가 경고를 내고 건너뜁니다 — 조용히 틀리는 것보다 낫습니다.

### 파츠 모듈 (11-3)

| | |
|---|---|
| 칸 | `ModuleSlotType.CoreSystem` 7(플레이어 코어 5종) · `BoosterNozzle` 8(Booster1·Beetle·Swift). `PartDataSO._moduleSlots`, 보급형·적 파츠 없음 |
| 개체 | `PartDataSO.CreateRuntimeInstance` → `PartItemInstance : ModdableItemInstance`. 저장 = `InstanceSnapshot.modules`(형식 그대로) |
| 수치 | `ModuleDataSO._agentDeltas` → `MechaPartController.Reapply`가 파츠 Deltas와 **같은 SlotOrigin**으로. 개체 `OnModuleChangedEvent` 구독(`Hook`/`Unhook`) → 다시 걸기 |
| 동작 | `ModuleDataSO._mechaBehaviourPrefab`(`MechaModuleBehaviour`: `OnAttached(Agent, ModuleDataSO)`/`OnDetached`) — Reapply가 기체 밑에 생성·제거. `BehavioursAt(slot)` |
| 2004 Bulwark 벌워크 증장갑 | 7 · Health +200 · MoveSpeed −8% |
| 2005 Aegis 이지스 축전기 | 7 · MaxShield +200 · MaxPower −150 |
| 2006 DashCharge 런지 점화기 | 8 · `DashChargeModule`: `PlayerMoveController.OnDashEvent` → 손마다 `PlayerRangedWeapon` Damage +40% Percent(origin = 모듈) 1.5초, 첫 `OnFiredEvent`·시간·손 바뀜·떼기에 걷음. 겹치지 않음. **재충전 `_rearmTime` 3s**(2-2) — 건 뒤 3초 동안 대시는 무시(걸린 것 유지) → 상시 +40% 막음. 건 팔이 0이면 재충전 안 돎. `Health.OnRevivedEvent` → 재충전·충전 걷음. 새 판은 장비 재장착으로 모듈 오브젝트가 새로 생겨 자동 리셋 |
| 2007 ReserveTank 예비 연료통 | 8 · MaxFuel +200 · MoveSpeed −6% |

- 확인(코드): 넷 다 끼고 빼면 기준값 그대로 · 추진체에 Bulwark 거부 · 추진체를 Swift로 바꾸면 점화기 동작 0 · 옛 개체 모듈 바꿔도 기체 영향 없음
- 툴팁 `ItemStatSheet`: 파츠 = Deltas + 모듈 agentDeltas 합침. 작업장 `PanelWorkshop` 목록에 코어·추진체(개인 창고·기체 칸), 개량은 무기만

**비주얼은 여기서 만들지 않습니다.** 스탯과 프리팹 생성을 한 클래스가 들면, 프리팹이 없는 파츠에서 스탯까지 같이 빠집니다. 아트가 안 나온 파츠로도 밸런스를 볼 수 있어야 합니다.

### 진입할 때 기체를 채우는 것

핫바가 없으므로 **`EquipmentController`가 비어 있으면 무장이 아예 생기지 않습니다.** `MechaLoadoutApplier`가 `MechaLoadoutSO`(구성표)를 읽어 채웁니다.

`AfterInitialize`가 아니라 **`Start`에서** 적용합니다. 컴포넌트 초기화 순서는 보장되지 않아서, `AfterInitialize`에서 장착하면 아직 구독하지 않은 컴포넌트가 장착 이벤트를 통째로 놓칩니다. (`MechaPartController`는 그래도 안전하도록 구독 직후 현재 상태를 한 번 훑습니다.)

**기체는 월드를 되돌리지 않습니다.** 새 판(레지스트리 `ClearExcept` + `GameRandom.Reseed`)은 `RunSession.ResetWorld` 한 곳 — `PlayerPilot.EnterScene`(씬 진입)·`RunController`(새 판)가 부른다([arch/run](run.md#판-리셋--runsession-gameflow-정적)). 레지스트리는 정적이라 플레이 모드를 나가도 남는다.

무기처럼 `RequiresInstance`인 아이템은 `ItemInstanceRegistry.CreateStack`으로 만듭니다. 그냥 `ItemStack`을 만들면 모딩·내구도가 붙을 자리가 없습니다.

### 프로토타입 칸·기체 밖 보너스 (2026-12-17)

| | |
|---|---|
| `EquipSlotType.Prototype` = 13 | `MechaRecord.Slots` 끝. 인벤토리 장비 칸 `CellEquipmentSlot_Prototype`(MainCanvas, 추진체 오른쪽) |
| `PrototypeModuleDataSO : PartDataSO` | 기체 수치 = `Deltas`(→ `MechaPartController`, 파츠와 같은 길) + `WeaponDeltas` + `MaxSorties`. `HasDurability` false(`EquipableItemDataSO.HasDurability` 가상 — 부위 아님, 수리·내구도 없음). 프리팹 없음 |
| `PrototypeItemInstance` | `RemainingSorties`. 스냅샷 `InstanceSnapshot.remainingSorties` |
| 닳기 | `PlayerPilot.LeaveScene`(결과 기록, 탈출) → `ConsumePrototype` −1, 0이면 `Unequip` + 레지스트리 `Release`. `RunResult.PrototypeName/Left` → 결과 화면 한 줄. 파괴 = 장착 파츠와 함께 잃음 |
| `MechaBonusController` | PlayerMecha. 연구 기체 수치(origin `Bonus:Research`) + 두 팔 무기 `Status`에 연구·프로토타입 무기 수치(origin 둘). 다시 걸기 = 손 바뀜·Prototype 칸 바뀜·`ResearchState.OnLevelsChangedEvent`. 미리보기·툴팁엔 없음 |

에셋 `08.SO/Items/Prototype/Item_Prototype_{Overload|Cryo|Thruster|Fusion}`(12000~12003), 제작법 16~19(제작소). 확인(코드): 과부하 장착 → Scatter 피해 10.9 → 13.4, 과급기 → 차체 +60, 융합 2회 → 1 → 0 칸에서 사라짐.

## 기체 자원 — 전력과 연료

`AgentStatus`가 **최대값**을, `VitalStatus`가 **현재값**을 갖습니다. `Health`와 같은 구조입니다 — 스탯은 "얼마까지 찰 수 있나"고, 컴포넌트는 "지금 얼마인가"입니다.

체력은 여기 들어가지 않습니다. 체력만 방어력·저항 계산을 타기 때문입니다.

**둘의 성격이 다릅니다.**

| | 전력 | 연료 |
|---|---|---|
| 쓰는 것 | **실드 회복만**(발사 ✗ — 과열이 연사를 막음) | 부스터·대시·활공(걷기 ✗) |
| 회복 | 시간당 (제너레이터) | **안 됨.** 출격 때 가득 · 보급 투하(`SupplyCrate`, 가득) |
| 바닥나면 | 임계치까지 차야 다시 쓸 수 있다 | 부스터·대시·활공 ✗ · 이동 -40% · 전력 회복 멈춤 → 남은 전력 쓰면 실드 회복도 멈춤. **손상 없음, 잠김 없음**(걸어서 탈출) |

수치(B-4, 2026-12-26 — `PlayerMecha` 프리팹 + `VitalStatus` 코드 기본값 같게):

| | 값 | 메모 |
|---|---|---|
| 최대 전력 | 200 (`AgentStatus.maxPower`, 전엔 1000) | |
| 전력 회복 | 10/s, 지연 1.5s, 잠금 해제 20% | |
| 실드 1당 전력 | 0.25 (`ShieldStatus._powerPerShield`, 전엔 0.05) | 회복 60~90/s → 15~22 전력/s > 회복 10/s. 큰 실드(800~1000)를 0에서 채우면 전력이 바닥나 한 번 쉰다 |
| 최대 연료 | 500 (전엔 1000), Beetle +200 | 부스트 15/s → 33s, 대시 12 → 41번, 활공 5/s |
| 연료 0 | 이동 -40% · 손상 0 · 전력 회복 ×0 | `_emptyFuel*` |

적 프리팹은 그대로(전력·연료 안 씀). 구렁(Chasm)은 활공만 건넌다 — 연료 0에서 활공 중이면 강제 착륙 → 구렁 위면 추락. 맵이 걸어서 탈출 지점까지 이어져 있어야 잠김이 없다(맵 규칙).

**연료가 시간만으로 줄지 않는 이유** — 자동 감소를 두면 가만히 서 있어도 손해라 "아껴 쓴다"는 선택이 사라집니다. 반대로 전력이 안 차면 무장이 일회용이 됩니다. 그래서 하나는 차고 하나는 안 찹니다.

최대 변경(추진체 교체·파괴) → `HandleMaxChanged`가 표시만 하고 `LateUpdate`에서 현재값 자르기 + 이벤트. 즉시 안 자르는 이유: 교체는 뗀다(−) → 단다(+) 순서라 같은 추진체 교체에서도 최대가 잠깐 내려감. 적재 칸(`InventoryController`)도 같은 이유로 **줄어드는 것만 프레임 끝**(늘어나는 건 즉시). 미루는 동안 `Inventory.FillLimit` = 새 칸 수 → `Add`·`AddStack`·`CanAdd`·`FindEmptySlot`·`CanAccept`가 잘릴 칸에 안 넣음(`ApplyCapacity`가 풂). `ItemTransfer.QuickMove`의 되돌리기 실패도 `Rescue`(빈 데 → 발밑)
- 꺼질 때(`OnDisable`) 미룬 자르기를 끝냄. 단 내림 중(`IsTearingDown` = 앱 종료 · `SceneFlow.IsLoading` · `!scene.isLoaded`)엔 떨구지 않고 `FillLimit` 풀기만(`LateUpdate`도 같은 검사)

**무엇이 쓰는지는 `VitalStatus`가 정하지 않습니다.** `TryConsume(VitalType, amount)`를 부르는 쪽이 정합니다. 여기서 부스터를 알게 되면 발사·실드가 생길 때마다 이 파일을 고쳐야 합니다.

부스터는 **입력(`_sprintHeld`)과 실제 상태(`_sprintActive`)를 나눠** 둡니다. 연료가 바닥나면 누르고 있어도 켜지지 않습니다. 제자리에서는 소모하지 않습니다 — 서서 Shift를 누르고 있다고 연료가 닳으면 이상합니다.

전력은 바닥나면 **일정 비율까지 차야 다시 쓸 수 있습니다**(`_powerRecoverThreshold`). 안 그러면 한 방울씩 차며 딸꾹질합니다. **연료에는 이 잠금이 없습니다** — 연료가 0인 것은 "못 쓰는 상태"가 아니라 "없는 상태"라서, 보급하면 바로 써야 합니다.

연료가 0이면 이동속도 페널티(modifier, 켜고 끄는 순간에만). 지속 손상(`_emptyFuelDamagePerSecond`, `ApplyDirectDamage` 방어 무시)은 자리만 있고 기본 0 — 바닥나도 죽이지 않는다. 제너레이터도 연료를 먹어 전력 회복 배율 `_emptyFuelPowerRegenScale`(기본 0).


## 실드

`ShieldStatus`가 현재값을, `AgentStatus`가 최대값·회복 대기·회복 속도(`MaxShield` / `ShieldRegenDelay` / `ShieldRegenRate`)를 듭니다. 전력·연료와 같은 구조입니다. **코어가 `Deltas`로 실드를 줍니다** — 기본 `MaxShield`가 0이라 코어가 없거나 컴포넌트가 없으면 실드 없는 유닛입니다.

```
Health.ApplyDamage
  └─ ShieldStatus.Absorb(실드 몫 = 피해·(1−관통률)·실드배수)   ← 장갑 계산 전
        실드 > 0 → 실드 몫만 깎는다(넘친 몫은 버린다). 관통분(피해·관통률)은 장갑으로
        실드 = 0 → 타이머만 초기화, 피해 전부 장갑으로
```

- **관통률만큼은 실드가 있어도 장갑으로 갑니다** (2026-12-18, 단계 4.5 — "실드가 통째로 막음"(2026-11-15)을 바꿈). 순서·표는 [combat-core](combat-core.md#피해-계산--실드-관통도탄장갑-2026-12-18-단계-45). 원형 실드에 맞은 관통분은 탄 선상의 첫 파츠가 받는다.
- 실드 몫이 넘쳐도 장갑으로 넘어가지 않습니다.
- 파츠 자체 실드(`PartShield`, 주로 적)는 원형 실드가 없을 때만, 그 파츠에 맞은 타격만.
- **실드는 방어력·저항을 타지 않습니다.** 장갑은 기체 껍데기 수치입니다.
- **피격 이벤트(`OnDamagedEvent`)는 실드에 막혀도 쏩니다.** 맞았다는 사실(흔들림·피격 표시)은 같습니다. 체력 변화(`OnHealthChangedEvent`)는 안 옵니다.
- `ApplyDirectDamage`(연료 고갈)는 실드를 거치지 않습니다.
- 맞을 때마다(실드가 0이어도) 대기 타이머가 처음부터. 대기가 끝나면 **전력을 쓰며** 찹니다(`_powerPerShield`). 전력이 모자라거나 잠기면 회복만 멈추고 타이머는 그대로 둡니다.
- 최대값이 바뀌면 비율을 유지합니다. 최대 0 → 양수(출격 시 코어 장착)는 가득 채웁니다.
- `Health.ResetHealth()`가 실드도 채웁니다. 풀 재사용·리스폰이 따로 부를 필요 없습니다.

**전력 회복과 엮입니다.** `VitalStatus`는 전력을 쓴 뒤 `_powerRegenDelay`(1초) 동안 안 찹니다. 실드가 차는 동안은 전력이 계속 줄기만 하므로, 실드 총량 × `_powerPerShield`가 최대 전력보다 크면 회복 도중 전력이 잠겨 딸꾹질합니다.

HUD는 `PartPlayerStatus._shieldGauge`(비우면 자식 `GaugeShield`를 찾음)입니다. **체력 게이지와 같은 자리에 겹쳐 있어서, 실드가 남아 있으면 실드만, 0이면(깨짐·실드 없는 기체) 체력만 보입니다.** 숨겨진 쪽도 값은 계속 갱신합니다.

**실드는 프리팹입니다** — `03.Prefabs/Unit/Shield/UnitShield`(트리거 원 + `HitBox` + `ShieldHitArea` + `Visual`). 플레이어와 `Enemy_Test`가 같은 프리팹을 씁니다. `ShieldHitArea`가 실드 0이면 **콜라이더와 그림을 같이 끕니다.** 반지름은 렌더러 bounds가 아니라 스프라이트 크기 × 스케일로 잽니다 — 꺼진 렌더러의 bounds는 0입니다.

**수치 (2026-11-17)** — 체력이 1000 단위라 실드도 맞췄습니다. 플레이어 코어(`TestCore`) 1000, 적 코어 `EnemyLight` 400 / `EnemyHeavy` 700(적 로드아웃 표가 둘 중 하나를 굴림). 회복 속도는 코어 Deltas로 플레이어 +90(=100/s), 적 +50(=60/s). `_powerPerShield`는 0.5 → **0.05** — 1000을 채우는 데 전력 50(최대 100의 절반). 0.5면 500이라 회복 내내 전력이 잠긴다.

**실드 원이 판정입니다** (2026-11-17). 플레이어의 `Shield`에 `CircleCollider2D`(트리거) + `HitBox` + `ShieldHitArea`. 실드가 남아 있는 동안만 콜라이더가 켜져서, 실드가 있으면 원(반지름 2)에 먼저 맞고 깨지면 안쪽 파츠 히트박스가 드러납니다. 트리거인 이유 — 캐스터는 트리거도 찾지만(`useTriggers`), 밀어내는 몸이 되면 안 됩니다. 실드가 있는 동안은 **맞는 범위가 커집니다** — 의도된 것입니다.

## 부위파괴

**코어 체력은 `Health` 그대로입니다.** 코어가 0이면 죽습니다(코어 파괴 = 사망). 팔·추진체만 `MechaPartHealth`가 따로 듭니다.

```
Health.ApplyDamage
  ├─ 실드 나누기(원형 / 파츠 자체)   실드 몫 → 실드, 관통분 → 아래
  ├─ 도탄(장갑 직격만) · 장갑 배수(경/중) · 방어력·저항
  ├─ MechaPartHealth.TryAbsorb(hitPart, 최종 피해)
  │     팔·추진체이고 살아 있으면 → 그 부위만 깎고 끝 (넘친 피해는 버린다)
  └─ 본체(코어) 체력
```

### 맞은 부위는 붙은 자리가 정한다

`DamageData.hitPart`는 `HitBox.Part`에서 옵니다. **`HitBox.Part`는 가장 가까운 상위 `MechaSocket`의 슬롯**입니다 — 같은 무기 프리팹이 왼팔에도 오른팔에도 붙기 때문에 프리팹에 적을 수 없습니다. 소켓 아래가 아니면(코어 자체, 실드 원, 메카가 아닌 유닛) `Core`입니다.

- 한 번의 훑기에 여러 부위가 걸리면 **먼저 만난 것**이 남습니다(`CasterBase.ResolveHits` — 배율이 같으면 앞의 것). 투사체의 `CircleCast` 결과는 거리순이라 앞에 있는 부위가 맞습니다
- **팔 히트박스는 팔이 만들어진 뒤에 생깁니다.** 조립기(`MechaAssembler`)가 콜라이더를 모은 다음이라, `HandController.Create`가 `TargetBase.RefreshColliders()`를 다시 부릅니다. 안 부르면 팔 콜라이더가 프리팹 레이어(Default)를 단 채로 남아 **아무것도 안 맞고 에러도 안 납니다**
- 무기 프리팹의 히트박스는 `Visual`의 `BoxCollider2D` + `HitBox`입니다 (`Part_Weapon_Scatter`, `PlayerWeapon_Scatter`, `PlayerWeapon_IronSpear`)

### 부서지면

| 부위 | 효과 |
|---|---|
| 팔 | **파츠가 사라진다** — 슬롯에서 빠지고 팔·무기·히트박스가 지워진다(뒤의 코어가 대신 맞는다). 차지·점사는 **쏘지 않고** 버린다 |
| 추진체 | **파츠가 사라진다.** 추진체가 없으면 내려앉고(빠르면 미끄러진다), 활공·부스터 불가, 이동속도 -40%(`PlayerMoveController._brokenBoosterSpeed`). 이동은 장착 변화(`OnEquipChangedEvent`)를 듣는다 — 처음부터 추진체가 없어도 같다 |
| 코어 | 사망 (`Health.OnDeadEvent`) |

**부서지면 잃는다** (2026-12-06). `MechaPartHealth.TryAbsorb`가 0에 닿으면 `OnPartDestroyedEvent`를 쏘고(이때는 **아직 슬롯에 있다** — 연출·잔해가 파츠를 읽는다) 곧바로 `LostParts`에 적고(스택 + 재료 가치, 결과 화면이 읽음 — [run](run.md#판의-끝--탈출--파괴--결과--주둔지-2026-11-27)) `Unequip` + `ItemInstanceRegistry.Release`. 수리로 되살아나지 않는다. 그 자리에는 **잔해**가 남는다 — `PartWreckLoot`(유닛 루트, `PlayerMecha`·`Enemy_Test`, 적 부위만)가 그 자리에 `LootContainer`를 만들고 특수 부품을 굴린다([run](run.md#잔해-적재함--lootcontainer-2026-11-25)). 비울 때까지 남는다. 비면 안 만들고 조각은 흐려져 사라진다.

다 닳은(내구도 0) 파츠를 끼우는 경우는 정상 흐름에 없다 — 생기면 부서진 채(히트박스 끔·무기 막음)로 붙어 있기만 한다. 장착 이벤트 안에서 다시 빼면 장착이 겹쳐서.

### 부위 체력의 출처

`EquipableItemDataSO._partHealth`. 무기는 지금 전부 150입니다. **0이면 부서지지 않는 부위**라 맞은 피해가 코어로 갑니다. 코어는 이 값을 쓰지 않습니다(`AgentStatus.Health`).

**부위 체력 = 아이템 내구도입니다** (2026-12-06 — 그 전에는 별개였고, 무기는 쏠 때마다 내구도가 닳았다. 사격 마모는 없앴다). `ItemInstance.Durability`(**만분율 정수** 0~10000, RULES — 저장·동기화 상태는 정수)에 바뀔 때마다 써 넣고(`SetDurabilityFrom` — 살아 있으면 0으로 내리지 않는다), 끼울 때 읽습니다. 비율인 이유는 밸런스로 최대치가 바뀌어도 어긋나지 않게. `ItemDataSO._maxDurability`는 지웠습니다 — 내구도가 있는 것 = 장비(`EquipableItemDataSO`). 깎인 팔을 떼었다 다시 끼워도 깎인 채이고, **탈출하면 손상을 그대로 들고 다음 판에 갑니다** → 주둔지 수리(M5). **코어도 같습니다** — 기체 체력(`Health`)을 코어 아이템에 써 넣고, 코어를 끼우면 `Health.RestoreRatio`로 맞춥니다(최소 1, 죽이지 않음). 죽으면 파츠를 잃으므로 새 판은 새 인스턴스 = 가득입니다. `ResetAll`(되살림)은 붙어 있는 파츠의 기록까지 가득으로 덮습니다.

그래서 **장비는 전부 개체입니다**(`EquipableItemDataSO.RequiresInstance => true`). 겹치지 않고, `CreateStack`으로 만듭니다. 인스턴스 없는 옛 스택은 기록 없이 가득으로 다룹니다.

추진체는 `Item_Booster_Booster1`(`PartView_Booster_1`, 스프라이트 `Unit_Booster_1_0`, 체력 120)이고 테스트 로드아웃에 장착했습니다. 남은 `Unit_Booster_1_1~3`은 아직 SO가 없습니다.

추진체 목록(부스트 배율·연료/s · 대시 거리/연료/쿨 · 체력):

| Id | 이름 | 값 | 그 밖 |
|---|---|---|---|
| 6001 | Booster1 | 1.4·15 · 3.5/12/1.5 · 120 | 회전 +30 |
| 6008 | SupplyBooster | 1.35·15 · 3.5/12/1.5 · 80 | 보급형. 체력 100 → 80(2-2, Swift 90보다 낮게) |
| 6011 | Swift 블링크 돌진(컨소시엄, 11-2) | 1.35·15 · **5/5/0.9** · 90 | 회전 +40. `PartView_Booster_Swift`(틴트 하늘색) |
| 6010 | Beetle 벌크 중장(프론티어, 11-2) | 1.3·18 · 2.5/16/2.2 · **240** | 회전 +10, 이동 -20%(Percent), 적재 +8, 최대 연료 +200. `PartView_Booster_Beetle`(틴트 갈색, ×1.15) |

### HUD 실루엣

`PartMechaSilhouette`(`PartHud/MechaSilhouette`)가 **조립된 기체를 그대로 UI로 옮깁니다.** 코어 아래의 보이는 SpriteRenderer를 전부 코어 기준 상대 위치·회전·크기로 `Image`에 복제합니다 — 기체가 돌거나 활공으로 커져도 실루엣은 정면을 봅니다. 왼팔 반전도 따라옵니다. 조립·팔이 바뀌면 다음 프레임에 다시 짓습니다(파괴 예약된 옛 파츠가 섞이지 않게).

색은 코어 = `Health`, 팔·추진체 = `MechaPartHealth`(그라디언트), 부서지면 `_destroyedColor`. 부위 판별은 `HitBox.Part`와 같은 규칙(상위 소켓). HUD 안 위치는 RectTransform, 크기는 `_pixelsPerUnit`.

## 필드 수리 (R)

`MechaRepair` + `RepairKitDataSO`. R을 누르면 적재함 앞칸부터 키트를 하나 찾아 **쓰고**, `Duration`(4초)에 걸쳐 코어와 **각** 부위를 `Amount`(60)만큼 채웁니다.

- **맞으면 끊깁니다.** 실드에 막혀도 끊깁니다. 키트는 이미 썼으므로 돌아오지 않습니다 — 전투 중에 쓰는 물건이 아닙니다
- 부서진 부위는 없습니다 — 부서지면 사라집니다(2026-12-06). 깎인 부위만 채웁니다
- 고칠 것이 없거나 키트가 없으면 시작하지 않고 `OnRepairRejectedEvent`(이유 포함)를 쏩니다. 안내음·UI용
- 게이지는 목표값만 받습니다. 차오르는 것은 로직이고 UI는 끊긴 줄 모릅니다
- Id 대역 10000~10999 (`RepairKitDataSO`). 폐기된 소모품 대역 4000은 재사용하지 않습니다
- 테스트 로드아웃(`Loadout_Test`)에 3개 실었습니다

### 부서질 때의 연출

- **떨어져 나간다** — `PartBreakFeedback`(유닛 루트, 적·플레이어 공통)이 그 부위의 스프라이트를 어두운 색(`_debrisTint`)으로 복제해 몸 바깥쪽으로 돌며 날려 보내고(`PartDebris`), 원본 스프라이트는 숨깁니다(곧 조립이 지운다). 조각은 **잔해**로 남는다 — `PartWreckLoot`가 적재함을 만들었으면 거기 붙어(`AnchorTo`) 비울 때까지, 아니면 1.4초 뒤 흐려진다
- **화면을 크게 흔든다** — `PartBreakCameraShake`(CameraManager, 0.6 / 0.45초). 내 기체만
- 실루엣에서도 그 부위가 사라집니다(파츠가 빠지므로) — 2026-12-06 전에는 어둡게 남았다

### 실루엣 셰이더

`UI/SilhouetteSolid`(`05.Materials/Shader/UI_SilhouetteSolid.shader`, 머티리얼 `Material/UI/UI_SilhouetteSolid`). 스프라이트는 **알파(모양)만** 쓰고 색은 `Image.color` 단색, 모양 **안쪽 가장자리**에 외곽선(`_OutlineColor`, `_OutlineWidth` 텍셀). 바깥이 아니라 안쪽인 이유 — 픽셀 아트 스프라이트는 여백이 없어 바깥 외곽선이 사각형 밖으로 잘립니다. 이웃 텍셀을 읽으므로 스프라이트 시트에서 옆 스프라이트와 붙어 있으면 경계가 섞입니다(1px 이상 간격).

체력 색은 가득 = 하늘색, 절반 = 노랑, 바닥 = 빨강. 부서짐 = 어두운 반투명. 파괴·복구 이벤트도 따로 듣습니다 — 체력 변화 이벤트가 파괴 판정보다 먼저 와서, 그것만 들으면 부서진 부위가 빨강으로 남습니다.
