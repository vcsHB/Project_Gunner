using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 개인 프로필 오가기 — <see cref="ProfileService"/> 위의 얇은 전송. 이름 붙은 메시지 하나(<see cref="MessageName"/>), JSON = <see cref="ProfileSnapshot"/>.
///
/// | 언제 | 무엇 |
/// |---|---|
/// | 게스트 연결됨 | <see cref="ProfileService.BeginGuest"/> → 호스트로 Join |
/// | 호스트가 Join 받음 | <see cref="ProfileService.AddRemote"/>(보낸 클라 번호) |
/// | 호스트 틱(1초에 한 번) | 담은 JSON이 지난번과 다른 게스트 → 그 게스트에게 Update(<see cref="ProfileService.TakeChanged"/>) |
/// | 게스트가 Update 받음 | <see cref="ProfileService.ReceiveFromHost"/>(자기 저장에 모아서 끼움) |
/// | 게스트 나감(호스트) | <see cref="ProfileService.RemoveRemote"/> |
/// | 세션 끝 | 호스트 = 게스트 프로필 전부 버림, 게스트 = <see cref="ProfileService.EndGuest"/> |
///
/// 조각내기·모으기는 <see cref="NetChannel"/>.
/// <see cref="NetSession"/>만 부른다. 혼자 하기는 여기를 안 지난다.
/// </summary>
public static class NetProfileTransport
{
    public const string MessageName = "gunner.profile";

    private const byte KindJoin = 1;   // 게스트 → 호스트
    private const byte KindUpdate = 2; // 호스트 → 게스트

    private static NetworkManager s_manager;
    private static readonly NetChannel s_channel = new(MessageName, ProfileWire.MaxChunks, HandleJson);
    private const float SendSeconds = 1f;

    private static readonly List<ulong> s_changedIds = new();
    private static readonly List<string> s_changedJsons = new();
    private static float s_nextSend;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_channel.Unregister();
        s_changedIds.Clear();
        s_changedJsons.Clear();
        s_nextSend = 0f;
    }

    /// <summary>NM을 만들었을 때(<see cref="NetSession"/>). 시작 뒤에 메시지 처리기를 건다.</summary>
    public static void Attach(NetworkManager nm)
    {
        s_manager = nm;
        s_channel.Unregister();
        nm.OnServerStarted += HandleStarted;
        nm.OnClientStarted += HandleStarted;
    }

    /// <summary>세션에서 NM을 뗐을 때(끊기·멈춤). 두 번 불러도 된다.</summary>
    public static void Detach(NetworkManager nm)
    {
        if (nm != null)
        {
            nm.OnServerStarted -= HandleStarted;
            nm.OnClientStarted -= HandleStarted;
            if (nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick -= HandleTick;
        }

        if (nm == s_manager || s_manager == null)
        {
            s_manager = null;
            s_channel.Unregister();
        }

        ProfileService.ClearRemote();
        ProfileService.EndGuest();
    }

    /// <summary>게스트: 호스트에 붙었다 — 내 프로필을 보낸다.</summary>
    public static void SendJoin(NetworkManager nm)
    {
        ProfileSnapshot mine = ProfileService.BeginGuest();
        s_channel.Send(nm, NetworkManager.ServerClientId, KindJoin, JsonUtility.ToJson(mine));
    }

    /// <summary>호스트: 게스트가 나갔다.</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_channel.Forget(clientId);
        ProfileService.RemoveRemote(clientId);
    }

    private static void HandleStarted()
    {
        NetworkManager nm = s_manager;
        if (nm == null || s_channel.IsRegistered || nm.CustomMessagingManager == null) return;

        s_channel.Register(nm);
        if (nm.IsServer && nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick += HandleTick;
    }

    // 호스트: 바뀐 게스트 프로필을 돌려보낸다 — 1초에 한 번, 담은 JSON이 지난번과 다를 때만(수동 표시 없이 격납고·지원·튜토리얼까지).
    private static void HandleTick()
    {
        NetworkManager nm = s_manager;
        if (nm == null || !nm.IsServer) return;
        if (Time.unscaledTime < s_nextSend) return;
        s_nextSend = Time.unscaledTime + SendSeconds;

        ProfileService.TakeChanged(s_changedIds, s_changedJsons);
        for (int i = 0; i < s_changedIds.Count; i++)
        {
            ulong clientId = s_changedIds[i];
            if (!nm.ConnectedClients.ContainsKey(clientId)) continue;
            s_channel.Send(nm, clientId, KindUpdate, s_changedJsons[i]);
        }
    }

    private static void HandleJson(ulong sender, byte kind, string json)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;
        if (kind != KindJoin && kind != KindUpdate) { Debug.LogWarning($"[NetProfile] {sender} — 모르는 종류 {kind}"); return; }

        ProfileSnapshot snapshot;
        try { snapshot = JsonUtility.FromJson<ProfileSnapshot>(json); }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[NetProfile] {sender}의 프로필을 못 읽음: {e.Message}");
            return;
        }
        if (snapshot == null) return;

        if (kind == KindJoin && nm.IsServer && sender != NetworkManager.ServerClientId)
        {
            ProfileService.AddRemote(sender, snapshot);
            Debug.Log($"[NetProfile] 게스트 {sender} 프로필 받음 (창고 {snapshot.personal.Count}칸, 격납고 {snapshot.hangar.Count}기)");
        }
        else if (kind == KindUpdate && !nm.IsServer && sender == NetworkManager.ServerClientId)
        {
            ProfileService.ReceiveFromHost(snapshot);
        }
    }
}
