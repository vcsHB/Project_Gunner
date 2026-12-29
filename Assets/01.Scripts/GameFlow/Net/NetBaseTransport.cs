using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 주둔지 — 기지는 호스트 것 하나. 이름 붙은 메시지 하나(<see cref="MessageName"/>, <see cref="NetChannel"/>).
///
/// | 종류 | 방향 | 무엇 |
/// |---|---|---|
/// | Snapshot | 호스트 → 게스트 | 호스트 시각 + "\n" + 기지 JSON(<see cref="BaseState.CaptureSyncJson"/>). 틱마다 보되 1초에 한 번·글이 바뀌었을 때만(조작을 받았으면 다음 틱, 건물·광맥 이벤트면 <see cref="PromptSeconds"/> 안에). 새 게스트에겐 바로, 안 바뀌어도 <see cref="KeepAliveSeconds"/>마다(시계) |
/// | Command | 게스트 → 호스트 | <see cref="BaseCommand"/> JSON. 호스트가 그 게스트 프로필로 실행(<see cref="BaseCommands.Execute"/>) |
/// | Reply | 호스트 → 게스트 | <see cref="BaseCommandReply"/> — 실패면 게스트가 토스트 |
///
/// 게스트는 첫 스냅샷에 자기 주둔지를 호스트 기지로 다시 연다(<see cref="BaseState.BeginMirror"/>, 주둔지에 있을 때만 — 아니면 들고 있다가). 그 뒤는 제자리에 입힌다(<see cref="BaseState.ApplyMirror"/>).
/// 시계는 호스트를 따른다(<see cref="WorldClock.FollowHost"/>). 끝나면 비춤을 끄고 시계를 놓는다 — 자기 기지는 게스트 저장이 다시 읽는다(<see cref="SaveSystem.EndGuestSave"/>).
/// 전부 상태 한 벌이라 어긋남이 쌓이지 않는다(대신 대역폭 — 건물 수백이면 차이만 보내기로).
/// </summary>
public static class NetBaseTransport
{
    public const string MessageName = "gunner.base";

    private const byte KindSnapshot = 1;
    private const byte KindCommand = 2;
    private const byte KindReply = 3;

    /// <summary>기지 한 벌 상한(조각 수) — 4 MiB.</summary>
    public const int MaxChunks = 1024;

    private const float SendSeconds = 1f;
    private const float KeepAliveSeconds = 10f;

    /// <summary>건물이 바뀌거나 맞았을 때 이만큼 안에 보낸다(전투 중 매 틱 통째로 보내지 않게 모은다).</summary>
    private const float PromptSeconds = 0.25f;

    private static NetworkManager s_manager;
    private static readonly NetChannel s_channel = new(MessageName, MaxChunks, HandleJson);

    // 호스트
    private static string s_lastJson;
    private static float s_nextSend;
    private static float s_nextKeepAlive;
    private static bool s_dirty;
    private static readonly HashSet<ulong> s_fresh = new();

    // 게스트
    private static BaseSnapshot s_pending;
    private static BaseSnapshot s_last; // 마지막에 입힌 것 — 확보 지역에 들어와 터를 켤 때 다시 입힌다(C-8)

    /// <summary>게스트: 호스트 스냅샷을 입혔다 — 확보 지역 필드가 터를 켤지 본다(<see cref="FieldSiteHost"/>).</summary>
    public static event System.Action OnMirrorAppliedEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_channel.Unregister();
        s_lastJson = null;
        s_nextSend = 0f;
        s_nextKeepAlive = 0f;
        s_dirty = false;
        s_fresh.Clear();
        s_pending = null;
        s_last = null;
        OnMirrorAppliedEvent = null;
        UnwatchBuildings();
        BaseAuthority.EndMirror();
    }

    /// <summary>NM을 만들었을 때(<see cref="NetSession"/>).</summary>
    public static void Attach(NetworkManager nm)
    {
        s_manager = nm;
        s_channel.Unregister();
        s_lastJson = null;
        s_fresh.Clear();
        s_pending = null;
        UnwatchBuildings();
        BaseState.OnBuildingChangedEvent += HandleBuildingEvent;
        BaseState.OnBuildingRemovedEvent += HandleBuildingEvent;
        BaseState.OnBuildingHealthChangedEvent += HandleBuildingEvent;
        BaseState.OnBuildingBrokenEvent += HandleBuildingEvent;
        BaseState.OnNodeChangedEvent += HandleNodeEvent;
        nm.OnServerStarted += HandleStarted;
        nm.OnClientStarted += HandleStarted;
    }

    private static void UnwatchBuildings()
    {
        BaseState.OnBuildingChangedEvent -= HandleBuildingEvent;
        BaseState.OnBuildingRemovedEvent -= HandleBuildingEvent;
        BaseState.OnBuildingHealthChangedEvent -= HandleBuildingEvent;
        BaseState.OnBuildingBrokenEvent -= HandleBuildingEvent;
        BaseState.OnNodeChangedEvent -= HandleNodeEvent;
    }

    // 호스트: 블럭·건물이 깨지거나 바뀌면(사격·습격·채굴) 1초를 다 기다리지 않는다 — PromptSeconds 안에.
    private static void HandleBuildingEvent(BuildingRecord _) => SendSoon();
    private static void HandleNodeEvent(int a, int b) => SendSoon();

    private static void SendSoon()
    {
        NetworkManager nm = s_manager;
        if (nm == null || !nm.IsServer || BaseAuthority.IsMirror) return;
        s_nextSend = Mathf.Min(s_nextSend, Time.unscaledTime + PromptSeconds);
    }

    /// <summary>세션에서 NM을 뗐을 때. 게스트면 비춤을 끄고 시계를 놓는다(프로필 쪽 <see cref="ProfileService.EndGuest"/>보다 먼저).</summary>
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
            UnwatchBuildings();
        }

        s_lastJson = null;
        s_fresh.Clear();
        s_pending = null;
        EndMirror();
    }

    /// <summary>호스트: 게스트가 붙었다 — 다음 틱에 기지 한 벌을 보낸다.</summary>
    public static void HandleClientJoined(ulong clientId)
    {
        s_fresh.Add(clientId);
        s_dirty = true;
    }

    /// <summary>호스트: 게스트가 나갔다.</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_fresh.Remove(clientId);
        s_channel.Forget(clientId);
    }

    /// <summary>호스트: 기지가 바뀌었다(조작 실행) — 1초를 기다리지 않고 다음 틱에 보낸다.</summary>
    public static void MarkDirty() => s_dirty = true;

    private static void HandleStarted()
    {
        NetworkManager nm = s_manager;
        if (nm == null || s_channel.IsRegistered || nm.CustomMessagingManager == null) return;

        s_channel.Register(nm);
        if (nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick += HandleTick;
    }

    private static void HandleTick()
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;

        if (nm.IsServer) TickHost(nm);
        else TryApplyPending();
    }

    private static void TickHost(NetworkManager nm)
    {
        if (nm.ConnectedClientsIds.Count <= 1) { s_lastJson = null; return; }
        if (SceneFlow.IsLoading) return;

        float now = Time.unscaledTime;
        if (!s_dirty && now < s_nextSend) return;
        s_nextSend = now + SendSeconds;
        s_dirty = false;

        string json = BaseState.Current.CaptureSyncJson();
        bool changed = json != s_lastJson;
        bool keepAlive = now >= s_nextKeepAlive;
        if (!changed && !keepAlive && s_fresh.Count == 0) return;

        s_lastJson = json;
        s_nextKeepAlive = now + KeepAliveSeconds;
        string text = WorldClock.NowMs + "\n" + json;

        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ulong id = ids[i];
            if (id == NetworkManager.ServerClientId) continue;
            if (changed || keepAlive || s_fresh.Contains(id)) s_channel.Send(nm, id, KindSnapshot, text);
        }
        s_fresh.Clear();
    }

    private static void HandleJson(ulong sender, byte kind, string json)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;

        bool fromHost = !nm.IsServer && sender == NetworkManager.ServerClientId;
        if (kind == KindSnapshot && fromHost) ReceiveSnapshot(json);
        else if (kind == KindReply && fromHost) BaseCommands.HandleReply(Parse<BaseCommandReply>(json));
        else if (kind == KindCommand && nm.IsServer && sender != NetworkManager.ServerClientId) ExecuteRemote(nm, sender, json);
        else Debug.LogWarning($"[NetBase] {sender} — 받을 수 없는 종류 {kind}");
    }

    private static T Parse<T>(string json) where T : class
    {
        try { return JsonUtility.FromJson<T>(json); }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[NetBase] {typeof(T).Name}을 못 읽음: {e.Message}");
            return null;
        }
    }

    // 호스트: 게스트 조작 — 그 게스트 프로필로 실행하고 답한다. 바뀐 것은 다음 틱 스냅샷이(프로필은 프로필 쪽이) 보낸다.
    private static void ExecuteRemote(NetworkManager nm, ulong sender, string json)
    {
        BaseCommand cmd = Parse<BaseCommand>(json);
        if (cmd == null) return;

        PlayerProfile who = ProfileService.FindRemote(sender);
        string reason;
        bool ok;
        if (who == null) { ok = false; reason = Localization.Get("ui.net.noProfile", "호스트가 아직 내 프로필을 받지 못했습니다"); }
        else if (SceneFlow.IsLoading) { ok = false; reason = Localization.Get("ui.net.hostAway", "호스트가 주둔지에 없습니다"); }
        else if (!BaseCommands.IsSiteAllowed(cmd, sender)) { ok = false; reason = Localization.Get("ui.net.hostAwaySite", "호스트가 그 기지에 없습니다"); } // 게스트가 선 곳이 아닌 터
        else ok = BaseCommands.Execute(cmd, who, out reason);

        if (ok)
        {
            MarkDirty();
            NetProfileTransport.SendChangedNow(); // 그 사람 사본이 바뀌었으면 판 번호를 바로 올린다 — 옛 판의 고침이 덮지 못하게
        }
        BaseCommandReply reply = new() { seq = cmd.seq, type = cmd.type, ok = ok, reason = ok ? null : reason, quiet = cmd.quiet };
        s_channel.Send(nm, sender, KindReply, JsonUtility.ToJson(reply));
    }

    /// <summary>게스트: 조작을 호스트로. 보냈으면 true.</summary>
    public static bool SendCommand(BaseCommand cmd)
    {
        NetworkManager nm = s_manager;
        if (nm == null || nm.IsServer || !nm.IsConnectedClient || !s_channel.IsRegistered) return false;
        // 조작이 가리키는 창고 칸이 호스트 사본과 맞게 프로필 편집을 먼저 — 같은 파이프라인이라 순서가 지켜진다
        NetProfileTransport.PushEdit();
        return s_channel.Send(nm, NetworkManager.ServerClientId, KindCommand, JsonUtility.ToJson(cmd));
    }

    #region 게스트

    private static void ReceiveSnapshot(string text)
    {
        int split = text.IndexOf('\n');
        if (split <= 0 || !long.TryParse(text.Substring(0, split), out long hostMs))
        {
            Debug.LogWarning("[NetBase] 기지 스냅샷 머리를 못 읽음");
            return;
        }

        BaseSnapshot snapshot;
        try { snapshot = JsonUtility.FromJson<BaseSnapshot>(text.Substring(split + 1)); }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[NetBase] 기지 스냅샷을 못 읽음: {e.Message}");
            return;
        }
        if (snapshot == null) return;

        // 시계는 주둔지에서만 맞춘다 — 필드의 타이머·연출이 출격 중에 튀지 않게
        if (SceneFlow.IsInGarrison && !SceneFlow.IsLoading) WorldClock.FollowHost(hostMs);
        s_pending = snapshot; // 밀린 것은 버린다 — 늘 한 벌 전체라 마지막 것만 입히면 된다
        TryApplyPending();
    }

    private static void TryApplyPending()
    {
        if (s_pending == null || SceneFlow.IsLoading || s_manager == null) return;

        if (BaseAuthority.IsMirror)
        {
            BaseSnapshot s = s_pending;
            s_pending = null;
            s_last = s;
            BaseState.Current.ApplyMirror(s);
            OnMirrorAppliedEvent?.Invoke();
            return;
        }

        // 처음 — 주둔지에서만 갈아 끼운다(필드에 있으면 돌아올 때)
        if (!SceneFlow.IsInGarrison) return;
        BaseSnapshot first = s_pending;
        s_pending = null;
        BeginMirror(first, ProfileService.IdFor(s_manager.LocalClientId));
    }

    // 자기 주둔지 → 호스트 기지. 개인 것(창고·격납고 — 세워 둔 기체는 씬을 떠날 때 격납고에 적힌다)은 담았다가 새 레지스트리에 다시 만든다.
    // 자기 수리 시설에 든 기체는 뺀다 — 집에 남는다(게스트 저장 PutProfile과 같은 판단).
    private static void BeginMirror(BaseSnapshot snapshot, int localId)
    {
        SceneFlow.ReloadGarrison(() =>
        {
            // 씬을 여는 사이 세션이 끝났으면 자기 기지 그대로 — 비춤을 켜면 혼자 하기에 남는다
            NetworkManager nm = s_manager;
            if (nm == null || nm.IsServer || !nm.IsConnectedClient || !ProfileService.IsGuest)
            {
                Debug.Log("[NetBase] 호스트 기지를 열기 전에 세션이 끝났다 — 자기 기지 그대로");
                return;
            }

            PlayerPilot pilot = PlayerPilot.Local;
            ProfileSnapshot mine = null;
            if (pilot != null)
            {
                mine = ProfileSnapshot.Capture(pilot.Profile, null);
                HashSet<uint> cores = new();
                foreach (RepairJob job in BaseState.Current.Repairs.Values)
                    if (job.coreInstanceId != 0) cores.Add(job.coreInstanceId);
                mine.RemoveMechasHolding(cores);
            }

            BaseState.ResetForNewGame();
            ItemInstanceRegistry.Clear();
            BaseAuthority.BeginMirror();
            BaseState.BeginMirror(snapshot);
            s_last = snapshot;

            if (pilot != null)
            {
                SetProfileId(pilot.Profile, localId);
                mine.ApplyTo(pilot.Profile);
            }
            Debug.Log($"[NetBase] 호스트 기지로 열었다 (건물 {snapshot.buildings.Count}, 내 번호 {localId})");
        });
    }

    private static void EndMirror()
    {
        WorldClock.StopFollowing();
        BaseCommands.ForgetPending();
        if (!BaseAuthority.IsMirror) return;

        s_last = null;
        BaseAuthority.EndMirror();
        if (BaseState.Current != null) BaseState.Current.SetStorageReadOnly(false);
        if (PlayerPilot.Local != null) SetProfileId(PlayerPilot.Local.Profile, PlayerProfile.LocalId);
    }

    /// <summary>게스트: 마지막 호스트 스냅샷을 지금 켠 터에 다시 입힌다 — 확보 지역에 들어와 터를 켠 직후. 없으면 false.</summary>
    public static bool ReapplyLast()
    {
        if (!BaseAuthority.IsMirror || s_last == null) return false;
        BaseState.Current.ApplyMirror(s_last);
        return true;
    }

    private static void SetProfileId(PlayerProfile profile, int id)
    {
        if (profile == null || profile.Id == id) return;
        PlayerDirectory.Unregister(profile);
        profile.Id = id;
        PlayerDirectory.Register(profile);
    }

    #endregion
}
