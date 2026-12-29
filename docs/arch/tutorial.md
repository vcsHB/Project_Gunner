# 안내(튜토리얼) — 틀 9-3 · 주둔지 첫 안내 9-4 · 첫 출격 9-5 · 세 고리·첫 습격 9-6 (2026-12-24) · 안내형 R-6 (2026-12-29)

**지금 순서(R-6)** = 4,5,6,1,7,8,**2**,9,10,11,12,13,14,15,22,**3**,16,25,**21**,23,17,18,24,**19**,20 — 굵게 = 고리의 문(시간 끝 없음: 출격 2·탈출 3·다시 출격 21·첫 습격 19). 나머지는 전부 시간 끝·"이미 했음"·다음 귀환 중 하나로 지나감(무시해도 진행)

코드: `GameFlow/Tutorial/`, 화면 `UI/GameUI/Hud/HudTutorialComms.cs`. 데이터: `Resources/Tutorial/`.

## 구성

| 것 | 메모 |
|---|---|
| `TutorialStepSO` | 단계 에셋. `_id`(저장됨, 1부터, **재사용 금지** — 순서 바꿔도 그대로) · `_lineKeys`(통신 글, 차례로) · `_objectiveKey` · `_highlight`(`TutorialTargetType`) · `_condition`(`[SerializeReference]`) · `_showWhen`(SerializeReference, null = 바로 보임. 안 맞으면 숨은 채 대기 — 상자·강조·시간 없음) · `_rewards`(`List<ItemAmount>`, 끝날 때 `StorageRoute.Store` → 토스트 `tut.reward`) · `_startsFirstRaid`(보이는 동안 주둔지면 Tick마다 `RaidDirector.CallFirstRaid()` — 멱등) |
| (단계 필드) | `_acceptContractId`(0 = 없음) — 보이면(`Publish`) `ContractService.AcceptById`. 지금 2 `_02_Sortie` → 13 첫 회수 |
| `TutorialSequenceSO` | `Resources/Tutorial/TutorialSequence` 하나. 순서 = 목록. `IndexOf(id)` — 0·없는 Id = 첫 non-null(경고), 단계 없음 -1. `NextIndex(i)`·`IsFirst(i)` — 빈 칸(null) 건너뜀. `OnValidate` Id 겹침 에러 |
| `TutorialCondition` | 추상 `IsMet(TutorialContext)`. **상태로 판정**(UI 클릭 금지). 새 조건 = [Serializable] 서브클래스 `TutorialCond*`(전역 이름 충돌 방지, 드로어가 접두사 떼고 보임) + 인스펙터 드롭다운 자동(`TutorialConditionDrawer`). **클래스 이름 바꾸면 에셋 끊김** → `[MovedFrom]`. SO에 붙어 있으니 필드에 판정 중 상태 금지 |
| 조건 (`TutorialCond` 접두) | `ArmWeaponEquipped{slot}`(그 팔에 `PlayerWeaponDataSO`) · `CargoHasAmmo{minCount, fitsEquipped}`(팔 무기에 맞는 탄 합) · `InField` · `Extracted`(`Progress.HasExtracted` = 안내 시작 뒤 탈출 ≥1 — 단계 순서 무관) · `AnyOf{any[]}`(중첩 SerializeReference — "이미 했으면 지나감"·시간 끝) · `Acknowledged`(마지막 글 넘김) · `StepTime{seconds, fieldOnly}`(`ctx.StepSeconds` — Director가 일시정지·로딩 빼고 더함. `fieldOnly` = `ctx.FieldStepSeconds`, `TutorialFieldSession.Current` 있는 동안만 — 필드 단계 9~15 켬, 죽고 주둔지에 서 있어도 안 지나감) · `CameraMoved{distance}`(Camera.main, 첫 판정 자리 기준) · `AssemblerOpened`(`PanelAssembly.OpenCount` > 단계 시작 때 값 — 이전 새 게임의 연 기록 안 셈, 저장 안 함) · `Boarded`(`LocalMecha != null`) · `AllOf{all[]}` · `Returned{extractions}`(InGarrison && Extractions ≥ n) · `MinedToStorage`(`BaseState.MinedDelivered` > 0) · `ResearchStarted`(Jobs 또는 Levels 있음) · `Fabricated`(제작소 하나라도 `!IsEmpty`) · `FirstRaidDone`(`Raid.firstRaidDone` — held 풀림만으론 X) · R-6: `BossSeen`(InField && HiveAlert Pending/Dropped > 0 — 게스트는 비춤이라 안 맞을 수 있음, 보이기 조건 전용) · `BossKilled`(`BaseState.BossKills` 또는 `PendingBossKills` 있음) · `BackFromField`(`ctx.WasInFieldThisStep` && InGarrison — 진행 단계 동안 필드에 있었음, Activate만 비움. 죽고 돌아와도 맞음) · `WorkshopUsed`(`PanelWorkshop.IsOpenNow`(단계 뜰 때 창이 이미 열림) 또는 `OpenCount` > 단계 시작 값 또는 작업장 `!IsEmpty` — 모듈 교체는 즉시라 남는 게 없어 창 열기로). 옛 이름 4개 `[MovedFrom]` |
| `TutorialContext` | `Profile` · `Mechas`(필드 = 탄 기체, 주둔지 = 씬 `Player` 전부 — 주둔지 기체는 주인 없음, 1인 기준) · 단계별: `StepSeconds`·`CameraAtStepStart`·`Acknowledged`·`AssemblerOpensAtStepStart`·`WorkshopOpensAtStepStart` — `BeginStep()`(Activate·Publish에서) |
| `TutorialProgress` | `PlayerProfile.Tutorial`. `StepId`·`Finished`(기본 **true**)·`Disabled`·`Extractions`/`StepExtractions`(탈출 횟수 / 단계 기준점 — `SetStep`이 Id가 **바뀔 때만** 기준점 갱신. `Begin`이 둘 다 0). `HasExtracted`·`ExtractedSinceStep`. `NoteExtracted()` ← `PlayerPilot.LeaveScene`(carried). `Remarks`(int 비트, `TutorialRemarkType`) — `HasRemark` / `MarkRemark` 처음이면 true — Director는 상자가 실제로 띄울 때(`Remark(line, onShown)` 콜백) 표시. 저장 `TutorialSnapshot.remarks`(덧붙인 필드, 기본 0) |
| `TutorialDirector` | 숨긴 DDOL(`AfterSceneLoad`, `SaveDriver` 방식). 0.25초(unscaled)마다 `Tick` — 로컬 조종권 진행만. 한 Tick에 한 단계만 넘김. 정적 `Current`·`OnStepChangedEvent`·`Skip()`·`SetDisabled()`·`Acknowledge()`·`HasUnfinished`·`IsDisabled`·`ReleasesRaidHold`(로컬 진행 있고 !IsActive), 인스턴스 `IsFirstStep`·`AwaitingAcknowledge`(조건 트리에 Acknowledged). 강조 찍기(`Highlight.ClearAll(Tutorial)` → `Mark`). 진행 단계 `_active` ≠ 보이는 `Step`(숨은 동안 null) — `Activate`(진행 바꿈, BeginStep 뒤 보이기 && **!IsMet**일 때만 보임) / `Publish`(보임 바뀔 때 BeginStep·강조·이벤트). **이미 끝난 단계는 안 보이고 넘김**(R-6 — 0.25초 번쩍임 없음, 로그 "끝(안 보이고)"), 그때도 `_acceptContractId`는 받음(`AcceptStepContract` — 못 받았고 활성·완료도 아니면 LogWarning). 단계 밖 한 줄: `HiveAlert.OnStepRaisedEvent`(단계 ≥1) → `HiveRaised`, `BossController.OnBossKilledEvent` → `BossKilled` — 안내 IsActive·시험 출격 아님·처음이면 `HudTutorialComms.Remark`(글 키 `tut.remark.*`, fallback) |
| `TutorialTargetType` | 강조 자리 enum(None 0 · Assembler 1 · CenterTower 2 · ResearchLab 3 · Extraction 4 · BuildAutoMiner 5 · BuildFabricator 6 · BuildWorkshop 7 — `Building_Workshop._tutorialTarget`, 시설 탭). 에셋 값 — 뒤에만 추가 |
| `TutorialMarker : HighlighterBase` | 자리에 붙임(`Building_Assembler`·`Building_CenterTower`·`Building_ResearchLab`·`World/ExtractionZone`(r 3.4) 프리팹 자식, `PanelBuild`가 `BuildingDataSO._tutorialTarget` 있는 줄(연구소 3·채굴기 5·제작소 6)에 그 값으로, 탭은 지금 단계 강조를 가진 건물이 든 분류만(고르지 않았을 때) — 코드로 — `SetTarget`, UI 고리는 `LayoutElement.ignoreLayout`). 키 = `HighlightKey.Of(2, target)`. 그림 = 코드 생성 둥근 사각 고리(9-slice, `MakeRing(thickness)`) — 월드 SpriteRenderer(`Effect_Front`/100 — 적 사거리 원 `Effect_Back` 위, 두께 10, 밝은 주황 `WorldColor`(1,.55,.1), 크기 1±0.12·알파 .8±.2 맥동 — 탈출 구역·조립기) / UI면 Image(`_uiPadding`, `UIPaletteSO.accent`, 1±0.08) |
| `HudTutorialComms` | `Resources/UI/Base/HudTutorialComms`, `GarrisonUILoader`가 두 씬에서. **PopupGroup**에 붙음(`SpawnHud(aboveWindows)` — 전체 창 위). 아이템 메뉴(`PopupItemContext.IsOpen`)·정보·나누기·파괴 화면(`PanelDeathScreen.IsShown`) 떠 있으면 `UpdateCovered` — 루트 CanvasGroup alpha 0·blocksRaycasts 끔·Enter 무시. 왼쪽 아래 560×150 (24,24), 주둔지 **건설 모드 켜졌을 때만** +352 x(`UpdatePosition`, 건설 창 폭 368 — U-2) — 탑승 HUD(아래 가운데 x 902~1402)와 안 겹침. 19단계(`StartsFirstRaid`) 자동 넘김: 습격 Warning→글 1, Active→글 2 — 지금 글 다 찍히고 4초(`_autoAdvanceHold`) 뒤. 초상 = 아트 슬롯 `Portrait_Broker`(없으면 초상 끄고 같은 부모의 이름·글·목표 offsetMin.x를 초상 폭+8만큼 왼쪽으로, `HidePortrait`). **중개인 한 줄** `Remark(line, onShown)`(static, 로컬 화면 상태. onShown = BeginRemark 때 한 번, 덮이면 안 불림) — 단계 글보다 앞, 목표·건너뛰기 숨김, 다 찍히고 `_remarkHold` 10초 또는 클릭·Enter 한 번 → `EndRemark`(단계 처음부터 다시). 덮인 동안(결과 화면) 타자·시간 멈춤. 지금 쓰는 곳: 귀환 요약(`PanelRunResult.BrokerLine`)·안내 단계 밖 한 줄(`TutorialDirector.TryRemark`, R-6). 글은 타자 40자/초(`maxVisibleCharacters`). 클릭(Body Image → 루트 `IPointerClickHandler`)·Enter = 글 넘김, 마지막 글에서 한 번 더 = `Acknowledge`. Enter는 일시정지·**골라진 Selectable(interactable)이 있으면** 무시 — 클릭한 버튼이 골라진 채 남아 Enter = 그 버튼 Submit(출격·탑승 재클릭)이라 겹침 방지. 통신 상자 자신이 골라졌으면 Submit이 넘김. 넘길 글 없고 `AwaitingAcknowledge` 아니면 raycastTarget 끔(주둔지 클릭 통과). 건너뛰기 = `IsFirstStep`. 막지 않음(UIInputBlocker 안 씀) |

## 주둔지 첫 안내 (9-4) — 순서 = Id 4,5,6,1,7,8,2,3

| Id | 에셋 | 강조 | 조건 |
|---|---|---|---|
| 4 | `_04_Intro` | 센터타워 | Any(Acknowledged, 60초) |
| 5 | `_05_Camera` | — | Any(CameraMoved 8, 30초) |
| 6 | `_06_Assembler` | 조립기 | Any(AssemblerOpened, Boarded, 오른팔 무기, InField, Extracted, 45초) |
| 1 | `_01_RightArm` | 조립기 | Any(오른팔 무기, InField, Extracted, 45초) — 장착은 탑승 → Tab(창고는 개인 먼저, 런 동안 마지막 탭 기억) → 무기 우클릭 '장착' 또는 끌기(조립기 창은 장착 못 함) |
| 7 | `_07_Ammo` | — | Any(적재 맞는 탄 ≥100, InField, Extracted, 45초) — 시작 60. Tab → ▸ 기지 → Shift+클릭 |
| 8 | `_08_Research` | 연구소 | Any(Acknowledged, 20초, InField, Extracted) — 새 게임엔 연구소 없음 → 건설 창 시설 탭(B로 내려야 보임) |
| 2 | `_02_Sortie` | 센터타워 | Any(InField, Extracted) |
| 3 | `_03_Extract` | 탈출 지점(4) | Extracted — 글 3줄(l1 R-6: "초록 화살표 = 탈출"·부서지면 잃음·8초 버티기) |

글 키 = `tut.s<Id>.l<n>` / `.obj` — Id 기준(순서 아님). 일시정지 버튼 `ui.pause.tutOn/tutOff`.

## 첫 출격 (9-5) — 순서 = 4,5,6,1,7,8,2,**9,10,11,12,13,14,15**,3

| Id | 에셋 | 조건 |
|---|---|---|
| 9 | `_09_Move` | Any(FieldMoved 10, 25초) |
| 10 | `_10_Shoot` | Any(FieldFired — 양팔 발사 또는 적 명중, 40초) |
| 11 | `_11_Dash` | Any(FieldDashed, 30초) |
| 12 | `_12_Drones` | Any(TrainingDronesCleared, 180초) |
| 13 | `_13_PartBreak` | Any(TrainingPartBroken, 180초) |
| 14 | `_14_Escort` | Any(TrainingEscortDead, 180초) |
| 15 | `_15_Loot` | Any(FieldLootGained, 90초) |

- 조건 베이스 `TutorialCondFieldSessionBase` — 필드: 세션 없음 = 참(막힘 방지), 있으면 세션 값 / 주둔지: `HasExtracted`(탈출했으면 줄줄이 지나감, 아니면 재출격까지 그 글 유지)
- `TutorialFieldSession` — 숨긴 GO, 정적 `Current`·`Ensure()`. Director Tick이 `InField && !HasExtracted && Current == null`이면 만듦(필드 씬과 함께 사라짐). 한 판 값: `Moved`(5 넘는 한 프레임 이동 = 순간이동, 안 셈) · `FiredLeft/Right`(`PlayerRangedWeapon.OnFiredEvent`, 손 바뀜·기체 바뀜에 다시 구독) · `HitEnemy`(`Health.OnAnyDamagedEvent`, Owner가 Enemy) · `Dashes`(`PlayerMoveController.OnDashEvent`) · `DronesCleared`·`EscortPartBroken`(`MechaPartHealth.OnPartDestroyedEvent`)·`EscortDead`(=부위도 참) · `LootGained`(Id별 적재 최저치보다 늘면, 0.2초 폴링 — 버리고 다시 주워도 셈. 기준은 Bind·새 판 뒤 2프레임 지나서 — 기록 입히기·적재 복원 뒤, 시작 적재 안 셈. 키 목록 재사용 리스트)
- 훈련 무리: 드론 `Item_Unit_DroneGun`(9004) ×2(피해 -50%, **사격 단계 10부터** 뜸 — 이동 9 중엔 안 싸움) → 다 잡거나 12 지나면 1.5초 뒤 호위 `Item_Unit_Elite`(9011, 체력 -30%·피해 -50%, 양팔 부위 75% 깎아 둠). 단계가 12/14를 지났으면 그 무리 안 띄움. modifier origin = 정적 object
- 자리 `Spot()`(한 판에 한 번 굴려 `_spot`에 둠): **기체가 필드에 들어온 직후** 맵 적 잠재움(`SetMapHold`)이 처음 부를 때 굴림 — 10단계(드론 등장) 때가 아님. `GameRandom.World`로 출발점 9~12칸 24번, 벽·낭떠러지·시야 막힘 제외(`IsOpenSpot`), 맵 적 자리(`Data` sites)에서 가장 먼 것. 다 막히면 8방향 9→3칸 열린 곳, 없으면 출발점. `EnemyManager.SpawnAt`
- 피해 -50%: `AgentStatus.Damage` Percent modifier → `Enemy.WeaponDamageScale`(비율 합만)을 UnitWeapon·조립 적 PlayerRangedWeapon 둘 다 곱함. 드론 4 → 2, 호위(Elite, Scatter) 10 → 5 확인
- TODO 멀티: `GameRandom.World`를 필드 월드 흐름과 같이 씀(훈련 자리 굴림이 월드 시드 순서를 밀어냄) — 멀티 때 별도 스트림 검토
- 보충 = **쏜 만큼까지만**(P-2 리뷰): `WeaponAmmoController.OnAnyAmmoSpentEvent`(정적, `TryConsumeForShot`이 뺀 뒤 (InventoryController, id, cost)) → 내 기체 것만 `_ammoSpent[id]` 누적(시작 양 잡힌 뒤부터), 보충 = `min(시작−지금, spent)` 후 spent 차감, `ResetCargoFloor`가 비움. 버리기·잔해 상자에 넣었다 빼기 복제 막음 — 버리기 막음(`BlocksDiscard`)은 지움
- 탄 보충(다듬기 P-1): 훈련 중(~15단계) 0.5초 폴링 — 시작 적재(2프레임 뒤)의 탄 Id별 양 기억, `min(60, 시작)` 아래면 시작 양까지(쏜 만큼 한도) `Inventory.Add`. `_cargoFloor`도 올림(LootGained 오판 X). `AmmoToppedUp` 합계. `ResetCargoFloor`가 두 폴링 시각도 0 — 탄 시작 양·적재 기준이 같은 프레임(2프레임 뒤)에 잡힘. 잠재움은 스포너를 찾은 뒤에만 `_holding` 세움(못 찾으면 다음 프레임 재시도)
- 맵 적 잠재움(다듬기 P-1): ~15단계 동안 `FieldEnemySpawner.SetHold(Spot(), 60)` → 원 안 자리 안 나옴·나온 무리 끔. 탈출 단계 3·안내 끔·세션 파괴 → `ReleaseHold`. 30은 못 미침(자리가 맵 자리에서 가장 먼 곳 — 가장 가까운 자리 ~47). 훈련조는 맵 자리 아님 — 무관
- 죽고 귀환(탈출 아님) → 다음 출격에 Director가 다시 만듦 — 지난 단계 무리는 안 띄움. 탈출하면 `HasExtracted` → 다시 안 만듦
- 9단계 첫 글 `tut.s9.l0` = 탈출·화살표 색 설명(R-1, 탈출 설명을 앞으로)
- 글 키 `tut.s9..s15.l<n>` / `.obj`. 열·과열, HUD 대시 칸, E 줍기, 미니맵 언급. 목표 줄 접두사 `> `(▸는 MonaS10에 없음)

## 세 고리 · 첫 습격 (9-6) — 순서 = …,3,**16,21,17,18,19,20**

| Id | 에셋 | 보이기 | 강조 | 조건 | 보상(기지 창고) |
|---|---|---|---|---|---|
| 16 | `_16_Mining` | Returned 1 | 채굴기 5 | Any(MinedToStorage, Returned 2) | 구리 60·납 30·회로 16·강철 10·무기 잔해 T1 ×2 |
| 21 | `_21_SortieAgain` | — | 센터타워 2 | Any(InField, Returned 2) — "다시 출격해 보자" 다리(다듬기 P-1) | — |
| 17 | `_17_Research` | Returned 2 | 연구소 3 | Any(ResearchStarted, Returned 3) | 구리 60·납 40 |
| 18 | `_18_Fabricate` | Returned 3 | 제작소 6 | Any(Fabricated, Returned 4) | 구리 80·납 40·강철 20(R-6 — 작업장 몫) |
| 19 | `_19_FirstRaid` | — | 센터타워 | FirstRaidDone — `_startsFirstRaid` | — |
| 20 | `_20_Debrief` | — | — | Any(Acknowledged, 30초) → 안내 끝 | — |

- Returned = 안내 시작 뒤 탈출 횟수(`Progress.Extractions`). 단계마다 "다음 귀환"이 막힘 방지 — 안 해도 한 번 더 다녀오면 지나감. 이미 지어 두었으면 귀환 즉시 판정 → 보상
- 16 보상 회로 16·강철 10·무기 잔해 T1 ×2 = 연구소(구리 80·납 40·회로 10) + 무기 계열 뿌리 기술 하나(강철 10·회로 6·잔해 ×2)(다듬기 P-2). 새 게임 구리 60·납 30 + 보상으로 채굴기(30/15)+벨트, 연구소, 제작소(60/40) 순으로 대략 닿음(필드 줍기 포함)
- `MinedDelivered` = `BaseState` 런타임 카운터(저장 X). `SettleBelt`가 `Miners.ContainsKey(line.sourceId)` 줄에서 `Deposit` 직전에 더함 — Deposit은 늘 창고(`StorageRoute.Store`)
- 첫 습격 = `RaidDirector` 쪽(defense.md "정해진 첫 습격"). 지든 이기든 `firstRaidDone = true` → 20 → 끝. 안내 껐다 켜서 held 풀려도 19 도달 시 `CallFirstRaid`가 다시 세움(9-6 전 저장도). 건설 창 열린 채 단계 바뀌면 `PanelBuild`가 `OnStepChangedEvent`로 탭·줄 고리 다시 그림
- 글 키 `tut.s16..s20.l<n>`/`.obj`, `tut.reward`("중개인 지원: {0}", 항목 "이름 ×n")

## 안내형 R-6 (2026-12-29) — 더한 단계

| Id | 에셋 | 자리 | 보이기 | 강조 | 조건 | 비고 |
|---|---|---|---|---|---|---|
| 22 | `_22_Contract` | 15 뒤(첫 필드) | — | — | Any(Acknowledged, 45초, Extracted) | 훈련 끝(`IsTraining` = 15 이하) → 하이브 시계 돈다·노란 화살표 = 의뢰 |
| 25 | `_25_Contracts` | 16 뒤 | — | 센터타워 | Any(Acknowledged, 30초, InField, Returned 2) | 행성 지도에서 의뢰 더 |
| 23 | `_23_Boss` | 21 뒤(둘째 필드) | Any(BossSeen, Returned 2, BackFromField) | — | Any(BossKilled, 100초, Returned 2, BackFromField) | 보스 예고에 뜸. 못 보고 귀환·파괴되면 안 보이고 지나감 |
| 24 | `_24_Workshop` | 18 뒤 | — | 작업장 7 | Any(WorkshopUsed, Returned 5, 50초) | 모듈·개량. 18 보상 구리 80·납 40·강철 20(작업장 1레벨 값) |

- 단계 밖 한 줄(`TutorialRemarkType`, 비트 = 저장, 재사용 금지): HiveRaised 0 · BossKilled 1
- 강제 = 조건에 시간 끝이 없는 것만: 2(InField)·3(Extracted)·21(InField/Returned 2)·19(FirstRaidDone)

## 흐름

- 켜짐: `GarrisonBootstrap.Start`(새 프로필·`Continued` 아님) → `_loadout.StartsTutorial`면 `Begin()`, 아니면 `Reset()`. 같은 자리에서 `Raid.held = StartsTutorial`·`scripted = false`. `GarrisonLoadout_NewGame`만 true(개발 구성 false)
- 새 게임: `SaveSystem.StartNew` → `Tutorial.Reset()` → 부트스트랩이 다시 켬
- 저장: `BaseState.Capture` → `BaseSnapshot.tutorial`, `Restore`의 `Personal` → `Tutorial.Restore`. Version 1 유지(덧붙인 필드)
- 끄기/켜기: `PanelGamePause` 복제 버튼 `ButtonTutorial`(안 끝났을 때만 보임). 타이틀엔 없음 — 타이틀은 저장 안 읽음
- 끝/꺼짐 → `Activate(null)` → 강조 지움·상자 숨김

## 함정

- 조건이 이미 참이면 안 보이고 넘어감(R-6, Tick당 한 단계) — 앞 단계의 `Acknowledged`·시간이 다음 단계를 끝내지 않게 `Activate`가 판정 전에 `BeginStep`
- `LastResult`로 탈출 판정 금지 — `PanelRunResult.OnHide`가 비운다. 탈출 횟수(`Progress.Extractions`)로
- 필드에 일찍 나가도 막히지 않게 주둔지 준비 단계(6·1·7·8·2)엔 `InField`·`Extracted` 탈출구 — 미리 출격·탈출해도 다음 판정에서 줄줄이 넘어감
- 새 강조 자리 = `TutorialTargetType` 값 추가 + 그 프리팹·UI에 `TutorialMarker`
