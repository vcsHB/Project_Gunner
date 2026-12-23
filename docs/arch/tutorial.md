# 안내(튜토리얼) — 틀 9-3 · 주둔지 첫 안내 9-4 (2026-12-24)

코드: `GameFlow/Tutorial/`, 화면 `UI/GameUI/Hud/HudTutorialComms.cs`. 데이터: `Resources/Tutorial/`.

## 구성

| 것 | 메모 |
|---|---|
| `TutorialStepSO` | 단계 에셋. `_id`(저장됨, 1부터, **재사용 금지** — 순서 바꿔도 그대로) · `_lineKeys`(통신 글, 차례로) · `_objectiveKey` · `_highlight`(`TutorialTargetType`) · `_condition`(`[SerializeReference]`) |
| `TutorialSequenceSO` | `Resources/Tutorial/TutorialSequence` 하나. 순서 = 목록. `IndexOf(id)` — 0·없는 Id = 첫 non-null(경고), 단계 없음 -1. `NextIndex(i)`·`IsFirst(i)` — 빈 칸(null) 건너뜀. `OnValidate` Id 겹침 에러 |
| `TutorialCondition` | 추상 `IsMet(TutorialContext)`. **상태로 판정**(UI 클릭 금지). 새 조건 = [Serializable] 서브클래스 `TutorialCond*`(전역 이름 충돌 방지, 드로어가 접두사 떼고 보임) + 인스펙터 드롭다운 자동(`TutorialConditionDrawer`). **클래스 이름 바꾸면 에셋 끊김** → `[MovedFrom]`. SO에 붙어 있으니 필드에 판정 중 상태 금지 |
| 조건 (`TutorialCond` 접두) | `ArmWeaponEquipped{slot}`(그 팔에 `PlayerWeaponDataSO`) · `CargoHasAmmo{minCount, fitsEquipped}`(팔 무기에 맞는 탄 합) · `InField` · `Extracted`(`Progress.HasExtracted` = 안내 시작 뒤 탈출 ≥1 — 단계 순서 무관) · `AnyOf{any[]}`(중첩 SerializeReference — "이미 했으면 지나감"·시간 끝) · `Acknowledged`(마지막 글 넘김) · `StepTime{seconds}`(`ctx.StepSeconds` — Director가 일시정지·로딩 빼고 더함) · `CameraMoved{distance}`(Camera.main, 첫 판정 자리 기준) · `AssemblerOpened`(`PanelAssembly.OpenCount` > 단계 시작 때 값 — 이전 새 게임의 연 기록 안 셈, 저장 안 함) · `Boarded`(`LocalMecha != null`). 옛 이름 4개 `[MovedFrom]` |
| `TutorialContext` | `Profile` · `Mechas`(필드 = 탄 기체, 주둔지 = 씬 `Player` 전부 — 주둔지 기체는 주인 없음, 1인 기준) · 단계별: `StepStartTime`·`CameraAtStepStart`·`Acknowledged` — `BeginStep()`(Show에서) |
| `TutorialProgress` | `PlayerProfile.Tutorial`. `StepId`·`Finished`(기본 **true**)·`Disabled`·`Extractions`/`StepExtractions`(탈출 횟수 / 단계 기준점 — `SetStep`이 Id가 **바뀔 때만** 기준점 갱신. `Begin`이 둘 다 0). `HasExtracted`·`ExtractedSinceStep`. `NoteExtracted()` ← `PlayerPilot.LeaveScene`(carried) |
| `TutorialDirector` | 숨긴 DDOL(`AfterSceneLoad`, `SaveDriver` 방식). 0.25초(unscaled)마다 `Tick` — 로컬 조종권 진행만. 한 Tick에 한 단계만 넘김. 정적 `Current`·`OnStepChangedEvent`·`Skip()`·`SetDisabled()`·`Acknowledge()`·`HasUnfinished`·`IsDisabled`, 인스턴스 `IsFirstStep`·`AwaitingAcknowledge`(조건 트리에 Acknowledged). 강조 찍기(`Highlight.ClearAll(Tutorial)` → `Mark`) |
| `TutorialTargetType` | 강조 자리 enum(None 0 · Assembler 1 · CenterTower 2 · ResearchLab 3). 에셋 값 — 뒤에만 추가 |
| `TutorialMarker : HighlighterBase` | 자리에 붙임(`Building_Assembler`·`Building_CenterTower`·`Building_ResearchLab` 프리팹 자식, `PanelBuild`가 연구소 줄·그 카테고리 탭(고르지 않았을 때)에 코드로 — `SetTarget`, UI 고리는 `LayoutElement.ignoreLayout`). 키 = `HighlightKey.Of(2, target)`. 그림 = 코드 생성 둥근 사각 고리(9-slice) — 월드 SpriteRenderer(`Effect_Front`/50, `_worldRadius`) / UI면 Image(`_uiPadding`). 주황(`UIPaletteSO.accent`) 깜빡임 |
| `HudTutorialComms` | `Resources/UI/Base/HudTutorialComms`, `GarrisonUILoader`가 두 씬에서. 왼쪽 아래 560×150 (24,24), 주둔지면 +552 x(건설 창 폭 560 피함). 초상 = 아트 슬롯 `Portrait_Broker`(없으면 어두운 판). 타자 40자/초(`maxVisibleCharacters`). 클릭(Body Image → 루트 `IPointerClickHandler`)·Enter = 글 넘김, 마지막 글에서 한 번 더 = `Acknowledge`. Enter는 일시정지·**포커스된 TMP_InputField** 중만 무시(클릭한 버튼은 골라진 채 남아 막으면 안 됨). 넘길 글 없고 `AwaitingAcknowledge` 아니면 raycastTarget 끔(주둔지 클릭 통과). 건너뛰기 = `IsFirstStep`. 막지 않음(UIInputBlocker 안 씀) |

## 주둔지 첫 안내 (9-4) — 순서 = Id 4,5,6,1,7,8,2,3

| Id | 에셋 | 강조 | 조건 |
|---|---|---|---|
| 4 | `_04_Intro` | 센터타워 | Any(Acknowledged, 60초) |
| 5 | `_05_Camera` | — | Any(CameraMoved 8, 30초) |
| 6 | `_06_Assembler` | 조립기 | Any(AssemblerOpened, Boarded, 오른팔 무기, InField, Extracted) |
| 1 | `_01_RightArm` | 조립기 | Any(오른팔 무기, InField, Extracted) — 장착은 탑승 → Tab → 개인 창고에서 끌기(조립기 창은 장착 못 함) |
| 7 | `_07_Ammo` | — | Any(적재 맞는 탄 ≥100, InField, Extracted) — 시작 60. Tab → ▸ 기지 → Shift+클릭 |
| 8 | `_08_Research` | 연구소 | Any(Acknowledged, 20초, InField, Extracted) — 새 게임엔 연구소 없음 → 건설 창 시설 탭(B로 내려야 보임) |
| 2 | `_02_Sortie` | 센터타워 | Any(InField, Extracted) |
| 3 | `_03_Extract` | — | Extracted (9-5에서 손봄) |

글 키 = `tut.s<Id>.l<n>` / `.obj` — Id 기준(순서 아님). 일시정지 버튼 `ui.pause.tutOn/tutOff`.

## 흐름

- 켜짐: `GarrisonBootstrap.Start`(새 프로필·`Continued` 아님) → `_loadout.StartsTutorial`면 `Begin()`, 아니면 `Reset()`. `GarrisonLoadout_NewGame`만 true(개발 구성 false)
- 새 게임: `SaveSystem.StartNew` → `Tutorial.Reset()` → 부트스트랩이 다시 켬
- 저장: `BaseState.Capture` → `BaseSnapshot.tutorial`, `Restore`의 `Personal` → `Tutorial.Restore`. Version 1 유지(덧붙인 필드)
- 끄기/켜기: `PanelGamePause` 복제 버튼 `ButtonTutorial`(안 끝났을 때만 보임). 타이틀엔 없음 — 타이틀은 저장 안 읽음
- 끝/꺼짐 → `Show(null)` → 강조 지움·상자 숨김

## 함정

- 조건이 이미 참이면 다음 Tick(0.25초)에 넘어감 — 연속으로 참인 단계는 0.25초씩 한 번은 보인다
- `LastResult`로 탈출 판정 금지 — `PanelRunResult.OnHide`가 비운다. 탈출 횟수(`Progress.Extractions`)로
- 필드에 일찍 나가도 막히지 않게 주둔지 준비 단계(6·1·7·8·2)엔 `InField`·`Extracted` 탈출구 — 미리 출격·탈출해도 다음 판정에서 줄줄이 넘어감
- 새 강조 자리 = `TutorialTargetType` 값 추가 + 그 프리팹·UI에 `TutorialMarker`
