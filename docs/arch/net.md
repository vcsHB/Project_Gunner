# 멀티 — 세션(`NetSession`) · 개인 프로필 · 주둔지 비춤 · 기지 명령 · 기체 · 적·월드 · 디버그 판

[아키텍처 목차](../ARCHITECTURE.md)로 돌아가기. 구현 현황은 [STATUS.md](../STATUS.md)에 있습니다. 규칙은 [RULES 멀티플레이](../RULES.md#멀티플레이-대비).

## 패키지

| | 버전 | 쓰임 |
|---|---|---|
| `com.unity.netcode.gameobjects` | 2.14.0 | NGO |
| `com.unity.services.multiplayer` | 2.6.0 | UGS Core·Authentication·Relay(`Unity.Services.Relay` 네임스페이스가 여기 들어 있음) |
| `com.unity.multiplayer.playmode` | 2.0.2 | 같은 PC 창 둘 — `Window > Multiplayer > Multiplayer Play Mode` |

- `Packages/`는 .gitignore(`**/[Pp]ackages/*`) — manifest가 저장소에 없다. 다른 PC는 패키지 직접 설치
- NGO가 만든 `Assets/DefaultNetworkPrefabs.asset`(빈 목록), MPPM `ProjectSettings/VirtualProjectsConfig.json`은 커밋
- 클라우드 프로젝트 = `Application.cloudProjectId`(연결돼 있음, 2026-12-27 확인)

## `NetSession` — `GameFlow/Net/NetSession.cs`

정적 클래스. 세션은 프로세스당 하나. 플레이어별 상태 없음.

| | |
|---|---|
| 상태 `NetSessionState` | `Offline`·`Connecting`·`Host`·`Client` (저장 안 함, enum 값 재사용 금지 규칙만) |
| `HostAsync()` | 로그인 → `CreateAllocationAsync(MaxPlayers-1)` → `GetJoinCodeAsync` → NM 만들기 → `SetRelayServerData(dtls)` → `StartHost` → `JoinCode` |
| `JoinAsync(code)` | 대문자·trim → `JoinAllocationAsync` → `StartClient`. `Client`는 로컬 `OnClientConnectedCallback`에서 |
| `Leave()` | 시도 번호 올림 → `nm.Shutdown()` → `Offline`. NM Destroy는 `OnServerStopped`/`OnClientStopped`에서(끊김 사유가 상대에게 갈 틈). 시작 못 한 NM은 바로 Destroy |
| 끊김 | 클라 자신 끊김(호스트 나감 등) → `Offline` + "연결 끊김 (DisconnectReason)". 우리가 안 멈췄는데 NM이 멈춤(`OnServerStopped`/`OnClientStopped`) → 같은 처리, `OnTransportFailure` → "전송 실패" |
| 이벤트 | `OnStateChangedEvent` — 상태·문구·인원(호스트에서 접속/끊김) |
| `Status` | 마지막 문구(로컬라이즈 키 `net.status.*`). 실패 = 예외를 문구로(`Describe`) + `LogWarning`, 던지지 않음 |
| `PlayerCount` | 호스트만 실제 값, 클라 −1(모름) |

- **혼자 하기 = NM 없음.** NM은 `CreateManager`에서 런타임 `AddComponent`(UnityTransport + NetworkManager, DDOL). 씬에 NM 두지 않는다. 게임 고리는 `NetSession`을 모른다
- 로그인: `cloudProjectId` 비면 즉시 "클라우드 프로젝트 연결 필요". `UnityServices.InitializeAsync` → `SignInAnonymouslyAsync`
- MPPM 가상 플레이어는 로그인 캐시를 같이 써서 같은 플레이어 Id가 된다 → `CurrentPlayer.IsMainEditor` 아니면 프로필 `vp<dataPath FNV-1a>`(`string.GetHashCode`는 실행마다 다를 수 있음). 빌드·주 에디터 = 기본 프로필
- **시도 번호 `s_attempt`** — 호스트·참가·끊기·예기치 않은 멈춤·`Application.quitting`(에디터 = 플레이 멈춤)마다 +1. 각 await 뒤·catch에서 자기 번호 + `Application.isPlaying` 아니면 아무것도 안 함 → 끊고 다시 시작해도 옛 이어짐이 새 세션을 죽이거나 편집 모드에 NM을 만들지 않는다(값 확인 ✅: 호스트→끊기→호스트 = NM 1개, 호스트 중 플레이 멈춤 = 편집 모드 NM 0)
- UGS 초기화·익명 로그인은 진행 중 Task를 다시 씀(겹쳐 부르기 금지)
- **`EnableSceneManagement = false`** — 씬은 각자 `SceneFlow`. 같이 출격도 NGO 씬 관리 없이 판 자리(Place)로 맞춤
- `InvalidRequest` → "코드 틀림" 문구는 참가 때만
- `ResetStatics`(SubsystemRegistration) — 도메인 리로드 꺼도 남지 않게
- 승인 콜백 없음 — 인원 상한은 Relay 할당(연결 3)이 막는다

## 디버그 판 — `HudNetDebug`

- `Resources/UI/Base/HudNetDebug` — `GarrisonUILoader.Start` 주둔지에서 `SpawnHud(.., aboveWindows)`, `#if UNITY_EDITOR || DEVELOPMENT_BUILD`
- 처음 숨김, **F8** 토글. 왼쪽 위(20,−160) 300폭. 제목·상태 줄·코드 줄(코드 + 복사 = `systemCopyBuffer`, 호스트일 때만)·코드 입력 + 참가·호스트 + 끊기
- 입력칸 선택 중 `UIInputBlocker.Push`
- 프리팹은 `execute_code`로 생성(TMP `MonaS10 SDF`, `TMP_DefaultControls.CreateInputField`). 꾸밈 없음(개발용)

## 전송 — `NetChannel`

- `Net/NetChannel.cs` — 이름 메시지 하나 = JSON 조각 전송. 조각 = kind byte·ushort index·ushort total·int len + UTF-8(≤ `ProfileWire.ChunkBytes` 4KB), `ReliableFragmentedSequenced`. 보낸 이별 `ProfileWire.Assembler`(상한 maxChunks). 깨지면 `Drop`
- 쓰는 곳: `gunner.profile`(256조각 = 1MiB) · `gunner.base`(1024조각 = 4MiB). 같은 파이프라인이라 두 이름 사이 순서도 지켜짐(편집 → 명령)

## 개인 프로필 — `ProfileService` · `NetProfileTransport`

게스트 개인 것(개인 창고·격납고·지원 선택·안내) = `ProfileSnapshot`(`GameFlow/Profile/`). 협동 중 정본 = 호스트 사본(`s_remote`).

| 파일 | |
|---|---|
| `Profile/ProfileSnapshot.cs` | `Capture`·`ApplyTo(profile, remap?)`·`ApplyPersonalTo`(개인 창고·지원 선택만, 개체 새로 만들고 옛것 Release — 격납고·안내는 손대지 않음)·`ToCanonicalJson`(개체 번호 등장 순 1..n, 개체 정렬, 격납고 위치 0 — 비교용)·`CollectIds`·`RemapIds`·`Clone`·`DropMissing`/`DropData`·`Holds`/`RemoveMechasHolding` |
| `Profile/ProfileService.cs` | 정적, 넷코드 모름. 호스트 = `s_remote`(clientId → `PlayerProfile`, Id = clientId+1 = `IdFor`, `PlayerDirectory` 등록), `s_sent`(정규 JSON)·`s_rev`(판 번호) → `TakeChanged(ids, jsons, revs)`, `AcceptEdit(client, rev, snap)`. 게스트 = `BeginGuest`/`ReceiveFromHost(rev, snap)`/`TakeLocalEdit(out rev)`/`EndGuest`, `s_guestKnown`(마지막 맞춘 정규 JSON)·`s_guestRev`·`s_guestPending`(씬 여는 중 온 것). `RequestLeave(LeaveMode)` → `OnLeaveRequestEvent`(=`NetSession.Leave`) + 정리 |
| `Net/ProfileWire.cs` | UTF-8 4KB 조각 `Split` + `Assembler` |
| `Net/NetProfileTransport.cs` | `gunner.profile` kind 1 Join(게스트→호스트, 스냅샷) · 2 Update(호스트→게스트, `{rev, profile}`) · 3 Edit(게스트→호스트, `{rev, profile}`). 틱 양쪽(1초 스로틀) — 호스트 Update, 게스트 `PushEdit` |

판 번호 규칙
- 호스트 사본이 바뀜(호스트가 게스트 명령 실행 등) → `TakeChanged`가 rev++ → Update
- 게스트 받음 → `s_guestRev = rev` → 주둔지면 `ApplyPersonalTo` + `s_guestKnown` = 지금 캡처 정규형 + `SaveSystem.QueueGuestProfile`. 씬 여는 중이면 `s_guestPending`(다음 `TakeLocalEdit`에서 입힘). 필드면 버림(판 번호만 따라감)
- 게스트 자기 편집(모듈·지원 선택·개인 창고 정리) → 1초 틱 또는 명령 직전(`NetBaseTransport.SendCommand` → `PushEdit`) `TakeLocalEdit` = 정규형 ≠ `s_guestKnown`이면 Edit {s_guestRev, 캡처}
- 호스트 `AcceptEdit` = `CanAcceptEdit`(rev 같음 **and** 지금 사본 정규형 == `s_sent`)일 때만 사본 갈아 끼움(옛 개체 Release) + `s_sent` 갱신(되돌려 보내지 않음). 다르면 버림 + 로그 → 다음 Update가 게스트를 덮음(동시 편집은 호스트 쪽이 이김)
- 게스트 명령 성공 → `NetBaseTransport.ExecuteRemote`가 `NetProfileTransport.SendChangedNow`(틱 안 기다리고 rev++·Update) — 틱 사이 옛 rev 고침이 명령 결과(받은 물건)를 덮던 경쟁 막음

흐름 (`NetSession`이 부름, 혼자 하기는 안 지남)
- `CreateManager` → `Attach(nm)` → 처리기 등록 + Tick
- 게스트 `Client` 됨 → `SendJoin` = `BeginGuest` → `SaveSystem.BeginGuestSave` → 호스트 `AddRemote(sender)`(rev 0)
- 게스트 저장 = 늘 손에 든 것(`SaveGarrison` 게스트 분기 → `s_guestQueued`) → `FlushGuest` 3초 모아 끼우기
- 게스트 나감(호스트) → `RemoveRemote`. `Detach` → `ClearRemote` + `EndGuest` → `SaveSystem.EndGuestSave(mode)`([save](save.md#개인-프로필-나누기-d-2))
- 호스트 저장 = 호스트 것만. 원격 개체는 `ProfileService.CollectInstanceIds`로 레지스트리 비우기에서 보호

## 주둔지 비춤 — `NetBaseTransport` · `BaseAuthority`

기지 = 호스트 것 하나, 상태 한 벌 통째(차이 아님).

| 파일 | |
|---|---|
| `Base/BaseAuthority.cs` | 정적, 넷코드 모름. `IsMirror`/`CanSimulate`, `BeginMirror`/`EndMirror`, `OnChangedEvent`. 막는 곳: `BaseState.ResumeTimers`·Settle·`SetBeltLines`·`ResearchState.NotifyJobs`, `BaseBuilder`(자동 수리·처음 건물), `Fabricator.Refill`, `ProjectService.Settle`, `RaidDirector.Update`, 기지 창고 `IsReadOnly` |
| `Base/BaseState.Mirror.cs` | `CaptureSyncJson`(호스트), `BeginMirror(snap)`(게스트 첫 판 — 씬 다시 열기), `ApplyMirror(snap)`(제자리 덮기, 건물 추가·삭제·값), `ClearMirror` |
| `Net/NetBaseTransport.cs` | `gunner.base` kind 1 Snapshot(호스트 ms + "\n" + JSON) · 2 Command · 3 Reply. 호스트 틱 1초·글 바뀜(또는 `MarkDirty`) 때만, 새 게스트는 바로, 10초 keep-alive. 게스트는 주둔지에서만 첫 판 적용(아니면 보류) |
| `Core/Time/WorldClock.cs` | `FollowHost(hostMs)` — 1초 넘게 어긋나면 맞춤. 게스트가 주둔지(로딩 아님)일 때만 따름(필드는 자기 시계). `StopFollowing`은 `s_last` 유지 = 단조(로컬이 따라잡을 때까지 멈춘 듯) |

- 카메라·선택·창은 로컬. 게스트 저장에 기지 안 씀(D-2 그대로) — 나가면 자기 기지 되읽기
- 혼자 하기 = NM 없음, `IsMirror` false → 전부 예전 경로
- `IsMirror` 끄는 곳: `NetSession` Detach, `ResetForNewGame`(→ `ReloadOwnGarrison`도), `NetBaseTransport.ResetStatics`. `BeginMirror` 씬 다시 열기 콜백은 맨 위에서 게스트 세션 재확인(그새 끊겼으면 자기 기지 그대로)
- `ClearMirror` = 비춘 개체 레지스트리 Release. `BuildingRecord.repairPaid`도 `MirrorStack` 거침
- `GarrisonBootstrap`(새 게임 구성)은 비춤 중 안 입힘

### 확보 지역 비춤 (C-8)

- 호스트 `CaptureSyncJson` = 평평한 필드(늘 주둔지) + `sites[]`에 호스트 `ActiveSite` 하나(확보·Pending 아님). `activeSite` = 그 번호
- 게스트 `ApplyMirror`: 전역(regions·contracts·projects·연구·보스) → `MirrorSiteList`(받은 터 `AddSite` 빈 자리 + 창고 ReadOnly, 안 온 터 `_sites.Remove` — RemoveSite 아님, 개체는 SyncMirrorInstances) → 게스트 `ActiveSite` 것만 입힘(주둔지 = `Flat()`, 지역 = 그 `sites[]` 항목, 없으면 멈춤 = 호스트 부재). `s_mirrorSite` 바뀌면 `s_mirrorParts` 비움
- `NetBaseTransport.s_last`·`OnMirrorAppliedEvent`·`ReapplyLast()`
- `FieldSiteHost` 게스트: Awake에서 구독 + `TryOpenMirror`(IsJoined && HasSite → SetActiveSite → ReapplyLast → Open). ApplyBlocks·BindSite·CaptureBlocks 안 함(블럭 = D-7c). 스냅샷마다: 안 켰으면 켤지, 켰는데 `Regions.FindRuins(R)` 오면 base 끄고 주둔지 터로
- 확보·재확보 퀘스트 = 호스트만(`ContractTracker.StartCapture`가 IsMirror·IsJoined면 false)
- 명령 `BaseCommand.site`(Run이 ActiveSiteId로 채움) — `Execute`: `site ≠ 호스트 ActiveSiteId`면 ProjectBegin·OutputTake·씬 명령 거절(`ui.net.hostAwaySite`, 주둔지면 `hostAway`). Pay는 `SiteWallet` → 그 터 창고(없으면 거절). Deposit: 같은 터 = 지갑 Refund(넘침 = 타워 출고함, 그래도 남으면 넣은 것 빼고 `ui.storage.full` 거절) / 다른 터 = `DepositToSite`(그 터 창고 → 넘침은 그 터 drones>0 건물 출고함, 없으면 빼고 거절). 게스트 `MirrorStored`는 `Run(cmd, done)` — 거절·못 보냄이면 `ReturnDeposit`(비춘 창고에서 빼고 적재함으로, 자리 없으면 `ui.net.depositLost`)
- 호스트 `ExecuteRemote`: `BaseCommands.IsSiteAllowed` = `site == ActiveSiteId || site == NetWorldTransport.GuestRegionOf(sender)`(s_guestPlaces: 주둔지 0, 필드 r, 모름 -1) 아니면 `hostAwaySite`
- `SyncMirrorInstances(instances, keepLocal)`: 게스트 ActiveSite가 스냅샷에 없으면(호스트 부재) 그 터가 든 로컬 개체 번호는 안 놓음
- EndMirror = `SetStorageReadOnly(false)` 모든 터
- 테스트 `MirrorTests.Sites_HostActiveOnly_GuestAppliesWhenStanding`

## 기지 명령 — `BaseCommands` (`GameFlow/Base/Command/`)

- `BaseCommand`(값만: type·seq·building·data·x·y·arg·index·job·quiet) · `BaseCommandType`(0 None … 17 ProjectBegin, 18 Deposit, 19 Pay, 20 ContractComplete, **값 고정·재사용 금지**) · `BaseCommandReply`(seq·type·ok·reason·quiet)
- `BaseCommands.Run(cmd)` — 비춤이면 `NetBaseTransport.SendCommand`(true = 보냄, 결과는 Reply), 아니면 `Execute(cmd, 로컬 프로필)`. 실패 토스트 = `HandleReply`(같은 사유 1초 스로틀), quiet는 토스트 없음
- `Execute(cmd, who, out reason)` — 지갑 `StorageRoute.WalletOf(who)`(기지 창고 + who 개인 창고). 씬 없는 것(계약·게이트 공사·출고함 꺼내기) / 씬 것은 `BaseBuilder.Current` 필요(없으면 `ui.net.hostAway`)
- 대상 찾기: 건물 = id(`FindSpawned`), 회전은 칸(`RotateAt`, building 0). 제작 취소 = job order, 연구·작업장 = index + id 확인(어긋나면 거절). `WorkshopStart` job = 그 칸 itemId(호스트가 확인)
- 주인 확인 `CanTouch(ownerId, who)` = 0 / who.Id / 주인 없음(`PlayerDirectory.Find` null — 혼자 이어 하기). 걸리는 것: ResearchCancel·FabCancel·WorkshopCancel(job.ownerId), CancelPlan·Remove(계획, record.ownerId), OutputTake(출고함 건물 ownerId). 사유 `ui.base.notOwner`/`ui.base.notYours`. 호스트도 남의 것 못 취소(RepairBay.Cancel과 같음)
- 혼자일 때 `Run`이 `NotInGarrison` 사유는 null로(예전처럼 조용). UI는 `IsRemote`(또는 `NetSession.IsOnline`)일 때만 실패 토스트 — 혼자 하기 문구·로그는 D-3 전 그대로
- **Deposit·Pay** — 게스트가 로컬에서 비춘 기지 창고에 넣고 뺀 것을 호스트로(quiet). 거는 곳 `BaseCommands.MirrorStored/MirrorSpent` ← `StorageRoute.Store`(개수형)·`CostWallet.Add/Remove/Refund`(넘친 것도 Deposit → 호스트 Refund가 출고함). 덮는 것: 적재함 내리기·남은 것 넣기(GarrisonZone·PlayerPilot·SupplyMecha)·즉시 수리·지원 비용/환불·부품 상호작용. 호스트는 믿고 받음(기지 물자만, 개수 > 0)
- 호스트가 게스트 명령 실행 → `FindRemote(sender)` 프로필로 → Reply + `MarkDirty`
- 부르는 곳: `BuildPlacementController`(짓기·끌기·회전·제거, 끌기 회전 quiet), `PopupBuildingInfo`·`PopupCenterTower`(개량·철거·계획 취소·꺼내기), `PanelFabricator`·`PanelResearch`·`PanelWorkshop`·`PanelPlanetMap`(계약)·`PlanetGateTab`(게이트), `CenterTower`·`AutoMiner` Interact(꺼내기)
- 게스트 수리 = 막음(`RepairBay.GuestBlockedText`). 코어 개체 id가 컴퓨터마다 달라 호스트 쪽 비춤 기체로 못 고침 → D-6(같이 출격 때 개체 맞추기)
- **ContractComplete** — 게스트 `ContractService.Complete` = 로컬 상태·로그 바로, `Run(cmd, done)`으로 호스트에 → 호스트 확인(받은 의뢰인가, 아니면 `contract.alreadyClosed` 거절) → `CompleteState`(상태·평판만). 게스트 보상(`PayRewards`, Store → Deposit)은 성공 답 뒤. 진행은 게스트 판에만 있어 호스트가 못 확인(믿음). 둘이 같이 끝내면 먼저 온 쪽만
- `BaseCommands.Run(cmd, Action<bool> done, out reason)` — 혼자·호스트 바로, 게스트는 Reply(seq)에서. `ForgetPending`(EndMirror) = 끊기면 답 없음 = 보상 없음

주의
- 게스트 토스트 중 성공 표시는 낙관적(실패면 Reply 토스트가 뒤따름)
- Deposit은 게스트 말을 믿는다(협동 전제). 스냅샷 사이 Pay가 호스트 창고보다 많으면 모자란 만큼 로그만
- `Inventory.Add/Remove` 직접 부르는 기지 창고 쓰기는 안 걸림: `DefenseTurret.TakeAmmo`(게스트 주둔지에 적이 없어 안 쏨), `BaseCheats`. 개체형 기지 물자는 없다고 봄(Store 개체 갈래는 안 거름)
- 계약 보상 = 완료한 쪽에서 한 번(게스트 → Deposit). 호스트는 게스트 판을 안 돌려 이중 지급 없음
- `ContractTracker`는 비춤에서 안 막음(진행 집계가 게스트에서도 돎 — 결과는 스냅샷이 덮음)
- PerPlayer 건물(게스트 몫)은 호스트 기지에 없음 — 사람별 배치가 필요해 미룸(D-7 이후)
- 계약·게이트 UI는 스냅샷 덮기 뒤 새로 고침 안 될 수 있음
- 호스트가 필드면 씬 명령 거절(`ui.net.hostAway`)
- 대역폭 = 1초마다 통째(바뀔 때만). 건물 수백이면 차이 보내기로
- `savedMs`는 참가 시점 그대로 — 되읽으면 자리 비움 알림이 세션 길이만큼 뜰 수 있음
- 호스트 타이틀(`SceneFlow` Keep)·새 게임(`SaveSystem` Discard) = `RequestLeave` 먼저 → 세션 끊김 → 게스트 나감

## 기체 — `NetMechaTransport` · `NetMechaView` (`GameFlow/Net/`)

NGO NetworkObject 안 씀 — 씬 관리 꺼짐(컴퓨터마다 SceneFlow) → NGO 스폰 물체가 씬 바뀔 때 깨짐. 오프라인 프리팹 그대로. 이름 붙은 메시지 `gunner.mecha`(NetChannel JSON) + 주인 시뮬 + 남의 기체는 로컬 비춤(`NetMechaView`). D-2 PlayerInput 사본은 안 씀.

| 종류 | 방향 | 내용 |
|---|---|---|
| 1 Poses | 게스트→호스트 `PoseList`, 호스트→게스트 `PoseBundle`(호스트 + 다른 게스트, 받는 이 뺌) | 0.1초. `PoseWire` k(키=GetInstanceID)·r(판)·위치·속도·조준점·ViewYaw·HullYaw·이동 모드·리프트·탑승·hp/max·과열 비율 |
| 2 Assembly | 게스트→호스트(바뀔 때), 호스트→게스트(요청 때) | `MechaSnapshot`(장착만) + `InstanceSnapshot` 목록. 판 = 서명(JSON, 내구도 0으로) 바뀌면 +1, 1초마다 비교 |
| 3 Want | 받는 쪽→가진 쪽 | 판 모르는 기체 조립 요청(1초 스로틀). 호스트는 표에서 답하거나 주인에게 다시 묻는다 |
| 4 Hit | 호스트→주인 게스트 | `HitWire.From/ToData` 피해·부위·치명·초치명·방향·맞은 점/장갑 점(기체 기준 차이)·hitShield·파츠 실드 칸(ps, -1 없음 → 주인 쪽 같은 칸 PartShield)·입사각(-1 모름 유지)·법선·`DamageProfile`. origin·bossPart 없음 |
| 5 Condition | 호스트→주인 게스트 | `ConditionWire` 종류·레벨·지속 → 주인 `AgentConditionEffector.AddCondition` |
| 6 Fire | 게스트→호스트→다른 게스트, 호스트→게스트 | `FireWire` o(주인)·k(기체 키)·s(EquipSlotType) + `ShotWire`(발 번호·WorldClock ms·풀·총구·방향·조준점·알갱이 수·퍼짐·시드·속도·사거리·피해·치명·넉백·관통·폭발·반동·DamageProfile) |

- 대상 = 같은 판(`InWorld` = 로딩 아님 + MechaSpawner + `NetWorldTransport.InSharedWorld`)의 비춤 아닌 `Player` 전부(세워 둔 것·탄 것). 판 밖이면 빈 목록 → 남들 화면에서 지워짐. 필드 씬에도 MechaSpawner(Environment/Managers, PlayerMecha 프리팹) — 비춤 세우기용
- 호스트 묶음: 게스트별 `HostSharesWith(to)`면 나 + 같은 판 다른 게스트, 아니면 빈 묶음. 다른 판 게스트 자세는 저장만, 비춤 안 세움(`DestroyAll(sender)`). Fire 중계·판정도 같은 판만
- 판 = 컴퓨터 전체 `s_revCounter`(오르기만, 목록 비워도 안 겹침)
- 비춤 세우기 = 로컬 registry에 개체 새로 만들고 `MechaRecord.FromSnapshot` + `DropData(MapOrZero)` → `Player.SpawningRemoteView` 켜고 `MechaSpawner.Spawn`(Awake부터 IsRemoteView, 조립 경로 같음) → `NetMechaView.Begin`
- `NetMechaView.Begin`: PlayerMoveController·MechaBoardable·InventoryController(줍기)·PlayerInteractor·MechaRepair 끔, Rigidbody2D Kinematic. `Push` → 표본 8개, 0.15초 뒤를 보간(최대 0.25초 외삽) `MovePosition`. `RemotePiloted`·`PlayerMoveController.ApplyRemote(mode, lift)`·`PlayerAimController.ApplyRemote(aim, viewYaw, hullYaw)`·`Health.SetRange`
- `Player.IsControlled` = IsPiloted || RemotePiloted — `MechaArmAim` 조준점 판정이 이걸 봄
- 체력: 주인이 진짜 값, 자세에 실어 복제. 호스트 비춤 `Health.Ignores`·`AgentConditionEffector.Ignores` = 주인에게 넘긴 뒤 true(주인 컴퓨터에서 ApplyDamage·AddCondition), 게스트 비춤 = 늘 무시. 넉백 없음(기체는 안 밀림). 게스트 주둔지 적은 비춤(피해 안 냄, D-6) → 이중 적용 없음
- 과열: 주인이 셈, 자세 `ht`로 복제 → `HeatRatios` 표시. 호스트 검사 안 함(협동 믿음)
- 사격(D-5): `PlayerRangedWeapon.FireProjectiles` → `ShotWire` 만들기 → `NetShots.TryClaim`(온라인 + InWorld + 주인 Player 비춤 아님 + 호스트면 게스트 1명 이상 — 아니면 JSON·전송 없음) → 시드 `ShotRandom.SeedOf(LocalClientId, 기체 키, 칸, 발 번호)`, visualOnly = !IsServer → `LaunchShot`(알갱이 i 방향 = `ShotWire.DirectionAt(i)`) → `Send`. Attach에서 `NetShots` 꽂고 Detach·ResetStatics에서 뺌
  - 게스트 발: 호스트로만. 호스트 `ReceiveFire` o=보낸 사람 강제 → `Sanitize`(NaN·풀·하한·상한 `ShotWire.Max*`·DamageProfile 유한·0~1/0~10) → 다른 게스트에 중계(판정 전) → 비춤 `PlayerHandController.Get(s)` 무기 `FireRemote(shot, false)` = 진짜 판정(Owner = 비춤 Agent, 락온은 호스트가 조준점으로 찾음)
  - 호스트 발: 로컬 판정 그대로 + 게스트 전부에. 게스트는 `FireRemote(shot, true)` 보이기만
  - `FireRemote` → `OnFiredEvent(rc)` → 총구 번쩍·소리·반동 연출(카메라 흔들림은 LocalMecha만)
  - visualOnly 탄(`ProjectileLaunchData.visualOnly` → `CasterBase.VisualOnly`): 찾기·멈춤·폭발 연출은 함, 이펙터·`ApplyWorld`(CircleCaster 블럭 깎기)·벽 블럭 피해 없음. `AfterCast`는 장부만(관통 기록) → 늘 돎. 월드 바꾸는 새 캐스터 효과는 `ApplyWorld`에. OnDespawn 리셋
  - 유도: 판정하는 컴퓨터만 대상 찾음. 보이기만 탄은 쏜 쪽 화면 포함 어디서나 직진
  - 풀 거르기: `LaunchShot`이 `ObjectPool.PrefabIs<Projectile>` 먼저, 꺼낸 게 Projectile 아니면 Release
  - 발 값은 무기 하나당 `_scratch` 재사용(혼자 할당 없음) — Send가 그 자리에서 JSON으로 굳힘
  - 호스트와 게스트가 다른 판: 게스트는 InWorld false → 제 컴퓨터 판정(혼자와 같음). 호스트는 그 발 버림
  - 사람끼리 오사 없음 — `CasterBase.ResolveHits`가 `Player.SamePerson` 아니면 건너뜀(`Player.RemoteOwner` = 비춤 주인 clientId)
  - 필드·오프라인: TryClaim false → 예전 그대로(시드 = GameRandom.Combat 한 번)
- 개체: 비춤 OnDestroy가 자기가 만든 개체만 Release(registry가 같은 물체일 때). `PlayerPilot.CollectPersistentInstances` ← `NetMechaView.CollectInstanceIds`(ClearExcept에 안 지워짐)
- 비춤 거르기(`IsRemoteView`): PlayerPilot.ParkMechas, SaveSystem parked, BaseCheats, BuildPlacementController.MechaAt, RepairBay.FindMecha, AssemblyStation, SupplyMecha, TutorialCondition, MechaDetailView.IsShowable, MechaBoardable.CanInteract, GarrisonBootstrap(`Player.AnyLocal`). HudMinimap = 하늘색
- 정리 `ForgetOwner`(비춤·조립·요청 시각·본 시각): 호스트 DropStale 3초(게스트 자세 끊김)·`HandleClientLeft`, 게스트 = 묶음에 빠진 주인·`s_ownerSeen` 3초 넘김(호스트 로딩). 없어진 내 기체·빠진 기체 조립도 지움. `Detach` → 전부. NetSession 떼기·나감 순서 = 기체 먼저(프로필 저장·되읽기 전)

주의
- 자세 = 믿음 있는 JSON 10Hz. 사람·기체 많아지면 비신뢰 바이너리로
- 호스트 쪽 게스트 기체 맞음 연출(번쩍임·이펙트) 없음 — Ignores가 먼저 끊음. 도탄 굴림은 주인 쪽 난수
- 부품 내구도는 서명에서 뺌 → 비춤 부품 깨짐 표시는 다시 세울 때까지 안 바뀜
- 게스트가 다른 판으로 가면 그 기체(세워 둔 것 포함)가 남 화면에서 사라짐. 주둔지에 세워 둔 게스트 기체는 게스트가 필드면 호스트 주둔지에 없음
- 사격: 호스트가 게스트 위력 값 믿음(범위만 자름). 지연 보정 없음(t는 싣기만). 탄 출발 = 주인 진짜 총구 → 보간 중인 비춤보다 살짝 앞. 게스트 맞음 불꽃·숫자 = 호스트 Hits(D-6). 블럭 깨짐은 기지 스냅샷(이벤트면 0.25초). 비춤 유도탄은 보이기만이면 직진
- 게스트 자기 발이 호스트 쪽 자기 다른 비춤(세워 둔 기체)은 맞힘 — 오프라인 자기 기체끼리와 같음(SamePerson)

## 적·월드 — `NetWorldTransport`(partial 7파일) · `NetEnemyView` (`GameFlow/Net/`)

메시지 `gunner.world` 하나(NetChannel JSON, 순서 보장). 호스트 권한 — 적 AI·피해·전리품 굴림 호스트만. 게스트 = 적 비춤 + 거울 적재함·바닥 아이템. 혼자 = 안 붙음(`UnitWeapon.Net`·`WorldItem.Net` null), 게스트 없는 호스트 = 안 보냄(`HostActive`). 범위 = 같은 판(아래 판 자리): 호스트 `HostActive` = 게스트 ≥1 + 자기 판(주둔지·필드), `SendToGuests` = `HostSharesWith(id)`인 게스트만(시드·판 자리는 `SendToEveryGuest`). 게스트 받기·보내기 = `SharesWithHost`.

| 종류 | 값 | 방향 | 내용 |
|---|---|---|---|
| 적 1~12 | Spawn·Poses·Want·Despawn·Dead·Hits·Condition·UnitFire·HandFire·Phase·Part·Boss | 호스트→게스트(Want만 반대) | 아래 |
| Seed | 20 | 호스트→게스트 | `SeedWire` s = `RunSession.CurrentSeed`. 0(판 리셋 전, 주둔지)이면 안 보냄. 참가 때 + `TickHostSeed`(시드 바뀌면 전원, 주둔지 밖도) → 게스트 `HostSeed`만(SeedOverride 안 건드림 — 혼자 필드 판은 제 시드) |
| Place | 32 | 양쪽 | `PlaceWire` p(0 없음·1 주둔지·2 필드)·s 시드·r 지역 Id·t 위협. `TickPlace` 바뀌면 바로 + 1초 keep-alive, 참가 때 바로. 호스트 필드 = FieldMap + Grid + 테스트 맵 아님(r 0 = 지역 없는 맵 → 합류 불가). 게스트 필드 = 합류 중 + CurrentSeed == JoinedSeed일 때만(혼자 필드 판 = 없음). `Same` = p 같고 필드면 s 같음 |
| Loot | 21 | 호스트→게스트 | `LootWire` 적재함(`CrateWire` 번호=GetInstanceID·자리·칸 수·잠김 ms·출처 적/부위·보는 사람·편집 q·칸 내용) + 바닥(`ItemWire` NetId·Id·개수·개체·자리·떨군 게스트 꼬리표 o/g) + `InstanceSnapshot`. 바뀌면 0.1초, 1초 keep-alive |
| Drop | 22 | 게스트→호스트 | `DropWire` t(떨굼 번호)·스택·자리·개체 → 호스트가 바닥에 만들고 꼬리표 → 게스트가 자기 임시 물건을 그 NetId로 입양 |
| Pick / Granted / Denied | 23·24·25 | 게스트→호스트→게스트 | 바닥 줍기. 호스트가 물건 없앰 → Granted(`PickWire` c·d·h·n = 아이템째) → 게스트 TryPickup, 남는 건 다시 Drop. 거울이 먼저 사라졌으면 `GrantWithoutMirror`(적재함 → 못 넣으면 발밑). `s_picks`는 ClearMirrors가 안 지움. 1.5초 시간 초과 |
| View | 26 | 게스트→호스트 | `ViewWire` v 열기/닫기, b = 보는 중 알림(1초). 거울 열기 = 요청만(`LootContainer.Net.RequestOpen`), 답 오기 전 창 안 열림 |
| Edit | 27 | 게스트→호스트 | 칸 하나 새 값 + seq q. 차례 없음·모르는 Id·개수(0, 최대 겹침·9999 초과)·개체 없음 → Revoke |
| ViewReply | 28 | 호스트→게스트 | `CrateStateWire` v = 허락 + 칸 내용 → 게스트 내용 덮고 `ViewGranted` → `OpenGranted`. 거절이면 안 열림 |
| Revoke | 29 | 호스트→게스트 | `CrateStateWire` 차례 거둠(Edit 거절·4초 알림 없음·차례 없는데 알림) + 호스트 내용 → 게스트 `Reconcile` + 창 닫힘 |
| DropReject | 30 | 호스트→게스트 | `PickWire` i = 떨굼 번호. 호스트 `!HostActive`·다른 판 게스트·틀린 스택 → 게스트가 제 것으로 둠 |
| Blocks | 33 | 양쪽 | `BlocksWire` c = `MapBlockDiff` 칸 묶음(Stride 6: x·y·terrain·hp·환급 Id·개수), f = 전체(처음 맵과 다른 칸 전부, 목록 밖 바뀐 칸은 처음으로). 아래 필드 블럭 |
| Progress | 34 | 호스트→게스트 | `ProgressWire` k = 호스트 처치 ‰(-1 모름)·s = 다 잡은 적 자리 번호·h = 하이브 시계 초(-1 없음)·b = 보스 예고 칸 x,y 짝. 바뀌면 0.5초 |
| Dig | 35 | 게스트→호스트 | `DigWire` x·y·t(게스트 칸 지형). 호스트 칸이 같은 블록이면 Dig → 재료 Granted(i 0), 아니면 그 칸 Blocks를 보낸 게스트에 |
| Nodes | 36 | 호스트→게스트 | `NodesWire` c = (순번·남은 개수) 짝, f = 전체. `NetWorldTransport.Ore.cs` |
| Mine | 37 | 게스트→호스트 | `MineWire` i 순번·n 개수(≤10) → 호스트 SetRemaining·광석 Granted(i 0) |
| Ping | 38 | 양쪽 | `PingWire` x·y 칸, t 글, c 색 번호, l 남은 ms. 호스트→같은 판 게스트 / 게스트→호스트→`SendToGuestsExcept`. `NetWorldTransport.Ping.cs` |
| DropCancel | 31 | 게스트→호스트 | `PickWire` i = 떨굼 번호. 게스트가 5초 답 없음·명단 끊김으로 되돌림 → 호스트가 만들었으면 치움, 아직이면 `s_cancelledDrops`(늦게 와도 안 만듦). 게스트 `s_revokedDrops` = 명단에 와도 거울 안 만듦 |

적
- 호스트 `Tracked`(Enemy.All 중 비춤 아님): 번호 오름, 게스트마다 Spawn 보낸 집합. `SpawnWire` 유닛 Id·위협·자리·장착 칸별 Id(굴린 구성) → 게스트 `Enemy.CreateRemote` → `NetEnemyView.Spawn`
- Poses 0.1초 정수 묶음 `PackPose`(PoseStride 11: id·위치·속도 ×100·facing ×10·조준각 ×10(NoAim 99999)·hp·max·hover ×100·burrowed) = 명단 — 없는 번호 비춤 Discard. 모르는 번호 → Want(1초)
- `NetEnemyView`: AI 끔(`EnemyAIController.BecomeRemoteView`)·`EnemyMoveController.RemoteDriven`(FixedUpdate 건너뜀, `ApplyRemote` facing·hover·속도. facing = 펼친 각(`_remoteFacing`/`_remoteCurrent`) — 이전 두 샘플 각속도(±1440, 0.5초 넘게 끊기면 0)로 외삽한 바퀴 고름 → 패킷 사이 180° 넘는 회전도 역회전 없음, 화면이 360° 넘게 뒤처지면 지금 각 기준 최단. Update에서 지수 추종(18))·Health 무시. 표본 8, 0.1초 뒤 보간, 0.25초 외삽
- Hits: `Health.OnAnyDamagedEvent`(호스트, 추적 적) → 틱마다 `HitFxWire`(=`HitWire`+실드·장갑 피해·막힘·도탄·가드·반사·`bp` 보스 부위 번호, 없으면 -1 → `ToData(.., boss.PartAt)`) 묶음 → 게스트 `Health.PlayRemoteHit` → 불꽃·숫자 같은 구독 경로. D-5 빈 곳 메움
- 적 공격: 호스트에서만 판정 — 게스트 기체 비춤 맞음 → D-4 Hit 넘김. 게스트 비춤 사격 = 보이기만: 유닛 무기 `UnitWeapon.INetFire`(각도째 UnitFire → `FireRemote`), 손 무기는 `NetMechaTransport.TryClaim`이 적 주인이면 `TryClaimEnemyShot`(호스트만) → HandFire(ShotWire) visualOnly. Phase = 예고 박자
- Dead/Despawn: 죽음(떠 있으면 추락) / 사라짐(w=부서짐 연출). 게스트 `UnitDetonator` 폭발 VisualOnly. 비춤은 DropLoot·OnAnyDeadEvent 안 냄(Wreck/PartWreckLoot 일찍 끝)
- 비춤 죽음 → 부서짐은 호스트 Despawn(w)까지 미룸: `Health.HoldWreck`(NetEnemyView.Begin true, `ForceWreck`가 품). 게스트 `s_deadIds` = 죽은 번호(Want 안 함, Spawn 와도 몸 없으면 안 세움, 명단에서 빠지면 지움). `OfferAnchor`는 비춤 없어도 표만 지움, Despawn → `DropAnchors(id)`, 거울 적재함 사라짐 → `DropAnchorsTo`
- Spawn `d` = 이미 죽음(늦게 들어온 게스트 — `DeadSpawnJson`, 처음 장착). 살아 있으면 `EnsureSpawned`가 그때 `CaptureSpawn`(잃은 부위는 장착에서 빠짐) + `SendLateState`: 걸린 상태이상 Condition(du = 영구면 Duration, 아니면 RemainTime) · KeepBrokenParts 적의 부서진 칸 Part · 보스 상태 Boss(q=조용히, 조건 없이 늘 — 주저앉음 풂도). Part q=조용히 → `NetEnemyView.BreakPart(slot, quiet)` → `MechaPartHealth.BreakQuietly`(`IsQuietBreak` 동안 TryAbsorb — `PartBreakFeedback` 건너뜀)
- 보스: `BossController` 비춤이면 Update·부위 보상·처치 보상·붕괴 시작 안 함. 호스트 `Tracked.boss` 구독(OnPhaseChanged·OnCollapse·OnPartBroken) → Boss `BossWire` i·ph 페이즈·b 부서진 부위 비트(`BrokenMask`, _parts 번호 ≤31)·c 주저앉음·q 연출 없음·f 날개 추락 진행 0~100(옛 신호 0) → 게스트 `BossController.ApplyRemote`: 비트 부위 TryAbsorb(Max)(`_quietBreak`면 OnPartBroken·피드백 안 냄)·`RaisePhase`(오르기만)·Begin/EndCollapse 맞춤·f>0이면 `SyncFall01`
- 굴 파기: 비춤도 `UnitBurrow` 숨음 시작(TargetType None·몸 숨김) → 자세 burrowed=false에 나옴. 따로 손댈 것 없음
- RaidDirector `Nearest`가 `NetMechaView.All`도 봄 → 습격 적이 게스트 기체도 노림. 습격 적은 Enemy.All이라 그대로 비춤으로 보임
- OutpostSite 게스트 = 거울(체력 무시, MirrorTick). 이미 무너진 채 들어오면 Build → BecomeWreck(알림 없음). 무너짐 알림 1초 뒤 — 근처 거울 적재함(비지 않음) 있으면 "특수 부품" 문구
- DefenseTurret 게스트(`BaseAuthority.IsMirror`) = 조준만, 안 쏨·창고 탄 안 뺌

전리품
- 호스트 `CaptureLoot` = `LootContainer.All`(사라지는 중·거울 뺌) + `WorldItem.Active`(NetId 없으면 붙임). 부서짐 적재함 출처는 `WreckLoot/PartWreckLoot.OnSpawnedEvent`에서 바로(`NoteCrateSource` → 바로 보냄) → 게스트가 잔해 부서지는 같은 프레임에 `OfferSpawned`(파편 붙이기)
- 게스트 `GuestApplyLoot`: 적재함 = "WreckMirror" + `LootContainer.BecomeMirror(cap)`(비어도 안 사라짐) → 칸 바뀌면 Edit(`ViewGranted`일 때만 — 아니면 `s_needReconcile` → 다음 명단에서 Reconcile).
- 적재함 차례: 요청 → ViewReply 허락 → 열림 → 1초 알림 → 닫으면 View(false)(TickGuestLoot `IsViewed` 끔 감지) / ClearMirrors도 View(false). 호스트는 4초 알림 없음·`!HostActive`·나감이면 풂(`ReleaseView`). `SectionLootingInventory`는 거울인데 `ViewGranted` 아니면 닫음. R-2b 스캔 = 게스트가 적재함마다 따로 요청(`s_viewAsks`·`s_crateViewer`·알림이 다 적재함 Id별이라 한 사람이 여러 차례 동시 보유 가능, 알림 1초 × 창 수). 남이 보는 적재함은 `RemoteBusy` → `CanInteract` false라 스캔에서 빠짐(주인 = 먼저 연 한 사람). 탐색 진행은 각 컴퓨터 로컬(보는 사람마다, 동기 안 함 — 내용만 호스트 정본)
- `Reconcile`: 거울 칸(local) vs 호스트 칸(want, MapIn) 차이 = 이 차례에 호스트가 안 받은 것 → 내 적재함(`PlayerPilot.LocalMecha` InventoryController)에서 꺼낸 건 다시 뺌(개체=번호로, 겹침=Remove), 넣은 건 돌려줌(못 넣으면 발밑 `SpillLocal` → 떨굼). 적재함 밖(창고·장착)으로 옮긴 건 못 뺌 → 경고 바닥 = `SpawnMirrorItem`(scatter 0, `s_spawningMirror`로 Drop 안 냄) `WorldItem.IsMirror` → TryPickup = `Net.RequestPick`. 개체 = host→local 맵(`s_instMap`), 사라지면 Release
- 못 받음 3초·다른 판 → 거울 전부 지움(`ClearMirrors`). 같은 판에 남았으면 답 없던 떨굼 = DropCancel. 떠났으면 씬과 사라지고 호스트 것이 남음. 게스트 자기 떨굼은 꼬리표로 입양
- 받은 사람 = 그 게스트 자기 인벤(→ 자기 프로필/적재함). 호스트는 남의 인벤 안 건드림

기타
- 시드: `RunSession.CurrentSeed`(ResetWorld = NextSeed ?? SeedOverride ?? TickCount, NextSeed 한 번 쓰고 비움). 판 리셋 = `MirrorsWorld`(게스트 주둔지·합류 필드)면 안 함(`RunController.ClearWorld` 이른 return) — 혼자 나간 필드 판은 지움. `EnemyManager.SpawnAt`도 MirrorsWorld면 null(스포너·경보·보스 소환·컷 전부)
- 기지 블럭: `NetBaseTransport` 건물·광맥 이벤트 → 0.25초 안에 스냅샷(`SendSoon`)
- `InventoryController` — 비춤 기체(`Player.IsRemoteView`)는 자동 줍기 안 함
- NetSession: 붙임 = 기체 뒤, 뗌 = 기체 앞, 참가 → `HandleClientJoined`(Spawn 다시·전리품 바로·판 자리 바로), 나감 → `HandleClientLeft`(보던 적재함 풂)
- 게스트 판 자리 바뀜(호스트) → `HandleGuestPlaceChanged`: `s_known` 지움(Spawn 다시) + `LootGuestMoved`(보던 적재함 풂·전리품 다시). 호스트 자기 판 바뀜은 로딩(없음)을 지나 HostActive false 리셋으로

주의
- 믿음 있는 선 하나 — 비신뢰·차이 전송 아님. 적 수십이면 자세 묶음 커짐(적당 11 int)
- 적 유도탄 게스트 직진
- 적재함 재적용마다 개체 다시 만듦(바뀐 때만). 열기는 호스트 허락제 → 두 사람 동시 열기 경쟁 없음(늦은 쪽 거절). 호스트 자신은 `RemoteBusy`로 막힘
- 게스트가 참가 전 자기 바닥 물건은 공유 안 됨(첫 Loot에서 사라지지 않고 로컬로 남음)

## 같이 출격 — 판 자리·합류 (`NetWorldTransport.World.cs`)

- 게스트 `SceneFlow.Sortie` → `PrepareSortie`: 호스트 판 자리가 필드(r > 0) + 테스트 맵 고름 아님 + 지역 `HasMap` → `JoinedSeed/JoinedRegion/JoinedThreat` + `IsJoined`(따로 bool) + `RunSession.NextSeed` = 호스트 시드, 토스트 `ui.net.joinRun`. 합류면 `ResolveDestination`(BaseState 고른 지역) 건너뜀. 아니면 혼자 판(지역 없음 → `ui.net.joinNoMap`)
- `FieldMap.PickRegion` = JoinedRegion·JoinedThreat 우선. `PlaceCrates` = 합류면 안 놓음(호스트 상자 = 거울). 지형·블럭은 같은 맵 + 같은 시드 → `ResourceFieldGenerator`·스포너 자리 같음. 적은 `SpawnAt` 막힘. 합류면 `FieldEnemySpawner` 자리 안 깨움(Update·SpawnAll 이른 return — 빈 무리 = 거짓 '다 잡음' 방지)
- 풀기 = `ClearJoin`(NextSeed도 비움): PrepareSortie 첫 줄, 주둔지 씬 열림(`HandleGarrisonLoaded`), 합류 필드 새 판(`RunController.StartNewRun` → `HandleNewRun` → 혼자 판: ClearWorld가 거울 지우고 FieldMap.Lay가 상자·적 깜), 세션 끊김(`ClearSession`)
- 끊김 = 합류 필드면 혼자 판 상태로 + 탈출 처리(아래 죽음·탈출)
- `PlaceWire.Same` 필드 = 시드 + 지역 r
- 호스트 스포너 깨우기·재우기 거리 = 로컬 기체 + `HostSharesWith(view.Owner)`인 `NetMechaView` 중 최단(`NearestMecha`)
- 필드 씬 `MechaSpawner`(IngameScene/Environment/Managers) = 원격 기체 세우기 전용. `PlayerPilot.EnterScene` 세워 두기·리셋 분기는 `SceneFlow.IsInGarrison` 기준
- 토스트: 주둔지 게스트에게 호스트가 새 필드 판(`ui.net.hostSortie`)
- 늦은 합류: 호스트가 필드인 동안 언제든 — 같은 판 되면 Spawn(d=죽음 포함)·전리품 묶음 다시

### 죽음·탈출 (D-7b)
- 개인 죽음·각자 탈출 = 혼자 하기 경로 그대로. 각 컴퓨터 `RunController`·`ExtractionZone`·`DeathCameraShake`·`CameraFollowEffector`는 `PlayerPilot.LocalMecha`만 봄 → 남의 죽음·탈출이 내 카메라·결과·판 리셋 안 건드림. 비춤 기체 체력은 `SetRange(max, ≥1)`라 남 화면에선 안 죽음(사라질 때까지 대파 1)
- 게스트가 필드를 떠나면 판 자리 바뀜 → 호스트 `HandleGuestPlaceChanged`·`ReceivePoses`(다른 판 → `DestroyAll(owner)`)가 비춤 치움. 끊김 = `NetMechaTransport.HandleClientLeft`
- 게스트 전리품: 연결 중 = D-3 귀환 내리기(호스트 사본 정본), 끊긴 뒤 = `SaveSystem.ResumeAfterGuest`(들고 온 것 끼우고 다시 읽기)
- 호스트 판 리셋은 호스트 판이 끝날 때만 — 게스트 죽음은 게스트만 주둔지로(`ReturnToGarrison(false)`), 호스트 적·상자 그대로
- 합류 판 끝남 = `JoinLostNote`(까닭 문구):
  - 호스트가 떠남 — `TickJoinLost`(게스트 틱 + 판 자리 받을 때): IsJoined + 판 다 깜(`FieldMap.Grid`, CurrentSeed == JoinedSeed) + 호스트 자리 ≠ (필드, JoinedSeed, 지역) → `ui.net.hostLeftField`. 호스트 탈출·죽음(3초 뒤 주둔지)·필드 새 판·씬 여는 중에 떠난 것 모두
  - 끊김 — `ClearSession`에서 IsJoined + 주둔지 아님 → `ui.net.lostField` (ClearJoin 전에)
  - 풂: PrepareSortie·HandleGarrisonLoaded·HandleNewRun·ResetStatics
- `RunController.TickJoinLost`(Update 맨 위): 노트 있고 로컬 기체 살아 있고 리스폰 대기 아님 → `TakeJoinLost` → `ReturnToGarrison(true)` → `LastResult.Note` = 까닭(`PanelRunResult` 맨 위 한 줄). 죽는 중이면 안 꺼냄 → 죽음대로, 주둔지에서 풂
- 끊겨 돌아온 게스트 결과 화면: `ReloadOwnGarrison`이 `ClearProfile` 전에 `LastResult`를 들고 `DetachInstances`(개체 번호 0 — 다시 읽으면 번호가 새로 매겨져 남의 개체를 가리킴) → 읽은 뒤 되돌림. 결과 칸 툴팁은 모듈 없는 맨 이름

### 필드 블럭·판 진행 (D-7c, `NetWorldTransport.Field.cs`)
- 블럭: `FieldBlocks(host)` = 판 자리가 필드일 때 `FieldMap.Current.Blocks`. `HookBlocks` = Grid.OnCellChangedEvent + MapBlocks.OnBlockHealthChangedEvent → `s_dirtyCells`(`s_applyingBlocks` 중엔 안 셈). 판 바뀌면 새 소스로 다시 걸고 비움
- 호스트 `TickHostField`: `s_fieldFresh`(같은 판 된 게스트 — `FieldGuestMoved`) → f=전체(`CaptureFull` vs `Data.Terrain`) + 진행. 못 보낸 게스트는 남겨 다음 틱. 그 뒤 dirty → SendToGuests. 게스트 Blocks(f 아님) = `HostReceiveGuestBlocks`: `GuestCellOk`(IsValidEntry + 바닥→블록 / 블록·약한 벽→바닥만) 통과분을 가드 중 Apply → `SendToGuestsExcept`(보낸 게스트 빼고), 거절 칸은 호스트 상태를 보낸 게스트에
- 게스트 드릴: `MapBlocks.Net`(`Digs : INetDig`) — 합류 중 필드 블럭이면 Dig 보내고 가드 중 칸 비움, 재료 없이(호스트가 Granted). 못 보내면 혼자처럼. 호스트 `HostReceiveDig` → `host.Dig` → dirty로 모두에게. `GrantToGuest` = Granted PickWire i 0(게스트 `GrantWithoutMirror` — 적재함, 넘치면 바닥)
- 광석(D-7c3, `.Ore.cs`): `ResourceNode.Net`(`Mines : INetMine`) — IsRemote = 게스트·InHostRun·miner == LocalMecha·Field 블록. `Mine`이 다 찬 개수만 RequestMine(로컬 Remaining 안 줄임). 호스트 `TickHostOre`: `s_nodesFresh`(GuestMoved) 전체, `s_nodesSent` 차이 → SendToGuests. 게스트 SetRemaining(늘지 않음)
- 지도 핑(U-4, `.Ping.cs`): `MapPings.Net`(`Pings : MapPings.INet`, Attach에서 붙임·Detach/ResetStatics null). 호스트 HostActive → SendToGuests, 게스트 SharesWithHost → 호스트. 받는 쪽 `MapPings.Receive(lifeMs)` — 끝 시각 안 보냄(컴퓨터별 WorldClock 차이). 땅 밖 칸·끝난 것 버림. 호스트 넘기기 = 정리한 값(`PingValues`)으로 다시 만든 JSON(받은 몸 그대로 X). 정본·저장 없음. 늦게 들어온 사람은 이미 떠 있는 핑을 못 받음(받아들임 — 20초짜리)
- 게스트 `TickGuestField`: InHostRun이면 자기 dirty(설치기) → 호스트, 못 보내면 다시 dirty. InHostRun 아니면 쥐고 있음(필드 떠나 blocks 바뀔 때 HookBlocks가 비움). 받기 = fromHost + InHostRun, 가드 중 `MapBlockDiff.Apply`(전체면 처음 지형 넘김). `IsValidEntry`(칸 밖·지형 0..255 밖·정의 없음·재료 Id 없음/개수 0·99 넘음) 건너뜀
- 진행: 호스트 `CaptureProgress` = `ContractTracker.Current.KillPermille` + `FieldEnemySpawner.IsSiteCleared` 번호 + `HiveAlert.ElapsedMs`(ms, `ProgressWire.h`)·`CopyPendingBossCells` → 0.5초, 바뀐 때만(시계라 매번 바뀜 — 0.5초마다 보냄). 게스트 `s_hostProgress` → `HostKillPermille`(-1 모름)·`HostSiteCleared(i)`·`HostHiveMs`·`HostBossSpots`. ClearJoin이 비움
- 게스트 ContractTracker KillRatio = IsJoined면 HostKillPermille(모르면 0), `FieldEnemySpawner.IsCleared` = IsJoined면 HostSiteCleared. 탐사·통신은 로컬

주의
- 게스트 HiveAlert = 호스트 시계 따라감(물결·보스는 비춤), ContractTracker·SupportCaller = 로컬(지원 상자는 로컬 상자)
- 같은 칸 동시 변경 = 나중 것이 이김. 게스트 놓기는 호스트 CanPlace 안 봄
- 같은 판 판정은 호스트 기준 — 게스트끼리 주둔지에 있고 호스트가 필드면 게스트끼리도 서로 안 보임
