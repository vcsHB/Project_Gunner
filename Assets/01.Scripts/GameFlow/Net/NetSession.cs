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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        // 도메인 리로드를 끈 에디터에서 지난 플레이 값이 남지 않게
        State = NetSessionState.Offline;
        JoinCode = null;
        Status = "";
        s_manager = null;
        s_transport = null;
        OnStateChangedEvent = null;
    }

    public static async Task HostAsync()
    {
        if (State != NetSessionState.Offline) return;
        SetState(NetSessionState.Connecting, Localization.Get("net.status.hosting", "호스트 여는 중…"));
        try
        {
            if (!await SignInAsync()) return;

            Allocation alloc = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
            string code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
            if (State != NetSessionState.Connecting) return; // 기다리는 사이 끊기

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
            Fail(Describe(e));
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

        SetState(NetSessionState.Connecting, Localization.Get("net.status.joining", "참가하는 중…"));
        try
        {
            if (!await SignInAsync()) return;

            JoinAllocation alloc = await RelayService.Instance.JoinAllocationAsync(code);
            if (State != NetSessionState.Connecting) return;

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
            Fail(Describe(e));
        }
    }

    public static void Leave()
    {
        if (State == NetSessionState.Offline) return;
        Shutdown();
        SetState(NetSessionState.Offline, Localization.Get("net.status.left", "끊음"));
    }

    // ── 로그인 ─────────────────────────────────────

    private static async Task<bool> SignInAsync()
    {
        // 클라우드 프로젝트가 없으면 초기화가 늦게·불분명하게 실패한다 — 먼저 걸러 문구를 분명히
        if (string.IsNullOrEmpty(Application.cloudProjectId))
        {
            Fail(Localization.Get("net.status.need_cloud", "클라우드 프로젝트 연결 필요"));
            return false;
        }

        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            InitializationOptions options = new();
            string profile = AuthProfile();
            if (profile != null) options.SetProfile(profile);
            await UnityServices.InitializeAsync(options);
        }

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();

        return State == NetSessionState.Connecting;
    }

    /// <summary>
    /// 같은 PC의 Multiplayer Play Mode 창들은 로그인 캐시를 같이 써 같은 플레이어가 된다 — 가상 플레이어는 프로젝트 경로로 프로필을 가른다.
    /// 빌드·주 에디터는 기본 프로필.
    /// </summary>
    private static string AuthProfile()
    {
#if UNITY_EDITOR
        if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) return null;
        // 프로필 이름 = 영숫자·-·_ 30자 이하
        return "vp" + ((uint)Application.dataPath.GetHashCode()).ToString("x8");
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
        s_manager = go.AddComponent<NetworkManager>();
        s_manager.NetworkConfig ??= new NetworkConfig();
        s_manager.NetworkConfig.NetworkTransport = s_transport;

        s_manager.OnClientConnectedCallback += HandleClientConnected;
        s_manager.OnClientDisconnectCallback += HandleClientDisconnected;
    }

    private static void Shutdown()
    {
        JoinCode = null;
        if (s_manager == null) return;

        s_manager.OnClientConnectedCallback -= HandleClientConnected;
        s_manager.OnClientDisconnectCallback -= HandleClientDisconnected;
        s_manager.Shutdown();
        UnityEngine.Object.Destroy(s_manager.gameObject);
        s_manager = null;
        s_transport = null;
    }

    private static void HandleClientConnected(ulong clientId)
    {
        if (State == NetSessionState.Connecting && !s_manager.IsServer && clientId == s_manager.LocalClientId)
        {
            SetState(NetSessionState.Client, Localization.Get("net.status.client", "참가함"));
            return;
        }
        OnStateChangedEvent?.Invoke(); // 호스트: 인원 바뀜
    }

    private static void HandleClientDisconnected(ulong clientId)
    {
        if (s_manager == null) return;
        if (s_manager.IsServer && clientId != NetworkManager.ServerClientId)
        {
            OnStateChangedEvent?.Invoke();
            return;
        }

        // 내가 끊겼다(호스트가 나감·거절·시간 초과)
        string reason = s_manager.DisconnectReason;
        Shutdown();
        string text = Localization.Get("net.status.disconnected", "연결 끊김");
        SetState(NetSessionState.Offline, string.IsNullOrEmpty(reason) ? text : $"{text} ({reason})");
    }

    // ── 상태 ───────────────────────────────────────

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
        OnStateChangedEvent?.Invoke();
    }

    private static string Describe(Exception e)
    {
        return e switch
        {
            RelayServiceException r when r.Reason == RelayExceptionReason.JoinCodeNotFound || r.Reason == RelayExceptionReason.InvalidRequest
                => Localization.Get("net.status.bad_code", "참가 코드가 없거나 만료됨"),
            RelayServiceException r => Localization.Format("net.status.relay_error", "Relay 오류 ({0})", r.Reason),
            AuthenticationException a => Localization.Format("net.status.auth_error", "로그인 실패 ({0})", a.ErrorCode),
            ServicesInitializationException => Localization.Get("net.status.need_cloud", "클라우드 프로젝트 연결 필요"),
            RequestFailedException q => Localization.Format("net.status.request_error", "서비스 오류 ({0})", q.ErrorCode),
            _ => Localization.Format("net.status.error", "오류: {0}", e.Message),
        };
    }
}
