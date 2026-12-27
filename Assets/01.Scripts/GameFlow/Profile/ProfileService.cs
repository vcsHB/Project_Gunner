using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 협동의 개인 프로필 — 넷코드를 모르는 쪽. 전송은 <c>NetProfileTransport</c>가 위에 얹는다. 혼자 하기는 이걸 한 번도 부르지 않는다.
///
/// | 쪽 | 하는 일 |
/// |---|---|
/// | 호스트 | 게스트가 참가 때 보낸 프로필(<see cref="ProfileSnapshot"/>)을 클라 번호별로 든다(<see cref="AddRemote"/>). 기지 것이 주인을 번호로 찾게 <see cref="PlayerDirectory"/>에 넣는다. 바뀐 것(<see cref="TakeChanged"/> — 정규 JSON 비교)을 판 번호를 올려 돌려보낸다. 게스트가 고친 것은 판 번호가 맞을 때만 받는다(<see cref="AcceptEdit"/>). 호스트 저장에는 안 들어간다 |
/// | 게스트 | 호스트 사본이 정본 — 받으면 개인 창고·지원 선택을 런타임에 입힌다(<see cref="ReceiveFromHost"/>, 주둔지에서만). 자기가 고친 것은 <see cref="TakeLocalEdit"/>로 올린다. 참가·나감은 <see cref="SaveSystem"/>의 게스트 저장으로(<see cref="BeginGuest"/>·<see cref="EndGuest"/>) |
///
/// 판 번호(rev) — 호스트가 사본을 바꿔 보낼 때마다 +1. 게스트는 받은 번호를 붙여 고친 것을 올리고, 그 사이 호스트가 바꿨으면(번호가 다르면) 버려진다 — 곧 올 호스트 판이 덮는다.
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
    private static readonly Dictionary<ulong, string> s_sent = new(); // 정규 JSON
    private static readonly Dictionary<ulong, int> s_rev = new();
    private static string s_guestKnown; // 게스트: 마지막으로 맞춘(받았거나 올린) 내 프로필의 정규 JSON
    private static int s_guestRev;
    private static ProfileSnapshot s_guestPending; // 씬을 여는 중에 온 호스트 판 — 열리면 입힌다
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
        s_rev.Clear();
        s_guestKnown = null;
        s_guestRev = 0;
        s_guestPending = null;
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
        s_sent[clientId] = ProfileSnapshot.Capture(profile, null).ToCanonicalJson(); // 받은 그대로는 돌려보내지 않는다
        s_rev[clientId] = 0;
        return profile;
    }

    /// <summary>게스트가 나갔다 — 프로필과 그 개체를 버린다(게스트 자기 저장에 이미 있다).</summary>
    public static void RemoveRemote(ulong clientId)
    {
        s_sent.Remove(clientId);
        s_rev.Remove(clientId);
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
    /// 마지막으로 맞춘 것과 달라진 게스트 프로필(클라 번호, 정규 JSON, 새 판 번호)을 꺼낸다 — 창고·격납고·지원 선택·안내 무엇이든.
    /// 꺼낸 것은 보낸 것으로 친다. 고치는 쪽이 따로 알릴 필요 없음.
    /// </summary>
    public static void TakeChanged(List<ulong> ids, List<string> jsons, List<int> revs)
    {
        ids.Clear();
        jsons.Clear();
        revs.Clear();
        foreach (KeyValuePair<ulong, PlayerProfile> kv in s_remote)
        {
            string json = ProfileSnapshot.Capture(kv.Value, null).ToCanonicalJson();
            if (s_sent.TryGetValue(kv.Key, out string last) && last == json) continue;
            ids.Add(kv.Key);
            jsons.Add(json);
        }
        for (int i = 0; i < ids.Count; i++)
        {
            s_sent[ids[i]] = jsons[i];
            int rev = (s_rev.TryGetValue(ids[i], out int r) ? r : 0) + 1;
            s_rev[ids[i]] = rev;
            revs.Add(rev);
        }
    }

    /// <summary>
    /// 게스트가 자기 프로필을 고쳐 올렸다(창고 정리·모듈·지원 선택…). <paramref name="rev"/>가 지금 판이면 사본을 갈아 끼운다 — 판 번호는 그대로(되돌려 보내지 않는다).
    /// 다르면(그 사이 호스트가 바꿨다) 버린다.
    /// </summary>
    public static bool AcceptEdit(ulong clientId, int rev, ProfileSnapshot snapshot)
    {
        if (snapshot == null || !s_remote.TryGetValue(clientId, out PlayerProfile profile)) return false;
        if (!s_rev.TryGetValue(clientId, out int current)) return false;
        s_sent.TryGetValue(clientId, out string sent);
        if (!CanAcceptEdit(current, rev, sent, ProfileSnapshot.Capture(profile, null).ToCanonicalJson())) return false;

        HashSet<uint> old = new();
        profile.CollectInstanceIds(old);
        snapshot.Clone().ApplyTo(profile);
        foreach (uint id in old) ItemInstanceRegistry.Release(id);

        s_sent[clientId] = ProfileSnapshot.Capture(profile, null).ToCanonicalJson();
        return true;
    }

    /// <summary>
    /// 게스트 고침을 받아도 되나 — 판 번호가 지금 것이고, 호스트 사본이 마지막으로 보낸 것(<paramref name="sentJson"/>) 그대로일 때만.
    /// 사본이 그 뒤 바뀌었으면(호스트가 명령·시뮬로 넣고 아직 안 보냄) 받으면 그 변화가 사라진다 — 버리고 다음 Update로 맞춘다.
    /// </summary>
    public static bool CanAcceptEdit(int currentRev, int editRev, string sentJson, string nowJson)
        => currentRev == editRev && sentJson != null && sentJson == nowJson;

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
        s_guestRev = 0;
        s_guestKnown = snapshot != null ? snapshot.ToCanonicalJson() : null;
        return snapshot;
    }

    /// <summary>
    /// 호스트가 바꾼 내 프로필(판 <paramref name="rev"/>) — 주둔지면 개인 창고·지원 선택을 입히고 자기 저장에 모아 쓴다.
    /// 씬을 여는 중이면 들고 있다가 열린 뒤에. 필드면 버린다(출격 결과와 엇갈린다) — 판 번호만 따라가 돌아와 올리는 것이 받아들여지게.
    /// </summary>
    public static void ReceiveFromHost(int rev, ProfileSnapshot snapshot)
    {
        if (!IsGuest || snapshot == null) return;
        s_guestRev = rev;
        s_guestPending = null;

        PlayerPilot pilot = PlayerPilot.Local;
        if (SceneFlow.IsLoading || pilot == null) { s_guestPending = snapshot; return; }
        if (!SceneFlow.IsInGarrison)
        {
            Debug.LogWarning("[ProfileService] 게스트 — 주둔지 밖이라 호스트 프로필을 버렸다.");
            return;
        }

        snapshot.ApplyPersonalTo(pilot.Profile);
        s_guestKnown = SaveSystem.CaptureLocalProfile().ToCanonicalJson();
        SaveSystem.QueueGuestProfile();
        OnHostProfileEvent?.Invoke(snapshot);
    }

    /// <summary>
    /// 게스트: 마지막으로 맞춘 뒤 내가 고친 프로필 — 있으면 (판 번호, 담은 것), 없으면 null. 호스트 기지를 비추는 주둔지에서만(그 전은 자기 기지 것이 섞인다).
    /// 꺼낸 것은 맞춘 것으로 친다.
    /// </summary>
    public static ProfileSnapshot TakeLocalEdit(out int rev)
    {
        if (s_guestPending != null && !SceneFlow.IsLoading && PlayerPilot.Local != null) ReceiveFromHost(s_guestRev, s_guestPending);

        rev = s_guestRev;
        if (!IsGuest || !BaseAuthority.IsMirror || PlayerPilot.Local == null || !SceneFlow.IsInGarrison || SceneFlow.IsLoading) return null;

        ProfileSnapshot mine = SaveSystem.CaptureLocalProfile();
        string json = mine.ToCanonicalJson();
        if (json == s_guestKnown) return null;
        s_guestKnown = json;
        return mine;
    }

    /// <summary>세션을 나왔다(까닭 무관) — 개인 것을 파일에 끼우고 자기 주둔지를 다시 읽는다(<see cref="SaveSystem.EndGuestSave"/>).</summary>
    public static void EndGuest()
    {
        if (!IsGuest) return;

        IsGuest = false;
        s_guestKnown = null;
        s_guestRev = 0;
        s_guestPending = null;
        SaveSystem.EndGuestSave(s_leaveMode);
    }

    #endregion
}
