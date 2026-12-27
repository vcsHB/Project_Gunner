using System.Collections.Generic;
using Unity.Collections;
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
/// 받는 쪽은 길이를 먼저 본다 — 깨진 패킷은 버리고 그 보낸 이의 조립도 버린다.
/// <see cref="NetSession"/>만 부른다. 혼자 하기는 여기를 안 지난다.
/// </summary>
public static class NetProfileTransport
{
    public const string MessageName = "gunner.profile";

    private const byte KindJoin = 1;   // 게스트 → 호스트
    private const byte KindUpdate = 2; // 호스트 → 게스트

    private static NetworkManager s_manager;
    private static bool s_registered;
    private static readonly Dictionary<ulong, ProfileWire.Assembler> s_incoming = new();
    private const float SendSeconds = 1f;
    private const int HeaderBytes = 1 + 2 + 2 + 4; // kind, index, total, length

    private static readonly List<ulong> s_changedIds = new();
    private static readonly List<string> s_changedJsons = new();
    private static float s_nextSend;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_registered = false;
        s_incoming.Clear();
        s_changedIds.Clear();
        s_changedJsons.Clear();
        s_nextSend = 0f;
    }

    /// <summary>NM을 만들었을 때(<see cref="NetSession"/>). 시작 뒤에 메시지 처리기를 건다.</summary>
    public static void Attach(NetworkManager nm)
    {
        s_manager = nm;
        s_registered = false;
        s_incoming.Clear();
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
            if (s_registered && nm.CustomMessagingManager != null) nm.CustomMessagingManager.UnregisterNamedMessageHandler(MessageName);
        }

        if (nm == s_manager || s_manager == null)
        {
            s_manager = null;
            s_registered = false;
            s_incoming.Clear();
        }

        ProfileService.ClearRemote();
        ProfileService.EndGuest();
    }

    /// <summary>게스트: 호스트에 붙었다 — 내 프로필을 보낸다.</summary>
    public static void SendJoin(NetworkManager nm)
    {
        ProfileSnapshot mine = ProfileService.BeginGuest();
        Send(nm, NetworkManager.ServerClientId, KindJoin, JsonUtility.ToJson(mine));
    }

    /// <summary>호스트: 게스트가 나갔다.</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_incoming.Remove(clientId);
        ProfileService.RemoveRemote(clientId);
    }

    private static void HandleStarted()
    {
        NetworkManager nm = s_manager;
        if (nm == null || s_registered || nm.CustomMessagingManager == null) return;

        nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, HandleMessage);
        s_registered = true;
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
            Send(nm, clientId, KindUpdate, s_changedJsons[i]);
        }
    }

    private static void Send(NetworkManager nm, ulong to, byte kind, string json)
    {
        if (nm == null || nm.CustomMessagingManager == null) return;

        List<byte[]> chunks = ProfileWire.Split(json);
        if (chunks.Count > ProfileWire.MaxChunks)
        {
            Debug.LogWarning($"[NetProfile] 프로필이 너무 크다({chunks.Count}조각) — 안 보냄");
            return;
        }

        for (int i = 0; i < chunks.Count; i++)
        {
            byte[] part = chunks[i];
            using FastBufferWriter writer = new(part.Length + 16, Allocator.Temp);
            writer.WriteValueSafe(kind);
            writer.WriteValueSafe((ushort)i);
            writer.WriteValueSafe((ushort)chunks.Count);
            writer.WriteValueSafe(part.Length);
            writer.WriteBytesSafe(part, part.Length);
            nm.CustomMessagingManager.SendNamedMessage(MessageName, to, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }
    }

    private static void Drop(ulong sender, string why)
    {
        s_incoming.Remove(sender);
        Debug.LogWarning($"[NetProfile] {sender}의 깨진 패킷 버림 — {why}");
    }

    private static void HandleMessage(ulong sender, FastBufferReader reader)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;

        if (!reader.TryBeginRead(HeaderBytes)) { Drop(sender, "머리가 짧다"); return; }
        reader.ReadValue(out byte kind);
        reader.ReadValue(out ushort index);
        reader.ReadValue(out ushort total);
        reader.ReadValue(out int length);
        if (kind != KindJoin && kind != KindUpdate) { Drop(sender, $"모르는 종류 {kind}"); return; }
        if (length < 0 || length > ProfileWire.ChunkBytes) { Drop(sender, $"길이 {length}"); return; }
        if (!reader.TryBeginRead(length)) { Drop(sender, "본문이 짧다"); return; }
        byte[] data = new byte[length];
        reader.ReadBytes(ref data, length);

        if (!s_incoming.TryGetValue(sender, out ProfileWire.Assembler assembler))
            s_incoming[sender] = assembler = new ProfileWire.Assembler();
        if (!assembler.Add(index, total, data, out string json)) return;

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
