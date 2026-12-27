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
/// | 호스트 틱(1초에 한 번) | 정규 JSON이 지난번과 다른 게스트 → 그 게스트에게 Update {판 번호, 프로필}(<see cref="ProfileService.TakeChanged"/>) |
/// | 게스트가 Update 받음 | <see cref="ProfileService.ReceiveFromHost"/>(개인 창고·지원 선택을 런타임에, 자기 저장에 모아서) |
/// | 게스트 틱(1초에 한 번)·기지 조작 직전 | 내가 고친 것 → Edit {받은 판 번호, 프로필}(<see cref="ProfileService.TakeLocalEdit"/>) |
/// | 호스트가 Edit 받음 | <see cref="ProfileService.AcceptEdit"/> — 판 번호가 맞을 때만 |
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
    private const byte KindUpdate = 2; // 호스트 → 게스트, Envelope
    private const byte KindEdit = 3;   // 게스트 → 호스트, Envelope

    /// <summary>Update·Edit의 몸 — 판 번호와 프로필.</summary>
    [System.Serializable]
    private sealed class Envelope
    {
        public int rev;
        public ProfileSnapshot profile;
    }

    private static NetworkManager s_manager;
    private static readonly NetChannel s_channel = new(MessageName, ProfileWire.MaxChunks, HandleJson);
    private const float SendSeconds = 1f;

    private static readonly List<ulong> s_changedIds = new();
    private static readonly List<string> s_changedJsons = new();
    private static readonly List<int> s_changedRevs = new();
    private static float s_nextSend;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_channel.Unregister();
        s_changedIds.Clear();
        s_changedJsons.Clear();
        s_changedRevs.Clear();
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
        if (nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick += HandleTick;
    }

    // 1초에 한 번. 호스트: 바뀐 게스트 프로필을 돌려보낸다(수동 표시 없이 격납고·지원·튜토리얼까지). 게스트: 내가 고친 것을 올린다.
    private static void HandleTick()
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;
        if (Time.unscaledTime < s_nextSend) return;
        s_nextSend = Time.unscaledTime + SendSeconds;

        if (!nm.IsServer)
        {
            PushEdit();
            return;
        }

        SendChangedNow();
    }

    /// <summary>
    /// 호스트: 바뀐 게스트 프로필을 지금 보낸다(판 번호가 오른다). 게스트 명령이 그 사람 사본을 바꾼 직후에 부른다 —
    /// 틱까지 기다리면 그 사이 옛 판 번호로 온 게스트 고침이 받아져 받은 물건이 사라지거나 둘이 된다.
    /// </summary>
    public static void SendChangedNow()
    {
        NetworkManager nm = s_manager;
        if (nm == null || !nm.IsServer || s_channel == null) return;

        ProfileService.TakeChanged(s_changedIds, s_changedJsons, s_changedRevs);
        for (int i = 0; i < s_changedIds.Count; i++)
        {
            ulong clientId = s_changedIds[i];
            if (!nm.ConnectedClients.ContainsKey(clientId)) continue;
            // 정규 JSON을 그대로 몸에 — 번호는 1..n이고 게스트가 새로 만든다
            s_channel.Send(nm, clientId, KindUpdate, "{\"rev\":" + s_changedRevs[i] + ",\"profile\":" + s_changedJsons[i] + "}");
        }
    }

    /// <summary>게스트: 고친 프로필이 있으면 지금 올린다. 기지 조작 직전에도 — 조작이 가리키는 창고 칸이 호스트 사본과 맞게(같은 파이프라 순서대로 간다).</summary>
    public static void PushEdit()
    {
        NetworkManager nm = s_manager;
        if (nm == null || nm.IsServer || !nm.IsConnectedClient || !s_channel.IsRegistered) return;

        ProfileSnapshot edit = ProfileService.TakeLocalEdit(out int rev);
        if (edit == null) return;
        s_channel.Send(nm, NetworkManager.ServerClientId, KindEdit, JsonUtility.ToJson(new Envelope { rev = rev, profile = edit }));
    }

    private static void HandleJson(ulong sender, byte kind, string json)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;
        if (kind != KindJoin && kind != KindUpdate && kind != KindEdit) { Debug.LogWarning($"[NetProfile] {sender} — 모르는 종류 {kind}"); return; }

        ProfileSnapshot snapshot;
        int rev = 0;
        try
        {
            if (kind == KindJoin) snapshot = JsonUtility.FromJson<ProfileSnapshot>(json);
            else
            {
                Envelope envelope = JsonUtility.FromJson<Envelope>(json);
                snapshot = envelope != null ? envelope.profile : null;
                rev = envelope != null ? envelope.rev : 0;
            }
        }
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
            ProfileService.ReceiveFromHost(rev, snapshot);
        }
        else if (kind == KindEdit && nm.IsServer && sender != NetworkManager.ServerClientId)
        {
            if (!ProfileService.AcceptEdit(sender, rev, snapshot)) Debug.Log($"[NetProfile] 게스트 {sender} 고침 버림(판 {rev}) — 호스트 판이 덮는다");
        }
    }
}
