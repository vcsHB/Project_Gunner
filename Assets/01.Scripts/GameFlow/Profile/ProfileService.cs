using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 협동의 개인 프로필 — 넷코드를 모르는 쪽. 전송은 <c>NetProfileTransport</c>가 위에 얹는다. 혼자 하기는 이걸 한 번도 부르지 않는다.
///
/// | 쪽 | 하는 일 |
/// |---|---|
/// | 호스트 | 게스트가 참가 때 보낸 프로필(<see cref="ProfileSnapshot"/>)을 클라 번호별로 든다(<see cref="AddRemote"/>). 기지 것이 주인을 번호로 찾게 <see cref="PlayerDirectory"/>에 넣는다. 바뀐 것(<see cref="TakeChanged"/> — 담은 JSON 비교)을 돌려보낸다. 호스트 저장에는 안 들어간다 |
/// | 게스트 | 참가·나감·호스트가 바꾼 것을 <see cref="SaveSystem"/>의 게스트 저장으로 넘긴다(<see cref="BeginGuest"/>·<see cref="ReceiveFromHost"/>·<see cref="EndGuest"/>) |
///
/// 프로필 번호(<see cref="PlayerProfile.Id"/>) = 클라 번호 + 1 — 호스트(클라 0)가 <see cref="PlayerProfile.LocalId"/>.
/// 세션 상태라 정적(프로세스당 하나). 플레이어별 상태는 각 <see cref="PlayerProfile"/>에 있고 여기는 번호로 가리키기만 한다.
/// </summary>
public static class ProfileService
{
    /// <summary>세션을 끝낼 때 게스트 저장을 어떻게 맺나.</summary>
    public enum LeaveMode
    {
        /// <summary>끊기·끊김 — 개인 것을 파일에 끼우고 자기 주둔지를 다시 읽는다.</summary>
        Reload = 0,
        /// <summary>타이틀로 — 끼우기만(곧 타이틀에서 다시 읽는다).</summary>
        Keep = 1,
        /// <summary>새 게임 — 파일을 버리니 아무것도 안 쓴다.</summary>
        Discard = 2,
    }

    private static readonly Dictionary<ulong, PlayerProfile> s_remote = new();
    private static readonly Dictionary<ulong, string> s_sent = new();
    private static LeaveMode s_leaveMode;

    /// <summary>이 실행이 남의 세션에 참가 중 — 자기 저장의 기지 부분을 쓰지 않는다(<see cref="SaveSystem"/>).</summary>
    public static bool IsGuest { get; private set; }

    /// <summary>게스트: 호스트가 바꾼 내 프로필이 왔다(저장에 넘긴 뒤). 화면 쪽이 듣는다.</summary>
    public static event Action<ProfileSnapshot> OnHostProfileEvent;

    /// <summary>
    /// 게임 흐름이 세션을 끝내 달라고 한다(타이틀로·새 게임) — 넷 쪽(<c>NetSession</c>)이 듣고 끊는다.
    /// 게임 흐름은 넷코드를 모르게 이 이벤트로만.
    /// </summary>
    public static event Action OnLeaveRequestEvent;

    /// <summary>호스트: 들고 있는 게스트 프로필(클라 번호 → 프로필).</summary>
    public static IReadOnlyDictionary<ulong, PlayerProfile> Remote => s_remote;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_remote.Clear();
        s_sent.Clear();
        s_leaveMode = LeaveMode.Reload;
        IsGuest = false;
        OnHostProfileEvent = null;
        OnLeaveRequestEvent = null;
    }

    public static int IdFor(ulong clientId) => (int)clientId + PlayerProfile.LocalId;

    /// <summary>
    /// 세션을 끝낸다(있으면) — 호스트는 게스트 프로필을 버리고(레지스트리를 비우기 전에), 게스트는 <paramref name="mode"/>대로 저장을 맺는다.
    /// 듣는 쪽이 같은 호출 안에서 끊는다(<see cref="EndGuest"/>까지).
    /// </summary>
    public static void RequestLeave(LeaveMode mode)
    {
        s_leaveMode = mode;
        try
        {
            OnLeaveRequestEvent?.Invoke();

            // 넷 쪽이 없었어도 상태는 남기지 않는다
            ClearRemote();
            if (IsGuest) EndGuest();
        }
        finally { s_leaveMode = LeaveMode.Reload; }
    }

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
        s_sent[clientId] = JsonUtility.ToJson(ProfileSnapshot.Capture(profile, null)); // 받은 그대로는 돌려보내지 않는다
        return profile;
    }

    /// <summary>게스트가 나갔다 — 프로필과 그 개체를 버린다(게스트 자기 저장에 이미 있다).</summary>
    public static void RemoveRemote(ulong clientId)
    {
        s_sent.Remove(clientId);
        if (!s_remote.TryGetValue(clientId, out PlayerProfile profile)) return;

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

    /// <summary>
    /// 마지막으로 보낸 것과 달라진 게스트 프로필(클라 번호, JSON)을 꺼낸다 — 창고·격납고·지원 선택·안내 무엇이든.
    /// 꺼낸 것은 보낸 것으로 친다. 고치는 쪽이 따로 알릴 필요 없음.
    /// </summary>
    public static void TakeChanged(List<ulong> ids, List<string> jsons)
    {
        ids.Clear();
        jsons.Clear();
        foreach (KeyValuePair<ulong, PlayerProfile> kv in s_remote)
        {
            string json = JsonUtility.ToJson(ProfileSnapshot.Capture(kv.Value, null));
            if (s_sent.TryGetValue(kv.Key, out string last) && last == json) continue;
            ids.Add(kv.Key);
            jsons.Add(json);
        }
        for (int i = 0; i < ids.Count; i++) s_sent[ids[i]] = jsons[i];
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

    /// <summary>참가했다 — 참가 시점 저장을 쓰고(<see cref="SaveSystem.BeginGuestSave"/>) 보낼 프로필을 담는다.</summary>
    public static ProfileSnapshot BeginGuest()
    {
        ProfileSnapshot snapshot = SaveSystem.BeginGuestSave();
        IsGuest = true;
        return snapshot;
    }

    /// <summary>호스트가 바꾼 내 프로필 — 자기 저장 파일의 프로필 부분에 쓴다(모아서).</summary>
    public static void ReceiveFromHost(ProfileSnapshot snapshot)
    {
        if (!IsGuest || snapshot == null) return;

        if (SaveSystem.QueueHostProfile(snapshot)) OnHostProfileEvent?.Invoke(snapshot);
    }

    /// <summary>세션을 나왔다(까닭 무관) — 개인 것을 파일에 끼우고 자기 주둔지를 다시 읽는다(<see cref="SaveSystem.EndGuestSave"/>).</summary>
    public static void EndGuest()
    {
        if (!IsGuest) return;

        IsGuest = false;
        SaveSystem.EndGuestSave(s_leaveMode);
    }

    #endregion
}
