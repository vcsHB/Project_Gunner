using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

public enum NetSessionState
{
    Offline,
    Connecting,
    Host,
    Client,
}

/// <summary>
/// 협동 세션 — 호스트(Relay 할당 + 참가 코드) / 코드로 참가 / 끊기.
/// 혼자 하기는 이걸 한 번도 부르지 않는다 — <see cref="NetworkManager"/>는 호스트·참가 때 처음 만들고 끊으면 없앤다.
/// 게임 고리는 이 클래스를 몰라야 한다(네트워크 없이 지금 경로 그대로).
/// 세션은 프로세스당 하나라 정적. 플레이어별 상태는 여기 두지 않는다.
/// </summary>
public static class NetSession
{
    public const int MaxPlayers = 4;

    // dtls = 암호화. Relay 기본 권장.
    private const string RelayProtocol = "dtls";

    public static NetSessionState State { get; private set; } = NetSessionState.Offline;
    /// <summary>호스트일 때만. 참가자는 비어 있다.</summary>
    public static string JoinCode { get; private set; }
    /// <summary>마지막 상태·실패 문구(표시용, 로컬라이즈된 것).</summary>
    public static string Status { get; private set; } = "";
    public static bool IsOnline => State == NetSessionState.Host || State == NetSessionState.Client;
    public static bool IsBusy => State == NetSessionState.Connecting;
    public static int PlayerCount => s_manager != null && s_manager.IsServer ? s_manager.ConnectedClientsIds.Count : IsOnline ? -1 : 0;

    public static event Action OnStateChangedEvent;

    private static NetworkManager s_manager;
    private static UnityTransport s_transport;

    // 시도 번호 — 호스트·참가·끊기·플레이 끝마다 오른다. await에서 돌아온 이어짐이 자기 번호가 아니면
    // (그 사이 끊고 다시 시작했거나 플레이가 끝났으면) 아무것도 건드리지 않고 그만둔다.
    private static int s_attempt;
    private static Task s_initTask;
    private static Task s_signInTask;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        // 도메인 리로드를 끈 에디터에서 지난 플레이 값이 남지 않게
        State = NetSessionState.Offline;
        JoinCode = null;
        Status = "";
        s_manager = null;
        s_transport = null;
        s_attempt = 0;
        s_initTask = null;
        s_signInTask = null;
        OnStateChangedEvent = null;

        // 에디터에서는 플레이를 멈출 때도 불린다 — 남은 await가 편집 모드에서 NM을 만들지 않게
        Application.quitting -= HandleQuitting;
        Application.quitting += HandleQuitting;
    }

    // 타이틀로·새 게임 — 세션을 먼저 끊게(ProfileService는 넷을 모른다). ProfileService가 SubsystemRegistration에서 비운 뒤에 건다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void HookProfileLeave()
    {
        ProfileService.OnLeaveRequestEvent -= Leave;
        ProfileService.OnLeaveRequestEvent += Leave;
    }

    private static void HandleQuitting() => s_attempt++;

    private static bool IsCurrent(int attempt) => attempt == s_attempt && Application.isPlaying;

    public static async Task HostAsync()
    {
        if (State != NetSessionState.Offline) return;
        int attempt = ++s_attempt;
        SetState(NetSessionState.Connecting, Localization.Get("net.status.hosting", "호스트 여는 중…"));
        try
        {
            if (!await SignInAsync(attempt)) return;

            Allocation alloc = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
            if (!IsCurrent(attempt)) return;
            string code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
            if (!IsCurrent(attempt)) return;

            CreateManager();
            s_transport.SetRelayServerData(AllocationUtils.ToRelayServerData(alloc, RelayProtocol));
            if (!s_manager.StartHost())
            {
                Fail(Localization.Get("net.status.host_failed", "호스트 시작 실패"));
                return;
            }
            JoinCode = code;
            SetState(NetSessionState.Host, Localization.Get("net.status.host", "호스트"));
        }
        catch (Exception e)
        {
            if (IsCurrent(attempt)) Fail(Describe(e, false));
        }
    }

    public static async Task JoinAsync(string code)
    {
        if (State != NetSessionState.Offline) return;
        code = code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
        {
            SetState(NetSessionState.Offline, Localization.Get("net.status.need_code", "참가 코드를 넣으세요"));
            return;
        }

        int attempt = ++s_attempt;
        SetState(NetSessionState.Connecting, Localization.Get("net.status.joining", "참가하는 중…"));
        try
        {
            if (!await SignInAsync(attempt)) return;

            JoinAllocation alloc = await RelayService.Instance.JoinAllocationAsync(code);
            if (!IsCurrent(attempt)) return;

            CreateManager();
            s_transport.SetRelayServerData(AllocationUtils.ToRelayServerData(alloc, RelayProtocol));
            if (!s_manager.StartClient())
            {
                Fail(Localization.Get("net.status.join_failed", "참가 실패"));
                return;
            }
            // 연결 확정은 OnClientConnected에서 — 그 전까지는 Connecting
        }
        catch (Exception e)
        {
            if (IsCurrent(attempt)) Fail(Describe(e, true));
        }
    }

    public static void Leave()
    {
        if (State == NetSessionState.Offline) return;
        s_attempt++;
        Shutdown();
        SetState(NetSessionState.Offline, Localization.Get("net.status.left", "끊음"));
    }

    // ── 로그인 ─────────────────────────────────────

    /// <returns>로그인됐고 시도가 아직 유효하면 true.</returns>
    private static async Task<bool> SignInAsync(int attempt)
    {
        // 클라우드 프로젝트가 없으면 초기화가 늦게·불분명하게 실패한다 — 먼저 걸러 문구를 분명히
        if (string.IsNullOrEmpty(Application.cloudProjectId))
        {
            Fail(Localization.Get("net.status.need_cloud", "클라우드 프로젝트 연결 필요"));
            return false;
        }

        // 지난 시도가 남긴 진행 중 작업은 다시 쓴다(겹쳐 부르면 SDK가 예외)
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            if (s_initTask == null || s_initTask.IsCompleted)
            {
                InitializationOptions options = new();
                string profile = AuthProfile();
                if (profile != null) options.SetProfile(profile);
                s_initTask = UnityServices.InitializeAsync(options);
            }
            await s_initTask;
            if (!IsCurrent(attempt)) return false;
        }

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            if (s_signInTask == null || s_signInTask.IsCompleted)
                s_signInTask = AuthenticationService.Instance.SignInAnonymouslyAsync();
            await s_signInTask;
        }

        return IsCurrent(attempt);
    }

    /// <summary>
    /// 같은 PC의 Multiplayer Play Mode 창들은 로그인 캐시를 같이 써 같은 플레이어가 된다 — 가상 플레이어는 프로젝트 경로로 프로필을 가른다.
    /// 빌드·주 에디터는 기본 프로필.
    /// </summary>
    private static string AuthProfile()
    {
#if UNITY_EDITOR
        if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) return null;
        // 프로필 이름 = 영숫자·-·_ 30자 이하. string.GetHashCode는 실행마다 달라질 수 있어 FNV-1a
        uint hash = 2166136261;
        foreach (char c in Application.dataPath)
        {
            hash ^= c;
            hash *= 16777619;
        }
        return "vp" + hash.ToString("x8");
#else
        return null;
#endif
    }

    // ── NetworkManager 수명 ───────────────────────

    private static void CreateManager()
    {
        if (s_manager != null) return;

        GameObject go = new("NetworkManager");
        UnityEngine.Object.DontDestroyOnLoad(go);
        s_transport = go.AddComponent<UnityTransport>();
        NetworkManager nm = go.AddComponent<NetworkManager>();
        nm.NetworkConfig ??= new NetworkConfig();
        nm.NetworkConfig.NetworkTransport = s_transport;
        // 씬은 각자 SceneFlow로 — 같이 출격(NGO 씬 관리)을 붙이기 전까지 호스트 씬으로 끌려가지 않게
        nm.NetworkConfig.EnableSceneManagement = false;

        nm.OnClientConnectedCallback += HandleClientConnected;
        nm.OnClientDisconnectCallback += HandleClientDisconnected;
        nm.OnTransportFailure += HandleTransportFailure;
        nm.OnServerStopped += _ => HandleStopped(nm);
        nm.OnClientStopped += _ => HandleStopped(nm);
        NetBaseTransport.Attach(nm);
        NetProfileTransport.Attach(nm);
        NetMechaTransport.Attach(nm);
        NetWorldTransport.Attach(nm);
        s_manager = nm;
    }

    /// <summary>
    /// 지금 세션을 놓는다. NM은 바로 없애지 않고 멈춤 콜백(<see cref="HandleStopped"/>)에서 — 끊김 사유가 상대에게 갈 틈을 준다.
    /// </summary>
    private static void Shutdown()
    {
        NetworkManager nm = Detach();
        if (nm == null) return;

        if (nm.ShutdownInProgress) return; // 멈춤 콜백이 없앤다
        if (nm.IsListening) nm.Shutdown();
        else UnityEngine.Object.Destroy(nm.gameObject); // 시작 못 함 — 멈춤 콜백이 안 온다
    }

    /// <summary>지금 세션에서 NM을 떼어 낸다(멈추지는 않음).</summary>
    private static NetworkManager Detach()
    {
        JoinCode = null;
        NetworkManager nm = s_manager;
        s_manager = null;
        s_transport = null;
        if (nm == null) return null;

        nm.OnClientConnectedCallback -= HandleClientConnected;
        nm.OnClientDisconnectCallback -= HandleClientDisconnected;
        nm.OnTransportFailure -= HandleTransportFailure;
        NetWorldTransport.Detach(nm); // 적 비춤·거울 전리품 먼저 — 게스트 쪽 개체가 프로필 되읽기에 끼지 않게
        NetMechaTransport.Detach(nm); // 남의 기체 먼저 — 프로필 쪽 저장·되읽기에 비춤 기체·개체가 끼지 않게
        NetBaseTransport.Detach(nm); // 비춤을 먼저 끈다 — 프로필 쪽이 게스트 저장을 맺으며 자기 주둔지를 다시 읽는다
        NetProfileTransport.Detach(nm);
        return nm;
    }

    private static void HandleStopped(NetworkManager nm)
    {
        if (nm == null) return;
        if (nm == s_manager)
        {
            // 우리가 끊지 않았는데 멈췄다(전송이 죽음 등) — 남은 "호스트 · n/4"를 지운다
            string reason = nm.DisconnectReason;
            s_attempt++;
            Detach();
            SetDisconnected(reason);
        }
        if (Application.isPlaying) UnityEngine.Object.Destroy(nm.gameObject); // 호스트는 두 번 온다 — 두 번 불러도 됨
    }

    private static void HandleClientConnected(ulong clientId)
    {
        if (s_manager == null) return;
        if (State == NetSessionState.Connecting && !s_manager.IsServer && clientId == s_manager.LocalClientId)
        {
            SetState(NetSessionState.Client, Localization.Get("net.status.client", "참가함"));
            NetProfileTransport.SendJoin(s_manager);
            return;
        }
        if (s_manager.IsServer && clientId != NetworkManager.ServerClientId)
        {
            NetBaseTransport.HandleClientJoined(clientId);
            NetWorldTransport.HandleClientJoined(clientId);
        }
        OnStateChangedEvent?.Invoke(); // 호스트: 인원 바뀜
    }

    private static void HandleClientDisconnected(ulong clientId)
    {
        if (s_manager == null) return;
        if (s_manager.IsServer && clientId != NetworkManager.ServerClientId)
        {
            NetMechaTransport.HandleClientLeft(clientId);
            NetWorldTransport.HandleClientLeft(clientId);
            NetBaseTransport.HandleClientLeft(clientId);
            NetProfileTransport.HandleClientLeft(clientId);
            OnStateChangedEvent?.Invoke();
            return;
        }

        // 내가 끊겼다(호스트가 나감·거절·시간 초과)
        string reason = s_manager.DisconnectReason;
        s_attempt++;
        Shutdown();
        SetDisconnected(reason);
    }

    private static void HandleTransportFailure()
    {
        if (s_manager == null) return;
        s_attempt++;
        Fail(Localization.Get("net.status.transport_failed", "전송 실패"));
    }

    // ── 상태 ───────────────────────────────────────

    private static void SetDisconnected(string reason)
    {
        string text = Localization.Get("net.status.disconnected", "연결 끊김");
        SetState(NetSessionState.Offline, string.IsNullOrEmpty(reason) ? text : $"{text} ({reason})");
    }

    private static void Fail(string message)
    {
        Shutdown();
        SetState(NetSessionState.Offline, message);
        Debug.LogWarning($"[NetSession] {message}");
    }

    private static void SetState(NetSessionState state, string status)
    {
        State = state;
        Status = status ?? "";
        GameTime.SetPauseAllowed(!IsOnline); // 협동 중엔 멈춤·멈칫 없음 — 호스트 timeScale이 손님 시계까지 끌지 않게
        OnStateChangedEvent?.Invoke();
    }

    /// <param name="joining">참가 중 — InvalidRequest를 "코드 틀림"으로 읽는 건 참가 때만.</param>
    private static string Describe(Exception e, bool joining)
    {
        return e switch
        {
            RelayServiceException r when r.Reason == RelayExceptionReason.JoinCodeNotFound
                || (joining && r.Reason == RelayExceptionReason.InvalidRequest)
                => Localization.Get("net.status.bad_code", "참가 코드가 없거나 만료됨"),
            RelayServiceException r => Localization.Format("net.status.relay_error", "Relay 오류 ({0})", r.Reason),
            AuthenticationException a => Localization.Format("net.status.auth_error", "로그인 실패 ({0})", a.ErrorCode),
            ServicesInitializationException => Localization.Get("net.status.need_cloud", "클라우드 프로젝트 연결 필요"),
            RequestFailedException q => Localization.Format("net.status.request_error", "서비스 오류 ({0})", q.ErrorCode),
            _ => Localization.Format("net.status.error", "오류: {0}", e.Message),
        };
    }
}
