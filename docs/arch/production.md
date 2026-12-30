# 기지 — 생산·물류 시설

[base.md](base.md)(시간·상태·격자·공사·건물)를 바닥으로 그 위에 도는 시설들. 2026-12-08에 base.md에서 나눴다.

## 파츠 제작소·가공소 (2026-12-01, 가공소 2026-12-16)

| | |
|---|---|
| `RecipeSO` | 재료 → 결과(×개수), 실제 초, 필요 건물 레벨. Id 재사용 금지. 재료 구성(분해)과 따로 |
| `FabricatorState` | 건물 하나의 대기열·반복. 출고함은 공통 `OutputBin`([출고함](#출고함--outputbin-2026-12-06)). `BaseState.Fabricators`(건물 번호 →) — **기지 것**, 씬이 없어도 흐른다 |
| `Fabricator` | 건물 프리팹의 기능 컴포넌트. 건물 창 "열기"(타고 있으면 E) → 제작 창. 걸기·취소·받기·반복. **제작소와 가공소가 같은 코드** — `_recipes` 목록만 다르다 |
| `PanelFabricator` | 제작법 / 대기열 / 출고함 세 구역(리스트형). 제작법 줄의 "반복" 버튼 |

- **시간 규칙은 건설과 같다** — 끝 시각을 적고, 한 줄이 끝난 그 시각에 다음 것 시작. 동시 제작 수 = 건물 레벨(업그레이드가 끝나면 그 시각부터 자리가 는다)
- 재료는 **걸 때** 지갑([비용 지갑](#비용-지갑--costwallet-2026-12-16))에서 낸다. 작업에 건 사람(`FabricationJob.ownerId`)을 적는다. 취소하면 돌려받는다(하는 중이던 것도). 대기열 최대 8
- **반복**(2026-12-16) — `FabricatorState.RepeatRecipeId`. 그 제작법이 끝나면 **끝난 시각으로** 같은 것을 다시 건다(낸 재료 `paid`를 다시 낸다 — 제작법 에셋을 찾지 않는다). 꺼져 있던 동안에도 재료가 있는 만큼 이어진다. 못 내면 `RepeatStalled`, 씬의 `Fabricator`가 1초마다 다시 건다(대기열에 없을 때). 비용은 반복을 켠 사람의 지갑
- **출고함 → 직접 받는다**(2026-12-01 결정). 파츠는 새 인스턴스(내구도 가득)로 하나씩. 받으면 노란 점(NewItem). 창고가 차면 남은 것은 출고함에 그대로
- **벨트**가 출고함에서 꺼내 센터타워로 → 창고(장비는 센터타워 출고함)
- 제작 중이거나 받지 않은 것이 있으면 철거 계획이 안 걸린다
- 걸 때 결과 아이템 Id를 같이 적는다 — 제작법을 찾지 않아도(씬 밖에서도) 끝낸다

### 임시 수치

에셋: `08.SO/Base/Building_Fabricator`(Id 2)·`Building_Refinery`(Id 8), `08.SO/Base/Recipes/Recipe_*`(Id 1~7 제작, 8~11 가공 `Recipe_Refine_*`), 프리팹 `03.Prefabs/World/Building_Fabricator`(주황)·`Building_Refinery`(제작소 복사 + 녹색). 건물 표는 [base](base.md#건물-표-2026-12-16).

**자원 분리(2026-12-16)** — 광석(구리·납·주석·티타늄·금·우라늄)은 기지 채굴, **가공재(강철·회로·고분자·연료 전지)는 가공소에서만.** 적 잔해에서는 나오지 않는다. **강한 장비 = 가공재 + 특수 부품**([특수 부품](items.md#특수-부품--salvagedataso-2026-12-16)), 제작소 Lv2가 연다.

| 가공(가공소) | 재료 | 시간 |
|---|---|---|
| 강철 ×2 | 납 2·티타늄 1 | 10초 |
| 회로 기판 | 구리 2·금 1 | 12초 |
| 고분자 | 주석 2·납 1 | 8초 |
| 연료 전지 | 우라늄 1·구리 2 | 15초 |

| 제작(제작소) | 재료 | 시간 | 레벨 |
|---|---|---|---|
| 기본 코어(TestCore) | 강철 12·회로 6·연료 전지 4·고분자 4 | 30초 | 1 |
| 드릴 | 구리 12·납 8 | 15초 | 1 |
| Scatter | 강철 8·구리 8 | 22초 | 1 |
| Hunter | 강철 10·티타늄 4 | 30초 | 1 |
| 부스터 1 (Rare) | 강철 8·연료 전지 4·**추진 1등급 3** | 30초 | 1 + 연구 |
| Burster (Rare) | 강철 12·회로 4·**무기 1등급 3** | 45초 | 1 + 연구 |
| IronSpear (Rare) | 강철 12·회로 8·**무기 2등급 2** | 60초 | 1 + 연구 |
| 직조자 집게포 1004 (Recipe 25, `_recipes` IronSpear 다음) | **신경핵 1·자이로 2**·강철 16·회로 10·연료 전지 6 | 90초 | 1 + 연구 26 |
| 탄 NormalSmall ×40 (14) / NormalHeavy270 ×20 (15) | 가공재 | 15·20초 | 1 |
| 프로토타입 과부하·냉각·과급기 (16~18) / 융합 (19) | 가공재 + 특수 부품 | 60 / 120초 | 1 + 연구 |

연구(2026-12-17): 강한 제작법의 잠금은 레벨 2 → 연구 노드(`TechEffects.IsLocked(RecipeSO)`). 제작 시간 단축(‰)은 **걸 때** 적용(`ApplyCraftTime`) — 반복은 처음 건 시간 그대로. [research](research.md)

아이템 재료 구성(분해)은 제작 비용의 가공재 부분과 같다 — 특수 부품은 넣지 않는다(분해로 복제되면 안 된다).

### 씬 연결 (2026-12-06)

주둔지: `Base/BaseBuilder/BuildPlacementController`. 창은 처음 쓸 때 만든다(`GarrisonUILoader`, `Resources/UI/Base/`) — `PanelBuild`(왼쪽 도구 막대) · 정보 창(`PopupBuildingInfo`·`PopupMechaInfo`·`PopupCenterTower`, 오른쪽 아래) · 작업 창(`PanelFabricator`·`PanelAssembly`, 가운데, 게임플레이 입력 막음). 전부 같은 창 틀([ui](ui.md#ui-틀--창-틀자리팔레트-2026-12-16)).

확인(2026-12-16, 플레이·코드로): 가공소 계획 → 완성 → 강철 반복 켜기 → 35초 감기 → 강철 8(4번)·납 8 소모, 대기열에 다음 것 / 제작소 L1에서 Burster 거절("파츠 제작소 레벨 2 필요") → L2 업그레이드(코어 1등급 2 개인 창고에서) → Burster 걸기: 무기 1등급 −3(개인)·강철 −6(기지), 건 사람 1 → 취소: 둘 다 제 창고로.

## 작업장 — `Workshop` (2026-12-17)

| | |
|---|---|
| `Workshop` | 건물 기능(`IBeltSource`). 모듈 즉시(`AttachModule`/`DetachModule` 정적, `ModdableItemInstance` — 개인 창고 ↔ 무기·코어·추진체 개체, 기체 칸도), 개량 걸기 `StartUpgrade(개인 창고, 칸, UpgradeSO, 지갑)` / `Cancel` / `Collect`. 못 거는 까닭 `UpgradeBlockReason` |
| `WorkshopState` | `BaseState.Workshops`(건물 번호 →). `Jobs`(대기열 없음, 자리 = 레벨, 건 즉시 시작), 출고함 공통 `OutputBin`. 끝 = `SetUpgradeLevel(target)` → 출고함. 타이머·`ResumeTimers`·`CancelAllTimers`·`FinishAll`(치트 "제작 전부 끝내기"에 같이) |
| `UpgradeJob` | 무기 개체 스택(창고에서 빠진 채)·upgradeId·targetLevel·시각·ownerId·paid |

- 무기는 **개인 창고에서만** 개량 걸림 — 기체 팔 무기는 "기체에서 내려야 개량". 묶임 검사 퍼뜨리지 않으려고
- 단계 비용·시간·작업장 레벨 = `UpgradeSO` 단계(`WeaponUpgradeLevel.cost/seconds/requiredLevel`)
- 헐기 막기: 개량 중·출고함 있음(`BaseBuilder.PlanDemolish`). 건물 업그레이드 끝 → `Slots` = 레벨
- 개체 보존: `BaseState.CollectInstanceIds`가 작업 중 무기를 남김. 스냅샷 = `WorkshopSnapshot`(작업 그대로, 시각 민다)
- 에셋: `08.SO/Base/Building_Workshop`(Id 9, 시설), 프리팹 `03.Prefabs/World/Building_Workshop`(가공소 복사, 보라, Fabricator → Workshop). 모듈 제작법 `Recipe_ScopeReddot`(12)·`Recipe_HeavyCoolant`(13)·11-3 `Recipe_KillVent`(32)·`NeedleChoke`(33)·`Bulwark`(34)·`Aegis`(35)·`DashCharge`(36)·`ReserveTank`(37)·11-6 `ImpactCorrector`(38) 제작소에(목록 32줄)
- 확인(2026-12-17, 코드): 모듈 끼움(창고 −1) → 화력 1 미리보기 피해 10→11 → 걸기(강철 −10, 창고에서 빠짐) → Hunter "자리가 없습니다" / Burster 3단계 "작업장 레벨 2 필요" → 61초 감기 → 출고함 "화력 1" → 받기. 취소 = 강철 돌아옴·무기 출고함. 스냅샷 저장 → 모듈·개량 지움 → 불러오기 → 돌아옴

## 수리 시설 (2026-12-06)

**지금 타고 있는 기체**를 고친다. 부서진 파츠는 대상이 아니다(이미 슬롯에서 빠져 없다 — [mecha](mecha.md)).

| | |
|---|---|
| `RepairQuote` | 견적. 장착된 코어·팔·추진체 중 깎인 것. `LowestPercent` = 가장 닳은 파츠 %(체력 가득해도 내구도가 닳을 수 있음 → 수리 글 "파츠 내구도 N% — 수리 (n초)", 목록 상태 "내구도 N%"(`MechaDetailView.ShortState`)). 비용 = 파츠마다·재료마다 `올림(구성 수량 × 잃은 내구도 ÷ 10000)` — **정수**, 조금 깎여도 재료마다 1개 |
| `RepairJob` | 걸린 수리 — 건물 번호·**주인**(`PlayerProfile.Id`)·**코어 개체 번호**(기체를 가리킴)·고칠 개체들과 걸 때 내구도·시각·낸 재료. `BaseState.Repairs`(건물 번호 →, 시설 하나에 한 대) |
| `RepairBay` | 건물 프리팹의 기능 컴포넌트. 창구 + 묶기 |
| `RepairDrone` | 표현 — 묶인 기체 둘레를 돌며 빔 |

- **시간 작업** — `시간 = max(최소 5초, 잃은 내구도 합 × 30초 ÷ 10000) ÷ 레벨`(임시, `RepairBay`의 값). 끝 시각을 적고 끝나는 순간 개체 내구도를 한 번에 가득(`ItemInstance.RepairFull`). 씬이 없어도 끝난다 → 씬에 그 기체가 있으면 `MechaPartHealth.ReloadDurability`
- **E** — 깎인 기체로 다가오면 문구에 시간, 그 아래 비용 칸(`IInteractCost`)이 뜨고, E → 개인 창고에서 내고 건다. 수리 중인 기체에 타고 있으면 E = **내리기**(→ 조립기가 열려 세워 둔 기체로 갈아탄다, 권장 흐름)
- **수리 중엔 묶인다** — 자리(`_dock`)로 끌려가고 `PlayerMoveController.Hold`(이동·활공·부스터 멈춤, 조준·상호작용은 됨), 장비 전부 잠김(`GarrisonZone.ApplyEquipmentRules` — 낸 비용의 파츠를 빼 가지 못하게)
- **기체는 코어 개체 번호로 찾는다** — 다른 기체로 출격하면 묶인 기체는 격납 기록이 되고, 돌아와 다시 서면 `RepairBay`가 0.5초마다 찾아 다시 묶는다
- **중단** — 건물 창(`PopupBuildingInfo`)의 "수리 중단", **건 사람만**. 흐른 만큼 채우고(파츠마다 `걸 때 + 잃은 만큼 × 흐른 ÷ 전체`, 내림) 남은 비율의 재료를 돌려준다(`낸 수 × 남은 ÷ 전체`, 내림) — 전부 정수(`BaseState.CancelRepair`). 창고가 차면 시설 앞에 떨어뜨린다. 수리 중엔 철거 계획이 안 걸린다
- 끝남·중단 모두 `BaseState.OnRepairEndedEvent(수리, 다 됐나)`
- 상호작용 문구가 바뀌면 `PartInteractPrompt`가 다시 쓴다(대상이 같아도)
- **낱개 즉시 수리**(B-4) — `ItemRepair`: 우클릭 메뉴 "수리 · 재료 n…"(`ItemContextActions`). 주둔지 + 돌아가는 `RepairBay` 하나 이상(비어 있을 필요 없음) + **장착 칸이 아닌** 깎인 장비(창고·적재함). 비용 = `RepairQuote.AddCostOf`(시설과 같은 식) × `InstantMultiplier` 2, 올림 정수, `StorageRoute.LocalWallet`. 즉시 `RepairFull`. 배율 2 = 떼고 고치고 다시 끼우는 우회가 시설(시간 작업)보다 비쌈. 재료 구성이 빈 것(시제품 등)은 고철 `RepairQuote.ScrapId` 7003 × 올림(`ScrapPerGrade` 3 × 등급 × 잃은 비율 × 배율), 최소 1 — 시설·즉시 같은 식. 예외 `SupplyMecha.IsSupplyPart` = 무료(10-2). 후보 제외: `EquipmentController`·`ModdableItemInstance`(모듈 칸) 컨테이너
- **플레이어 번호** `PlayerProfile.Id`(1인 = `LocalId` 1) — 기지 것에 "누구 것"을 적는 첫 자리. 멀티(M8)에서 세션이 정한다

에셋: `08.SO/Base/Building_RepairBay`(Id 4, 3×3, Lv1 구리 20·납 10 / 60초, 헐기 10초, 조건 조립기 Lv2), 프리팹 `03.Prefabs/World/Building_RepairBay`(제작소 복사 + 초록, `Dock`(0, -2.6), 자식 `RepairDrone`). 주둔지 카탈로그에 넣었다. 치트: 기지 > 수리 전부 끝내기, 상태 글에 수리 줄.

## 출고함 — `OutputBin` (2026-12-06)

건물이 내놓은 것이 쌓이는 곳을 **하나로** 묶었다. `BaseState.Outputs`(건물 번호 →), 처음 쓰일 때 생기고 기록이 사라질 때 같이 사라진다.

| 쓰는 건물 | 넣는 것 |
|---|---|
| 제작소 | 다 만든 것(`FabricatorState.Output`이 같은 출고함을 가리킨다) |
| 센터타워 | 장비·파츠(주인 없음) · 기지 창고가 차서 못 들어간 것 |
| 자동 채굴기(다음) | 캔 자원 |

- 넣기 `Add` — 개수만 있는 것은 같은 아이템 칸에 합치고, 파츠(개체 상태)는 하나씩
- 꺼내기 `TakeInto(창고, 칸)` — 창고가 차면 남은 것은 그대로. 받으면 노란 점(NewItem). 벨트(다음)도 여기만 본다
- 바뀌면 `BaseState.OnOutputChangedEvent(건물 번호)`. 제작소 대기열은 따로 `OnFabricationChangedEvent`
- 받지 않은 것이 있으면 **철거 계획이 안 걸린다**(어느 건물이든)
- 안의 인스턴스는 새 판에 지우지 않는다(`BaseState.CollectInstanceIds` → `PlayerPilot.CollectPersistentInstances`)
- 건물 창에 "출고함 N"(건물 공통)

## 창고 — 기지·개인 (2026-12-14)

| 창고 | 무엇 | 누구 것 |
|---|---|---|
| 기지 창고 `BaseState.Storage`(120칸, `StackScale` 20 → 재료 칸당 1000) | 기지 물자 — `ItemDataSO.IsBaseStock`(재료·탄약·수리 키트가 켬) | 공용 |
| 개인 창고 `PlayerProfile.Storage`(60칸) | 장비·모듈·특수 부품 | 플레이어 |

- **`StorageRoute`가 나눈다** — `For(아이템, 주인)`, `Store(스택, 주인)`(남은 것 반환). 코어 넣기(`Deposit` — 벨트), 출고함 받기(`OutputBin.TakeInto(주인)`), 비상탈출 안전 슬롯·못 실은 짐, 시작 구성, 수리 중단 환불이 전부 이 길
- **비용 = 지갑**(두 창고, 아래)
- **손으로 옮길 때 서로의 것을 받지 않는다** — `Inventory.Filter`(`CanAccept`·`ItemTransfer.QuickMove`가 본다. 코드가 채우는 `Add`는 안 본다 — 부르는 쪽이 `StorageRoute`로)
- 인벤토리 화면의 창고 구역은 둘 중 하나를 보여 주고 **제목을 누르면 바꾼다**(`SectionStorageInventory._switchButton`). Shift+클릭 적재함 → 창고는 보이는 창고가 아니라 **그 아이템의 창고**로
- 도감의 "창고 N"도 그 아이템이 사는 창고를 센다

## 비용 지갑 — `CostWallet` (2026-12-16)

비용에 가공재(공용)와 특수 부품(개인)이 섞인다. **지갑 = 기지 창고 + 한 사람의 개인 창고.** 아이템마다 `StorageRoute.For`와 같은 규칙으로 어느 창고에서 낼지 정한다(두 창고를 합쳐 세지 않는다).

| | |
|---|---|
| 만들기 | `StorageRoute.WalletOf(프로필)`, 로컬은 `StorageRoute.LocalWallet`. 치트의 임시 창고는 `CostWallet.Single(inv)` |
| API | `CountOf`·`Has`·`Remove`·`Add`(Inventory와 같은 뜻) + `CanAfford`·`TryPay`(비용 목록) + `Refund` |
| 돌려주기 | `Refund` — 창고가 차서 넘치면 **센터타워 출고함**으로. 코어도 없을 때만 부르는 쪽이 그 자리에 떨어뜨린다 |
| 쓰는 곳 | 건설·업그레이드·계획 취소, 제작 걸기·취소·반복, 수리, 비용 칸(`CostStrip`의 보유 수), 치트 — `Inventory`를 받던 비용 API가 전부 지갑을 받는다(두 벌 두지 않는다) |
| 주인 | `OwnerId` — 제작 작업(`FabricationJob.ownerId`)·반복·수리(`RepairJob.ownerId`)에 남긴다. 공사 계획에는 아직 안 남긴다(취소는 누른 사람의 지갑으로 — 1인에서는 같다) |

## 센터타워 — `CenterTower` (2026-12-14)

**맵에 하나**인 기지의 중심. 6×6, 철거 불가, 처음부터 서 있다(`BaseBuilder._preplaced`, 주둔지 `CenterTowerSpot`(0, 0)). **주인이 없다**(기지 것, `ownerId` 0). 플레이어마다 하나이던 센터타워(2×2, 2026-12-06)를 대체했다 — 같은 에셋(Id 5)·프리팹·스크립트 GUID를 이름만 바꿔 이었다.

| 하는 일 | |
|---|---|
| 창고의 입구 | `BaseState.Deposit(코어, 스택)` → 기지 물자는 기지 창고([창고](#창고--기지개인-2026-12-14)). **장비·파츠는 주인이 없어 센터타워 출고함에 쌓인다** — 누가 받든 받는 사람의 개인 창고로. 기지 창고가 차도 출고함. 벨트가 이 길로 넣는다 |
| 받기 | 센터타워 창의 "출고함 받기"(지휘 모드) 또는 타고 있으면 E(남은 것이 있을 때만) |
| 센터타워 창 | 누르면 건물 창 대신 **센터타워 창**(`PopupCenterTower` — 격납고 목록 + 기체 상세 + 출고함 받기). [ui](ui.md#커맨더-코어-창--popupcommandercore-2026-12-16) |
| 도착 자리 | `MechaSpawner.ArrivalPosition` = `CenterTower.Current.ArrivalPosition`(코어 앞 (0, -4.2), 없으면 씬의 도착 지점). 귀환 기체·시작 구성 기체가 여기 선다 |

- 찾기는 `CenterTower.Current`(씬에 하나, 둘이면 경고)
- 출격구(`SortieGate` (0, 7) — 타고 몰아 들어가면 출격)는 코어 위쪽에 그대로. 지휘 모드의 출격은 센터타워 창·기체 창(같은 `MechaDetailView`)
- `BuildingDataSO._perPlayer`·`BuildingRecord.ownerId`·`PlayerDirectory`는 남아 있지만 지금 쓰는 건물은 없다(멀티 M8에서 개인 건물이 생기면)

에셋: `08.SO/Base/Building_CenterTower`(Id 5, 6×6, 비용 없음, 내구도 1000, 철거 불가, 하나만), 프리팹 `03.Prefabs/World/Building_CenterTower`(파랑 원 임시, `ArrivalPoint`(0, -4.2), `InteractPoint`(0, -3.3)). 치트: 기지 > 센터타워에 넣기(벨트 대신).

## 자동 채굴기 — `AutoMiner` (2026-12-07)

| | |
|---|---|
| `MinerState` | 채굴기 하나 — 캘 블록(`MinerTarget` = 순번·아이템 Id), 레벨별 한 개 시간(ms), **마지막으로 거둔 시각**, 멈춤. `BaseState.Miners`(건물 번호 →) |
| `AutoMiner` | 건물 프리팹의 기능 컴포넌트. 자리 확인·계획 때 블록 찾기(`Prepare`)·씬에서 1초마다 거두기·빔·받기 [E]. `Active`(켜진 것)·`OnEnabledEvent`·`BeamTarget` = 채굴 파티클용([feedback](feedback.md#공유-방출기--miningparticles-채굴)) |

- **자리** — 남은 블록이 변에 하나라도 닿아야 한다(`BaseBuilder.CanPlace` → "자원 블록 옆에 지어야 합니다"). 닿은 블록 전부를 발견 순서대로 캔다
- **계획할 때 블록을 적는다** — 블록의 아이템·양은 씬의 생성기가 시드로 정해서, 씬 밖에서도 캐려면 그때 적어 둬야 한다. 아직 안 캔 블록은 그 양을 `BaseState.Nodes`에 써 둔다
- **타이머 없음** — `BaseState.SettleMiner(건물)`이 `(지금 − 마지막) ÷ 한 개 시간`만큼 한 번에 캐고, 마지막 시각은 캔 개수 × 한 개 시간만큼만 민다(나머지 보존). 몇 번 불러도 같다. 부르는 쪽: 씬의 채굴기(1초), 건물 창, 헐기 계획, 치트 "채굴기 거두기", 벨트(다음)
- **레벨 경계** — 업그레이드가 끝나는 시각까지는 이전 레벨로 거두고(`Complete`), 끝난 뒤 처리 전에 불려도 끝 시각에서 자른다. 처음 짓기는 다 지은 시각부터 센다. (나머지 시간은 새 레벨로 넘어간다 — 한 개 몫 이하의 오차)
- **헐기 계획 중엔 멈춘다** — 헐면 출고함이 같이 사라지니까. 헐기 계획 전에 한 번 거두고 출고함이 비었는지 본다. 취소하면 그 시각부터 다시 센다
- 다 캐면 블록은 잔해, 채굴기는 멈춤(`exhausted`). 씬의 블록은 `BaseState.OnNodeChangedEvent` → `ResourceNode.SetRemaining`으로 따라 준다. 손으로 캐는 것과 같은 `Nodes`를 나눠 쓴다
- 수치는 씬에 들어올 때 프리팹 값으로 다시 맞춘다(이미 지은 채굴기에도 밸런스 조정이 닿게)

주둔지 블록 양(2026-12-16) = 전 종류 57,600~86,400(= 6초 × 실제 5일 ±20%). 희귀도는 블록 수(생성기 weight)로. 필드 그대로. 꺼진 동안 상한 = 기지 창고 크기.

에셋: `08.SO/Base/Building_AutoMiner`(Id 6, 비용은 [건물 표](base.md#건물-표-2026-12-16)), 프리팹 `03.Prefabs/World/Building_AutoMiner`(`AutoMiner` 6초 / 4초에 하나, 자식 `Beam`).

## 센터타워 기본 채굴 — 바닥 보장 (2026-12-16)
- `CenterTower._extract`(광석·초·상한): 구리 10초 / 납·주석 20초, 상한 200
- `BaseState.TowerExtracts`(`TowerExtractState` = itemId·periodMs·cap·lastMs, MinerState.cs) ← 코어 `Start`에서 `ConfigureTowerExtract`
- `SettleTowerExtract` — 채굴기식(마지막 시각만). 기지 창고에 cap 미만일 때 `min(만든 수, cap − 있음)`만, 막히면 lastMs = 지금(쌓지 않음). 코어 1초마다 + 씬 시작
- 표시 = 센터타워 창 코어 줄

확인(플레이, 코드로): 떨어진 칸은 거절 / 구리 블록(9) 옆 계획 → 완성 → 150초 감기 → 2개·블록 7·씬 블록도 7 / 다시 거둬도 0 / 1시간 → 나머지 7, 잔해·멈춤 / 출고함 남으면 헐기 거절 → 받고 헐기 → 상태 사라짐 / 업그레이드 경계: Lv1 2개 + Lv2 2개.

## 벨트 1차 — `Conveyor` (2026-12-08)

**속도 그래프 + 사건 시각** — 아이템을 칸마다 옮기지 않는다. 줄 하나 = 출발 건물(출고함) → 벨트 칸들 → 센터타워.

| | |
|---|---|
| `BeltLine` | 출발·도착 건물 번호, 칸 번호들, 칸당 시간, 싣는 간격(처리량), 다음에 실을 시각, 실린 것(`BeltCargo` = 스택·떠난·닿을 시각). `BaseState.BeltLines` |
| `BaseState.SettleBelts` | 줄마다 — 출발 채굴기를 거두고, 싣는 간격마다 출고함에서 하나씩(`OutputBin.TakeOne`) 싣고, 닿을 시각이 지난 것은 코어로(`Deposit` → 주인의 창고, 차면 센터타워 출고함). 출고함이 비면 다음 실을 시각을 지금으로 당긴다(쉬는 동안 처리량을 쌓지 않는다). 몇 번 불러도 같다 |
| `ConveyorNetwork` | 기지 씬(`Base`). 건물이 바뀌거나 돌면 거둔 다음 줄을 다시 찾는다. 0.25초마다 거두기. 실린 것을 떠난·닿을 시각 사이로 칸 위에 그린다(아이템 월드 그림) |
| `Conveyor` | 벨트 프리팹의 수치 — 칸당 0.5초, 1초에 하나. 줄은 첫 칸의 값 |

- **줄 찾기** — `BeltTracer.Trace`(정적, 정수 격자, 테스트 `BeltTests`). 다 지은 칸만(레벨 0 = 없는 칸 → 그 앞에서 막힌 줄, 거기서 시작 안 함). 칸은 앞(나가는 변)을 뺀 세 변(등·왼·오른)에서 받는다 — 출고함 건물·다른 벨트 모두. 출발 = `IBeltSource` 건물(AutoMiner·Fabricator·Refinery)에 받는 변이 닿은 칸마다; 같은 건물의 다른 줄이 그 칸을 이미 지나가면 뺌(건물 옆을 따라 깐 줄 중복 방지). 가운데 칸 옆 건물도 그 칸에서 줄. 합류 = 줄이 칸을 겹쳐 씀 → `BeltMerge.Groups`(칸 하나라도 공유 = 한 묶음, union-find, 저장 안 함)·`BeltMerge.Pull`: 묶음이 한 줄 몫 처리량 공유 — 실을 수 있는 줄 중 nextPullMs 최소(같으면 앞), 실은 줄 = at + period × (출고함 남은 줄 수), 나머지 ≥ at + period. 막힌 묶음 = 합집합 칸 수만큼. `SettleBelts` → `SettleBeltGroup`. 그림은 줄마다(합친 칸 겹침 가능). 테스트 `BeltTests.Merge_*`. 센터타워 = sink, 막힘·마주 봄·고리는 끝. 그림의 첫 칸 들어오는 변 = 출발 건물 쪽(`EntryDir`). 분기·필터는 2차 (V-1 2026-12-30)
- **막힌 줄(2026-12-16)** — `BeltLine.IsDeadEnd`(sinkId 0)도 줄. 싣기 = cargo < 칸 수일 때만, 내려놓기 없음. 그림 = 앞 것부터 끝 칸·그 뒤 칸 가운데에 멈춤(DrawCargo에서 t 상한). 이어지면 `SetBeltLines`가 선 자리에서 다시 출발한 시각으로 고침(한꺼번에 쏟아지지 않게). 더 짧은 막힌 줄로 바뀌어 넘친 것은 출발 출고함으로(`ReturnOne`)
- **줄이 바뀌면** — 출발 건물·첫 칸이 같은 줄은 실린 것과 시각을 이어받는다(닿을 시각은 새 길이로). 없어진 줄에 실린 것은 출발 건물의 출고함으로 돌아간다(없으면 코어로)
- **쉬는 줄** — 헐리는 중·부서진 칸, 출발·도착이 안 지어진 줄은 아무것도 안 옮긴다(`IsBeltActive`). 덜 지어진 칸은 아예 줄에 안 든다. 줄 모양은 씬에서만 찾으니, 씬 밖에서 칸이 다 지어지면 다음에 씬에 들어올 때 이어진다
- **꺼진 동안** — 돌아와 씬이 처음 거둘 때 한 번에(채굴기 → 출고함 → 벨트 → 창고). 꺼진 동안의 싣기는 "그때 실을 수 있었던 것"을 정확히 따지지 않는다(총량은 맞다)
- **방향** — `BuildingRecord.dir`(0 위·1 오른쪽·2 아래·3 왼쪽, 격자 축). `BuildingDataSO._rotatable`. 돌리기는 공짜·즉시(`BaseBuilder.SetDirection`). 오브젝트는 -90°×방향으로 돈다
- **비워 둘 자리 위에도** — `BuildingDataSO._overReserved`. 예약 원(출격구·도착 지점) 둘레를 지나가야 해서. 격자가 예약 칸을 기억해(`_reservedMask`) 벨트가 사라지면 다시 예약 칸이 된다
- **건설 모드** — 벨트를 고르면 미리보기에 방향 막대. **R** = 돌리기(놓기 전 방향, 또는 고른 선 벨트). **좌클릭 끌기** = 지나간 칸마다 끈 방향으로 계획하고, 꺾으면 앞 칸도 돌린다. 재료가 떨어지면 멈춘다. 필드 수리(R)는 게임플레이 입력이 막혀 있으면 무시
- 건물 창 — 줄에 든 건물이면 "벨트 출발 → 도착 · N칸 · 실린 것 N", 이어지지 않은 칸이면 안내

에셋: `08.SO/Base/Building_Conveyor`(Id 7, 1×1, 돌림·예약 칸 위, 구리 1 / 2초, 헐기 1초, 내구도 100), 프리팹 `03.Prefabs/World/Building_Conveyor`(시험 건물 ×1/3 + 회색, 노란 `Arrow`·`Head`). 주둔지 `Base`에 `ConveyorNetwork`, 카탈로그에 넣었다.

확인(플레이, 코드로): 제작소 → 13칸 → 코어 줄 생김 / 금 5개 → 3초 뒤 4개 실림 → 20초 뒤 창고 +5 / 칸 헐기 계획 → 줄 끊김 / 칸 돌려 끊으면 실린 2개가 출고함으로 돌아감, 되돌리면 다시 이어짐 / 채굴기(구리 59) → 14칸 → 코어, 1시간 감기 → 창고 +59·블록 0.
