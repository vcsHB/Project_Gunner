using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 주둔지의 기체 — 이름 붙은 메시지 하나(<see cref="MessageName"/>, JSON, <see cref="NetChannel"/>). NetworkObject는 안 쓴다(씬 관리가 꺼져 있어 각자 씬이 지운다 — D-7).
///
/// 기체는 <b>주인 컴퓨터에서 돈다</b>(입력·이동·조준·체력값). 남의 컴퓨터에는 비추는 기체(<see cref="NetMechaView"/>)가 선다. 호스트가 허브.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Poses | 게스트 → 호스트 | <see cref="PoseList"/> — 내 기체 전부(주둔지 밖이면 빈 목록 = 다 없앰) |
/// | Poses | 호스트 → 게스트 | <see cref="PoseBundle"/> — 호스트 것 + 다른 게스트 것(받는 사람 것은 뺌). 빠진 주인 = 그 기체 다 없앰 |
/// | Assembly | 양쪽 | <see cref="AssemblyWire"/> — 조립(장착 칸 + 개체 상태). 판(rev)이 오르면 다시 보냄 |
/// | Want | 게스트 → 호스트, 호스트 → 주인 게스트 | <see cref="WantWire"/> — 모르는 조립 판을 달라 |
/// | Hit | 호스트 → 주인 게스트 | <see cref="HitWire"/> — 호스트 쪽 비춤 기체가 맞은 것. 주인이 깎는다 |
///
/// 자세 <see cref="PoseSeconds"/>마다, 조립 확인 <see cref="AssemblySeconds"/>마다. 소식이 <see cref="StaleSeconds"/> 넘게 없으면 그 주인 기체를 없앤다.
/// <see cref="NetSession"/>만 붙이고 뗀다. 혼자 하기는 여기를 안 지난다.
/// </summary>
public static class NetMechaTransport
{
    public const string MessageName = "gunner.mecha";

    public const float PoseSeconds = 0.1f;
    private const float AssemblySeconds = 1f;
    private const float StaleSeconds = 3f;
    private const float WantSeconds = 1f;
    private const int MaxChunks = 64;

    private const byte KindPoses = 1;
    private const byte KindAssembly = 2;
    private const byte KindWant = 3;
    private const byte KindHit = 4;

    #region 선

    /// <summary>기체 하나의 자세. 이름은 짧게(초당 10번).</summary>
    [Serializable]
    public sealed class PoseWire
    {
        public int k;        // 주인 쪽 기체 번호
        public int r;        // 조립 판
        public float x, y;   // 자리
        public float vx, vy; // 속도
        public float ax, ay; // 조준점
        public float vw, hy; // 시점·차체 각
        public int m;        // MechaMoveMode
        public float l;      // 고도 진행
        public bool p;       // 타고 있음
        public float hp, hm; // 체력·최대
        public List<float> ht = new(); // 팔 칸별 열 0~1
    }

    [Serializable]
    public sealed class PoseList
    {
        public long o; // 주인 클라 번호
        public List<PoseWire> list = new();
    }

    [Serializable]
    public sealed class PoseBundle
    {
        public List<PoseList> owners = new();
    }

    [Serializable]
    public sealed class AssemblyWire
    {
        public long o;
        public int k;
        public int r;
        public MechaSnapshot mecha = new();
        public List<InstanceSnapshot> instances = new();
    }

    [Serializable]
    public sealed class WantWire
    {
        public long o;
        public int k;
        public int r;
    }

    [Serializable]
    public sealed class HitWire
    {
        public int k;
        public float d;
        public int part;
        public bool c;
        public float dx, dy;
        public DamageProfile pf;
    }

    #endregion

    /// <summary>내 기체 하나 — 조립 판을 센다.</summary>
    private sealed class LocalMecha
    {
        public Player mecha;
        public int rev;
        public string signature;
        public AssemblyWire wire;
    }

    /// <summary>남의 주인 하나의 마지막 자세(호스트 = 게스트별, 게스트는 안 씀).</summary>
    private sealed class OwnerPoses
    {
        public PoseList list;
        public float at;
    }

    private static NetworkManager s_manager;
    private static readonly NetChannel s_channel = new(MessageName, MaxChunks, HandleJson);

    private static readonly Dictionary<int, LocalMecha> s_local = new();
    private static readonly Dictionary<ulong, AssemblyWire> s_assemblies = new(); // (주인, 번호) → 마지막 조립
    private static readonly Dictionary<ulong, OwnerPoses> s_remote = new();      // 호스트: 게스트별 마지막 자세
    private static readonly Dictionary<ulong, float> s_wantAt = new();
    private static readonly Dictionary<ulong, float> s_ownerSeen = new();        // 주인별 마지막 소식(받는 쪽)
    private static readonly List<int> s_scratchKeys = new();
    private static readonly List<ulong> s_scratchOwners = new();
    private static float s_nextPose;
    private static float s_nextAssembly;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_channel.Unregister();
        ClearState();
    }

    private static void ClearState()
    {
        s_local.Clear();
        s_assemblies.Clear();
        s_remote.Clear();
        s_wantAt.Clear();
        s_ownerSeen.Clear();
        s_nextPose = 0f;
        s_nextAssembly = 0f;
    }

    private static ulong Pair(ulong owner, int key) => (owner << 32) | (uint)key;

    #region 세션

    public static void Attach(NetworkManager nm)
    {
        s_manager = nm;
        s_channel.Unregister();
        ClearState();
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
        }

        ClearState();
        NetMechaView.DestroyAll();
    }

    /// <summary>호스트: 게스트가 나갔다 — 그 사람 기체를 없앤다(다음 묶음에서 다른 게스트도 뺀다).</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_channel.Forget(clientId);
        s_remote.Remove(clientId);
        s_ownerSeen.Remove(clientId);
        RemoveAssemblies(clientId);
        NetMechaView.DestroyAll(clientId);
    }

    private static void HandleStarted()
    {
        NetworkManager nm = s_manager;
        if (nm == null || s_channel.IsRegistered || nm.CustomMessagingManager == null) return;

        s_channel.Register(nm);
        if (nm.NetworkTickSystem != null) nm.NetworkTickSystem.Tick += HandleTick;
    }

    #endregion

    #region 보내기

    /// <summary>이 컴퓨터가 기체를 세우고 비출 수 있는 곳 — 주둔지가 다 열렸다.</summary>
    private static bool InGarrison => !SceneFlow.IsLoading && GarrisonZone.Current != null && MechaSpawner.Current != null;

    private static void HandleTick()
    {
        NetworkManager nm = s_manager;
        if (nm == null || !s_channel.IsRegistered) return;
        if (!nm.IsServer && !nm.IsConnectedClient) return;

        float now = Time.unscaledTime;
        if (now >= s_nextAssembly)
        {
            s_nextAssembly = now + AssemblySeconds;
            RefreshLocal(nm);
        }

        if (now < s_nextPose) return;
        s_nextPose = now + PoseSeconds;

        PoseList mine = CaptureLocal(nm.LocalClientId);

        if (nm.IsServer)
        {
            DropStale(now);
            BroadcastBundles(nm, mine);
        }
        else
        {
            s_channel.Send(nm, NetworkManager.ServerClientId, KindPoses, JsonUtility.ToJson(mine));
            if (!InGarrison) NetMechaView.DestroyAll();
        }
    }

    // 1초에 한 번 — 내 기체 목록을 맞추고, 조립이 바뀐 것은 판을 올린다(게스트는 호스트로 보낸다).
    private static void RefreshLocal(NetworkManager nm)
    {
        if (!InGarrison)
        {
            s_local.Clear();
            return;
        }

        s_scratchKeys.Clear();
        foreach (KeyValuePair<int, LocalMecha> kv in s_local)
            if (kv.Value.mecha == null || kv.Value.mecha.IsRemoteView) s_scratchKeys.Add(kv.Key);
        for (int i = 0; i < s_scratchKeys.Count; i++) s_local.Remove(s_scratchKeys[i]);

        foreach (Player mecha in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsRemoteView) continue;
            int key = mecha.GetInstanceID();
            if (!s_local.TryGetValue(key, out LocalMecha entry)) s_local[key] = entry = new LocalMecha { mecha = mecha };

            AssemblyWire wire = CaptureAssembly(mecha, nm.LocalClientId, key);
            string signature = SignatureOf(wire);
            if (signature == entry.signature) continue;

            entry.signature = signature;
            entry.rev++;
            wire.r = entry.rev;
            entry.wire = wire;
            if (nm.IsServer) s_assemblies[Pair(nm.LocalClientId, key)] = wire;
            else s_channel.Send(nm, NetworkManager.ServerClientId, KindAssembly, JsonUtility.ToJson(wire));
        }
    }

    // 판을 올릴지 — 내구도(부위 체력)는 뺀다. 맞을 때마다 남의 화면에서 기체를 다시 세우지 않게(체력은 자세가 싣는다).
    private static string SignatureOf(AssemblyWire wire)
    {
        AssemblyWire copy = JsonUtility.FromJson<AssemblyWire>(JsonUtility.ToJson(wire));
        for (int i = 0; i < copy.instances.Count; i++) copy.instances[i].durability = 0;
        return JsonUtility.ToJson(copy);
    }

    /// <summary>장착 칸 + 그 개체 상태만(적재함·안전 슬롯은 남에게 필요 없다).</summary>
    private static AssemblyWire CaptureAssembly(Player mecha, ulong owner, int key)
    {
        AssemblyWire wire = new() { o = (long)owner, k = key };
        MechaRecord record = MechaRecord.Capture(mecha);
        for (int i = 0; i < MechaRecord.Slots.Length; i++)
        {
            ItemStack stack = record.GetEquipped(MechaRecord.Slots[i]);
            if (stack.IsEmpty) continue;
            wire.mecha.slots.Add((int)MechaRecord.Slots[i]);
            wire.mecha.equipped.Add(stack);
            if (stack.instanceId != 0 && ItemInstanceRegistry.TryGet(stack.instanceId, out ItemInstance inst))
                wire.instances.Add(InstanceSnapshot.Of(stack.instanceId, inst));
        }
        return wire;
    }

    private static PoseList CaptureLocal(ulong owner)
    {
        PoseList list = new() { o = (long)owner };
        if (!InGarrison) return list;

        foreach (KeyValuePair<int, LocalMecha> kv in s_local)
        {
            Player mecha = kv.Value.mecha;
            if (mecha == null || kv.Value.rev == 0) continue;
            list.list.Add(CapturePose(mecha, kv.Key, kv.Value.rev));
        }
        return list;
    }

    private static PoseWire CapturePose(Player mecha, int key, int rev)
    {
        Vector2 pos = mecha.transform.position;
        PoseWire pose = new() { k = key, r = rev, x = pos.x, y = pos.y, p = mecha.IsPiloted };

        PlayerMoveController move = mecha.GetCompo<PlayerMoveController>();
        if (move != null)
        {
            Vector2 v = move.Velocity;
            pose.vx = v.x;
            pose.vy = v.y;
            pose.m = (int)move.Mode;
            pose.l = move.LiftProgress;
        }

        PlayerAimController aim = mecha.GetCompo<PlayerAimController>();
        if (aim != null)
        {
            pose.ax = aim.AimPosition.x;
            pose.ay = aim.AimPosition.y;
            pose.vw = aim.ViewYaw;
            pose.hy = aim.HullYaw;
        }

        Health health = mecha.GetCompo<Health>();
        if (health != null)
        {
            pose.hp = health.CurrentHealth;
            pose.hm = health.MaxHealth;
        }

        PlayerHandController hands = mecha.GetCompo<PlayerHandController>();
        if (hands != null)
            for (int i = 0; i < hands.MountCount; i++)
                pose.ht.Add(hands.HandAt(i) is PlayerWeaponBase weapon && weapon.Heat != null ? weapon.Heat.Ratio01 : 0f);

        return pose;
    }

    // 호스트: 받는 게스트마다 그 사람 것을 뺀 묶음. 호스트 화면도 같은 자세로 맞춘다.
    private static void BroadcastBundles(NetworkManager nm, PoseList mine)
    {
        float now = Time.unscaledTime;

        if (!InGarrison) NetMechaView.DestroyAll();

        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ulong to = ids[i];
            if (to == NetworkManager.ServerClientId) continue;

            PoseBundle bundle = new();
            bundle.owners.Add(mine);
            foreach (KeyValuePair<ulong, OwnerPoses> kv in s_remote)
                if (kv.Key != to && now - kv.Value.at <= StaleSeconds) bundle.owners.Add(kv.Value.list);
            s_channel.Send(nm, to, KindPoses, JsonUtility.ToJson(bundle));
        }
    }

    private static void DropStale(float now)
    {
        s_scratchOwners.Clear();
        foreach (KeyValuePair<ulong, OwnerPoses> kv in s_remote)
            if (now - kv.Value.at > StaleSeconds) s_scratchOwners.Add(kv.Key);
        for (int i = 0; i < s_scratchOwners.Count; i++)
        {
            s_remote.Remove(s_scratchOwners[i]);
            NetMechaView.DestroyAll(s_scratchOwners[i]);
        }
    }

    private static void RemoveAssemblies(ulong owner)
    {
        List<ulong> drop = new();
        foreach (ulong pair in s_assemblies.Keys)
            if (pair >> 32 == owner) drop.Add(pair);
        for (int i = 0; i < drop.Count; i++) s_assemblies.Remove(drop[i]);
    }

    /// <summary>호스트: 비추는 기체가 맞았다 — 주인에게 넘긴다(<see cref="NetMechaView"/>가 <see cref="Health.Ignores"/>에서 부른다).</summary>
    public static void ForwardHit(ulong owner, int key, DamageData data)
    {
        NetworkManager nm = s_manager;
        if (nm == null || !nm.IsServer || owner == NetworkManager.ServerClientId || !nm.ConnectedClients.ContainsKey(owner)) return;
        if (data.damage <= 0f) return;

        HitWire hit = new()
        {
            k = key, d = data.damage, part = (int)data.hitPart, c = data.isCritical,
            dx = data.direction.x, dy = data.direction.y, pf = data.profile,
        };
        s_channel.Send(nm, owner, KindHit, JsonUtility.ToJson(hit));
    }

    #endregion

    #region 받기

    private static void HandleJson(ulong sender, byte kind, string json)
    {
        NetworkManager nm = s_manager;
        if (nm == null) return;

        try
        {
            switch (kind)
            {
                case KindPoses: ReceivePoses(nm, sender, json); break;
                case KindAssembly: ReceiveAssembly(nm, sender, JsonUtility.FromJson<AssemblyWire>(json)); break;
                case KindWant: ReceiveWant(nm, sender, JsonUtility.FromJson<WantWire>(json)); break;
                case KindHit: ReceiveHit(nm, sender, JsonUtility.FromJson<HitWire>(json)); break;
                default: Debug.LogWarning($"[NetMecha] {sender} — 모르는 종류 {kind}"); break;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NetMecha] {sender}의 {kind}를 못 읽음: {e.Message}");
        }
    }

    private static void ReceivePoses(NetworkManager nm, ulong sender, string json)
    {
        float now = Time.unscaledTime;

        if (nm.IsServer)
        {
            if (sender == NetworkManager.ServerClientId) return;
            PoseList list = JsonUtility.FromJson<PoseList>(json);
            if (list == null) return;
            list.o = (long)sender; // 남의 이름으로 보낸 것은 믿지 않는다
            s_remote[sender] = new OwnerPoses { list = list, at = now };
            ApplyOwner(nm, list, now); // 중계는 다음 묶음에서(BroadcastBundles)
            return;
        }

        if (sender != NetworkManager.ServerClientId) return;
        PoseBundle bundle = JsonUtility.FromJson<PoseBundle>(json);
        if (bundle == null) return;

        if (!InGarrison)
        {
            NetMechaView.DestroyAll();
            return;
        }

        s_scratchOwners.Clear();
        for (int i = 0; i < bundle.owners.Count; i++)
        {
            PoseList list = bundle.owners[i];
            if (list == null || (ulong)list.o == nm.LocalClientId) continue;
            s_scratchOwners.Add((ulong)list.o);
            ApplyOwner(nm, list, now);
        }

        // 묶음에 없는 주인 = 나갔거나 주둔지 밖
        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = views.Count - 1; i >= 0; i--)
            if (views[i] != null && !s_scratchOwners.Contains(views[i].Owner)) NetMechaView.DestroyAll(views[i].Owner);
    }

    // 한 주인의 기체 목록을 이 컴퓨터에 맞춘다 — 없는 것은 세우고, 판이 바뀐 것은 다시 세우고, 빠진 것은 없앤다.
    private static void ApplyOwner(NetworkManager nm, PoseList list, float receivedAt)
    {
        if (list == null) return;
        ulong owner = (ulong)list.o;
        if (owner == nm.LocalClientId) return;

        if (!InGarrison) return;
        MechaSpawner spawner = MechaSpawner.Current;

        s_scratchKeys.Clear();
        for (int i = 0; i < list.list.Count; i++)
        {
            PoseWire pose = list.list[i];
            if (pose == null) continue;
            s_scratchKeys.Add(pose.k);

            NetMechaView view = NetMechaView.Find(owner, pose.k);
            if (view != null && view.Rev != pose.r)
            {
                if (!HasAssembly(owner, pose.k, pose.r)) { RequestAssembly(nm, owner, pose.k, pose.r); view.Push(pose, receivedAt); continue; }
                view.Discard();
                view = null;
            }

            if (view == null)
            {
                if (!HasAssembly(owner, pose.k, pose.r)) { RequestAssembly(nm, owner, pose.k, pose.r); continue; }
                view = SpawnView(spawner, s_assemblies[Pair(owner, pose.k)], owner, new Vector2(pose.x, pose.y), nm.IsServer);
                if (view == null) continue;
            }

            view.Push(pose, receivedAt);
        }

        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = views.Count - 1; i >= 0; i--)
        {
            NetMechaView v = views[i];
            if (v != null && v.Owner == owner && !s_scratchKeys.Contains(v.Key)) v.Discard();
        }
    }

    private static bool HasAssembly(ulong owner, int key, int rev)
        => s_assemblies.TryGetValue(Pair(owner, key), out AssemblyWire wire) && wire != null && wire.r == rev;

    private static void RequestAssembly(NetworkManager nm, ulong owner, int key, int rev)
    {
        ulong pair = Pair(owner, key);
        float now = Time.unscaledTime;
        if (s_wantAt.TryGetValue(pair, out float at) && now - at < WantSeconds) return;
        s_wantAt[pair] = now;

        // 호스트는 주인 게스트에게 직접, 게스트는 호스트에게(호스트가 갖고 있거나 주인에게 묻는다).
        ulong to = nm.IsServer ? owner : NetworkManager.ServerClientId;
        if (nm.IsServer && !nm.ConnectedClients.ContainsKey(owner)) return;
        s_channel.Send(nm, to, KindWant, JsonUtility.ToJson(new WantWire { o = (long)owner, k = key, r = rev }));
    }

    private static NetMechaView SpawnView(MechaSpawner spawner, AssemblyWire wire, ulong owner, Vector2 position, bool forwardHits)
    {
        // 개체는 이 컴퓨터 레지스트리에 새로 — 남의 번호를 그대로 쓰면 여기 개체를 가리킨다.
        Dictionary<uint, uint> map = new();
        List<ItemInstance> created = new();
        for (int i = 0; i < wire.instances.Count; i++)
        {
            InstanceSnapshot snap = wire.instances[i];
            if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(snap.itemId, out ItemDataSO data)) continue;
            ItemInstance inst = ItemInstanceRegistry.Create(data);
            if (inst == null) continue;
            snap.ApplyTo(inst);
            map[snap.id] = inst.InstanceId;
            created.Add(inst);
        }

        MechaSnapshot snapshot = new() { position = position };
        snapshot.slots.AddRange(wire.mecha.slots);
        snapshot.equipped.AddRange(wire.mecha.equipped);
        MechaRecord record = MechaRecord.FromSnapshot(snapshot, stack => ProfileSnapshot.DropData(ProfileSnapshot.MapOrZero(stack, map)));

        Player mecha = spawner.Spawn(record, position);
        if (mecha == null)
        {
            for (int i = 0; i < created.Count; i++) ItemInstanceRegistry.Release(created[i].InstanceId);
            return null;
        }

        NetMechaView view = mecha.gameObject.AddComponent<NetMechaView>();
        view.Begin(owner, wire.k, wire.r, created, forwardHits);
        return view;
    }

    private static void ReceiveAssembly(NetworkManager nm, ulong sender, AssemblyWire wire)
    {
        if (wire == null) return;

        if (nm.IsServer)
        {
            if (sender == NetworkManager.ServerClientId) return;
            wire.o = (long)sender; // 게스트는 자기 것만
        }
        else if (sender != NetworkManager.ServerClientId) return;

        ulong owner = (ulong)wire.o;
        if (owner == nm.LocalClientId) return;
        s_assemblies[Pair(owner, wire.k)] = wire;
    }

    private static void ReceiveWant(NetworkManager nm, ulong sender, WantWire want)
    {
        if (want == null) return;
        ulong owner = (ulong)want.o;

        // 내 기체를 묻는다 — 지금 조립을 보낸다(판이 달라도 지금 것).
        if (owner == nm.LocalClientId)
        {
            if (!s_local.TryGetValue(want.k, out LocalMecha entry) || entry.wire == null) return;
            s_channel.Send(nm, sender, KindAssembly, JsonUtility.ToJson(entry.wire));
            return;
        }

        if (!nm.IsServer) return;

        // 호스트: 갖고 있으면 답, 아니면 주인에게 묻는다(묻는 쪽은 1초 뒤 다시 묻는다).
        if (s_assemblies.TryGetValue(Pair(owner, want.k), out AssemblyWire wire) && wire != null && wire.r == want.r)
            s_channel.Send(nm, sender, KindAssembly, JsonUtility.ToJson(wire));
        else
            RequestAssembly(nm, owner, want.k, want.r);
    }

    // 게스트: 호스트 쪽에서 내 기체가 맞았다.
    private static void ReceiveHit(NetworkManager nm, ulong sender, HitWire hit)
    {
        if (hit == null || nm.IsServer || sender != NetworkManager.ServerClientId) return;
        if (!s_local.TryGetValue(hit.k, out LocalMecha entry) || entry.mecha == null) return;

        Health health = entry.mecha.GetCompo<Health>();
        if (health == null) return;

        DamageData data = new()
        {
            damage = hit.d,
            isCritical = hit.c,
            hitPart = (EquipSlotType)hit.part,
            direction = new Vector2(hit.dx, hit.dy),
            profile = hit.pf,
        };
        health.ApplyDamage(data);
    }

    #endregion
}
