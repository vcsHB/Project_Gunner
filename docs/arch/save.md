# 저장 (단계 4, 2026-12-18)

정식 저장 = 개발 스냅샷(`BaseSnapshot`, [base](base.md)) 모양 그대로 + 머리. 다른 점 = **시각 안 밂**(꺼진 동안 흐름).

| 파일 | 내용 |
|---|---|
| `GameFlow/Save/SaveSystem.cs` | 정적. `SaveFile`(version·savedMs·skippedMs·inSortie·sortieName·data). Boot(BeforeSceneLoad)·HasSave·Continue·CloseSession·SaveGarrison·SaveBeforeSortie·NewGame(→StartNew)·quitting |
| `GameFlow/Save/SaveDriver.cs` | 숨긴 DDOL(AfterSceneLoad). 주둔지 로드 1초 뒤 첫 저장 + 알림 flush, 이후 60초. "저장됨" 표시 = 자체 오버레이 캔버스(sortingOrder 500, 글꼴 = 씬 TMP 중 `HasCharacters("저장됨")`인 것 — 아무거나 빌리면 영문 글꼴이 걸려 □). 자리 = 오른쪽 위 미니맵 아래(CanvasScaler 2304×1296, (-16,-172)) — 오른쪽 아래는 기지 정보 창 출고함 버튼과 겹쳤다 |
| `GameFlow/Save/Editor/SaveMenu.cs` | `Tools/Save/새 게임 (저장 지우기)`(플레이 중이면 `NewGame`, 새 게임 구성) · `새 게임 (개발 구성)`(플레이 중, `GarrisonBootstrap.UseOnce(GarrisonLoadout_Test)` → `NewGame`) · `저장 폴더 열기` |
| `GameFlow/Save/Editor/FreshStartMenu.cs` | `Tools/처음부터 시작` = `Save` → `Save_beforeFresh`로 옮김(백업 있으면 지금 것만 지움) → `playModeStartScene`=TitleScene으로 플레이(열린 씬 안 바꿈, 끝나면 되돌림 — SessionState) · `Tools/처음부터 되돌리기` = 백업을 `Save`로(플레이 중 불가) |

## 파일

- `persistentDataPath/Save/save.json`, 직전 `save.prev.json`, 쓰기 `save.tmp` → main을 prev로 move → tmp를 main으로 move
- 읽기: main 실패(깨짐) → prev + 알림. main 없이 prev만(바꿔치기 중 꺼짐) → prev + 알림 `ui.save.prevOnly`. 둘 다 실패 → 새 게임 + 알림
- `Version` 상수(**2**, U-7 주둔지 고정 맵 — 옛 50×36 칸 좌표 무효) ≠ → **실제로 읽은 파일**(본, 본이 깨졌거나 없으면 prev)을 `save.v{n}.bak.json`으로 복사(`BackupOldVersion`), 복사 성공해야 main·prev 삭제. 복사 실패 = 아무것도 안 지움 + `s_versionBackupFailed`(WritesBlocked·Enabled false·StartNew 파일 정리 건너뜀) + 경고 알림. 새 게임 + 알림. 형식 바꾸면 올린다(변환 코드 안 둠, 개발 중 결정)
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

파일 형식 그대로(Version 1) — 개인 필드(`personal`·`hangar`·`supportPicks`·`tutorial`)는 `BaseSnapshot`에 평평하게. 나누기·합치기는 `ProfileSnapshot` 거침([net](net.md#개인-프로필--profileservice--netprofiletransport)).
- `BaseState.Capture` = 기지 칸 개체(`CollectBaseIds`) + `AppendProfile(ProfileSnapshot.Capture(profile, parked))`(겹친 개체 한 번만 — 수리 시설에 든 기체)
- `BaseState.Restore` = 개체 전부 한 번에 만들고 맵 하나 → `TakeProfile().ApplyTo(p, Remap)`(보류 `s_pendingPersonal` 그대로)
- `BaseSnapshot.TakeProfile`(깊은 복사, 개인 칸 개체만) / `PutProfile`(옛 개인 전용 개체 지움, 남은 기지 개체와 겹치는 번호는 max+1로)
- `PutProfile` — 수리 중 코어(`CollectRepairCores`)를 단 기체는 들어온 것에서 빼고 집 것을 남김. keep = 기지 칸 번호 + 집 기체 번호(개체 기록 없어도 taken). 겹치면 max+1
- 게스트 끼우기 `WriteGuestSplice`(main → prev 읽어 `PutProfile` → `Write(guest: true)` = 본 파일만 `File.Replace`, prev 안 돌림, `OnSavedEvent` 없음). prev = 참가 전 파일, 세션 내내
- 게스트 동안: `SaveGarrison` = `s_guestQueued`에 손에 든 것 담기만(호스트 사본은 받을 때 런타임에 입힘 — `QueueGuestProfile`), `SaveDriver.Update` → `FlushGuest` 3초에 한 번. `SaveBeforeSortie` = 출격 표시 끼우기. 끌 때 `HandleQuitting` = 최종본 `FlushGuest(force)`
- `EndGuestSave(mode)` — Discard(새 게임) = 리셋만. 그 밖 = 최종본(주둔지면 손에 든 것, 필드면 없음) 끼우고 `ReloadPending`. Keep(타이틀) / 끄는 중(`s_quitting`·`!isPlaying`) / 주둔지 밖 = 여기서 끝. Reload + 주둔지 = `s_reloadNext` → 다음 프레임 `FlushGuest`가 `ReloadOwnGarrison`(넷 정리 안에서 씬 안 엶)
- `ResumeAfterGuest` — 필드에서 나왔다 주둔지로: `SaveDriver` 저장 틱에서 손에 든 것(출격 결과) 끼우고 `ReloadOwnGarrison`(새 게임처럼 비우고 `TryLoad` + `ApplyPendingPersonal`, 실패 = 새 게임 구성)
- `ResetGuest`(ReloadPending·큐·플래그) = `ResetOnPlay`·`Continue`·`CloseSession`·새 게임·다시 읽기. `ClearProfile`은 지원 선택·장전·튜토리얼까지

## 터 (C-1)

Version 1 유지, 덧붙이기만. 평평한 터 필드(`buildings`·`storage`·`raid`·`droneOverride`…) = 주둔지(터 0) — 옛 저장 = 주둔지 하나. 확보 지역 = `sites[]`(`SiteSnapshot`, regionId 순 — 비춤이 글자 비교), `activeSite`(없던 저장 0). `workPausedMs`(U-2, 공사 멈춘 시각 — `BaseSnapshot` 끝 = 주둔지, `SiteSnapshot` 끝 = 지역, `RestoreSite`가 shift, 없던 저장 0 = 진행).
- `BaseSnapshot.Flat()`(평평한 필드를 같은 목록 가리키는 `SiteSnapshot`으로)·`SetFlat`·`AllSites()`(주둔지 + sites, regionId 0 중복은 거름)
- `CollectBaseIds`·`CollectRepairCores` = 모든 터
- `BaseState.Rebuild(s, shiftTime, out remap)` = 싱글턴·타이머 없이 세움(테스트 왕복). `Restore` = Rebuild → s_current → ResumeTimers. 터마다 `RestoreSite`가 그 터를 켜 둔 채 품(GetOutput 등이 켜진 터를 봄, 같은 regionId 둘째부터 무시), 끝에 **늘 주둔지**(`activeSite`는 기록만 — 확보 지역은 필드 들어갈 때 `FieldSiteHost`가 켬). `ReloadGarrison`도 beforeLoad 뒤 다시 `ActivateGarrisonSite`
- `SiteState.Pending`(확보 방어 중) 터 = 안 적음, 켜져 있으면 `activeSite` 0
- 비춤(`CaptureSyncJson`) = `Capture(.., garrisonOnly: true)` — 주둔지 + 호스트 켠 확보 지역 터 하나(C-8, [net](net.md#확보-지역-비춤-c-8)). `BaseCommand.site`는 전송만
- `BaseState.Dispose()` = 타이머 + `WorldClock.OnSuspendingEvent` 구독 풀기(교체·테스트 TearDown)

## 확보 지역 저장 — 교전 창

- `CombatWindow`(정적, `Health.OnAnyDamagedEvent` 구독, `Time.time`) — 로컬 기체가 받거나 준 피해 뒤 10초 `IsActive`·`LeftSeconds`
- `SaveSystem.CapturedSaveLosesMecha` = 확보 지역 && (창 안 || 탄 기체 없음·죽음·원격). 참이면 `SaveGarrison`이 parked 없이 `inSortie=true`·`sortieName`(코어 이름) → 켜면 기존 "출격 중 종료" 손실
- `SaveLeavingSession()` = 타이틀로·끄기(`HandleQuitting`) — 확보 지역이면 먼저 `PlayerPilot.EndRunWithoutResult(extracted)`(의뢰 `EndRun`·`EndRunBossKills`·`TakeRunLog`·`RefundUnused`·프로토타입·`DepartureCargo.Clear`). 1분 자동 저장은 판 안 닫음
- 타이틀로: 확보 지역 && 창 안 → `PanelGamePause`가 `ui.pause.inCombat` 토스트, `GoToTitle`도 거름
- 확인: 지금 save.json → Rebuild → Capture = 원본과 같은 JSON(개체 번호만 새로) · `SaveTests.OldSaveWithoutSites_IsGarrisonOnly`·`SitesRoundTrip_SameJsonAndSeparated`

## 확보 지역 상실 (C-6)

- `SaveSiteLost()` = 습격에 핵심 파괴 순간(`RaidDirector.LoseSite`). 터는 Pending이라 sites[]에서 빠짐, `regions.ruins[]` 적힘. inSortie=true·탄 기체 이름(교전 창 저장과 같은 손실). 덧붙임 필드 `RegionState.ruins`·`BuildingRecord.ruin` — Version 1 유지

## 습격 중 저장 금지

`RaidDirector.IsUnderAttack`이면 저장 안 함(시작 때 예고 직전 상태로 한 번). `raid`·`outpost`·`researchPausedMs`·`bossKills`(List<uint>, `BaseState.BossKills` — `BaseState.Bosses.cs`, 풀 때 `RecordBossKill`로 중복 거름)는 덧붙인 필드라 `Version` 1 유지 — 옛 저장은 기본값으로 읽힌다. `tutorial`(`TutorialSnapshot`, 로컬 플레이어 것, `finished` 기본 **true** → 옛 저장 = 안내 끝남)도 같음. [tutorial](tutorial.md) [defense](defense.md)
