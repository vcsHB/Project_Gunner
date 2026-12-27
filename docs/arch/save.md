# 저장 (단계 4, 2026-12-18)

정식 저장 = 개발 스냅샷(`BaseSnapshot`, [base](base.md)) 모양 그대로 + 머리. 다른 점 = **시각 안 밂**(꺼진 동안 흐름).

| 파일 | 내용 |
|---|---|
| `GameFlow/Save/SaveSystem.cs` | 정적. `SaveFile`(version·savedMs·skippedMs·inSortie·sortieName·data). Boot(BeforeSceneLoad)·HasSave·Continue·CloseSession·SaveGarrison·SaveBeforeSortie·NewGame(→StartNew)·quitting |
| `GameFlow/Save/SaveDriver.cs` | 숨긴 DDOL(AfterSceneLoad). 주둔지 로드 1초 뒤 첫 저장 + 알림 flush, 이후 60초. "저장됨" 표시 = 자체 오버레이 캔버스(sortingOrder 500, 글꼴 = 씬 TMP 중 `HasCharacters("저장됨")`인 것 — 아무거나 빌리면 영문 글꼴이 걸려 □). 자리 = 오른쪽 위 미니맵 아래(CanvasScaler 2304×1296, (-16,-172)) — 오른쪽 아래는 기지 정보 창 출고함 버튼과 겹쳤다 |
| `GameFlow/Save/Editor/SaveMenu.cs` | `Tools/Save/새 게임 (저장 지우기)`(플레이 중이면 `NewGame`, 새 게임 구성) · `새 게임 (개발 구성)`(플레이 중, `GarrisonBootstrap.UseOnce(GarrisonLoadout_Test)` → `NewGame`) · `저장 폴더 열기` |

## 파일

- `persistentDataPath/Save/save.json`, 직전 `save.prev.json`, 쓰기 `save.tmp` → main을 prev로 move → tmp를 main으로 move
- 읽기: main 실패(깨짐) → prev + 알림. main 없이 prev만(바꿔치기 중 꺼짐) → prev + 알림 `ui.save.prevOnly`. 둘 다 실패 → 새 게임 + 알림
- `Version` 상수(1) ≠ → main을 `save.v{n}.bak.json`으로 복사, main·prev 삭제, 새 게임 + 알림. 형식 바꾸면 올린다(변환 코드 안 둠, 개발 중 결정)
- JSON `JsonUtility`. 개발 스냅샷은 `DevSaves/slot{n}.json` 따로(시각 밂)

## 켤 때

- `Enabled` = 첫 씬이 타이틀 또는 주둔지. 아니면(에디터 필드 시험) 이 실행은 읽지도 쓰지도 않음 → 필드 시험 상태가 저장을 못 덮음. `NewGame`이 켬. `Continue`도 무조건 켬 — 타이틀에서만 불리고 타이틀 실행은 이미 켜져 있어 같은 값(의도)
- 읽기(`TryLoad`) = 첫 씬이 주둔지면 Boot에서 바로(에디터 직접 플레이). 타이틀이면 **이어 하기 때**(`Continue`: CloseSession → TryLoad → `SceneFlow.EnterGarrison`, 읽기 실패면 `StartNew` — 알림 유지)
- `HasSave` = main 또는 prev 있음(타이틀 이어 하기 버튼). 새 게임이 둘 다 치우므로 prev만 = 쓰다 꺼짐뿐
- `WorldClock.RestoreSkip(skippedMs)` → `BaseState.Restore(data, null, shiftTime: false)` → 개인 것(창고·격납고)은 `s_pendingPersonal`에 → `PlayerPilot.Awake`(로컬, 처음)에서 `BaseState.ApplyPendingPersonal` → `GarrisonZone.Start`가 격납고 세움
- `Continued` = true → `GarrisonBootstrap` 건너뜀
- 알림(모았다가 첫 저장 때 토스트): 자리 비움 ≥1분, `inSortie`면 "출격 중 종료 — {코어 이름} 손실"

## 쓸 때

| 언제 | 코드 |
|---|---|
| 출격 직전 | `SceneFlow.Go`에서 `LeaveAll` 뒤(`startsRun`) → `SaveBeforeSortie` — `ParkMechas`가 격납고에 적은 뒤, 출격 기체는 `Profile.Sortie`라 안 담김. `inSortie` = Sortie 있음 |
| 주둔지 1초 뒤·60초마다 | `SaveGarrison` — 채굴기·벨트 정산 + 씬 `Player` 전부(탄 것 포함)를 parked로. 주둔지에서 `Hangar`는 비어 있음(씬에 섬) |
| 끌 때 | `Application.quitting` → 주둔지·로딩 아님이면 `SaveGarrison`. 필드면 안 씀 |

필드에서 끄면 = 출격 직전 저장이 남음 → 그 기체 없음(파괴 처리). 귀환·파괴 후 주둔지 1초 뒤 저장이 `inSortie` 끔.

## 새 게임

일시정지 `OnClickNewGame` — 두 번 누르기(3초). 버튼 = `_buttonNewGame`, 비면 `OnClickQuit` 버튼 복제(LocalizedText 제거 → 글은 `Localization.OnChangedEvent`로 `RefreshLabels`, 레이아웃 없으면 새 복제가 종료 바로 위·먼저 만든 복제는 한 칸씩 위 = 레이아웃과 같은 순서). `NewGame`: 읽히는 것 중 최신(main → 없으면 prev)을 `save.discarded.json`으로(켤 때 안 읽음, 손 복구용), 나머지 삭제. 둘 다 깨졌으면 있던 discarded를 덮지 않음. main은 맨 끝에 옮김/삭제 — 사이에 꺼지면 지난 판 이어 하기. (main→prev로 옮기면 첫 저장 전에 꺼질 때 버린 판이 돌아온다.) 그 뒤 `ReloadGarrison`(LeaveAll 뒤) → `BaseState.ResetForNewGame`(새 시드) + 프로필 비움 + `ItemInstanceRegistry.Clear` + `GarrisonBootstrap.AllowAgain` + Enabled=true·Continued=false. `NewGame` = 알림 비움 + `StartNew`(타이틀 새 게임·일시정지 새 게임 공통). 시작 구성 = [base](base.md#주둔지-시작-구성--garrisonloadoutso--garrisonbootstrap)

## 타이틀로

`SceneFlow.GoToTitle`(일시정지 "타이틀로", 주둔지만 · 습격 중엔 감춤 — `SaveGarrison`이 습격 중 안 쓰므로) — `SaveGarrison` → DDOL `PlayerPilot` 전부 Destroy → `CloseSession`(`BaseState.ResetForNewGame` + 레지스트리 비움 + Continued=false) → TitleScene. 이어 하기가 파일에서 새로 읽는다(처음 켠 것과 같은 길).

## 담지 않는 것

`LastResult`(못 본 결과 화면 버림)·`DepartureCargo`·`Sortie`·개체 번호 카운터(불러올 때 새로 매김). 언어 = `Localization`의 PlayerPrefs `language`(BeforeSceneLoad에서 읽음).

확인(2026-12-18, 플레이): 이어 하기(건물·창고·공사 중) · 끌 때 저장 · 출격 → 저장 inSortie·격납고 0 → 필드에서 끔 → 켜면 기체 0 · 새 게임 두 번 → 시작 구성(건물 3·기체 1) · 새 게임 버튼 = 종료 버튼 복제(레이아웃 그룹 안, 계속하기와 종료 사이)

## 개인 프로필 나누기 (D-2)

파일 형식 그대로(Version 1) — 개인 필드(`personal`·`hangar`·`supportPicks`·`tutorial`)는 `BaseSnapshot`에 평평하게. 나누기·합치기는 `ProfileSnapshot` 거침([net](net.md#개인-프로필--profileservice--netprofiletransport-d-2)).
- `BaseState.Capture` = 기지 칸 개체(`CollectBaseIds`) + `AppendProfile(ProfileSnapshot.Capture(profile, parked))`(겹친 개체 한 번만 — 수리 시설에 든 기체)
- `BaseState.Restore` = 개체 전부 한 번에 만들고 맵 하나 → `TakeProfile().ApplyTo(p, Remap)`(보류 `s_pendingPersonal` 그대로)
- `BaseSnapshot.TakeProfile`(깊은 복사, 개인 칸 개체만) / `PutProfile`(옛 개인 전용 개체 지움, 남은 기지 개체와 겹치는 번호는 max+1로)
- 게스트: `WriteGuestProfile`(main→prev 읽어 `PutProfile` → `Write`). 게스트 동안 `SaveGarrison`·`SaveBeforeSortie`·끌 때 저장 안 씀(`WritesBlocked`)
- `ReloadFromSave` — 게스트를 끝냈고 호스트가 바꿨으면. 주둔지·로딩 아님이면 바로 `ReloadGarrison`(새 게임처럼 비우고 `TryLoad` + `ApplyPendingPersonal`, 실패 = 새 게임 구성), 아니면 `ReloadPending` → `SaveDriver.Update`가 주둔지에서 처리. 대기 중엔 저장 안 씀

## 습격 중 저장 금지

`RaidDirector.IsUnderAttack`이면 저장 안 함(시작 때 예고 직전 상태로 한 번). `raid`·`outpost`·`researchPausedMs`·`bossKills`(List<uint>, `BaseState.BossKills` — `BaseState.Bosses.cs`, 풀 때 `RecordBossKill`로 중복 거름)는 덧붙인 필드라 `Version` 1 유지 — 옛 저장은 기본값으로 읽힌다. `tutorial`(`TutorialSnapshot`, 로컬 플레이어 것, `finished` 기본 **true** → 옛 저장 = 안내 끝남)도 같음. [tutorial](tutorial.md) [defense](defense.md)
