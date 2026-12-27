using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 협동의 개인 프로필 — 넷코드를 모르는 쪽. 전송은 <c>NetProfileTransport</c>가 위에 얹는다. 혼자 하기는 이걸 한 번도 부르지 않는다.
///
/// | 쪽 | 하는 일 |
/// |---|---|
/// | 호스트 | 게스트가 참가 때 보낸 프로필(<see cref="ProfileSnapshot"/>)을 클라 번호별로 든다(<see cref="AddRemote"/>). 기지 것이 주인을 번호로 찾게 <see cref="PlayerDirectory"/>에 넣는다. 바뀌면(<see cref="MarkDirty"/>, 개인 창고는 저절로) 돌려보낸다. 호스트 저장에는 안 들어간다 |
/// | 게스트 | 참가 = 자기 저장을 한 번 쓰고(참가 시점) 프로필을 보낸다(<see cref="BeginGuest"/>). 세션 동안 자기 저장은 호스트가 돌려준 프로필로만 쓴다(<see cref="ReceiveFromHost"/>) — 기지 부분은 참가 시점 그대로. 나가면 바뀐 게 있으면 자기 저장을 다시 읽는다 |
///
/// 프로필 번호(<see cref="PlayerProfile.Id"/>) = 클라 번호 + 1 — 호스트(클라 0)가 <see cref="PlayerProfile.LocalId"/>.
/// 세션 상태라 정적(프로세스당 하나). 플레이어별 상태는 각 <see cref="PlayerProfile"/>에 있고 여기는 번호로 가리키기만 한다.
/// </summary>
public static class ProfileService
{
    private static readonly Dictionary<ulong, PlayerProfile> s_remote = new();
    private static readonly Dictionary<ulong, Action<int>> s_storageHooks = new();
    private static readonly HashSet<ulong> s_dirty = new();

    /// <summary>이 실행이 남의 세션에 참가 중 — 자기 저장의 기지 부분을 쓰지 않는다(<see cref="SaveSystem"/>).</summary>
    public static bool IsGuest { get; private set; }

    /// <summary>게스트: 이번 세션에 호스트가 프로필을 바꿔 보냈다 — 나갈 때 저장을 다시 읽는다.</summary>
    public static bool HostChanged { get; private set; }

    /// <summary>게스트: 호스트가 바꾼 프로필이 왔다(저장에 쓴 뒤). 화면 쪽이 듣는다.</summary>
    public static event Action<ProfileSnapshot> OnHostProfileEvent;

    /// <summary>호스트: 들고 있는 게스트 프로필(클라 번호 → 프로필).</summary>
    public static IReadOnlyDictionary<ulong, PlayerProfile> Remote => s_remote;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_remote.Clear();
        s_storageHooks.Clear();
        s_dirty.Clear();
        IsGuest = false;
        HostChanged = false;
        OnHostProfileEvent = null;
    }

    public static int IdFor(ulong clientId) => (int)clientId + PlayerProfile.LocalId;

    #region 호스트

    public static PlayerProfile FindRemote(ulong clientId) => s_remote.TryGetValue(clientId, out PlayerProfile p) ? p : null;

    /// <summary>게스트 프로필을 받는다 — 개체를 이 레지스트리에 새 번호로 만든다. 같은 클라가 다시 보내면 갈아 끼운다.</summary>
    public static PlayerProfile AddRemote(ulong clientId, ProfileSnapshot snapshot)
    {
        if (snapshot == null) return null;

        RemoveRemote(clientId);

        PlayerProfile profile = new() { Id = IdFor(clientId) };
        snapshot.Clone().ApplyTo(profile);
        s_remote[clientId] = profile;
        PlayerDirectory.Register(profile);

        Action<int> hook = _ => s_dirty.Add(clientId);
        profile.Storage.OnSlotChangedEvent += hook;
        s_storageHooks[clientId] = hook;
        return profile;
    }

    /// <summary>게스트가 나갔다 — 프로필과 그 개체를 버린다(게스트 자기 저장에 이미 있다).</summary>
    public static void RemoveRemote(ulong clientId)
    {
        if (!s_remote.TryGetValue(clientId, out PlayerProfile profile)) return;

        if (s_storageHooks.TryGetValue(clientId, out Action<int> hook)) profile.Storage.OnSlotChangedEvent -= hook;
        s_storageHooks.Remove(clientId);
        s_dirty.Remove(clientId);
        PlayerDirectory.Unregister(profile);

        HashSet<uint> ids = new();
        profile.CollectInstanceIds(ids);
        foreach (uint id in ids) ItemInstanceRegistry.Release(id);

        s_remote.Remove(clientId);
    }

    /// <summary>세션이 끝났다(호스트) — 게스트 프로필 전부 버린다.</summary>
    public static void ClearRemote()
    {
        List<ulong> ids = new(s_remote.Keys);
        for (int i = 0; i < ids.Count; i++) RemoveRemote(ids[i]);
    }

    /// <summary>호스트가 게스트 프로필을 고쳤다 — 다음 틱에 돌려보낸다. 개인 창고 칸 변경은 저절로 온다. 격납고·지원 선택을 고치는 쪽은 직접 부른다.</summary>
    public static void MarkDirty(PlayerProfile profile)
    {
        if (profile == null) return;
        foreach (KeyValuePair<ulong, PlayerProfile> kv in s_remote)
            if (kv.Value == profile) { s_dirty.Add(kv.Key); return; }
    }

    /// <summary>돌려보낼 게스트(클라 번호)를 꺼낸다. 꺼내면 비운다.</summary>
    public static void TakeDirty(List<ulong> into)
    {
        into.AddRange(s_dirty);
        s_dirty.Clear();
    }

    /// <summary>게스트 프로필을 보낼 모양으로 담는다. 없으면 null.</summary>
    public static ProfileSnapshot CaptureRemote(ulong clientId)
        => s_remote.TryGetValue(clientId, out PlayerProfile profile) ? ProfileSnapshot.Capture(profile, null) : null;

    /// <summary>게스트 프로필이 붙잡은 개체 — 새 판에 레지스트리를 비울 때 남긴다(<see cref="PlayerPilot.CollectPersistentInstances"/>).</summary>
    public static void CollectInstanceIds(ICollection<uint> into)
    {
        foreach (PlayerProfile profile in s_remote.Values) profile.CollectInstanceIds(into);
    }

    #endregion

    #region 게스트

    /// <summary>
    /// 참가했다 — 지금 상태로 자기 저장을 한 번 쓰고(참가 시점), 보낼 프로필을 담는다. 그 뒤로 자기 저장은 프로필만 바뀐다.
    /// </summary>
    public static ProfileSnapshot BeginGuest()
    {
        SaveSystem.SaveGarrison();
        ProfileSnapshot snapshot = SaveSystem.CaptureLocalProfile();
        IsGuest = true;
        HostChanged = false;
        return snapshot;
    }

    /// <summary>호스트가 바꾼 내 프로필 — 자기 저장 파일의 프로필 부분에 쓴다.</summary>
    public static void ReceiveFromHost(ProfileSnapshot snapshot)
    {
        if (!IsGuest || snapshot == null) return;

        HostChanged = true;
        SaveSystem.WriteGuestProfile(snapshot);
        OnHostProfileEvent?.Invoke(snapshot);
    }

    /// <summary>세션을 나왔다. 호스트가 바꾼 게 있으면 자기 저장을 다시 읽는다 — 손에 든 프로필은 참가 전 것이라.</summary>
    public static void EndGuest()
    {
        if (!IsGuest) return;

        IsGuest = false;
        bool changed = HostChanged;
        HostChanged = false;
        if (changed) SaveSystem.ReloadFromSave();
    }

    #endregion
}
