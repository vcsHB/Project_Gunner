# 아이템 — 데이터, 내구도와 사용

[아키텍처 목차](../ARCHITECTURE.md)로 돌아가기. 구현 현황은 [STATUS.md](../STATUS.md)에 있습니다.

## 아이템 데이터

모든 게임 데이터(무기·모듈·블럭·자원·유닛)는 `ItemDataSO` 파생입니다. **식별은 `uint Id` 하나로만** 합니다.

`ItemDatabaseSO`가 유일한 레지스트리이고, 인스펙터의 "프로젝트 스캔 & 갱신"이 Id를 부여합니다. **한 번 부여된 Id는 절대 바뀌지 않고 재사용되지 않습니다.**

### Id 대역

Id를 만든 순서대로 1, 2, 3으로 주면 **번호만 보고는 그게 무엇인지 알 수 없습니다.** 로그·세이브 파일·네트워크 패킷에서 종류가 바로 읽히도록 타입별로 번호대를 나눕니다.

```
    1 ~   999   기타 / 미분류   ItemDataSO      ← 대역을 못 찾은 것이 여기로 떨어진다
 1000 ~  1999   무기            PlayerWeaponDataSO
 2000 ~  2999   모듈            ModuleDataSO
 3000 ~  3999   탄약            AmmoDataSO
 6000 ~  6999   기체 파츠       PartDataSO
 7000 ~  7999   재료            MaterialDataSO  (2026-11-25 — 예약 "자원"을 채웠다)
10000 ~ 10999   수리 키트       RepairKitDataSO
11000 ~ 11999   특수 부품       SalvageDataSO
12000 ~ 12999   프로토타입 모듈 PrototypeModuleDataSO (2026-12-17)
 4000 / 5000 / 8000 / 9000   (폐기)소모품 · 도구 · 블럭 · 유닛 (예약)
```

표는 `ItemDatabaseSO._idRanges`에 있고 인스펙터에서 편집합니다. 예약 대역은 `typeName`을 비워둔 자리이고, 클래스를 만들면 이름만 채우면 됩니다.

**키는 SO 파생 타입입니다.** `ItemCategoryType`이 아닙니다 — 표시 전용이라 언제든 바뀌는데 Id는 바뀌지 않으므로, 그걸로 나누면 대역 밖에 남는 아이템이 생깁니다.

타입에 대역이 없으면 **부모로 거슬러 올라갑니다.** `ShotgunDataSO : PlayerWeaponDataSO`를 새로 만들어도 설정 없이 무기 대역을 물려받습니다. `ItemDataSO` 자신이 표에 있으므로 결국 어딘가에서는 잡힙니다.

**커서는 대역마다 따로입니다.** 하나의 전역 `_nextId`로는 무기를 지웠을 때 그 번호가 탄약에게 넘어갑니다. 대역이 꽉 차면 옆으로 넘기지 않고 Id를 주지 않은 채 에러를 냅니다 — 조용히 넘기면 대역을 나눈 의미가 사라집니다.

`_nextId`는 대역이 없는 타입을 위한 예비 커서로만 남아 있습니다.

아이템 전체를 아우르는 enum은 **만들지 않습니다.** 도감처럼 "전체 목록"이 필요한 기능은 `database.All`을 순회하세요. 아이템이 몇백 개로 늘어도 코드는 그대로고, enum 재생성에 따른 리컴파일도 없습니다.

`ItemCategoryType`은 **표시 목적 전용**입니다(정렬·필터). 장착 가능 여부 같은 사용처 판정은 `PlayerWeaponDataSO` 같은 **파생 타입**으로 하세요.

### 이름은 세 겹이다

한 아이템이 이름을 세 개 갖습니다. 역할이 달라서 합칠 수 없습니다.

| | 필드 | 쓰임 | 화면에 나오나 |
|---|---|---|---|
| 에디터 식별자 | `_editorName` | 에셋 이름 규칙(`Item_Ammo_RustySmall`)의 재료 | ✗ |
| 기본 표시명 | `_displayName` | 시트가 없을 때 보여줄 이름 | ✓ (폴백) |
| 로컬라이즈 키 | `_localizationKey` | 구글 시트의 행을 찾는 열쇠 | ✗ |

**표시는 항상 `DisplayName`/`Description`을 통합니다.** 시트가 로드되어 있으면 그쪽이 이기고, 없으면 기본 표시명 → 에디터 식별자 → 에셋 이름 순으로 내려갑니다. 어느 단계에서도 빈 문자열이 나오지 않으므로 이름 없는 칸이 생기지 않습니다.

키는 `item.{종류}.{식별자}` 규칙으로 **만들 때 한 번 채워지고 그 뒤로는 따라 바뀌지 않습니다.** 에셋 이름에서 매번 계산하면 이름을 바꾸는 순간 시트 행이 고아가 되고, 화면에는 조용히 폴백이 뜹니다. 빈 키와 중복 키는 `ItemDatabase` 인스펙터가 잡습니다.

이름과 설명은 **키 하나에서 접미사로 갈립니다.** `item.ammo.rustysmall` → `.name` / `.desc`.

아이템은 씬이 아니라 에셋에 있어서 씬을 훑는 등록으로는 걸리지 않습니다. `Tools > Localization > 아이템 이름·설명 표에 일괄 등록`이 따로 있고, SO 인스펙터에서도 한 개씩 등록할 수 있습니다.

**표에 넣을 값은 `FallbackName`/`RawDescription`이지 `DisplayName`이 아닙니다.** `DisplayName`은 이미 표를 거친 값이라, 영어로 보고 있는 중이면 영어가 한국어 칸에 들어갑니다.

### 로컬라이제이션

`Localization.Get(key, fallback)` 하나가 전부입니다. 표는 `ILocalizationTable`로 갈아끼웁니다.

```
LocalizationTableSO (Resources)      ← 지금
구글 시트에서 받아온 표               ← 나중, SetTable로 덮어씀
        │
        ▼
   Localization.Get(key, fallback)
        │
        ├──▶ LocalizedText        (화면에 박힌 고정 문구)
        └──▶ ItemDataSO.DisplayName (데이터에서 오는 이름)
```

**표가 없어도 지금부터 이 창구로 읽습니다.** 나중에 시트 로더를 꽂으면 호출부는 한 줄도 바뀌지 않습니다. 반대로 키를 나중에 끼우려 하면 모든 호출부를 다시 찾아야 합니다.

유니티 Localization 패키지를 쓰지 않은 이유는 **Addressables가 강제로 딸려오기 때문**입니다. 지금 필요한 건 "키로 문자열 찾기"뿐이고, Addressables는 [BACKLOG](../BACKLOG.md)에서 아직 미뤄둔 항목입니다. 로케일별 폰트·에셋이나 복수형이 필요해지면 그때가 갈아탈 시점입니다 — 창구가 하나라 갈아타는 비용은 표 구현 하나입니다.

`LanguageType`은 표의 값 **배열 인덱스**라 0부터 빈틈없이 이어져야 합니다. 뒤에만 추가하세요.

### 고정 문구와 동적 문구

| | 방식 | 예 |
|---|---|---|
| 화면에 박힌 문구 | `LocalizedText` 컴포넌트 | "재장전 중", 슬롯 이름 |
| 숫자·기호만 | 로컬라이즈하지 않는다 | 잔탄 `12/30` |
| 값이 끼어드는 문장 | `Localization.Format(key, fallback, args)` | "남은 시간 {0:0.0}초" |
| 데이터에서 오는 이름 | `ItemDataSO.DisplayName` | 아이템·탄약 이름 |

**값이 끼어들면 표에 넣는 건 포맷 문자열입니다.** 코드에서 `"남은 시간 " + t + "초"`처럼 이어붙이면 번역이 아예 불가능해집니다 — 언어마다 어순도 단위 위치도 다릅니다. 조각이 아니라 문장 전체를 번역하게 합니다. 번역자가 중괄호를 깨먹는 건 반드시 생기므로 `Format`은 예외를 잡아 원문을 돌려줍니다.

**언어가 바뀌면 코드가 조립한 문구는 아무도 다시 그려주지 않습니다.** `UIPanelBase`가 `Localization.OnChangedEvent`를 구독해 `RefreshLocalization()`을 부르므로, 문자열을 만드는 패널만 그걸 오버라이드하면 됩니다.

패널 밖 한 번 쓰고 끝나는 글은 각자 `OnChangedEvent` 구독: `Building` 이름표(OnEnable/OnDisable) · `DefenseTurret` 탄 없음(AfterInitialize/Dispose) · `PopupItemInformation`(떠 있으면 `ShowFor(_current, _currentSource)`) · `SectionInventoryGrid` 사용 칸 · `SectionLootingInventory`·`SectionStorageInventory` 제목 · `CellEquipmentSlot` 칸 이름. 매 프레임 그리는 HUD는 구독 안 함. 상태이상 이름 키 `ui.condition.{ConditionType}`, 장비 칸 `ui.slot.{EquipSlotType}`(`ItemText.SlotKey`). 언어 = PlayerPrefs `language`.

`LocalizedText`는 **원문을 함께 들고 있습니다.** 표에 키가 없을 때 화면에 키 문자열 대신 원문이 뜨고, 에디터의 "원문을 표에 등록"이 그 값을 한국어 칸에 그대로 넣습니다. 그래서 텍스트를 적어두는 것만으로 표가 채워집니다.

키는 **버튼을 누른 그 순간에만** 계층 경로에서 계산합니다(`ui.maincanvas.parthud.popupreload.texttitle`). 매번 경로에서 계산하면 오브젝트를 옮기거나 이름을 바꾸는 순간 시트 행이 조용히 고아가 됩니다. 아이템 키와 같은 판단입니다.

TMP 인스펙터를 덮어쓰지 않고 **컴포넌트 ⋮ 메뉴의 `Localize`** 로 붙입니다. TMP 인스펙터를 상속해 갈아끼우면 TMP가 업데이트될 때마다 깨집니다.

표는 `Tools > Localization > 표 편집기`에서 키 × 언어 격자로 편집합니다. 기본 인스펙터로는 키를 찾을 수도, 어느 칸이 비었는지 볼 수도 없습니다 — 번역 작업은 "빠진 칸 찾기"가 대부분이라 그게 안 보이면 도구가 아닙니다.

구글 시트와는 **TSV로 오갑니다.** 시트에서 범위를 복사해 붙여넣거나, 여기서 복사해 시트에 붙이면 그대로 들어갑니다. 붙여넣기는 **있는 키를 갱신하고 없는 키를 추가할 뿐 지우지 않습니다** — 시트에서 일부만 복사해 온 경우 나머지가 통째로 날아갑니다. 값 안의 줄바꿈은 `\n`으로 escape합니다(TSV는 줄바꿈이 곧 행 구분입니다).

### 수치 표시 (툴팁)

툴팁(`PopupItemInformation`)은 아이템 타입을 모릅니다. **어떤 수치를 보일지는 `ItemStatSheet.Collect` 한 곳**이 타입별로 가릅니다 — 무기·파츠·탄·모듈·수리 키트. 새 아이템 타입이 생기면 여기에 한 갈래를 더합니다.

| | 근거 |
|---|---|
| 무기는 `WeaponStatusBuilder.Build(instance)` 최종값 | 데이터 기본값을 보이면 개량한 무기가 툴팁에서는 순정으로 보인다 |
| 줄마다 `key`(라벨 아님)로 비교 | 라벨은 언어마다 다르다 |
| 한쪽에만 있는 줄은 상대를 0으로 | 장착품에만 있는 스탯도 "바꾸면 잃는 것"으로 보여야 한다 |
| 비율 스탯의 차이는 `%p` | 20%와 30%의 차이는 10%p지 50%가 아니다 |
| 낮을수록 좋은 스탯은 `ItemStatSheet.IsHigherBetter` | 공격 간격·퍼짐·발당 열 등. 비교 색이 이걸로 갈린다 |

enum 이름(`ArmLeft`, `MaxShield`)은 화면에 내지 않습니다. 슬롯·스탯·구경 이름은 `ItemText`가 `ui.slot.*` / `ui.stat.agent.*` / `ui.stat.weapon.*` / `ui.caliber.*` 키로 `Localization.Get`을 거치고 한국어 원문을 폴백으로 줍니다. enum에 값을 더하면 여기도 한 줄 — 빠지면 enum 이름이 그대로 보여서 눈에 띕니다.

### 재료 구성과 분해 (2026-11-25)

모든 아이템은 **재료 구성**(`ItemDataSO.Composition` — `ItemAmount` 목록, 한 개 기준)을 가질 수 있습니다. 한 데이터를 세 곳이 읽습니다.

| 누가 | 어떻게 |
|---|---|
| 분해(우클릭 → 분해) | `_disassemblable`을 켠 것만. 하나 꺼내 재료를 같은 적재함에, 넘치면 발밑에(`ItemDisassembly`). 모듈(`ModuleDataSO`)은 절반 내림(`ReturnCount`, 10-3), 0개는 안 줌. 고철은 그대로 |
| 잔해 | 부서진 적의 **코어** 구성에서 일부(`WreckLoot`). 코어는 분해를 꺼 둔다 — 구성은 잔해용 |
| 제작(나중) | 레시피로 |

**고철은 따로 타입을 두지 않았습니다.** 분해를 켠 `MaterialDataSO`일 뿐입니다 — 분해는 재료만의 일이 아니라(파츠·무기도 언젠가 분해된다) 판정을 데이터로 합니다.

임시 재료 4종 + 고철 — 강철(7004) · 회로 기판(7000) · 고분자(7002) · 연료 전지(7001) · 고철(7003, 강철 2 + 고분자 1). **아이콘 없음.**

보스 재료: 직조자 자이로 7011(등급 3, 다리 부서질 때 35%) · 직조자 신경핵 7012(등급 4, 거미 `_exclusiveReward`). 아이콘 = 특수 부품 T3 자리(`Icon_Salvage_PropulsionT3`·`CoreT3`). 전용 무기 직조자 집게포 1004(PlayerWeapon, IronSpear 복제, 오른팔만).

보급형 3종(10-2, 보급 기체 `Loadout_Supply`): SupplyCore 6009 · SupplyHunter 1005("보급형 점사총", 모듈 칸·개량 없음) · SupplyBooster 6008. 일반형 복제 후 조금 낮춤. **구성 비움 + `_disassemblable` 0** → 분해 불가·가치 0·수리비 0·조립기 제작 목록 제외. 아이콘은 일반형 그대로. **보급 기체에 묶임**(10-4 리뷰): `EquipmentController.IsSupplyBound`(칸 아이템이 `SupplyMecha.IsSupplyPart`) → `IsSlotLocked` → CanTake/Take 막힘(옮기기·바꾸기·버리기 다 막힘), CanAccept도 보급형 거부. 사유 `ui.equip.supplyLocked`. 코드 경로(`Equip`/`Unequip` — 기록 복원·파츠 상실·죽음)는 그대로 통과.

**재료 가치** `ItemValue`(static) — 구성 × 개수 펼친 합(무기·파츠 개체의 모듈 구성 포함 — `ModdableItemInstance`). 구성 없는 `MaterialDataSO`·`SalvageDataSO`만 그 자체로. 탄·수리 키트·보급형 = 0, 개량 단계 재료 안 셈. 쓰는 곳: `RunResult.LostValue`(파괴 결과 + 도중에 부서진 파츠 — `MechaPartHealth.LostPart.Value`에 잃는 순간 잰 값을 `AddAmount`로).

### 아이콘과 월드 스프라이트

같은 아이템이라도 UI에 그려질 때와 바닥에 떨어져 있을 때 쓰는 리소스가 다릅니다.

| | 필드 | 쓰는 곳 |
|---|---|---|
| UI 아이콘 | `IconSprite` | 인벤토리 칸, 드래그 고스트 |
| 월드 스프라이트 | `WorldSprite` | `WorldItem` |

`WorldSprite`는 **비어있으면 `IconSprite`로 되돌아갑니다.** 아이콘 하나로 충분한 아이템이 대부분이라 필수로 두지 않았습니다.

**월드에 그릴 때는 반드시 `WorldSprite`를 통하세요.** `IconSprite`를 직접 읽는 경로가 하나라도 생기면, 전용 스프라이트를 지정해도 그 경로만 조용히 안 바뀝니다.

### 개체 상태

`ItemStack`은 `(itemId, count, instanceId)`입니다. 같은 아이템이라도 개체마다 달라지는 상태는 `ItemInstance`가 들고 있고, `ItemInstanceRegistry`(정적)가 보관합니다.

`ItemDataSO.RequiresInstance`가 true인 아이템만 인스턴스를 갖습니다 — 자원 수천 개에 객체를 붙이지 않기 위해서입니다. 그런 아이템은 인벤토리에서 **겹치지 않고 한 칸을 혼자 씁니다**. 넣을 때는 `Inventory.Add`가 아니라 `AddStack`을 쓰세요.

`EquipmentController`가 SO가 아니라 `ItemStack`을 들고 있는 이유도 `instanceId`를 잃지 않기 위해서입니다.

## 특수 부품 — `SalvageDataSO` (2026-12-16)

**적 잔해에서만** 나온다(기지에서 못 만든다). 강한 장비 제작법·건물 업그레이드의 비용. "강한 장비 = 가공재(양) + 특수 부품(질)"의 질 쪽.

| | |
|---|---|
| 계열 `SalvageFamilyType` | Weapon=0 · Propulsion=1 · Core=2 (뒤에만 추가) |
| 등급 `Tier` | 1~3. 표시는 `ItemGrade`(1=Normal, 2=Rare, 3=Unique) |
| 창고 | **개인**(`IsBaseStock` false). 귀환하면 적재함 → 개인 창고(`StorageRoute.UnloadCargo`) |
| 쌓임 | 50, 개체 상태 없음, 분해 불가. 다른 아이템의 재료 구성에 넣지 않는다 |
| Id | 11000~11999(새 대역). 지금 11000~11008 |
| 찾기 | `SalvageDataSO.Find(계열, 등급)` |

| | 1등급 | 2등급 | 3등급 |
|---|---|---|---|
| 무기 | 화기 기구부 | 정밀 격발 장치 | 실험형 가속 코일 |
| 추진 | 추력 노즐 | 벡터 제어기 | 고밀도 추진 셀 |
| 코어 | 전력 조절기 | 신경 처리기 | 융합로 파편 |

에셋 `08.SO/Items/Salvage/Item_Salvage_{Weapon|Propulsion|Core}T{1~3}`, 아이콘 `02.Sprites/Items/Placeholder/Icon_Salvage_*`(16px 임시 — 계열 색, 등급 모양). 나오는 곳은 [run — 잔해](run.md#잔해-적재함--lootcontainer-2026-11-25). 3등급은 아직 쓰는 곳이 없다(단계 3 설계도·단계 5 엘리트). 치트: 아이템 > 개인 창고에 모든 특수 부품.

## 내구도와 아이템 사용

> ⚠ **소모품 사용은 폐기 대상입니다**(안전지대 수리만). `ItemUsability`와 내구도는 그대로 남습니다. `PlayerItemUseController`의 쿨타임 UI(`_cooldownFill`)는 **과열 락 게이지로 재활용할 자리**입니다 — "쿨타임은 `ItemUsability`가 보지 않는다"는 구분이 오버히트 락에 그대로 들어맞습니다. 배선은 UI 재배선 단계에서 합니다.

내구도는 개체마다 달라야 하므로 `ItemInstance`(베이스)에 있습니다. 무기·도구·방어구가 전부 같은 자리를 씁니다.

`ItemDataSO.MaxDurability > 0`이면 **`RequiresInstance`가 자동으로 true**가 됩니다. 내구도가 있는데 개체 상태가 없으면 두 자루가 같은 내구도를 공유합니다.

**"지금 쓸 수 있나"는 `ItemUsability` 한 곳에서만 판정합니다.** 슬롯 표시(`_itemNotUseable`), 무기 발사, 사용 입력이 같은 답을 내야 합니다. 각자 판단하면 "표시는 멀쩡한데 안 쓰이는" 칸이 반드시 생깁니다.

**쿨타임은 여기 포함되지 않습니다.** 쿨타임은 기다리면 풀리는 것이고, `ItemUsability`가 보는 것은 손을 쓰지 않으면 영영 안 풀리는 상태입니다. 표시 방식도 달라야 합니다(`_itemNotUseable` vs `_cooldownFill`).

소모품 쿨타임은 **아이템 종류별**이고 `PlayerItemUseController`가 들고 갑니다. 개체별로 두면 칸을 나눠 담아 우회할 수 있고, 정적으로 두면 멀티에서 섞입니다.

