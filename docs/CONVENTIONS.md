# 코드 규약

## 네이밍

- **네임스페이스를 쓰지 않습니다** (전역)
- private 필드 `_camelCase`, `[SerializeField] private`
- 인스펙터에 노출할 프로퍼티는 `[field: SerializeField] public T Foo { get; private set; }`
- 이벤트는 `On___Event` (`OnDeadEvent`, `OnCastEvent`, `OnTargetLostEvent`)
- 접미사 — `___Base`(상속용 베이스), `___Type`(enum), `___SO`(ScriptableObject), `___Manager`(싱글턴), `___Controller`(Agent 컴포넌트)
- 주석은 한국어. **무엇이 아니라 왜**를 씁니다
  - 지금 상태만 — 날짜·경과("예전에는 …였다", "…를 대체했다") 안 씀. git이 든다
  - 계획 번호(M7·단계 3) 대신 주제어(저장·멀티·맵 생성·습격). 번호는 계획이 바뀌면 틀린다. 문서 절을 가리킬 때만 문서 이름(`INCIDENTS`·`RULES 식별자`)
  - 점검은 `/comment-review` 스킬

### UI 클래스 (2026-11-24)

UI 클래스는 **화면에 어떻게 떠 있는가**를 접두사로 붙입니다. 씬 오브젝트 이름도 클래스 이름과 같게 둡니다.

| 접두사 | 뜻 | 예 |
|---|---|---|
| `Part` | **상시** 떠 있는 HUD 구성 요소 | `PartHud`, `PartPlayerStatus`, `PartGlideStatus` |
| `Panel` | 그 위에 **간헐적으로** 뜨는 화면. 열고 닫는다 | `PanelInventory`, `PanelGamePause`, `PanelDeathScreen` |
| `Popup` | **조건에 따라** 뜨는 확인창·안내. 입력을 막는지는 `_blocksGameplayInput`으로 | `PopupItemInformation` |
| `Section` | Panel·Popup **안의 큰 구역** | `SectionPlayerInventory`, `SectionInventoryGrid` |
| `Cell` | 목록·격자에서 반복되는 한 칸 | `CellInventorySlot`, `CellConditionDisplay` |

UI가 아닌 것(입력·드래그 처리)은 접두사 없이 `___Controller`. 공용 부품(`SimpleGauge`, `SlicedFilledImage`)과 바탕(`UIPanelBase`, `WeaponPartBase`)도 접두사 없음.
`___UI` 접미사는 쓰지 않습니다 — 상시인지 간헐인지 이름에서 안 보입니다.

클래스를 바꿀 때는 `.cs`와 `.cs.meta`를 **같이** 옮깁니다(`git mv` 두 번). GUID가 따라가서 씬·프리팹 참조가 안 끊깁니다.

## 용어

**파츠**와 **모듈**을 섞어 쓰지 마세요. 층이 다릅니다.

| 용어 | 무엇 | 슬롯 | 데이터 | 프리팹 |
|---|---|---|---|---|
| **파츠** | 기체를 구성한다 | `PartSlotType` | `PartDataSO` | **필수** |
| **모듈** | 파츠에 얹힌다 | `ModuleSlotType` | `ModuleDataSO` | 선택 |
| **개량** | 수치를 단계별로 손본다 | 없음 | `UpgradeSO` | 없음 |

구분 기준은 **"비주얼이 유닛 실루엣을 바꾸는가"**입니다. 코어·팔·추진체가 파츠고, 스코프·냉각기가 모듈입니다.

"파츠마다 모듈이 더 붙는다"가 한 줄 요약입니다. 자세한 것은 [PIVOT.md](PIVOT.md#용어)에 있습니다.

## 반복 패턴

### 키를 고를 때

| | 방식 | 예 |
|---|---|---|
| 개수가 정해져 있고 코드가 이름으로 지목함 | **enum + 코드 생성** | `PoolType` |
| 계속 늘어나고 코드가 이름을 몰라도 됨 | **uint Id + 레지스트리 SO** | `ItemDataSO` |

어느 쪽이든 **한 번 부여한 값은 재사용하지 않습니다.**

### 인터페이스 + MonoBehaviour 베이스

인터페이스에 상태가 필요해지면 짝이 되는 추상 클래스를 둡니다 (`IPoolable` + `PoolableMono`). 인터페이스만으로 밀어붙이지 마세요.

### Base 클래스 우선

유니티는 컴포넌트라 상속 충돌이 잘 안 생깁니다. **구현체가 사실상 하나면 인터페이스보다 클래스가 낫습니다.** 인터페이스는 구현체가 구조적으로 다를 때만.

### SO는 데이터, 로직은 MonoBehaviour

SO에 런타임 상태를 두지 마세요. 에셋이라 **플레이 모드를 나가도 값이 남습니다.**

공유되는 SO에서 인스턴스별 상태를 만들어야 하면 기본값만 읽어와 런타임 객체를 따로 만듭니다 (`WeaponStatDefaults` → `WeaponStatus`).

### 컨트롤러가 한 곳에서

같은 종류의 처리(스탯 적용, 오브젝트 생성)를 두 경로로 나누지 마세요. 예외 케이스가 생기면 그 경로만 조용히 어긋납니다.

### 요구 자원은 비용 칸으로 (2026-12-06)

재료가 드는 것(건설·업그레이드·제작·수리)의 비용은 **`CostStrip`(가로 칸 — 아이콘 + 개수)** 으로 보인다. 글로 "구리 3/5, 주석 2/2"처럼 늘어놓지 않는다.
- **요구량**(가진 쪽 인벤토리를 넘김)은 늘 [아이콘 가진/필요], 모자라면 붉게. **단순 표시**(`have` = null — 출고함 내용 등)는 [아이콘 ×개수] (2026-12-08)
- 재료가 아닌 까닭(조건·하나만)으로 못 하는 줄은 검은 덮개 위에 까닭을 적는다(건설 창 `Blocked`). 재료만 모자라면 덮지 않는다
- 프리팹 `03.Prefabs/UI/Common/CostStrip`을 쓰는 곳에 중첩해 넣는다. 줄 견본에 넣으면 줄마다 `GetComponentInChildren<CostStrip>`
- 상호작용 대상이면 `IInteractCost`를 구현 — 안내 문구 아래에 칸이 붙는다
- 아이콘이 없는 아이템은 이름으로 대신 보인다 — **아이템은 아이콘을 꼭 채운다.** 재료 11종은 임시 아이콘(`02.Sprites/Items/Placeholder/`, 16px)
- 아이콘은 누르면 도감(`PopupItemCodex`)이 열린다 — `CostStrip`은 저절로, 다른 곳의 아이콘은 `ItemIconLink`를 붙인다(2026-12-08)

### 글자 크기 (2026-12-08)

PC 기준 — 설명·보조 글도 **18 이상**. 그 밑으로 내리지 않는다.

단계표(사용자 2026-12-29) — 화면 UI(Canvas TMP)는 이 셋만 쓴다:

| 단계 | 크기 | 쓰는 곳 |
|---|---|---|
| 본문 | 18 | 설명·목록 줄·버튼 글·보조 글·값 |
| 소제목 | 22 | 창 안 칸·묶음 제목, 탭 |
| 창 제목 | 28 | `UIWindowFrame` 머리 |

- 예외 = **큰 숫자만**(결과 화면 합계·카운트다운 등 그 화면의 주인공 숫자). 글은 예외 없음
- 사이 값(19~21·23~27)은 가까운 단계로. 18 밑(14·16)은 18로
- 월드 글(TextMeshPro, 월드 유닛)·자동 크기(Auto Size) 글은 표 밖

### 실패 이유는 토스트로 (2026-12-08)

눌렀는데 안 되는 일(건설·업그레이드·철거 실패 등)은 **`Toast.Warn(이유)`** 로 화면 가운데 위에 띄운다. 창 안에 메시지 줄을 따로 두지 않는다.
- 알림(성공 등)은 `Toast.Show`. 연달아 같은 말이면 새 줄 없이 "×N"
- 뷰(`ToastView`)는 `MainCanvas/GameCanvas`에 있다. 없으면 로그로만

### 창은 같은 틀로 (2026-12-16)

새 창(`UIPanelBase`)은 **[UI 틀](arch/ui.md#ui-틀--창-틀자리팔레트-2026-12-16)** 을 쓴다 — 지금 프로토타입이어도 틀은 지키고, 꾸밈만 마지막에 한다.
- 루트에 `UIWindowFrame`(머리 띠 64 — 제목·닫기 X), `_closesOnCancel` 켬
- 자리 `_windowSlot` — 무언가를 눌러 보는 창 = `Info`(오른쪽 아래), 일을 거는 창 = `Work`(가운데). 같은 자리에 하나만
- 색은 `UIPaletteSO.Current`에서 — 창에 `Color` 필드를 새로 두지 않는다. 리치 텍스트는 `UIPaletteSO.Hex(...)`
- 버튼은 `UIButtonStyle` — 주(그 창의 핵심 행동 하나)·보조·위험(되돌리기 어려운 것). 버튼 글은 짧게(164px 칸). 주 강조는 지금 누를 수 있을 때만 — 막혔거나 경고가 뜰 것이면 보조로 내린다(꺼진 틴트만으론 주황이 남는다, 출격 버튼 = `SceneFlow.CheckLoadout` None + 습격·타워·수리·로딩). 한글 줄바꿈은 띄어쓰기 기준(`TMP Settings` `m_UseModernHangulLineBreakingRules` 켬 — 끄면 "탑/승"처럼 낱자로 끊긴다)
- 목록은 `UIListRow` 견본 복제. 정보 창 버튼은 아래 격자
- 정보 창의 `OnHide`는 **자기 것이 골라져 있을 때만** 고르기를 거둔다
- 무게가 있는 창(지도 등)은 **전체 화면**으로 덮고, 뒤 배경이 아예 안 보이게 막는다. 루트를 끝까지 늘리고 `UIWindowFrame._fullScreen`을 켜면 바탕이 불투명(`screenBackground`)이 된다. 내용은 화면 끝에 붙는 그룹으로 나눠 넓어진 화면을 쓴다(가운데 고정 상자에 모으지 않는다). 지금 행성·필드·기지 지도. 사용자 지시 2026-12-22
- **계층은 역할·자리로 묶는다**(사용자 지시 2026-12-22) — 루트 아래 바로 요소를 늘어놓지 않는다. 루트 = `Header` + `Content`(+ `Footer`). `Content` 안은 자리별 그룹(`LeftPanel`·`Center`·`RightPanel`), 그룹 안은 역할별(`Tabs`·`Pages`·`List`). 그룹은 앵커를 늘려(stretch) 부모 크기를 따르고, 같은 줄의 반복은 LayoutGroup. 고정 좌표(앵커 한 점 + 위치)는 그룹 안의 작은 요소만. 본보기 = `PanelPlanetMap`

## 유니티 관행

- 핫패스는 `foreach` 대신 인덱스 `for`. 물리 질의는 논알로케이션 (`ContactFilter2D` + 버퍼)
- **구체 타입 `GetComponent`가 인터페이스 조회보다 빠릅니다.** 프레임마다 도는 곳에선 구체 타입으로
- **Unity 오브젝트에 `?.`(null 전파)를 쓰지 마세요.** 파괴된 오브젝트의 가짜 null을 통과시킵니다. `if (x != null)`로 쓰세요
- 기즈모·검증은 `#if UNITY_EDITOR`
- 에디터 스크립트는 `Editor/` 하위 폴더 (별도 어셈블리로 들어감)
- 인스펙터 전용 필드의 CS0649 경고는 `#pragma warning disable CS0649`로 그 블록만 끕니다
- `transform.localPosition`/`localRotation`을 연달아 쓰지 말고 `SetLocalPositionAndRotation`
- 풀링 대상은 `OnSpawn`/`OnDespawn`에서 **상태를 전부 되돌려야** 합니다 (체력, TargetType, 타이머, 이벤트 구독)

## 에디터 툴

데이터가 손으로 관리하기 힘들어지는 지점에 툴을 만듭니다. 지금 있는 것:

- `Tools > Pool Manager` — 풀 등록, `PoolType` 생성
- `Tools > Item Creator` — 아이템 SO 생성, 이름 규칙 일괄 적용
- `ItemDatabase` 인스펙터 — 프로젝트 스캔 & Id 부여, Id 대역 편집, **Id 충돌 해결**, 전체 재부여
- `Tools > Asset Highlight Settings` — 에셋 색칠 팔레트. 프로젝트 창에서 `Ctrl+/`
- `Tools > Asset Bookmarks` — 자주 여는 에셋·폴더를 탭별로 모아둔다. 창에 끌어다 놓으면 지금 탭에 등록. 검색, 순서 변경. 키는 `PlayerSettings.productGUID`
- `Tools > Item Database > Rebuild` — 프로젝트 스캔 & Id 부여. 인스펙터 버튼과 같은 일을 메뉴로도 부를 수 있게 한 것
- `Tools > Cleanup > Remove Missing Scripts` — 스크립트를 지운 뒤 남는 끊어진 컴포넌트 정리. 비활성 오브젝트까지 훑는다
- `Tools > Mecha > Part Forge` — 파츠 생성 → 설정 → 로드아웃 → Play를 한 창에서. 씬을 더럽히지 않는다
- `Agent` 인스펙터 지도 — 무엇이 어디에 붙어 있는지, 의존이 빠지지 않았는지
- `Tools > Cheats` — `[Cheat("묶음","이름")]`을 정적 메서드에 붙이면 버튼. 상태 글은 `[CheatInfo]`. 치트는 정식 API만 부른다
- 레거시 클립 (`LegacyClipTools`) — `04.Animations/UI/` 아래 새 클립 자동 Legacy, `Create > Animation (Legacy)`, 클립 우클릭 `Animation > Legacy 켜기/끄기`
- 하이어라키 장식 (`HierarchyRowDecorator`, `HierarchyActiveToggle`) — 계층선, 휠클릭 활성 토글, 컴포넌트 아이콘

`Assets/01.Scripts/Core/EditorTools/Editor/`의 것들은 데이터가 아니라 **작업 편의**를 위한 것이라 게임 코드에 아무것도 남기지 않습니다. 저장이 필요하면 EditorPrefs를 씁니다 — 에셋으로 두면 개인 취향이 git diff로 올라옵니다.

**인스펙터 버튼이 에셋을 고치면 그리는 도중에 실행하지 마세요.** 항목 수가 달라져 레이아웃이 어긋납니다. 버튼은 할 일을 필드에 적어두고, `OnInspectorGUI` 끝에서 한 번에 실행합니다 (`ItemDatabaseSOEditor._pendingAction`).

**툴이 유일한 편집 경로면 인스펙터는 읽기 전용으로 막으세요.** 양쪽에서 편집하면 Id 관리가 꼬입니다 (`PoolListSOEditor`, `ItemDatabaseSOEditor`가 그렇게 되어 있습니다).

에디터 툴에서 값을 쓸 때는 `SerializedProperty`를 쓰세요. Undo와 dirty 처리가 자동으로 됩니다. 런타임 코드에 공개 setter를 만들 필요도 없어집니다.

## 아이템 에셋 이름

`Item_{종류}_{이름}` — 종류는 SO 타입명에서 `DataSO`를 뗀 것.

```
PlayerWeaponDataSO + "Glock7"  →  Item_PlayerWeapon_Glock7
```

`Tools > Item Creator`가 자동으로 붙이고, "이름 규칙 일괄 적용"으로 기존 에셋도 맞춥니다.

**에셋 이름의 재료는 `_editorName`(에디터 식별자)입니다.** 화면에 나가는 이름이 아니므로 영문으로 짧게 씁니다. 표시명과 로컬라이즈 키는 따로입니다 — [ARCHITECTURE.md](arch/items.md#이름은-세-겹이다)를 보세요.

**화면에 문자열을 낼 때는 `Localization.Get`을 통합니다.** 아이템은 `DisplayName`/`Description`이 이미 그렇게 되어 있습니다. SO 필드를 직접 읽으면 나중에 시트를 붙여도 그 자리만 안 바뀝니다.
