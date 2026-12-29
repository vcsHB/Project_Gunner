using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 세계 — 시드·판 자리. 종류 값 <see cref="KindSeed"/>부터는 적이 아닌 월드 소식(전리품은 <c>NetWorldTransport.Loot.cs</c>).
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Seed | 호스트 → 게스트 | <see cref="SeedWire"/> — 호스트의 마지막 판 시드(<see cref="RunSession.CurrentSeed"/>). 들어오자마자 한 번, 호스트 판 리셋마다 다시 |
/// | Place | 양쪽 | <see cref="PlaceWire"/> — 지금 있는 판(주둔지 / 필드 시드·지역·위협 / 없음). 바뀌면 바로, 1초 keep-alive |
///
/// 같이 출격 — NGO 씬 관리 없이 각자 <see cref="SceneFlow"/>로 씬을 연다. 호스트가 필드면 게스트 출격(<see cref="PrepareSortie"/>)이
/// 호스트 판의 지역·위협·시드로 필드를 연다(<see cref="IsJoined"/>, 시드는 <see cref="RunSession.NextSeed"/> 한 번). 혼자 나가는 판은 제 시드
/// (<see cref="RunSession.SeedOverride"/>는 건드리지 않는다). 선(적·전리품·기체)은 서로의 판 자리가 같을 때만 — <see cref="SharesWithHost"/>·<see cref="HostSharesWith"/>.
/// 판 리셋(적·적재함·바닥 아이템 지우기)은 거울을 비추는 동안 호스트만 — <see cref="RunController"/>가 <see cref="MirrorsWorld"/>면 건너뛴다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindSeed = 20;
    private const byte KindPlace = 32;

    private const float PlaceKeepAliveSeconds = 1f;

    /// <summary>판 자리 종류. 값 고정(전송).</summary>
    public const int PlaceNone = 0;
    public const int PlaceGarrison = 1;
    public const int PlaceField = 2;

    /// <summary>지금 있는 판 — p 종류, 필드면 s 시드·r 지역 Id(0 = 지역 없는 맵, 합류 불가)·t 위협.</summary>
    [Serializable]
    public sealed class PlaceWire
    {
        public int p;
        public int s;
        public int r;
        public int t;

        public bool Same(PlaceWire other)
            => other != null && p == other.p && (p != PlaceField || (s == other.s && r == other.r));

        public bool Equal(PlaceWire other)
            => other != null && p == other.p && s == other.s && r == other.r && t == other.t;
    }

    [Serializable]
    public sealed class SeedWire
    {
        public int s;
    }

    /// <summary>게스트: 호스트의 마지막 판 시드. 없으면 null(합류는 판 자리의 시드를 쓴다).</summary>
    public static int? HostSeed { get; private set; }

    /// <summary>게스트로 주둔지에 있거나 호스트 판에 합류했다 — 적·적재함·바닥 아이템은 호스트 것(비춤·거울). 판 리셋이 지우지 않고, 제 적을 만들지 않는다.</summary>
    public static bool MirrorsWorld => IsGuest && (InGarrison || IsJoined);

    // 호스트: 마지막으로 게스트 전원에게 보낸 시드.
    private static int s_seedSent;

    #region 판 자리

    /// <summary>게스트: 이번 필드 판은 호스트 판에 합류한 것(출격 때 굳음, 주둔지·새 판·연결 끊김에 풂).</summary>
    public static bool IsJoined { get; private set; }

    /// <summary>합류 판의 시드. <see cref="IsJoined"/>일 때만 뜻이 있다.</summary>
    public static int JoinedSeed { get; private set; }

    /// <summary>게스트 합류 판의 지역·위협 — <see cref="FieldMap"/>이 고른 지역 대신 쓴다. 합류 아니면 null.</summary>
    public static RegionDataSO JoinedRegion { get; private set; }

    public static int JoinedThreat { get; private set; } = RegionThreat.Min;

    // 게스트: 호스트가 마지막으로 알린 자리. 호스트: 게스트별 자리.
    private static PlaceWire s_hostPlace;
    private static readonly System.Collections.Generic.Dictionary<ulong, PlaceWire> s_guestPlaces = new();

    // 마지막으로 보낸 자리와 시각.
    private static PlaceWire s_placeSent;
    private static float s_placeSentAt = -1f;

    /// <summary>호스트: 그 게스트가 지금 선 터 번호 — 주둔지 0, 필드 그 지역 Id, 모르면 -1(<see cref="BaseCommands.IsSiteAllowed"/>).</summary>
    public static int GuestRegionOf(ulong clientId)
    {
        if (!s_guestPlaces.TryGetValue(clientId, out PlaceWire place) || place == null) return -1;
        if (place.p == PlaceGarrison) return SiteState.GarrisonId;
        return place.p == PlaceField ? place.r : -1;
    }

    /// <summary>게스트: 호스트가 지금 합류할 수 있는 필드에 있다.</summary>
    public static bool HostInField => IsGuest && s_hostPlace != null && s_hostPlace.p == PlaceField && s_hostPlace.r > 0;

    /// <summary>게스트: 호스트와 같은 판(주둔지끼리, 같은 시드 필드끼리)이다 — 이때만 적·전리품·기체 선을 받는다.</summary>
    public static bool SharesWithHost
    {
        get
        {
            if (!IsGuest || s_hostPlace == null) return false;
            PlaceWire local = LocalPlace(false);
            return local.p != PlaceNone && local.Same(s_hostPlace);
        }
    }

    /// <summary>이 컴퓨터가 협동 선(적·전리품·기체)을 쓰는 판에 있다 — 호스트: 주둔지·필드, 게스트: 호스트와 같은 판(<see cref="SharesWithHost"/>).</summary>
    public static bool InSharedWorld
    {
        get
        {
            NetworkManager nm = s_manager;
            if (nm == null || !s_channel.IsRegistered) return false;
            return nm.IsServer ? LocalPlace(true).p != PlaceNone : SharesWithHost;
        }
    }

    /// <summary>게스트: 호스트 판에 합류해 같은 필드에 있다.</summary>
    public static bool InHostRun => IsJoined && SharesWithHost && s_hostPlace.p == PlaceField;

    /// <summary>호스트: 그 게스트가 호스트와 같은 판에 있다.</summary>
    public static bool HostSharesWith(ulong clientId)
    {
        NetworkManager nm = s_manager;
        if (nm == null || !nm.IsServer || !s_guestPlaces.TryGetValue(clientId, out PlaceWire place)) return false;
        PlaceWire local = LocalPlace(true);
        return local.p != PlaceNone && local.Same(place);
    }

    /// <summary>
    /// 게스트 출격 직전(<see cref="SceneFlow.Sortie"/>). 호스트가 합류할 수 있는 필드에 있으면 그 판의 지역·위협·시드로 간다.
    /// 아니면(호스트 주둔지·혼자·다음 출격 맵을 고름) 혼자 판 — 합류 표시를 지운다.
    /// </summary>
    public static void PrepareSortie()
    {
        ClearJoin(); // 지난 출격이 씬을 못 열고 남긴 NextSeed도 지운다
        JoinLostNote = null;
        if (!HostInField || SortieMap.PendingName != null) return;

        RegionDataSO region = RegionDatabaseSO.Find(s_hostPlace.r);
        if (region == null || !region.HasMap)
        {
            Toast.Warn(Localization.Get("ui.net.joinNoMap", "호스트 지역을 열 수 없어 혼자 출격합니다"));
            return;
        }

        IsJoined = true;
        JoinedSeed = s_hostPlace.s;
        JoinedRegion = region;
        JoinedThreat = Mathf.Max(RegionThreat.Min, s_hostPlace.t);
        RunSession.NextSeed = s_hostPlace.s;
        Toast.Show(Localization.Get("ui.net.joinRun", "호스트 판에 합류합니다"));
    }

    /// <summary>주둔지가 열렸다(<see cref="SceneFlow"/>) — 합류 판이 끝났다.</summary>
    public static void HandleGarrisonLoaded()
    {
        ClearJoin();
        JoinLostNote = null;
    }

    /// <summary>합류 필드에서 새 판(<see cref="RunController.StartNewRun"/>) — 시드가 바뀌어 공유가 끊기니 혼자 판으로.</summary>
    public static void HandleNewRun()
    {
        ClearJoin();
        JoinLostNote = null;
    }

    /// <summary>탈출 처리 표시만 버린다 — 죽어서 새 판·주둔지로 갈 때(합류가 이미 풀렸어도).</summary>
    public static void DropJoinLost() => JoinLostNote = null;

    /// <summary>
    /// 게스트: 합류 판이 끝났다 — 호스트가 그 필드를 떠났거나(탈출·파괴·새 판) 연결이 끊겼다. 까닭 문구, 없으면 null.
    /// 필드의 <see cref="RunController"/>가 가져가 탈출로 처리한다(들고 있던 것 유지, 결과 화면). 주둔지·출격 준비·새 판에 풂.
    /// </summary>
    public static string JoinLostNote { get; private set; }

    /// <summary>합류 판이 끝났으면 까닭을 꺼낸다(한 번).</summary>
    public static bool TakeJoinLost(out string note)
    {
        note = JoinLostNote;
        JoinLostNote = null;
        return note != null;
    }

    // 게스트: 합류해 판을 다 깐 뒤 호스트 판 자리가 그 판이 아니다 — 탈출 처리를 건다. 씬을 여는 동안 호스트가 떠난 것도 여기서 잡는다.
    private static void TickJoinLost()
    {
        if (!IsJoined || JoinLostNote != null || SceneFlow.IsLoading || SceneFlow.IsInGarrison) return;

        FieldMap map = FieldMap.Current;
        if (map == null || map.Grid == null || RunSession.CurrentSeed != JoinedSeed) return; // 아직 판을 까는 중

        PlaceWire host = s_hostPlace;
        int region = JoinedRegion != null ? JoinedRegion.Id : 0;
        if (host != null && host.p == PlaceField && host.s == JoinedSeed && host.r == region) return;

        JoinLostNote = Localization.Get("ui.net.hostLeftField", "호스트가 필드를 떠나 탈출했습니다");
        Debug.Log("[NetWorld] 호스트가 합류 판을 떠났다 — 탈출 처리");
    }

    private static void ClearJoin()
    {
        RunSession.NextSeed = null; // 합류 시드가 다음 혼자 판에 새지 않게
        IsJoined = false;
        JoinedSeed = 0;
        JoinedRegion = null;
        JoinedThreat = RegionThreat.Min;
        s_hostProgress = null;
    }

    // 이 컴퓨터의 판 자리 — 프레임마다 한 번 잰다(적 피해마다 묻는다). 돌려받은 것은 고치지 않는다.
    private static PlaceWire s_localPlace;
    private static int s_localPlaceFrame = -1;

    private static PlaceWire LocalPlace(bool host)
    {
        int frame = Time.frameCount;
        if (s_localPlace == null || frame != s_localPlaceFrame)
        {
            s_localPlace = CaptureLocalPlace(host);
            s_localPlaceFrame = frame;
        }
        return s_localPlace;
    }

    // 게스트 혼자 필드 판은 없음(호스트 판이 아니다).
    private static PlaceWire CaptureLocalPlace(bool host)
    {
        PlaceWire place = new();
        if (SceneFlow.IsLoading) return place;
        if (InGarrison) { place.p = PlaceGarrison; return place; }

        FieldMap map = FieldMap.Current;
        if (map == null || map.Grid == null || SortieMap.IsTest) return place;

        if (host)
        {
            place.p = PlaceField;
            place.s = RunSession.CurrentSeed;
            place.r = map.Region != null ? map.Region.Id : 0;
            place.t = map.Threat;
        }
        else if (IsJoined && RunSession.CurrentSeed == JoinedSeed)
        {
            place.p = PlaceField;
            place.s = JoinedSeed;
            place.r = JoinedRegion != null ? JoinedRegion.Id : 0;
            place.t = JoinedThreat;
        }
        return place;
    }

    // 바뀌면 바로, 아니면 1초마다. 호스트는 게스트 전원에게, 게스트는 호스트에게.
    private static void TickPlace(NetworkManager nm, float now)
    {
        PlaceWire local = LocalPlace(nm.IsServer);
        bool changed = !local.Equal(s_placeSent);
        if (!changed && now - s_placeSentAt < PlaceKeepAliveSeconds) return;

        s_placeSent = local;
        s_placeSentAt = now;
        string json = JsonUtility.ToJson(local);
        if (nm.IsServer) SendToEveryGuest(nm, KindPlace, json);
        else s_channel.Send(nm, NetworkManager.ServerClientId, KindPlace, json);
    }

    private static void ReceivePlace(NetworkManager nm, ulong sender, bool fromHost, PlaceWire wire)
    {
        if (wire == null) return;

        if (nm.IsServer)
        {
            if (sender == NetworkManager.ServerClientId) return;
            s_guestPlaces.TryGetValue(sender, out PlaceWire before);
            s_guestPlaces[sender] = wire;
            if (before == null || !before.Same(wire)) HandleGuestPlaceChanged(sender);
            return;
        }

        if (!fromHost) return;
        PlaceWire old = s_hostPlace;
        bool wasShared = InHostRun;
        s_hostPlace = wire;

        // 주둔지 게스트에게 — 호스트가 합류할 수 있는 필드로 나갔다.
        bool nowField = wire.p == PlaceField && wire.r > 0;
        bool wasField = old != null && old.p == PlaceField && old.r > 0 && old.s == wire.s;
        if (nowField && !wasField && InGarrison)
            Toast.Show(Localization.Get("ui.net.hostSortie", "호스트가 출격했습니다 — 출격하면 합류합니다"));

        // 같이 있던 필드를 호스트가 떠났다 — 남은 게스트는 탈출 처리(TickJoinLost가 매 틱 본다, 씬을 여는 중에 떠난 것도).
        if (wasShared && !InHostRun) TickJoinLost();
    }

    // 호스트: 게스트가 다른 판으로 옮겼다 — 그 게스트 몫 적 명단을 처음부터(같은 판에 들어오면 Spawn을 다시), 적재함 차례를 풀고 전리품을 다시.
    private static void HandleGuestPlaceChanged(ulong clientId)
    {
        s_known.Remove(clientId);
        LootGuestMoved(clientId);
        FieldGuestMoved(clientId);
        OreGuestMoved(clientId);
    }

    private static void ClearPlaces()
    {
        s_hostPlace = null;
        s_guestPlaces.Clear();
        s_placeSent = null;
        s_placeSentAt = -1f;
        s_localPlace = null;
        s_localPlaceFrame = -1;
    }

    #endregion

    private static void ClearSession()
    {
        HostSeed = null;
        s_seedSent = 0;
        ClearPlaces();
        ClearLoot();
        ClearField();
        ClearOre();
        // 합류 필드에서 끊겼다 — 혼자 판 상태로 두고 탈출 처리(RunController). 주둔지에서 끊긴 것은 해당 없음.
        if (IsJoined && !SceneFlow.IsInGarrison)
        {
            JoinLostNote = Localization.Get("ui.net.lostField", "연결이 끊겨 탈출했습니다");
            Debug.Log("[NetWorld] 합류 중 연결 끊김 — 탈출 처리");
        }
        ClearJoin();
    }

    // 호스트: 판 리셋으로 시드가 바뀌었으면 다시 보낸다(주둔지 밖에서도).
    private static void TickHostSeed(NetworkManager nm)
    {
        int seed = RunSession.CurrentSeed;
        if (seed == 0 || seed == s_seedSent || nm.ConnectedClientsIds.Count <= 1) return;
        s_seedSent = seed;
        SendToEveryGuest(nm, KindSeed, JsonUtility.ToJson(new SeedWire { s = seed }));
    }

    private static void SendSeed(ulong clientId)
    {
        NetworkManager nm = s_manager;
        if (nm == null || !s_channel.IsRegistered || !nm.IsServer) return;
        if (RunSession.CurrentSeed == 0) return; // 이 세션에서 아직 판 리셋이 없었다(주둔지로 바로 시작) — 필드 판을 열 때 보낸다
        s_channel.Send(nm, clientId, KindSeed, JsonUtility.ToJson(new SeedWire { s = RunSession.CurrentSeed }));
    }

    private static void ReceiveWorld(NetworkManager nm, ulong sender, byte kind, string json)
    {
        bool fromHost = !nm.IsServer && sender == NetworkManager.ServerClientId;

        if (kind == KindSeed)
        {
            if (!fromHost) return;
            SeedWire wire = JsonUtility.FromJson<SeedWire>(json);
            if (wire == null) return;
            HostSeed = wire.s;
            return;
        }

        if (kind == KindPlace)
        {
            ReceivePlace(nm, sender, fromHost, JsonUtility.FromJson<PlaceWire>(json));
            return;
        }

        if (ReceiveField(nm, sender, fromHost, kind, json) || ReceiveOre(nm, sender, fromHost, kind, json) || ReceivePing(nm, sender, fromHost, kind, json)) return;

        ReceiveLoot(nm, sender, fromHost, kind, json);
    }
}
