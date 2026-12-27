# 무기 — 모딩, 탄약, 과열

[아키텍처 목차](../ARCHITECTURE.md)로 돌아가기. 구현 현황은 [STATUS.md](../STATUS.md)에 있습니다.

## 무기 모딩

> 모듈 주인 = `ModdableItemInstance`(무기 `WeaponItemInstance`·파츠 `PartItemInstance` 공통, 11-3). 칸 목록 = `IModuleHostData.ModuleSlots`(무기·`PartDataSO`). 파츠 쪽 반영은 [mecha](mecha.md#파츠-모듈-11-3)
>
> 용어 리네임은 끝났습니다 — 무기에 끼우는 것이 **모듈**, 기체를 구성하는 코어·팔·추진체가 **파츠**입니다.

무기 스탯은 **모든 스탯을 다 가지는 단일 클래스**입니다(`WeaponStatus`). 근접무기도 탄창 크기를 갖습니다. 호환 판정은 스탯 보유 여부가 아니라 **슬롯과 카테고리로 명시**하기 때문에 그래도 됩니다.

`WeaponStatType`을 배열 인덱스로 쓰므로 **enum 값이 0부터 빈틈없이 이어져야 합니다.** 중간에 끼워 넣지 말고 뒤에 추가하세요.

`WeaponStatus`는 **무기 인스턴스마다 따로** 만듭니다. SO는 여러 무기가 공유하므로 기본값만 읽어옵니다. 같은 소총 두 정에 다른 모듈을 끼울 수 있어야 합니다.

### 개량과 모듈의 차이

| | 개량 (`UpgradeSO`) | 모듈 (`ModuleDataSO`) |
|---|---|---|
| 성격 | 무기 자체를 단계별로 손봄 | 갈아끼움 |
| 트레이드오프 | 올리는 대신 떨굼 | 보통 순수 강화 |
| 단계 | 있음 (누적 아닌 **교체**) | 없음 |
| 제한 | 무기별 허용 목록 | 슬롯 + 카테고리 |
| origin | `UpgradeSO` 자신 | `ModuleDataSO` 자신 |

개량 단계가 **누적이 아니라 교체**인 이유: 누적하면 3단계쯤에서 실제 수치가 얼마인지 아무도 못 읽습니다.

모듈은 **스탯만 바꾸면 프리팹이 필요 없습니다.** 동작이 필요한 모듈(유탄 발사기 추가 등)만 `ModuleBehaviour` 프리팹을 등록합니다. 프리팹이면 동작·설정·비주얼이 한 덩어리로 갑니다.

**스탯 적용/해제는 프리팹 유무와 무관하게 `ModdingController` 한 곳에서만** 합니다. `ModuleBehaviour`는 동작과 비주얼만 담당합니다. 경로가 둘로 갈리면 "프리팹 있는 모듈만 해제 시 스탯이 안 돌아옴" 같은 버그가 반드시 납니다.

"연사 → 점사 전환" 정도는 모듈의 `AddFireModes`로 처리되므로 프리팹이 필요 없습니다.

### 모듈·개량의 주인은 WeaponItemInstance

**인벤토리에 들어있는(오브젝트가 없는) 무기도 모딩할 수 있어야 하므로**, 상태는 `WeaponItemInstance`가 갖습니다. 살아있는 `PlayerWeaponBase`는 그 상태를 따라가기만 합니다.

```
WeaponItemInstance   ← 모듈 / 개량 단계의 주인. 인벤토리에 있어도 편집 가능
        │ 이벤트
        ▼
ModdingController  ← 살아있는 무기에 반영 (스탯 modifier, 모듈 프리팹)
```

`WeaponItemInstance`는 `IItemSlotContainer`도 구현하므로, **인벤토리에서 모듈을 끌어다 모듈 칸에 놓는 게 별도 코드 없이 동작합니다.**

### 모듈 6종 (11-3)

| Id | 이름 | 칸 | 효과 |
|---|---|---|---|
| 2002 KillVent 사이펀 배기판 | 동작 | Cooling(4) | `KillVentModule`: `Owner.OnKillEvent` → `Heat.Vent(0.35)`. `WeaponHeatController.Vent`/`VentedHeat`(정적, 테스트) — 끔·잠김이면 무시 |
| 2003 NeedleChoke 니들 초크 | 수치 | Muzzle(3) | Spread −40% · Range +15% · HeatPerShot +20% |
| 2004~2007 | 파츠 모듈 | 7/8 | [mecha](mecha.md#파츠-모듈-11-3) |

- `Agent.OnKillEvent(Health)` / `NotifyKill` — `Health.ApplyDamage`가 죽인 뒤 `damageData.origin`(자기 아님)에 알림. 기체 단위(무기 출처 없음) → 배기판 두 팔이면 둘 다 식음
- 새 모듈 범주 제한 없음(`_allowedCategories` 빈칸). `ModuleDataSO.IsCompatible(ItemDataSO)` — 범주 검사는 무기만

`ModdingController.Unbind()`는 **개체 상태를 건드리지 않습니다.** 거기서 모듈을 떼면 무기를 인벤토리에 넣는 순간 모딩이 통째로 날아갑니다.

장착하지 않은 무기의 최종 스탯은 `WeaponStatusBuilder.Build(instance)`로 계산합니다. 살아있는 무기와 UI 미리보기가 같은 결과를 내도록 계산 규칙을 한 곳에 모았습니다.

### 개량 에셋 (2026-12-17)
- `UpgradeSO._id`(1부터, 재사용 금지) + 전역 조회 `UpgradeSO.Find(id)` = `Resources/Upgrades` 전부 읽음(중복 Id 경고). 저장·스냅샷은 Id → 단계
- 단계(`WeaponUpgradeLevel`) = deltas + cost + seconds + requiredLevel(작업장). 거는 곳 = 작업장([production](production.md#작업장--workshop-2026-12-17))
- 4종: 화력(1) 피해·발열 +10/20/30% / 냉각(2) 냉각 +20/35/50%·피해 −3/5/8% / 연사(3) 간격 −8/15/22%·퍼짐 +10/20/30% / 정밀(4) 퍼짐 −15/25/35%·반동 −10/20/30%·간격 +5/5/10%. 비용 1단계 강철 10·회로 4 60초, 2단계 + 무기 1등급 2 120초, 3단계 + 고분자 10·무기 2등급 2 240초(작업장 Lv2)
- 허용: 화력·냉각 전부, 연사 Scatter·Burster, 정밀 Hunter·IronSpear·Burster(`PlayerWeaponDataSO._allowedUpgrades`)
- 연구 상한(2026-12-17): `UpgradeSO._freeLevel`(화력·냉각 2, 정밀·연사 0) 위는 연구 효과가 연다(`TechEffects.UpgradeCap`). 작업장 레벨 요구는 전부 1 — 위 "3단계(작업장 Lv2)"는 연구 "개량 심화"로 바뀜. [research](research.md)
- 미리보기 `WeaponStatusBuilder.BuildPreview(instance, upgrade, level, slot, module)` — 개체 안 건드림
- 툴팁: 무기 줄에 "개량 화력 2 · 냉각 1"(`ItemStatSheet.UpgradeSummary`)

## 새 계열 4종 (2026-12-25, 11-1)

| 무기 | Id | 범주 | 발사 | 투사체 | 프로필(속성, 중장갑, 실드, 발화) | 핵심 |
|---|---|---|---|---|---|---|
| FireAnt 토치 | 1006 | Flamer 8 | Auto | Flame_0 (11) | Fire .5 1.5 발화 | 피해 4, 0.07s, 2발·퍼짐 24, 관통 2, 사거리 7. 열 4/100/냉각 30/락 2 |
| Firefly 프리즘 | 1007 | Beam 9 | Auto | Laser_0 (13) | Energy .6 1.6 | 피해 7, 0.08s, 속도 240 = 광선. r 0, 관통 0, 사거리 13. 열 5/100/30/2.5 |
| Heron 랜스 | 1008 | SniperRifle 4 | Charge 1.4s | Rail_0 (12) | Kinetic 1.3 1 | 피해 100, p .6, 관통 4, 블록 통과. 열 46/냉각 22 (다듬기 2-2: 150/40 → 100/46, 5발째 과열 ≈7s, 지속 ≈55 dps) |
| Osprey 시커 | 1009 | Rocket 6 | Single | Missile_1 (14) | Explosive .9 .6 | 피해 45, 폭발 1.6, 잠금 4. 열 32/냉각 24 (2-2: 22 → 32, 과열 ≈9s, 지속 ≈40 dps 직격) |

- **탄 없음** — `_calibers` 빈칸 → `Ammo.CanFire` 늘 true, 소모 없음. 이유: 장전 탄이 무기 투사체(`_projectilePool`)·프로필을 **덮어쓴다** → EnergyCell을 쓰면 레일·광선·화염이 Bullet_0 + 탄 프로필로 돌아감. 우선순위 규칙을 새로 만들지 않으려고 빼 둠. 출격 점검(`CheckLoadout`)도 None
- **잠금** `PlayerWeaponDataSO._lockOnRadius`(>0만) → `PlayerRangedWeapon.FindLockOnTarget` — 쏘는 순간 조준점(`IAimPointProvider.AimPosition`, 없으면 총구 + 사거리 절반) 반경 안 `TargetBase.Active` 중 가장 가까운 것. 거름: 자신·같은 Owner·Owner 없음(미사일 몸체)·같은 진영·Neutral·`!IsTargetable`. `ProjectileLaunchData.homingTarget`으로 넘김 — 유도 안 하는 탄은 무시
- 광선은 새 캐스터가 아니라 **빠른 풀 탄**(벽 멈춤·피해 경로 그대로). 진짜 빔 연출은 아트 슬롯 `FX_Beam`
- 범주 `PlayerWeaponCategory.Flamer`·`Beam` 뒤에 추가. 모듈 허용: HeavyCoolant += 6·8·9, ScopeReddot += 6·9
- 손 프리팹 `PlayerWeapon_{FireAnt,Firefly,Heron,Osprey}` = IronSpear 사본 + Visual 틴트·크기. 아이콘·월드 그림 = IronSpear 것(슬롯 `Weapon_*`·`Icon_Weapon_*`)
- 이름 키 `item.weapon.{fireant,firefly,heron,osprey}.name/.desc`(KR·EN)
- 적 구성표에는 안 넣음

## 시험 무기 — PartBreaker (2026-12-28)

- `Item_PlayerWeapon_PartBreaker` Id 1010 = Heron 사본(손 프리팹·Rail_0 12). Single, 피해 9999, 0.25s, 열 1/냉각 50, 관통 0(부위 하나만), 차지 0, p 1, 도탄 0. 모듈 칸·개량·구성 재료 없음
- 드롭·상점·제작·적 구성표 어디에도 없음 — 치트 `기체 > 시험 무기 장착(부위 파괴)`(`MechaCheats`)와 템플릿 `08.SO/Mecha/Loadout_PartBreak`(Loadout_Test 사본, 좌·우만 교체)만
- 확인 ✅: 거미 다리 1발 BROKEN(본체 생존), 선회자 Wing_Front_Left 1발 BROKEN

## 탄약

재장전은 없습니다. 구경·탄종 두 층은 그대로 남고, 탄창이 사라져 적재함에서 **자동 급탄**합니다.

두 층으로 나뉩니다. **구경은 "끼워지는가", 탄종은 "얼마나 잘 나가는가"입니다.**

| | 담당 | 형태 |
|---|---|---|
| `AmmoCaliberType` | 무기와 탄약이 맞는지 | enum |
| `AmmoDataSO` | 같은 구경 안에서의 성능 차이 | `ItemDataSO` 파생 |

**구경 정리 (2026-12-18)** — 실탄은 **소구경(Small) 하나**: Scatter·Hunter·Burster. Middle·Heavy·Buckshot은 폐기(자리만). EnergyCell = IronSpear. Grenade·Rocket = 적 터렛만. Heavy270 탄약 2종(3000·3002)·제작법 삭제 — 저장에 남은 것은 `BaseState.Restore`의 `Remap`이 버린다. 탄종은 피해 프로필([combat-core](combat-core.md#피해-계산--실드-관통도탄장갑-2026-12-18-단계-45))로 갈린다.

구경을 enum으로 둔 이유는 개수가 정해져 있고 코드가 이름으로 지목할 일이 있기 때문입니다(CONVENTIONS의 키 선택 기준). 반면 탄종은 계속 늘어나므로 아이템 Id 체계에 올라탑니다. **새 구경은 뒤에만 추가하세요.**

### 성능 차이를 WeaponStatDelta로 표현한다

철갑탄(`Penetration +2`, `Damage -10%`), 고폭탄(`ExplosionRadius +1.5`), 소이탄 — 전부 모듈·개량과 **똑같은 `WeaponStatDelta` 목록**입니다. origin은 탄약 SO 자신입니다.

전용 필드(`damageMultiplier` 등)를 두지 않은 이유는 스탯 적용 경로가 둘로 갈리기 때문입니다. 한번 갈리면 "모듈은 반영되는데 탄약은 안 되는" 버그가 반드시 납니다. 적용은 모듈과 마찬가지로 **`ModdingController` 한 곳에서만** 합니다.

`WeaponStatusBuilder.ApplyAll`도 장전된 탄약을 포함하므로, UI 미리보기가 실제 성능과 같은 수치를 냅니다.

**스탯으로 표현되지 않는 것**(화상 부여, 폭발 연출, 예광 색)은 `AmmoDataSO.ProjectilePool`에 다른 투사체 프리팹을 지정해서 처리합니다. 프리팹이면 동작·설정·비주얼이 한 덩어리로 가고, 순수 스탯 탄은 비워두면 무기 기본 투사체를 씁니다. 모듈의 `BehaviourPrefab`과 같은 판단입니다.

### 잔탄의 주인은 적재함이다

탄창이 없어졌으므로 `WeaponItemInstance`가 들고 가는 것은 **장전 탄종뿐**입니다. 잔탄이라는 별도 수치가 없고, 적재함에 남은 그 탄의 개수가 곧 잔탄입니다.

```
WeaponItemInstance   ← LoadedAmmoId   (주둔지: MechaDetailView 본문 링크로 순환 — CycleAmmo → SelectAmmo)
        │ 이벤트
        ├──▶ ModdingController     ← 탄종이 바뀌면 스탯 modifier 교체
        └──▶ WeaponAmmoController  ← 적재함에서 바로 당겨 쓴다
```

탄창을 두면 "적재함에 300발 있는데 30발만 쏠 수 있는" 층이 하나 더 생기고, 그걸 비우는 수단(재장전)이 다시 필요해집니다. 연사를 제한하는 일은 **과열**이 대신합니다.

`WeaponAmmoController`가 `Inventory`를 직접 캐시하지 않고 `InventoryController`를 통해 매번 읽는 이유는 초기화 순서 때문입니다. `AfterInitialize`가 도는 순서는 정해져 있지 않아서, 무기가 먼저 서면 그 시점의 `Inventory`는 아직 null입니다.

**발사마다 적재함을 조회하게 됩니다.** 연사 무기가 매 발 전 칸을 훑지 않도록 마지막 결과를 캐시합니다.

## 과열

재장전이 없어진 자리를 열이 메웁니다. 발사마다 오르고, 가만히 두면 식습니다.

| 스탯 | 뜻 |
|---|---|
| `HeatPerShot` | 한 발에 오르는 열. **0이면 이 무기는 열을 쓰지 않습니다** |
| `HeatCapacity` | 이만큼 차면 잠깁니다 |
| `HeatCooling` | 초당 식는 양 |
| `OverheatLockTime` | 잠기는 시간(초). 0이면 잠기지 않고 열만 비워집니다 |

페널티가 둘이고 성격이 다릅니다.

- **소프트** — 열이 높을수록 `AttackCooltime`이 길어집니다. 가득 찼을 때 +15%로, **눈치채기 어려울 만큼** 미미합니다
- **하드** — 용량을 채우면 `OverheatLockTime` 동안 그 무기가 멈춥니다

### 소프트 페널티는 modifier로 건다

`WeaponHeatController`가 자기 자신을 origin으로 `AttackCooltime`에 Percent modifier를 걸고, 식으면 자기 것만 걷어냅니다. 모듈·개량이 쓰는 경로와 같아서 적용 순서를 따로 고민할 일이 없습니다.

**1% 단위로 끊어서 겁니다.** 매 프레임 갈아끼우면 `Status`가 쉬지 않고 변경 이벤트를 쏘고 그걸 구독한 UI가 같이 돕니다. 눈에 보이지 않는 차이를 위해 그럴 이유가 없습니다.

### 락은 ItemUsability가 아니라 쿨타임이다

`ItemUsability`는 "손을 쓰지 않으면 영영 안 풀리는 상태"(내구도 소진 등)만 봅니다. 과열 락은 **기다리면 풀립니다.** 그래서 소모품 쿨타임이 쓰던 `_cooldownFill` 자리에 들어갑니다 — `WeaponHeatController.LockRatio01`이 1에서 0으로 갑니다.

### 열은 무기 오브젝트와 함께 산다

`ItemInstance`가 아닙니다. 핫바가 없어져 무기가 전투 중에 파괴되지 않고, 교체는 안전지대에서만 일어나므로 **뗄 때 식는 것**이 자연스럽습니다. 개체 상태로 저장하면 "창고에 넣어둔 총이 아직 뜨거운" 상태를 설명해야 합니다.

락이 풀리는 순간 열을 **0으로 비웁니다.** 안 그러면 풀리자마자 한 발에 다시 잠깁니다.

### 빈 격발로는 달아오르지 않는다

`Heat.AddShot()`은 탄이 실제로 나간 뒤에만 불립니다. 내구도가 닳았거나 적재함이 비어 실패한 격발은 열을 올리지 않습니다.

**락 중에는 트리거를 놓게 하지 않습니다.** 탄 떨어짐(`OnDryFire`)은 `_triggerHeld`를 꺼서 재클릭을 요구하지만, 과열은 기다리면 풀리므로 식자마자 연사가 이어지는 쪽이 자연스럽습니다.
