using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 세계 — 적·전리품·시드. 이름 붙은 메시지 하나(<see cref="MessageName"/>, JSON, <see cref="NetChannel"/>). <b>호스트가 권한</b>: 적 AI·피해·전리품 굴림은 호스트에서만,
/// 게스트는 비춤(<see cref="NetEnemyView"/>)과 거울 적재함을 본다. 같은 판끼리만 — 주둔지끼리, 같은 호스트 필드 판끼리(판 자리는 <c>NetWorldTransport.World.cs</c>).
///
/// 적(<c>NetWorldTransport.Enemies.cs</c>):
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Spawn | 호스트 → 게스트 | <see cref="SpawnWire"/> — 유닛 Id·위협·자리·굴린 구성(장착 칸별 Id). 게스트별로 보낸 번호를 센다 |
/// | Poses | 호스트 → 게스트 | <see cref="PoseBundleWire"/> — 정수 묶음(<see cref="PoseStride"/>개씩). <b>명단</b>이기도 하다 — 없는 번호의 비춤은 없앤다 |
/// | Want | 게스트 → 호스트 | <see cref="IdsWire"/> — 모르는 번호. 호스트가 Spawn을 다시 보낸다 |
/// | Despawn / Dead | 호스트 → 게스트 | <see cref="DespawnWire"/> — 사라짐(부서짐이면 연출과 함께) / 죽음(떠 있으면 추락) |
/// | Hits | 호스트 → 게스트 | <see cref="HitBundleWire"/> — 틱마다 모은 맞은 연출(불꽃·숫자) |
/// | Condition | 호스트 → 게스트 | <see cref="NetMechaTransport.ConditionWire"/> — 걸린 상태이상(보이기 — 비춤은 피해를 안 받는다) |
/// | UnitFire / HandFire | 호스트 → 게스트 | <see cref="UnitFireWire"/>(각도째) / <see cref="HandFireWire"/>(<see cref="ShotWire"/>) — 보이기만 |
/// | Phase / Part | 호스트 → 게스트 | 무기 예고 박자 / 부위 파괴 |
///
/// 시드는 <c>NetWorldTransport.World.cs</c>, 전리품(적재함·바닥 아이템)은 <c>NetWorldTransport.Loot.cs</c>, 지도 핑은 <c>NetWorldTransport.Ping.cs</c>.
///
/// 순서 보장 선(ReliableFragmentedSequenced) 하나라 Spawn은 그 적의 다른 소식보다 늘 먼저 간다(<see cref="EnsureSpawned"/>).
/// 혼자 하기·게스트 없는 호스트는 안 지난다(<see cref="HostActive"/>). <see cref="NetSession"/>만 붙이고 뗀다.
/// </summary>
public static partial class NetWorldTransport
{
    public const string MessageName = "gunner.world";

    private const int MaxChunks = 128;
    private const float StaleSeconds = 3f;

    #region 세션

    private static NetworkManager s_manager;
    private static readonly NetChannel s_channel = new(MessageName, MaxChunks, HandleJson);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_channel.Unregister();
        UnitWeapon.Net = null;
        WorldItem.Net = null;
        LootContainer.Net = null;
        MapBlocks.Net = null;
        ResourceNode.Net = null;
        MapPings.Net = null;
        Health.OnAnyDamagedEvent -= HandleAnyDamaged;
        ClearJoin(); // 먼저 — 지난 플레이의 합류 표시를 ClearSession이 끊김으로 읽지 않게(문구 조회 없이)
        JoinLostNote = null;
        ClearState();
    }

    private static void ClearState()
    {
        ClearEnemies();
        ClearSession();
    }

    public static void Attach(NetworkManager nm)
    {
        s_manager = nm;
        s_channel.Unregister();
        ClearState();
        UnitWeapon.Net = s_unitFire;
        WorldItem.Net = s_items;
        LootContainer.Net = s_crates;
        MapBlocks.Net = s_digs;
        ResourceNode.Net = s_mines;
        MapPings.Net = s_pings;
        Health.OnAnyDamagedEvent -= HandleAnyDamaged;
        Health.OnAnyDamagedEvent += HandleAnyDamaged;
        nm.OnServerStarted += HandleStarted;
        nm.OnClientStarted += HandleStarted;
    }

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
            UnitWeapon.Net = null;
            WorldItem.Net = null;
            LootContainer.Net = null;
            MapBlocks.Net = null;
            ResourceNode.Net = null;
            MapPings.Net = null;
            Health.OnAnyDamagedEvent -= HandleAnyDamaged;
        }

        ClearState();
        NetEnemyView.DestroyAll();
    }

    /// <summary>호스트: 게스트가 들어왔다 — 시드를 먼저(D-6b).</summary>
    public static void HandleClientJoined(ulong clientId)
    {
        s_known.Remove(clientId);
        s_placeSentAt = -1f; // 판 자리를 다음 틱에 바로
        SendSeed(clientId);
    }

    /// <summary>호스트: 게스트가 나갔다.</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_channel.Forget(clientId);
        s_known.Remove(clientId);
        s_guestPlaces.Remove(clientId);
        LootClientLeft(clientId);
        FieldClientLeft(clientId);
        OreClientLeft(clientId);
    }

    private static void HandleStarted()
    {
        NetworkManager nm = s_manager;
        if (nm == null || s_channel.IsRegistered || nm.CustomMessagingManager == null) return;

        s_channel.Register(nm);
        if (nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick += HandleTick;
    }

    #endregion

    #region 공통

    /// <summary>이 컴퓨터가 적을 세우고 비출 수 있는 곳 — 주둔지가 다 열렸다.</summary>
    private static bool InGarrison => !SceneFlow.IsLoading && GarrisonZone.Current != null && MechaSpawner.Current != null;

    /// <summary>게스트로 붙어 있다(호스트 소식을 따른다).</summary>
    public static bool IsGuest
    {
        get
        {
            NetworkManager nm = s_manager;
            return nm != null && s_channel.IsRegistered && !nm.IsServer && nm.IsConnectedClient;
        }
    }

    // 호스트이고 게스트가 있고 판(주둔지·필드)에 있다 — 이때만 적을 센다. 누구에게 보낼지는 SendToGuests가 판 자리로 거른다.
    private static bool HostActive(out NetworkManager nm)
    {
        nm = s_manager;
        return nm != null && s_channel.IsRegistered && nm.IsServer && nm.ConnectedClientsIds.Count > 1 && LocalPlace(true).p != PlaceNone;
    }

    // 호스트와 같은 판의 게스트에게만(HostSharesWith).
    private static void SendToGuests(NetworkManager nm, byte kind, string json)
    {
        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] != NetworkManager.ServerClientId && HostSharesWith(ids[i])) s_channel.Send(nm, ids[i], kind, json);
    }

    // 판과 상관없이 게스트 전원에게 — 시드·판 자리.
    private static void SendToEveryGuest(NetworkManager nm, byte kind, string json)
    {
        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] != NetworkManager.ServerClientId) s_channel.Send(nm, ids[i], kind, json);
    }

    private static void HandleTick()
    {
        NetworkManager nm = s_manager;
        if (nm == null || !s_channel.IsRegistered) return;
        if (!nm.IsServer && !nm.IsConnectedClient) return;

        float now = Time.unscaledTime;
        TickPlace(nm, now);
        if (nm.IsServer)
        {
            TickHostSeed(nm);
            TickHostEnemies(nm, now);
            TickHostLoot(nm, now);
            TickHostField(nm, now);
            TickHostOre(nm);
        }
        else
        {
            TickGuestEnemies(now);
            TickGuestLoot(nm, now);
            TickGuestField(nm);
            TickJoinLost();
        }
    }

    private static void HandleJson(ulong sender, byte kind, string json)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;

        try
        {
            if (kind < KindSeed) ReceiveEnemy(nm, sender, kind, json);
            else ReceiveWorld(nm, sender, kind, json);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NetWorld] {sender}의 {kind}를 못 읽음: {e.Message}");
        }
    }

    #endregion
}
