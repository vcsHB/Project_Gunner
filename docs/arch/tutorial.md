# 안내(튜토리얼) — 틀 (2026-12-24, 9-3)

코드: `GameFlow/Tutorial/`, 화면 `UI/GameUI/Hud/HudTutorialComms.cs`. 데이터: `Resources/Tutorial/`.

## 구성

| 것 | 메모 |
|---|---|
| `TutorialStepSO` | 단계 에셋. `_id`(저장됨, 1부터, **재사용 금지** — 순서 바꿔도 그대로) · `_lineKeys`(통신 글, 차례로) · `_objectiveKey` · `_highlight`(`TutorialTargetType`) · `_condition`(`[SerializeReference]`) |
| `TutorialSequenceSO` | `Resources/Tutorial/TutorialSequence` 하나. 순서 = 목록. `IndexOf(id)` — 0·없는 Id = 처음(경고). `OnValidate` Id 겹침 에러 |
| `TutorialCondition` | 추상 `IsMet(TutorialContext)`. **상태로 판정**(UI 클릭 금지). 새 조건 = [Serializable] 서브클래스 하나 + 인스펙터 드롭다운 자동(`TutorialConditionDrawer`). **클래스 이름 바꾸면 에셋 끊김** → `[MovedFrom]`. SO에 붙어 있으니 필드에 판정 중 상태 금지 |
| 조건 4 | `ArmWeaponEquipped{slot}`(그 팔에 `PlayerWeaponDataSO`) · `CargoHasAmmo{minCount, fitsEquipped}`(팔 무기에 맞는 탄 합) · `InField` · `Extracted`(단계 시작 뒤 새 `LastResult`가 탈출) |
| `TutorialContext` | `Profile` · `Mechas`(필드 = 탄 기체, 주둔지 = 씬 `Player` 전부 — 주둔지 기체는 주인 없음, 1인 기준) · `ResultAtStepStart` |
| `TutorialProgress` | `PlayerProfile.Tutorial`. `StepId`·`Finished`(기본 **true**)·`Disabled`. `Begin`/`SetStep`/`Finish`/`SetDisabled`/`Reset` → `OnChangedEvent` |
| `TutorialDirector` | 숨긴 DDOL(`AfterSceneLoad`, `SaveDriver` 방식). 0.25초(unscaled)마다 `Tick` — 로컬 조종권 진행만. 한 Tick에 한 단계만 넘김. 정적 `Current`·`OnStepChangedEvent`·`Skip()`·`SetDisabled()`·`HasUnfinished`·`IsDisabled`. 강조 찍기(`Highlight.ClearAll(Tutorial)` → `Mark`) |
| `TutorialTargetType` | 강조 자리 enum(None 0 · Assembler 1 · CenterTower 2). 에셋 값 — 뒤에만 추가 |
| `TutorialMarker : HighlighterBase` | 자리에 붙임(`Building_Assembler`·`Building_CenterTower` 프리팹 자식). 키 = `HighlightKey.Of(2, target)`. 그림 = 코드 생성 둥근 사각 고리(9-slice) — 월드 SpriteRenderer(`Effect_Front`/50, `_worldRadius`) / UI면 Image(`_uiPadding`). 주황(`UIPaletteSO.accent`) 깜빡임 |
| `HudTutorialComms` | `Resources/UI/Base/HudTutorialComms`, `GarrisonUILoader`가 두 씬에서. 왼쪽 아래 560×150 (24,24), 주둔지면 +552 x(건설 창 폭 560 피함). 초상 = 아트 슬롯 `Portrait_Broker`(없으면 어두운 판). 타자 40자/초(`maxVisibleCharacters`). 클릭(Body Image → 루트 `IPointerClickHandler`)·Enter = 글만 넘김. 건너뛰기 = `StepIndex == 0`일 때만. 막지 않음(UIInputBlocker 안 씀) |

## 흐름

- 켜짐: `GarrisonBootstrap.Start`(새 프로필·`Continued` 아님) → `_loadout.StartsTutorial`면 `Begin()`, 아니면 `Reset()`. `GarrisonLoadout_NewGame`만 true(개발 구성 false)
- 새 게임: `SaveSystem.StartNew` → `Tutorial.Reset()` → 부트스트랩이 다시 켬
- 저장: `BaseState.Capture` → `BaseSnapshot.tutorial`, `Restore`의 `Personal` → `Tutorial.Restore`. Version 1 유지(덧붙인 필드)
- 끄기/켜기: `PanelGamePause` 복제 버튼 `ButtonTutorial`(안 끝났을 때만 보임). 타이틀엔 없음 — 타이틀은 저장 안 읽음
- 끝/꺼짐 → `Show(null)` → 강조 지움·상자 숨김

## 함정

- 조건이 이미 참이면 다음 Tick(0.25초)에 넘어감 — 연속으로 참인 단계는 0.25초씩 한 번은 보인다
- `Extracted`는 결과 창이 닫히기 전(`LastResult` 살아 있음)에 판정돼야 함 — 결과 창이 열린 동안 Tick이 돈다(unscaled)
- 새 강조 자리 = `TutorialTargetType` 값 추가 + 그 프리팹·UI에 `TutorialMarker`
