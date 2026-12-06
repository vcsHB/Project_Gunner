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
- 불러온 뒤(M7)에는 `ResumeTimers()` 한 번

## 공사 = 계획 → 건설 드론 (2026-11-30)

짓기·업그레이드·헐기 **모두 계획**으로 줄을 서고, 빈 드론이 계획 순서(`jobOrder`)대로 맡는다.

- 시간은 **상태가 잰다**(`WorldClock.Schedule`). 기지 씬이 없어도(필드에 있어도) 끝난다. 씬 쪽은 `OnBuildingChangedEvent`/`OnBuildingRemovedEvent`만 듣는다
- **드론이 빈 그 시각에 다음 공사를 시작한다**(지금이 아니라, `Dispatch(끝난 공사의 끝 시각)`). 꺼져 있던 동안 여러 공사가 줄줄이 끝나도 시각만으로 정확히 따라잡는다. 다만 계획한 시각보다 먼저 시작하지는 않는다(`jobPlannedMs`)
- `ConstructionDrone`은 **표현** — 정박지에서 떠돌다 맡은 건물 위를 돌며 빔(LineRenderer). 날아가는 시간이 공사 시간을 늘리지 않는다(꺼진 동안과 같은 규칙이어야 해서). 씬을 다시 열면 하는 중인 공사 자리에 바로 선다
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
| 그 밖의 음수 | 자원 블록 `NodeOccupant(순번)` |

- 건물은 **정사각형**(2×2, 3×3 …). 확인·채우기 비용 = size². 50×36 기지 전체가 int 1800개
- 블록 설치(M6)도 같은 배열에 1×1로. 넓은 필드에서 칸이 수십만이 되면 청크로 나눈다
- `BaseGrid`(씬 컴포넌트) — 오브젝트 위치가 격자 가운데. 처음 접근할 때 격자를 만든다(Awake 순서 무관)
- 기즈모: 칸 선은 줄 수만큼, 플레이 중에는 주인 있는 칸을 색칠

**차지 순서가 중요하다** — 예약 칸 → 자원 블록(`ResourceFieldGenerator`, `_grid`가 있으면 칸에 맞춰 `_nodeCells`×`_nodeCells`) → 건물(`BaseBuilder`, `DefaultExecutionOrder(100)`). 블록이 시드로 늘 같은 칸을 먼저 잡아야 저장된 순번이 맞는다. **잔해도 칸을 차지한다.**

## 건물 — `BuildingDataSO` / `Building` / `BaseBuilder`

- `BuildingDataSO` — `Id`(**재사용 금지**, 아이템 Id와 따로), 크기, 프리팹, 레벨별 비용(`ItemAmount`)·짓는 초. 레벨 1 = 처음 짓기
- `Building` — 씬 표현. 상태는 기록에 있다. 짓는 중/완성 비주얼 전환. 기능 컴포넌트(수리 시설 등)는 `IsOperational`·`Level`·`OnChangedEvent`를 본다. 업그레이드 중에는 이전 레벨로 계속 돈다
- `Building` 비주얼 세 칸: 짓기 전(`_constructionVisual`) / 다 지음(`_builtVisual`) / 드론 기다림(`_planMark`). 빔 받는 곳 `_workPoint`
- `BaseBuilder` — 기지 씬에 하나. 계획의 확인·지불(계획하는 사람의 창고에서), 기록 → 오브젝트, 드론 수 맞추기·배정. 카탈로그는 컴포넌트의 목록(전역 조회 SO를 만들지 않았다)

### 씬 구성 (주둔지)

`Base` 오브젝트(0,0) — `BaseGrid`(50×36, 예약: SortieGate·AssemblyStation·BuildPoint·ArrivalPoint 반지름 3) + `BaseBuilder`. 자식 `DroneDock`(-9,4)·`Buildings`. `ResourceField._grid` = 이 격자(블록 2×2칸).
시험 에셋: `08.SO/Base/Building_Test`(Id 1, 3×3, Lv1 구리 5·20초 / Lv2 구리 10·주석 5·40초, 헐기 8초), 프리팹 `03.Prefabs/World/Building_Test`·`ConstructionDrone`(임시 사각형·원).

## 치트 — `Tools > Cheats`

`[Cheat("묶음", "이름")]`을 **정적 메서드에 붙이면** 버튼이 생긴다(`Core/Cheat/`). 인자는 int·float·double·bool·string — 창이 입력 칸을 만들고 값은 EditorPrefs에 남는다. `[CheatInfo("묶음")]`(string 반환)은 묶음 머리의 상태 글(플레이 중 갱신). 목록은 `CheatRegistry`(런타임 — 나중의 게임 안 콘솔도 같이 쓴다).

| 묶음 | 있는 것 |
|---|---|
| 시간 (`TimeCheats`) | 지금·감은 시간·타이머 수 / 1분·10분·1시간·1일 감기, N초 감기, 오프라인 흉내 |
| 기지 (`BaseCheats`) | 드론·공사 목록(진행률·남은 시간) / 공사 전부 끝내기, 드론 수, 기체 앞에 짓기 계획(무료 선택), 전부 업그레이드·헐기 계획, 기다리는 계획 취소 |
| 아이템 | 창고에 모든 재료 N개 |

치트는 **정식 경로만** 부른다(무료 짓기도 비용만큼 든 임시 창고를 건네 같은 확인·지불을 탄다) — 치트로 본 결과가 실제와 같게.

## 건설 계획 UI (2026-12-01)

- **B** — 건설 모드(`BuildPlacementController`, 주둔지 씬에 하나). 켜져 있는 동안 조준·발사를 막는다(`UIInputBlocker`), 걷기는 된다. 기체가 없으면 안 켜진다
- 건설 창(`PanelBuild`)에서 건물을 고르면 마우스 칸에 미리보기(놓을 수 있으면 초록, 아니면 빨강) → **좌클릭 = 계획**(같은 건물을 계속 놓을 수 있다), 우클릭 = 고른 것 해제 → 한 번 더 = 건설 모드 끄기. ESC로 창이 닫혀도 꺼진다
- 모자라도 고를 수는 있다 — 놓을 때 까닭을 알린다(자리를 먼저 보고 재료를 모으러 갈 수 있게)
- 아무것도 안 고르고 선 건물을 클릭 → 건물 창(`PopupBuildingInfo`): 레벨·공사 진행률·다음 레벨 비용, 업그레이드·철거·계획 취소
- 미리보기는 런타임에 만든 흰 사각형(칸 크기에 맞춤) — 건물 그림이 생기면 그걸로
- 입력: `Controls.inputactions`에 `Build`(B) 추가 → `PlayerInput.OnBuildToggleEvent`. **`Controls.cs`는 유니티가 다시 만든다**

### 건설 시점 (2026-12-06)

건설 모드에 들어가면 **기체를 놓는다** — 카메라가 회전 없이(격자가 화면 축에 맞게) 돌아가고 넓게(× `_buildViewScale` 1.5) 보며, **WASD는 카메라를 옮긴다**(`CameraFollowEffector.EnterBuildView`/`PanBuildView`, 속도 = 화면 반높이 × 1.6/초). 기체는 선다(`UIInputBlocker.PushMove` → `PlayerMoveController`가 이동 입력을 0으로). 나오면 지금 자리에서 기체로 미끄러져 돌아가고 시점 각도로 부드럽게 돈다.

## 건물 조건 (2026-12-06)

`BuildingDataSO`: `_removable`(끄면 철거 계획 거절 — 조립기), `_unique`(기지에 하나), `_requires` + `_requiresLevel`(먼저 있어야 하는 건물·레벨 — 수리 시설 ← 조립기 Lv2). `BaseBuilder.MeetsRequirement`가 확인하고 건설 창 줄에 까닭을 붙인다.

## 조립기 = 건물 (2026-12-06)

`Building_Assembler`(Id 3, 3×3, 철거 불가·하나만, Lv2 = 구리 30·납 20·티타늄 10 / 120초 — 임시). 프리팹은 씬의 조립기를 그대로 옮기고 `Building`·앞쪽 `InteractPoint`를 붙였다(`AssemblyStation._interactPoint`).

- **처음부터 서 있는 건물** — `BaseBuilder._preplaced`(데이터 + 씬의 자리 표시 `AssemblerSpot`). 기록에 없으면 다 지은 레벨 1로 적는다(`BaseState.AddBuilt`)
- **`BaseBuilder.Awake`에서 세운다** — 주둔지 규칙(`GarrisonZone.Start`)이 기체가 없을 때 조립기를 찾으므로 그보다 먼저. 자원 블록(Start)보다도 먼저 칸을 잡는다(늘 같은 자리라 블록 배치는 시드대로)
- 새 기체 자리(`AssemblerSpot/BuildPointReserve`)는 격자 예약·블록 비움 목록에 남겼다

## 주둔지 시작 구성 — `GarrisonLoadoutSO` / `GarrisonBootstrap` (2026-12-06, 개발용)

주둔지에서 바로 플레이를 켜면 빈 손이라 테스트가 불편해서. **판 밖 상태가 새것일 때 한 번만** 입힌다(창고·격납고 비었고, 건너온 기체 없고, 이 실행에서 처음) — 필드에서 돌아왔을 때는 안 건드린다.

| 칸 | 지금(`08.SO/Base/GarrisonLoadout_Test`) |
|---|---|
| 창고 | 재료 전부 ×100, 탄 ×300, 무기 4·드릴·부스터·기본 코어 ×1(파츠는 하나씩 새 인스턴스) |
| 탄 기체 | `Loadout_Test`(코어·Scatter·드릴·부스터 + 적재) — 조립기를 건너뛰고 도착 지점에서 탄 채 시작 |
| 건물 | 파츠 제작소 Lv1 (6, -4) — 막혔으면 둘레로 비켜 선다(`BaseBuilder.AddBuilt`, 비용·드론·조건 없이. 하나만인 건물은 레벨만 올린다) |
| 드론 | 3 |

주둔지 `Managers/GarrisonBootstrap`(실행 순서 -100 — 조립기(BaseBuilder.Awake) 뒤, 자원 블록·주둔지 규칙(Start) 앞). `_enabled`를 끄면 빈 손으로 시작(실제 흐름 확인). 탄 기체는 `MechaRecord.FromLoadout`으로 만든다. 정식 새 게임 구성은 저장(M7)과 같이.

## 파츠 제작소 (2026-12-01)

| | |
|---|---|
| `RecipeSO` | 재료 → 결과(×개수), 실제 초, 필요 제작소 레벨. Id 재사용 금지. 재료 구성(분해)과 따로 |
| `FabricatorState` | 제작소 하나의 대기열. 출고함은 공통 `OutputBin`([출고함](#출고함--outputbin-2026-12-06)). `BaseState.Fabricators`(건물 번호 →) — **기지 것**, 씬이 없어도 흐른다 |
| `Fabricator` | 건물 프리팹의 기능 컴포넌트. E → 제작 창. 걸기·취소·받기 |
| `PanelFabricator` | 제작법 / 대기열 / 출고함 세 구역(리스트형 임시 UI) |

- **시간 규칙은 건설과 같다** — 끝 시각을 적고, 한 줄이 끝난 그 시각에 다음 것 시작. 동시 제작 수 = 제작소 레벨(업그레이드가 끝나면 그 시각부터 자리가 는다)
- 재료는 **걸 때** 창고에서 낸다. 취소하면 돌려받는다(하는 중이던 것도). 대기열 최대 8
- **출고함 → 직접 받는다**(2026-12-01 결정). 파츠는 새 인스턴스(내구도 가득)로 하나씩. 받으면 노란 점(NewItem). 창고가 차면 남은 것은 출고함에 그대로
- 나중에 **벨트**가 출고함에서 꺼내 출격 코어로 → 주인의 창고
- 제작 중이거나 받지 않은 것이 있으면 철거 계획이 안 걸린다
- 걸 때 결과 아이템 Id를 같이 적는다 — 제작법을 찾지 않아도(씬 밖에서도) 끝낸다

### 임시 수치

에셋: `08.SO/Base/Building_Fabricator`(Id 2), `08.SO/Base/Recipes/Recipe_*`(Id 1~7), 프리팹 `03.Prefabs/World/Building_Fabricator`(시험 건물 복사 + 주황 + `Fabricator` + 앞쪽 `InteractPoint`). 주둔지 `BaseBuilder` 카탈로그 = [제작소, 시험 건물].

| 건물 | Id | 크기 | Lv1 | Lv2 |
|---|---|---|---|---|
| 파츠 제작소 | 2 | 3×3 | 구리 15·납 10 / 60초 | 구리 20·티타늄 8 / 180초 |

| 제작법 | 재료 | 시간 | 레벨 |
|---|---|---|---|
| 기본 코어(TestCore) | 구리 10·납 6·주석 4 | 60초 | 1 |
| 드릴 | 구리 6·납 4 | 30초 | 1 |
| Scatter | 구리 6·주석 4 | 45초 | 1 |
| Hunter | 구리 8·티타늄 3 | 60초 | 1 |
| 부스터 1 | 구리 5·납 5·우라늄 1 | 60초 | 1 |
| Burster | 납 8·티타늄 4 | 90초 | 2 |
| IronSpear | 티타늄 6·금 2 | 120초 | 2 |

### 씬 연결 (2026-12-06)

주둔지: `Base/BaseBuilder/BuildPlacementController`. `GameCanvas` 아래 `PanelBuild`(왼쪽) · `PopupBuildingInfo`(오른쪽 위, 버튼 셋) · `PanelFabricator`(가운데 두 단 — 제작법 / 대기열·출고함·모두 받기, 게임플레이 입력 막음 → 커서 풀림). 셋 다 `PanelAssembly`를 복사해 만들었다(UI 임시). ESC로 닫힌다.

확인(플레이, 코드로): 건설 창 열림·입력 막힘·커서 풀림 / 제작소 계획(구리 15 차감) → 완성 → E 상호작용 → 제작 창 / Scatter·드릴 걸기(Lv2 제작법은 "제작소 레벨 2 필요"로 거절) → 80초 감기 → 한 자리로 둘 다 이어서 완성 → 모두 받기 → 창고에 새 인스턴스·노란 점 2.

## 수리 시설 (2026-12-06)

**지금 타고 있는 기체**를 고친다. 부서진 파츠는 대상이 아니다(이미 슬롯에서 빠져 없다 — [mecha](mecha.md)).

| | |
|---|---|
| `RepairQuote` | 견적. 장착된 코어·팔·추진체 중 깎인 것. 비용 = 파츠마다·재료마다 `올림(구성 수량 × 잃은 내구도 ÷ 10000)` — **정수**, 조금 깎여도 재료마다 1개 |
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
- **플레이어 번호** `PlayerProfile.Id`(1인 = `LocalId` 1) — 기지 것에 "누구 것"을 적는 첫 자리. 멀티(M8)에서 세션이 정한다

에셋: `08.SO/Base/Building_RepairBay`(Id 4, 3×3, Lv1 구리 20·납 10 / 60초, 헐기 10초, 조건 조립기 Lv2), 프리팹 `03.Prefabs/World/Building_RepairBay`(제작소 복사 + 초록, `Dock`(0, -2.6), 자식 `RepairDrone`). 주둔지 카탈로그에 넣었다. 치트: 기지 > 수리 전부 끝내기, 상태 글에 수리 줄.

## 출고함 — `OutputBin` (2026-12-06)

건물이 내놓은 것이 쌓이는 곳을 **하나로** 묶었다. `BaseState.Outputs`(건물 번호 →), 처음 쓰일 때 생기고 기록이 사라질 때 같이 사라진다.

| 쓰는 건물 | 넣는 것 |
|---|---|
| 제작소 | 다 만든 것(`FabricatorState.Output`이 같은 출고함을 가리킨다) |
| 출격 코어 | 주인의 창고가 차서 못 들어간 것 |
| 자동 채굴기(다음) | 캔 자원 |

- 넣기 `Add` — 개수만 있는 것은 같은 아이템 칸에 합치고, 파츠(개체 상태)는 하나씩
- 꺼내기 `TakeInto(창고, 칸)` — 창고가 차면 남은 것은 그대로. 받으면 노란 점(NewItem). 벨트(다음)도 여기만 본다
- 바뀌면 `BaseState.OnOutputChangedEvent(건물 번호)`. 제작소 대기열은 따로 `OnFabricationChangedEvent`
- 받지 않은 것이 있으면 **철거 계획이 안 걸린다**(어느 건물이든)
- 안의 인스턴스는 새 판에 지우지 않는다(`BaseState.CollectInstanceIds` → `PlayerPilot.CollectPersistentInstances`)
- 건물 창에 "출고함 N"(건물 공통)

## 출격 코어 — `SortieCore` (2026-12-06)

**플레이어마다 하나**인 건물. 주인 = `BuildingRecord.ownerId`(0 = 기지 것). 그 플레이어 **창고의 입구**이자 **시작 자리**.

| 하는 일 | |
|---|---|
| 창고의 입구 | `BaseState.Deposit(코어, 스택)` → 주인의 창고. 창고가 차거나 주인이 접속해 있지 않으면 코어의 출고함에 쌓인다. 벨트(다음)가 이 길로 넣는다 |
| 받기 [E] | 코어 출고함에 남은 것이 있을 때만, 주인에게만 뜬다 → 창고로 |
| 시작 자리 | `MechaSpawner.ArrivalPosition` = 내 코어의 `ArrivalPoint`(없으면 씬의 도착 지점). 필드에서 돌아온 기체·시작 구성 기체가 여기 선다 |

- **주인 찾기** — `PlayerDirectory`(번호 → 판 밖 상태). 상태를 들지 않고 가리키기만 한다. 1인 = 로컬 조종권이 `Awake`에서 넣는다. 멀티(M8)는 세션이 접속·퇴장에 맞춰
- `BuildingDataSO._perPlayer` — 플레이어마다 하나. 1인 플레이에서는 `BaseBuilder._preplaced`로 처음부터 서 있다(주인 = `BaseBuilder.LocalOwnerId`). 건설 창에서는 "플레이어마다 하나 — 이미 있습니다"로 막힌다(다시 짓기·자리 정하기는 M8). 철거 불가
- 시작 구성(`AddBuilt`)도 하나만인 건물처럼 — 주인별로 하나

에셋: `08.SO/Base/Building_SortieCore`(Id 5, 2×2, 비용 없음, 내구도 1000, 철거 불가, 플레이어마다), 프리팹 `03.Prefabs/World/Building_SortieCore`(조립기 복사 + 파랑, `ArrivalPoint`(0, -2.4), `InteractPoint`(0, -1.2)). 주둔지 `SortieCoreSpot`(0, 6) — 예전 도착 지점(0, 3) 바로 위. 카탈로그에 넣었다. 치트: 기지 > 출격 코어에 넣기(벨트 대신).

## 건물 내구도 (2026-12-06)

`BuildingDataSO.Level.maxHealth`(정수, 레벨별) → 기록 `BuildingRecord.health`·`maxHealth`. 최대는 **기록에 적는다** — 기지 상태가 데이터 없이도 레벨업을 끝내야 해서(씬 밖). 계획할 때 끝나면 될 최대를 `jobMaxHealth`로 같이 적고, 끝나는 순간 최대가 는 만큼 지금 내구도도 는다(처음 짓기 0 → 가득). 처음부터 선 건물·시작 구성은 가득.

건물 창에 막대(`SimpleGauge`)와 "현재 / 최대", 다음 레벨 줄에 그 레벨의 최대. **깎는 쪽(습격·방어)과 고치는 쪽은 단계 3.** 지금 값은 전부 기본 500.

## 건물 창 — `PopupBuildingInfo` (2026-12-06 정리)

머리(이름·레벨) · 내구도 · 공사 · **시설 상태**(수리 시설: 진행률·남은 시간·파츠 수·남의 기체인지 / 비었음, 제작소: 대기열·동시 제작, 건물 공통: 출고함 N·남의 건물인지) · 다음 레벨(시간·내구도 + 비용 칸) · 버튼(업그레이드·철거·계획 취소·수리 중단 — 수리 중일 때만 보임, 건 사람만 누름). 시설 상태는 `AppendFacility`에 줄을 더한다.

## 아직 없는 것

- 건설 모드의 실제 마우스 클릭 흐름(미리보기·좌클릭·우클릭)은 손으로 확인 전 — 같은 경로(`PlanBuild`)는 코드로 확인
- 조립기를 건물로 옮기기(지금은 정해진 자리의 별도 오브젝트)
- 자동 채굴기(생산 = 마지막 거둔 시각 방식), 적 전초기지(기지 시드의 일부), 방어 시설 자동 전투, 습격(퀘스트·이벤트로만)
- 헐 때 되돌려 받기, 잔해 치우기
