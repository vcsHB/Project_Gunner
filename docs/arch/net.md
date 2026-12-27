# 멀티 — 세션(`NetSession`) · 디버그 판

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
| `Leave()` | `Shutdown` + NM GameObject Destroy → `Offline` |
| 끊김 | 클라 자신 끊김(호스트 나감 등) → `Offline` + "연결 끊김 (DisconnectReason)" |
| 이벤트 | `OnStateChangedEvent` — 상태·문구·인원(호스트에서 접속/끊김) |
| `Status` | 마지막 문구(로컬라이즈 키 `net.status.*`). 실패 = 예외를 문구로(`Describe`) + `LogWarning`, 던지지 않음 |
| `PlayerCount` | 호스트만 실제 값, 클라 −1(모름) |

- **혼자 하기 = NM 없음.** NM은 `CreateManager`에서 런타임 `AddComponent`(UnityTransport + NetworkManager, DDOL). 씬에 NM 두지 않는다. 게임 고리는 `NetSession`을 모른다
- 로그인: `cloudProjectId` 비면 즉시 "클라우드 프로젝트 연결 필요". `UnityServices.InitializeAsync` → `SignInAnonymouslyAsync`
- MPPM 가상 플레이어는 로그인 캐시를 같이 써서 같은 플레이어 Id가 된다 → `CurrentPlayer.IsMainEditor` 아니면 프로필 `vp<dataPath 해시>`. 빌드·주 에디터 = 기본 프로필
- awaits 사이 `Leave` → `State != Connecting` 보고 그만둠
- `ResetStatics`(SubsystemRegistration) — 도메인 리로드 꺼도 남지 않게
- 승인 콜백 없음 — 인원 상한은 Relay 할당(연결 3)이 막는다

## 디버그 판 — `HudNetDebug`

- `Resources/UI/Base/HudNetDebug` — `GarrisonUILoader.Start` 주둔지에서 `SpawnHud(.., aboveWindows)`, `#if UNITY_EDITOR || DEVELOPMENT_BUILD`
- 처음 숨김, **F8** 토글. 왼쪽 위(20,−160) 300폭. 제목·상태 줄·코드 줄(코드 + 복사 = `systemCopyBuffer`, 호스트일 때만)·코드 입력 + 참가·호스트 + 끊기
- 입력칸 선택 중 `UIInputBlocker.Push`
- 프리팹은 `execute_code`로 생성(TMP `MonaS10 SDF`, `TMP_DefaultControls.CreateInputField`). 꾸밈 없음(개발용)

## 다음 (SPEC D-2~)

플레이어별 입력·프로필 → 주둔지 동기화(BaseSnapshot + 명령 RPC) → 기체 NetworkObject → 사격 → 적·월드 → 같이 출격. 씬 전환은 아직 NGO 씬 관리와 안 엮였다(D-7).
