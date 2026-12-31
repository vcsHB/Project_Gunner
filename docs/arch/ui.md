# UI — 강조(Highlight) · 결과 화면

## 강조 — `Highlight` (2026-11-29)

플레이어의 눈길을 끌 곳(새 아이템, 받을 퀘스트…)을 한곳에 모으고, 표시는 따로 둡니다. 코드: `UI/Common/Highlighter/`.

| 조각 | 하는 일 |
|---|---|
| `HighlightType` | 종류. **비트 플래그**(None=0, Quest=1, NewItem=2, Tutorial=4). 값 재사용 금지, 뒤에만 추가 |
| `HighlightKey` | 대상. `None`(늘 0) · `Any`(종류 전체 합계) · `ForItem(stack)`(개체면 그 개체, 겹치는 것이면 그 Id 전부) · `Of(band, id)`(그 밖 — 대역은 2부터 종류마다 하나. 2 = 안내 대상 `TutorialMarker.HighlightBand`) |
| `Highlight` (정적) | 상태. 값 = **찍은 수** + **관측 소스가 답한 수** |
| `IHighlightSource` | 관측되는 데이터 모델. 값을 물어보면 답하고, 바뀌면 알린다 |
| `HighlighterBase` | 표시의 바탕. 볼 종류(`_highlightType`) − 뺄 종류(`_ignoreHighlightType`). `_aggregate`면 전체 합계(탭 배지), 아니면 주인이 `SetKey`. `Acknowledge()`로 지운다(`_clearOnAcknowledge`) |
| `YellowDot` / `CountHighlighter` | 점(수 없음) / 숫자 배지(99+). 그림은 자식 — 컴포넌트가 붙은 오브젝트는 꺼지면 안 된다(알림을 못 듣는다) |

**강조가 생기는 두 길**

| 길 | 어떻게 | 맞는 경우 |
|---|---|---|
| 찍기 | `Highlight.Mark` / `Clear` / `ClearAll` | 한 번 일어난 일 — "탈출해서 이걸 얻었다" |
| 관측 | `Highlight.Register(type, source)` / `Unregister` | 늘 참인 상태 — "받을 수 있는 퀘스트가 3개". 소스가 사라질 때 꼭 푼다 |

**씬을 건너도 남고**(정적) 플레이 시작 때 비웁니다. **이 화면의 표시 상태**입니다 — 판정·저장에 쓰지 않습니다. 그래서 싱글턴이어도 RULES(싱글턴에 플레이어별 상태 금지)에 걸리지 않습니다. 찍는 쪽도 로컬 조종권만 찍습니다.

### 아이템 칸의 새것 점

- `CellInventorySlot._highlighter`(프리팹 우상단 `YellowDot`, NewItem) — 칸이 내용이 바뀔 때마다 `SetKey(ForItem(stack))`
- 커서를 올리면(`OnPointerEnter`) `Acknowledge` → 그 대상의 점이 꺼진다
- 찍는 곳: 탈출할 때 `PlayerPilot.LeaveScene`이 `RunResult.Gained`(출격 때 적재함 `Profile.DepartureCargo`와 비교 — 새 개체, 늘어난 수량)를 찍는다. 파괴면 잃은 것의 점을 지운다
- 겹치는 아이템은 Id로 찍으므로 같은 Id의 다른 칸에도 점이 뜬다(의도 — "새 종류")
- **프리팹 인스턴스가 아닌 칸**(씬에 풀어 둔 잔해 칸 `LootGrid`의 12칸, `CellSafeSlot`)과 `CellEquipmentSlot` 프리팹에는 점·덮개가 없다

## 타이틀 — `PanelTitle` (2026-12-24)

`UI/SystemUI/PanelTitle.cs`, `00.Scenes/TitleScene`(Build 0). UIPanelBase 아님(조종권·HUD 없음). 씬은 execute_code로 만듦: 카메라(screenBackground)·EventSystem(InputSystemUIInputModule)·Canvas(2304×1296, match 0).

- 왼쪽: 강조색 세로 띠 + 제목 `ui.title.name`(150) + 메뉴(VerticalLayout, 버튼 380×64, `UIButtonStyle`). 오른쪽 아래 `v{Application.version}`
- 이어 하기 = `SaveSystem.HasSave`일 때만, 주 버튼. 저장 없으면 새 게임이 주 버튼(`Kind` 바꿈)
- 새 게임: 저장 있으면 확인 상자(Danger "새로 시작"/취소) → `BeginNewGame` → `_prologue.Play(SaveSystem.NewGame)`. 저장 치우기(main → `save.discarded.json` + prev 삭제, [save](save.md))는 프롤로그 **끝난 뒤** — 중간에 끄면 이전 판 그대로
- 설정 상자: 소리·감도 슬라이더(interactable false) + "준비 중" — 자리만
- Esc = 상자 닫기. 글은 전부 `ui.title.*`(LocalizedText)

### 프롤로그 — `PanelPrologue` (2026-12-24)

`UI/SystemUI/PanelPrologue.cs`, TitleScene `Canvas/PanelPrologue`(꺼진 채, 맨 뒤 형제). 새 게임 길에만 — 이어 하기엔 없음, 다시 볼 일 없어 저장 없음.
- 카드 6 = 코드 표 `Cards`(슬롯 `Prologue_01..06` · 키 `prologue.card1..6` · 폴백 한국어 · 그림 없을 때 판 색). 문구는 표에도(ko/en)
- 계층: `Background`(검정, Button = 화면 클릭 다음) · `Content`(CanvasGroup, raycast 끔 — `Picture`[Frame 테두리 / `Base` 판 색 / `Art` preserveAspect / `Vignette` RawImage 코드 생성 64² / `Accent`+`Counter` "01 / 06"] · `Text` 34) · `Footer`(`Hint` `prologue.hint`, `ButtonSkip` = ButtonQuit 복제 `prologue.skip`)
- 입력: Space·Enter·클릭 = 다음, Esc·건너뛰기 = 끝. 띄운 프레임 입력 무시(새 게임 누른 Enter), 띄울 때 EventSystem 선택 지움(뒤 버튼 재제출 막기). 흐려지는 중(0.2) 다음 무시 → 연타해도 한 장씩. 들어옴 0.3, 끝 0.35(내용만 지움 → 검은 바탕 유지한 채 콜백)
- 시간 unscaled. 그림 = `ArtSlotTableSO.GetArt`, 없으면 `Art` 꺼지고 `Base` 판 색

일시정지 "타이틀로"(`ui.pause.toTitle`) — 종료 버튼 복제(`CloneQuitButton`, 새 게임과 같은 길), 새 게임과 종료 사이. `OnShow`마다 `CanGoToTitle`(PanelGamePause — `IsInGarrison && !RaidDirector.IsUnderAttack`)로 보임.

## 결과 화면 — `PanelRunResult`

주둔지 GameCanvas 맨 위. 판의 끝([run](run.md#판의-끝--탈출--파괴--결과--주둔지-2026-11-27))에서 적은 `Profile.LastResult`를 `Start`에서 보고 뜬다.

| | 왼쪽 글 | 가운데 칸 (`ResultGrid`, 인벤토리와 같은 칸) |
|---|---|---|
| 탈출 | 작전 시간·보스·의뢰 · (부서진 파츠 있으면) 잃은 가치 + 그 파츠 | **기체 적재함 그 자체**(만질 수 있다). 얻은 것에 노란 점 |
| 파괴 | 작전 시간·보스·의뢰 · 잃은 가치 · 창고로 옮긴 안전 슬롯 | 잃은 것을 늘어놓은 **읽기 전용** 칸(`Inventory.IsReadOnly`). 전부 붉은 덮개(`CellInventorySlot.SetLost`) — 덮인 칸은 점을 보지 않는다 |

- `Inventory.IsReadOnly` — `IItemSlotContainer` 경로(드래그·놓기·꺼내기·메뉴의 사용/분할/분해/버리기)만 막는다. 코드에서 채우는 `AddStack`/`SetAt`은 통한다
- 왼쪽 글은 **칸에 없는 것만**(TopLeft 정렬) — 칸이 보여 주는 들고 나온 것·잃은 것을 글로 다시 적으면 "잃은 것" 제목이 두 번(2-7)
- 닫을 때(`OnHide`, 결과 비우기 전) `BrokerLine(result)` → `HudTutorialComms.Remark` — 중개인 한 줄: 건진 것(탈출 `Gained` / 파괴 `Kept` 개수) · 잃은 것(`LostParts` / `Items`) · 다음 할 일(파괴·잃은 파츠 → 조립기, 의뢰 → 행성 지도, 건짐 → 제작소, 그 밖 → 상자·탈출)
- 배경 불투명(alpha 1) — 0.94면 밑의 건설 창이 비쳤다. 떠 있는 동안 `PanelRunResult.IsOpen`(띄운 인스턴스 `s_open` — 그 인스턴스의 OnHide/OnDestroy만 지움) → `HudTutorialComms`(PopupGroup, 창보다 위)가 숨는다(닫기 안내를 가렸다)
- 빈 곳 클릭·ESC로 닫으면 결과를 비운다
- 잃은 개체는 주둔지에 오면서 레지스트리에서 지워진다 — 칸은 Id로 그리므로 보이지만, 개체 정보(개량)는 툴팁에 안 나온다

## 애니메이션 — `UIAnimationPlayer` (2026-11-30)

UI 애니메이션은 **레거시 `Animation` 컴포넌트**로 튼다. UI마다 Animator 상태 머신을 만들지 않으려고 — 클립을 칸에 끼우면 끝.

- 칸: Show(열 때) · Hide(닫을 때, **끝난 뒤 숨김**) · 이름 붙인 나머지(`Play("Pulse")`)
- **`UIPanelBase`가 알아서 쓴다** — 같은 오브젝트에 있으면 `Show()`/`Hide()`가 튼다. 닫힘은 논리가 먼저: `IsShown`·입력 막기·클릭은 즉시 꺼지고 alpha만 클립 뒤에 0. 닫히는 중에 다시 열면 Hide를 끊는다
- Show 클립이 없고 Hide만 있으면, 닫힌 뒤 Hide의 0초 모양으로 되돌려 둔다(작아진 채로 다시 뜨지 않게)
- **멈춤에도 돈다**(`_unscaledTime`, 기본 켬) — 일시정지 메뉴는 timeScale 0. 상태 속도를 0으로 두고 `AnimationState.time`을 직접 민다
- `Animation` 컴포넌트의 클립 목록은 비워 둬도 된다 — 처음 틀 때 `AddClip`(이름 겹침 방지로 `이름#InstanceID`)
- 클립이 레거시가 아니면 에러 로그 후 건너뛴다(콜백도 안 부른다 — 패널은 바로 숨는다)

### 레거시 클립 만들기 (`LegacyClipTools`)

| 경로 | |
|---|---|
| `Assets/04.Animations/UI/` 아래 새 `.anim` | **자동으로 Legacy** — 애니메이션 창에서 만들어도, 옮겨 와도 |
| 프로젝트 창 `Create > Animation (Legacy)` | 처음부터 레거시 |
| 클립 우클릭 `Animation > Legacy 켜기/끄기` | 여러 개 한 번에 |
| `UIAnimationPlayer` 인스펙터 | 빈 칸 옆 "새로"(위 폴더에 `오브젝트_Show` 생성·연결), 레거시 아닌 클립 경고 + "Legacy로 바꾸기" |

자동 변환을 폴더로 한정한 이유 — Animator용 클립이 레거시가 되면 Animator에서 안 돈다.

## 화면 UI는 프리팹 하나 — `03.Prefabs/UI/MainCanvas` (2026-12-06)

주둔지·필드가 **같은 프리팹**을 쓴다. 씬마다 따로 두었더니 한쪽만 고쳐져 어긋났다(필드에만 새 HUD `PartHud/CenterGroup`, 주둔지에만 조립·건설·제작 창).
필드 캔버스를 바탕으로 주둔지 전용 창(`PanelAssembly`·`PanelRunResult`·`PanelBuild`·`PopupBuildingInfo`·`PanelFabricator`·창고 칸 `SectionStorageInventory`)을 합쳤다. 주둔지의 옛 `PartHud/ArmStatus_*`는 버렸다.

- 씬 전용 창도 다 들어 있다 — 각 창은 자기 대상(조립기·탈출 지점)이 없으면 뜨지 않는다. **주둔지 전용 창(조립·결과·건설·건물·제작)은 빠졌다** — 아래
- **UI 고칠 때는 프리팹을 연다.** 씬에서 고치면 그 씬 인스턴스에만 덮어쓰기(override)로 남는다
- **GameCanvas 층**(2026-12-23, 뒤 → 앞): `HudLayer`(PartHud·PartTask·PartExtractionStatus + 로더의 `Hud*`, 맨 앞에 끼움) / `WindowLayer`(PanelInventory·PanelDeathScreen + 로더의 창, 뒤에 붙임) / `PopupGroup`(팝업 자리 + `HudTutorialComms` — 로더 `SpawnHud(name, aboveWindows: true)`, 전체 창 위. 아이템 팝업·메뉴·파괴 화면 동안은 스스로 숨음) / `ToastView`. 층은 전부 stretch, 그래픽 없음. 로더 `_hudParent` = HudLayer, `_parent` = WindowLayer. `PopupItemCodex`는 GameCanvas 맨 끝
- 다듬기 P-2: Esc = 맨 위 창 닫기 → 열린 창 없을 때만 일시정지(`PanelResearch`·`PanelBaseTasks`도 `_closesOnCancel` 켬, `PanelBuild`만 끔 — B 토글). 창고 칸 `SectionStorageInventory.Open` = 개인 먼저, 런 동안 마지막 탭(`s_lastShared`, SubsystemRegistration 리셋). 아이템 우클릭 메뉴 `ItemContextActions`에 '장착'(`action.equip` — EquipableItemDataSO·장비 밖·주인 EquipmentController 있음 → 빈 허용 칸 우선 — 여럿이면 지금 안내 단계 조건의 `TutorialCondArmWeaponEquipped.slot`(AnyOf/AllOf 안까지) → ArmRight → 나머지, 빈 칸 없으면 교체, `ItemTransfer.Move`). 제작 창 잠긴 줄 disabledColor 불투명(.7). **인벤토리 주인** `InventoryOwner.Current` = 들여다보는 기체(지휘 모드, `Inspect`) ?? `LocalMecha`. `OnChangedEvent` — `PanelInventory`·`SectionPlayerInventory`·`SectionInventoryGrid`(`_bindPlayerInventory`)가 듣는다. 우클릭 주인(`PopupItemContext.Owner`)·툴팁 비교도. 갈아타면·창 닫으면·기체가 `!IsShowable`면 끝. `Inspect`가 `GarrisonZone.ApplyEquipmentRules`(코어·수리 중 잠금). 버리기·`ItemTransfer.Rescue` 발밑 = 그 기체. `Inspect`는 `ReferenceEquals` 비교(파괴된 기체도 비우고 알림). 장비 버튼 = 탑승 버튼 복제(onClick 새로·`LocalizedText` 제거), 누르면 같은 오브젝트의 떠 있는 `UIPanelBase` 전부 Hide(센터타워 루트엔 PopupMechaInfo·PopupCenterTower 둘 — `GetComponentInParent` ✗). 상세 본문 `raycastTarget` = 탄종 링크 줄 있을 때만. 끌어 버리기(`ItemDragController`/`ItemDropArea`)는 그대로 `LocalMecha`(지휘 모드에선 안 됨). `PartInteractPrompt.AvoidMecha` — 내 기체와 겹치면 라벨을 기체 위(+1.7)로. 타이틀 확인 상자 뒤 `ConfirmDim`(검정 .65, 열 때마다 상자 바로 앞 형제로). `PopupCenterTower` 기체 줄 이름 자동 크기 18~28
- `PartPlayerStatus`(다듬기 P-1): `MainGauge` 34px — 체력 늘 보임 + 실드 = 위 9px 띠(`GaugeShield` 앵커 위, 글 왼쪽 18pt). 실드 최대 > 0이면 띠 켬·체력 윗변 = 프리팹 `offsetMax`(Awake 캐시, 프리팹엔 0) −`_shieldReserve`(11), 아니면 띠 끔·원래 값. 체력 게이지는 늘 `SetGaugeVisible(true)`. 체력 < 25%(`_lowHealthRatio`) → `_healthBackground`(프리팹에 배선, 비면 `GaugeHealth/Background`) 색 ↔ `buttonDanger` 2.5Hz(unscaled). 주둔지도 같은 MainCanvas → 탑승하면 그대로 뜸
- `PartHud` 안은 자리별: `Bottom`(PlayerStatus·Silhouette·RepairStatus) / `Center`(CenterGroup 무기 게이지) / `WorldFollow`(InteractPrompt). `PanelInventory/Box/Popups` = 아이템 정보·메뉴·나누기
- 캔버스는 Screen Space - Camera이고 UI를 그리는 카메라는 **`UICamera`(UI 레이어만)**. 프리팹은 씬 카메라를 들 수 없으니 `MainCanvas.Awake`가 캔버스 레이어를 그리는 카메라를 찾아 붙인다

## 주둔지 창은 처음 쓸 때 만든다 — `GarrisonUILoader` (2026-12-06)

`PanelAssembly`·`PanelRunResult`·`PanelBuild`·`PopupBuildingInfo`·`PopupMechaInfo`·`PopupCenterTower`·`PanelFabricator`·`PanelWorkshop`·`PanelResearch`는 **`Resources/UI/Base/{타입 이름}`** 프리팹이고 캔버스에 없다. `MainCanvas/GameCanvas`의 `GarrisonUILoader`가 처음 필요할 때 `Resources.Load` + `Instantiate`(GameCanvas 맨 뒤 = 맨 위).

| 계기 | 만드는 것 | 놓아주기 |
|---|---|---|
| 주둔지에 들어옴 + 지난 판 결과 | 결과 창 | 닫히면 |
| 조립기 열기(E·기체 없음) | 조립 창 — `PanelAssembly.Open(station)` | 닫혔고 탄 기체가 있으면(없으면 닫혀도 다시 떠야 해서 둔다) |
| 건설 모드가 처음 켜질 때 | 건설 창 + 건물 창(건물 고르기 이벤트를 들어야 해서 같이) | 씬 동안 둔다 |
| 제작소에서 처음 E | 제작 창 — `PanelFabricator.Open(fabricator)` | 씬 동안 둔다 |
| 작업장 처음 열기 | 작업장 창 — `PanelWorkshop.Open(workshop)` | 씬 동안 둔다 |
| 연구소 처음 열기 | 연구 창 — `PanelResearch.Open(lab)`([research](research.md)) | 씬 동안 둔다 |
| 센터타워 창 머리줄 "작업 현황" | `PanelBaseTasks`(Work 자리, 900×760) — 공사·제작/가공(반복 멈춤 포함)·개량·연구·수리·센터타워 기본 채굴·출고함을 묶음 제목 + `UIListRow`로. 0.5초마다 다시 모음. 보기 전용, 줄 누름 = 창 닫고 `SelectRecord` + `CenterBuildView`(연구 = 첫 연구소). 프리팹 = PanelResearch 복사 | 씬 동안 둔다 |
| 지휘 모드에서 기체를 처음 누름 | 기체 창 `PopupMechaInfo` | 씬 동안 둔다 |
| 지휘 모드에서 센터타워를 처음 누름 | 센터타워 창 `PopupCenterTower` | 씬 동안 둔다 |

- **창은 구독을 Awake에서 한다**(Start를 기다리면 만든 그 프레임의 이벤트를 놓친다). 만들게 한 이벤트는 이미 지났으므로 로더가 대신 연다
- 로더는 실행 순서 -50, 조립기 열기를 Awake부터 듣는다 — 결과 창이 주둔지 규칙(`GarrisonZone.Start`의 조립기 열기)보다 먼저 떠야 겹치지 않는다(조립 창은 결과 창이 닫힌 뒤 뜬다)
- 필드에도 로더가 있지만 계기가 없어 아무것도 만들지 않는다

### 메모리 — 읽고 놓기

- **놓아주기는 창이 정한다** — `UIPanelBase.ReleaseWhenHidden`(기본 false). 로더가 `OnHideCompletedEvent`(닫는 클립까지 끝난 뒤)에 보고 인스턴스를 `Destroy`
- **프리팹 참조를 쥐지 않는다** — 만들 때만 읽는다. 읽어 둔 프리팹 에셋은 **씬이 바뀔 때** 유니티가 거둔다(Single 로드가 안 쓰는 에셋을 정리)
- **닫을 때마다 `Resources.UnloadUnusedAssets`를 부르지 않는다** — 전체를 훑어 프레임이 끊긴다. 주둔지에 오래 머물며 메모리가 문제되면 그때 한가한 순간(창 없음·건설 모드 아님)에 한 번
- 자주 여닫는 창(건설·건물·제작)은 씬 동안 둔다 — 매번 만들면 할당·GC가 더 든다. 한 번 보고 마는 창(결과)·드물게 쓰는 창(조립)은 놓는다
- 창을 고칠 때는 `Resources/UI/Base/`의 프리팹을 연다. 새 기지 창도 같은 길 — 프리팹 이름 = 타입 이름
- 나중에 Addressables로 옮기면 `GarrisonUILoader.Get<T>`만 바뀐다

## UI 틀 — 창 틀·자리·팔레트 (2026-12-16)

**꾸밈은 마지막, 틀은 지금**(SPEC 단계 2) — 단계 3~6이 창을 계속 늘리므로 같은 틀 위에 쌓는다. 그림·애니메이션·최종 색은 마지막 단계.

| | |
|---|---|
| 창 틀 `UIWindowFrame` | 창 루트에 붙는다. 머리 띠(`Header`, 높이 64) — 제목(`Title`) + 닫기 X(`ButtonClose` → `Hide`). 바탕·머리 색은 팔레트. 도구 막대(`PanelBuild`)는 X 없음 |
| 자리 `UIPanelBase._windowSlot` | `Info` = 오른쪽 아래(pivot (1,0), (-40, 36)) — 건물·기체·센터타워 창. `Work` = 가운데 — 제작·조립. **같은 자리에는 하나만** — 열 때 같은 자리의 다른 창을 닫는다(`CloseSameSlot`). `None` = 규칙 없음 |
| 종류 `UIPanelBase._windowKind` (W-1) | enum `UIWindowKind` None0·Modal1·Side2·Popup3(뒤에만). Modal = 공용 dim + 입력 막기 자동(`BlocksInput`) + 열면 다른 모달 닫음(`CloseOtherModals`, `_overModal`이면 안 닫음 — 도감; `StaysOverModals`(PanelRunResult)는 안 닫히고 `RaiseStayingModals`로 형제·목록·ESC 맨 위 유지) + `SetAsLastSibling`. Side = dim·막기 없음, 모달 떠 있으면 `SetAsLastSibling`. Popup = 투명 `PopupCatcher`가 밖 클릭 받아 **떠 있는 팝업 전부** 닫음(`HideAllPopups`), 늘 `SetAsLastSibling`, 입력 막기 안 밂 → 누름 입력은 `UIBackdrop.IsCatching` 확인(PlayerHandController.Route·MechaRepair). 목록 `s_modals`·`s_popups`·cancel·slot = `Register`(SetShown·떠 있는 채 OnEnable), OnDisable 뺌, SubsystemRegistration 리셋, `TopOf(kind)`·`HasModal`. 코드 지정 `SetKind`(Awake 전, 프리팹 커밋 제외인 PanelPlanetMap·PopupItemCodex) |
| `UIBackdrop` (W-1) | `UI/UIBackdrop.cs`. 정적 둘 `ModalDim`·`PopupCatcher`(Canvas+GraphicRaycaster+CanvasGroup+Image). 생성은 숨은 `UIBackdropHost`(DontDestroyOnLoad, `MarkDirty` 첫 호출 때) LateUpdate의 `Revive` — 맨 위 창 있는데 판이 null·꺼진 부모 밑이면 그 창 부모 밑에 새로(켜짐·꺼짐 중 계층 변경 금지라 지연). `Place`는 대상·부모·형제 순서·뿌리 캔버스 크기·정렬 order가 바뀔 때만(`NeedsPlace`, 확인용 `PlaceCount`). 일시정지 열림이면 raycast도 끔(SystemCanvas가 GameCanvas 뒤 형제 = 위). LateUpdate에서 `MarkDirty` 보고 대상(`TopOf`) 바로 앞 형제로 옮김·대상 부모로 재부모(WindowLayer/GameCanvas/Popups). 대상이 override 캔버스면 같은 sorting layer, order-1. 크기 = 루트 캔버스. 알파 0.15초(unscaled), 일시정지 열림이면 0(`PanelGamePause` 자기 dim). raycast 받음 → `IsPointerOverUI` 참 → BuildPlacementController 클릭·호버·휠 안 감. `Press(screen,left)` — 맨 위 히트가 자기(또는 팝업 루트 전체 이미지 — ItemContext·ItemSplit)면 닫기. 모달은 왼쪽만·`ClosesOnCancel`일 때. 보여진 프레임엔 안 받음(`ShownFrame`) |
| 색 `UIPaletteSO.modalDim` | (0.02,0.03,0.05,0.6) |
| 전체 화면 `UIWindowFrame._fullScreen` | 루트 stretch + 바탕 `UIPaletteSO.screenBackground`(불투명). 행성 지도(`Content` > `LeftPanel` 420 · `Center`(행성 1:1 맞춤·목적지 줄) · `RightPanel` 460 > `Tabs`·`Pages`·`Footer`)·필드 지도·기지 지도 |
| 닫기 | X · ESC(`_closesOnCancel`, 틀을 단 창은 전부 켬) · 빈 땅 클릭(건설 컨트롤러가 고르기를 거둔다 → 정보 창이 닫힌다) |
| 정보 창의 고르기 | 정보 창은 `OnHide`에서 **자기 것이 골라져 있을 때만** 고르기를 거둔다 — 같은 자리의 다른 창이 열려 닫힌 것이면 새 고르기를 건드리지 않는다 |
| 팔레트 `UIPaletteSO` | `Resources/UI/UIPalette` 하나(없으면 코드 기본값). 글·흐린 글·강조, 상태 넷(좋음·정보·주의·나쁨), 창·머리·줄 바탕, 버튼 3종, 등급색(`ItemGradeType` 순서). 창마다 있던 `_lackColor` 등은 지웠다 |
| 버튼 3종 `UIButtonStyle` | 주(그 창에서 가장 하려는 일) · 보조 · 위험(헐기·취소·중단). 색만 정한다 |
| 목록 줄 `UIListRow` | 아이콘 · 이름 · 보조 글 · 오른쪽 상태, 고른 줄 바탕. `UIListRow.EnsureRows`로 견본 복제 |
| 아래 버튼 줄 | 정보 창 버튼은 아래 격자(3열, 164×52) — 숨긴 버튼은 칸을 차지하지 않는다 |

적용: 건설·건물·기체·코어·제작(제작소·가공소)·조립 창. 인벤토리·HUD·결과 화면은 아직 옛 모양.

## 센터타워 창 — `PopupCenterTower` (2026-12-16)

코어를 누르면 건물 창 대신 뜬다(건물 창은 코어 기록을 받으면 숨는다). 정보 창 자리, 1000×640.

| 구역 | |
|---|---|
| 왼쪽 목록 | 격납고 — 세워 둔 기체 전부(`UIListRow`: 코어 아이콘·이름 · 코어 체력 · 대기/수리 중 남은 시간/손상 %). 0.5초마다 다시 센다. 비면 안내 글 |
| 오른쪽 상세 | `MechaDetailView` — 기체 창과 **같은 부품**(본문·수리 비용·출격·탑승·수리). 처음 열면 첫 기체 |
| 목적지 | "목적지: 기본 구역" 자리만(단계 6) |
| 아래 | 센터타워 출고함 칸 수 + "출고함 받기"(받는 사람의 개인 창고로) |

목록에서 고르면 카메라가 그 기체로 미끄러져 간다(`CameraFollowEffector.CenterBuildView`).

## 주둔지 HUD·지도 (2026-12-16)
- 필드 `SpawnHud("HudFieldMinimap"|"HudComms"|"HudBoss")`. `HudBoss` — 위 가운데, `BossController.Current.IsEngaged`일 때만(CanvasGroup α). 이름·부위 남은 수·체력(Fill 빨강 + Trail 잔상, 0.35초 뒤 초당 0.6)·페이즈 눈금(`PhaseThresholds`, 견본 복제)·주저앉음 깜빡임. 색은 팔레트
- `GarrisonUILoader.Start`(주둔지) → `SpawnHud("HudBaseResources"|"HudMinimap")` — `Resources/UI/Base/`, 창 아님, 맨 뒤 형제. `GarrisonUILoader.Current`
- `HudBaseResources` — 위 가운데. `_items` 10개(광석 6 | 가공재 4, `_groupBreakAfter` 6), 기지 창고 0.25초마다. 0 흐림(textDim·아이콘 α), 바뀌면 accent 0.6초, `Short`(1.2k). 호버 이름 = 칸에 EventTrigger로 `_tooltip`
- `HudMinimap` — 오른쪽 위. `Texture2D` 텍셀 = k×k칸(`CellsPerTexel`, `_maxSize` 200×144 안에 들면 k=1 ×`_pixelsPerCell`(4), 아니면 k=ceil(W/maxX,H/maxY) — 512칸 → k=4, 128×128, UI 128px), 점 필터. 텍셀 색 = k×k 중 최고 순위(코어5>건물4>광맥3>캔 광맥2>바닥1>벽0). 색: 바닥·예약·블록(`ResourceNode.Color`, 다 캠 흐림)·건물 분류색·코어 강조·미완성 반반. 다시 칠하기: 건물 이벤트 = 그 자리 텍셀(`_dirty`) + 내용 텍셀(`_content` = 건물·광맥 있는 텍셀) / 광맥 이벤트·1초 = 내용 텍셀만 / 텍스처 만들 때 전체. BaseCamp_0 부분 2ms·전체 37ms. `PanelBaseMap`은 낮은 ppc에서 이 텍스처(줄인 해상도) 그대로. 클릭·M → `PanelBaseMap.Toggle`
- `MapOverlay`(HudMinimap.cs) — 카메라 사각형(뷰포트 네 모서리 → 돌아간 사각형), 기체 점, 드론 점. toLocal = 칸 → 부모 왼쪽 아래 기준
- `PanelBaseMap` — 가운데 1200×860, 틀·ESC. 휠 4~32px/칸(커서 고정), 끌기 이동, 클릭 = `CenterBuildView` + 닫기. 열 때 = min(맞춤, 문턱×0.75). **≥16px/칸 = 지도 카메라(main CopyFrom, 정북) → RenderTexture**(그때만 켬)
- 인벤토리 열림 → `PanelInventory.OnShownChangedEvent` → `PanelBuild`가 그림·입력만 숨김(건설 모드 유지) + `UIPanelBase.HideSlot(Info|Work)` + 고르던 건물 해제

## 작업장 창 — `PanelWorkshop` (2026-12-17)
- 프리팹 = `PanelFabricator` 복사 → 1480×880, 세 칸(무기 0.8 / 모듈·개량 1.25 / 수치·진행 중·출고함 1, `LayoutElement.flexibleWidth`)
- 줄 견본 하나(Button + Text + `CostStrip` + `UIHover`)를 모든 구역이 씀. 줄 → `RowInfo`(종류·무기·칸·모듈·개량·작업) 사전
- 무기 목록 = 개인 창고 + 세워 둔 기체(`MechaDetailView.IsShowable`) 팔. 고른 것 = 개체 번호(`_selected`)
- 모듈: 빈 칸 누름 → 같은 칸 후보(개인 창고, 종류당 한 줄) 펼침 → 누르면 `Workshop.AttachModule`. 찬 칸 누름 → `DetachModule`
- 미리보기: 후보·찬 칸·개량 줄에 마우스(`UIHover`) → `WeaponStatusBuilder.BuildPreview` → `ItemStatSheet.CollectWeaponStatus` 두 벌을 키로 맞춰 "지금 → 뒤"(좋음/나쁨 색)
- `UIHover`(UI/Common) — 범용 마우스 올림/떠남 이벤트. 꺼질 때 떠남

## 비용 칸 — `CostStrip` (2026-12-06)

요구 자원 표기 규칙([CONVENTIONS](../CONVENTIONS.md#요구-자원은-비용-칸으로-2026-12-06)). 보유 수는 지갑(`CostWallet` — 아이템마다 기지/개인 창고)으로 센다. 칸 견본 하나를 늘려 쓰고(남는 것은 끔), 칸 너비 = 아이콘 + 글 길이. 쓰는 곳: 건설 창 줄 · 제작 창 제작법 줄(대기열·출고함 줄은 비움) · 건물 창 다음 레벨 · 상호작용 안내(`PartInteractPrompt._cost`, 0.25초마다 다시 셈).

## 토스트 — `Toast` / `ToastView` (2026-12-08)

어디서나 `Toast.Show(msg, type)`(정적 이벤트) → `MainCanvas/GameCanvas/ToastView`가 그린다. 위치는 가운데 위(-250).
- 새 것이 맨 아래, 먼저 뜬 것은 한 칸(`_spacing`)씩 위로 밀리며 `_olderAlpha`로 흐려진다. 최대 `_maxCount`(3) — 넘치면 가장 오래된 것을 바로 뺀다
- `_seconds`(2.8) 뒤 `_fadeSeconds`로 사라진다. 실시간(멈춤 무관)
- 맨 아래 것과 같은 말이면 시간만 다시 채우고 "×N"
- 줄 견본 `RowTemplate`(CanvasGroup + 배경 Image + TMP, 꺼 둠)을 복제해 쓴다

## 아이템 도감 — `PopupItemCodex` (2026-12-08)

아이콘을 누르면 뜨는 아이템 정보 창. `PopupItemCodex.Open(item)` — 처음 부를 때 `Resources/UI/Common/PopupItemCodex`를 `GameCanvas` 밑에 만든다(그 뒤로 재사용).
- 내용: 아이콘 · 이름 · 분류 + 창고 개수 · 설명 · 수치(`ItemStatSheet`) · **쓰이는 곳**(건물 레벨 비용과 제작소 제작법에서 찾음)
- 여는 쪽: `ItemIconLink`(`IPointerClickHandler`, 왼쪽 클릭). `CostStrip`은 칸 아이콘에 저절로 붙인다
- ESC로 닫힌다(`_closesOnCancel`)

## 목표 줄·안내 화살표 — `HudObjective` (R-1, 2026-12-29)

- `Resources/UI/Base/HudObjective`, 로더가 주둔지·필드 둘 다(HudLayer). 루트 stretch + CanvasGroup(raycast 끔). `Line`(왼쪽 위 (12,-12), Image 바탕 + HLG + CSF) > `Text`(18pt — U-2에서 30→18, Distance 24→18, LayoutElement.preferredWidth = min(`_maxLineWidth` 620, 글 너비) — 위 가운데 자원 줄 −480·보스 체력 −380에 안 닿게)
- 필드: "목표 · [ContractTracker.FirstOpen 목표 — 진행] → 탈출" / 달성 대기 "탈출 — 의뢰 달성" / 의뢰 없음 "챙길 것 챙겨서 탈출". 0.5초마다. 로컬 기체 없음·`PanelDeathScreen.IsShown`이면 α 0
- 주둔지: "받은 의뢰" + 줄마다 이름 — 목표 + 보상(accent). 받은 것 없으면 숨김. Start에서 `ContractService.Sync()`(호스트만) — 새 게임 메인이 행성 지도를 안 열어도 들어감
- 화살표: `Arrows/ArrowTemplate`(꺼 둠) > `Pointer`(코드가 돌리고 밖이면 (0.75,1.5) 늘림) > `Shape`(45도 Image = 마름모) + `Distance` TMP. 복제 풀. 늘 = 켜진(`isActiveAndEnabled`) `ExtractionZone` 중 가장 가까운 것(초록) + `FieldGuide.Targets` 최대 `_maxTargets` 3(의뢰 노랑 accent·보스 빨강). `Camera.main.WorldToViewportPoint` → 루트 좌표, 여백 `_edgeMargin` 70 상자에 붙임, 화면 안이면 그 자리 +40. `_hideWithin` 5칸 안이면 숨김. 확인용 `Shown`·`ArrowsShown`
- `FieldGuide`(GameFlow/, 정적) — owner → {position, `GuideTargetType` Exit0·Objective1·Boss2}. 로컬 표시 전용, 동기화 아님. 주인이 Set/Clear. 탈출구는 넣지 않음(HUD가 직접)
- 그림 슬롯 `UI_GuideArrow`

## 지도 핑 — `MapPings`·`HudMapPings`·`PopupMapPing` (U-4, 2026-12-30)

- 상태 `GameFlow/MapPings.cs` static: `Active`(≤8, 오래된 것부터 밀림)·`LifeMs` 20000·`MaxText` 24·색 번호 0~4 → `ColorOf` = UIPalette accent/info/good/warn/bad. `Place`(로컬 → Net.Send, 땅 밖 false) / `Receive(.., out PingValues)`(선, 땅 밖·끝남 false, 정리한 값 돌려줌) / `Tick`(만료) / `Clear`. `InBounds` = `BaseGrid.Current.Grid` 없으면 `MapGrid.Current`(둘 다 없으면 통과). `Clean` = 제어 문자(`char.IsControl`) → 칸, 꺾쇠 뺌, 24자. 이벤트 `OnPlacedEvent`·`OnRemovedEvent`. 칸 = `CellOf` 내림, `World` = 칸 + 0.5
- 입력: 휠클릭 — `HudMinimap`·`PanelBaseMap`·`HudFieldMinimap`·`PanelFieldMap` 각 `OnPointerClick`(Middle) → 월드 → `PopupMapPing.Open(world)`. 미니맵·필드 지도는 `TryLocalToWorld(local, out world)`(아직 안 그렸으면 false — 안 열림), `PanelFieldMap`은 맞춤 여백(그림 밖)도 false. `PanelBaseMap`은 `LocalToWorld` 그대로 — 격자 밖은 `PopupMapPing.Open`이 `InBounds`로 거름. 필드 미니맵은 지난 `DrawWindow`의 min·scale 저장. `PanelFieldMap` `_overlayRoot` = Viewport 자식, 크기 0·왼쪽 아래 고정 → 원점이 `_viewport` 왼쪽 아래와 같음
- `PopupMapPing`(UI/Common, `Resources/UI/Base/`, `GarrisonUILoader.Get`) — 입력칸 + 색 칸(견본 복제, `Selected` 자식) + 찍기. Enter = Submit. `IsTyping` static(OnShow true / OnHide·OnDisable false, OnHide에서 입력칸 선택 해제). 글 입력 판정은 `UI/UITyping.IsTyping`(이 창 || 고른 `TMP_InputField.isFocused`) 한 곳 — `PlayerPilot.Update` → `PlayerInput.SetTyping`(Pause 빼고 Player 액션 전부 Disable → 눌린 것 canceled) + 키보드 직접 읽는 곳(`HudComms` C·1·2, 두 미니맵 M, `BuildPlacementController` P·Space, `DebugItemSpawner`)
- `HudMapPings`(HUD, 두 씬 SpawnHud) — 핑마다 템플릿 복제(Pointer>Shape·Ring·Label·CanvasGroup), 월드 → 뷰포트 → 로컬. 화면 밖 + 아직 못 봄 = 가장자리 화살표(HudObjective와 같은 계산) + 거리. 처음 화면 안 = `seen` + 펄스 한 번(DOTween, 링 퍼짐) — 전체 지도(`PanelBaseMap`/`PanelFieldMap` IsShown, `IsLoaded`로만 봄)가 떠 있으면 seen 안 함. 글은 거리(m 반올림)·가장자리 여부가 바뀔 때만 새로 만듦(`shownDist`·`shownEdge`). OnEnable에서 `MapPings.Active`로 표식 다시 만듦. 본 뒤 화면 밖 = 숨김. 끝 1초 흐려짐. 확인용 `EdgeShown`·`Pulses`
- 미니맵·지도 점: `MapOverlay.Draw`·`HudFieldMinimap.DrawMarks`에 핑 색 점
- 그림 슬롯 `UI_MapPing`(임시 흰 사각 45°)

## UI 확인 씬 — `UICheckController` (U-6, 2026-12-30)

- 씬 `00.Scenes/Dev/UICheckScene`(빌드 설정 밖) = 카메라 + EventSystem(InputSystemUIInputModule) + `MainCanvas` 프리팹 인스턴스 + `UICheckSample`(오버레이 캔버스 500, `SampleBox` = Image·CanvasGroup·`UIAnimationPlayer`) + `UICheckController`
- 코드 `01.Scripts/Dev/UICheck/UICheckController.cs` — 파일 전체 `#if UNITY_EDITOR`(빌드·게임 씬 비용 0). static 없음
- 저장: `Awake` → `SaveSystem.DisableForDevScene()`(Enabled·SessionOpen false). 씬 이름이 주둔지·타이틀이 아니라 `Boot`도 이미 끔 — 둘 다
- 가짜 데이터: 이 실행의 `BaseState.Current`(저장 안 읽은 새것) 창고에 `MaterialDataSO`마다 200(`_fakeMaterialCount`). 그 밖은 없음
- 목록(IMGUI 왼쪽 300px): 캔버스 안 `Panel*`/`Popup*`(`Show`) · `Resources/UI/Base` 창(프리팹 이름 = 타입 이름 → `GarrisonUILoader.Get<T>` 리플렉션 → `Show`) · `PopupItemCodex.Open(첫 아이템)` · `Hud*`(HudLayer에 Instantiate, 닫으면 Destroy). 하나씩 — 열면 앞의 것 닫음
- 표시: 열 때 새 에러 수(`Application.logMessageReceived`), 1초 뒤 보였나(`IsShown`·alpha·HUD는 보이는 Graphic) → ✓ / 안 보임 / 에러 n. "전부 한 번씩" = 창 1초씩 → 클립 차례로(코루틴, realtime)
- 클립: 런타임 레거시 `Sample_Pulse`(크기 1→1.15→1, 0.4초 — 프로젝트에 UI 클립이 아직 0개라 길 확인용) + `04.Animations/UI`(AssetDatabase) + 창 프리팹 `UIAnimationPlayer.EnumerateClips`. `SampleBox`에서 `Play(clip)` — 뿌리 경로("") 클립 기준
- 안 보이는 것(에러 0, 대상이 없어 스스로 닫힘/숨음): `PanelFabricator`·`PanelResearch`·`PanelWorkshop`(Update에서 대상 건물 null → 닫음) · `PopupCenterTower`(타워 기록) · `PopupMechaInfo`(기체) · HUD `HudBoss`·`HudHiveAlert`·`HudKillStreak`·`HudMapPings`·`HudNetDebug`·`HudTutorialComms`(일이 생길 때만 뜸)

## 한글 폰트 — 정적 (2026-12-06)

`11.Fonts/MonaS10 SDF`를 **Static**으로 바꿨다. 한글 완성형 11172자 전부 + 자모 + ASCII + 자주 쓰는 기호(11416자), 30pt(원본 10px 도트의 3배), 4096 아틀라스 한 장(Alpha8).
- 동적이었을 때 아틀라스(1024, 60pt)가 290자쯤에서 가득 차 "미" 같은 글자가 □로 나왔고, 에디터에서 글자가 늘 때마다 에셋이 git에 수정으로 떴다
- 글자를 더 넣을 일이 생기면 아틀라스를 다시 만든다 — 런타임에 늘지 않는다

## 팔 HUD — `PartEquipmentStatus`
- 좌우 2개(`MainCanvas`). 잔탄 = 적재함 재고 하나(분모 없음). 탄종 이름
- 갱신: `Ammo.OnAmmoChangedEvent`(발사) + 적재함 `Inventory.OnSlotChangedEvent`(줍기·잃기 — 발사 이벤트 안 남) → `Ammo.Invalidate`
- 탄 0: 잔탄·탄종 `_emptyColor`, 탄종 자리 `ui.weapon.noAmmo`("탄 없음"). `OnDryFireEvent` → 잔탄 글자 0.25초 커졌다 돌아옴(unscaled)
- 과열 게이지·OVERHEAT 표시도 여기
- 탄 없는 무기(Heron·Osprey·Firefly·FireAnt) + 열 켬(`Heat.IsEnabled`) 또는 차지 사격(`CurrentFireMode == Charge`, `OnFireModeChangedEvent`로 다시 판정)일 때만: 잔탄 글자 "-" 대신 `AmmoBar`(120×12 가로, 잔탄 자리 y112, `_ammoBarRoot`/`_ammoBarFill`) — 차지 중 충전(`ChargeRatio01`, `_chargeColor`), 아니면 열(잠기면 남은 잠금). 탄종 자리 = "충전"/"열"(`ui.weapon.charge`/`ui.weapon.heat`). 충전은 이벤트가 없어 Update에서 읽음. 세로 열 게이지는 그대로
