using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 기체 — 이름 붙은 메시지 하나(<see cref="MessageName"/>, JSON, <see cref="NetChannel"/>). NetworkObject는 안 쓴다(씬 관리가 꺼져 있어 각자 씬이 지운다).
/// 선은 같은 판끼리만(주둔지끼리, 같은 호스트 필드 판끼리 — <see cref="NetWorldTransport.InSharedWorld"/>·<see cref="NetWorldTransport.HostSharesWith"/>).
///
/// 기체는 <b>주인 컴퓨터에서 돈다</b>(입력·이동·조준·체력값). 남의 컴퓨터에는 비추는 기체(<see cref="NetMechaView"/>)가 선다. 호스트가 허브.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Poses | 게스트 → 호스트 | <see cref="PoseList"/> — 내 기체 전부(같은 판 밖이면 빈 목록 = 다 없앰) |
/// | Poses | 호스트 → 게스트 | <see cref="PoseBundle"/> — 호스트 것 + 같은 판 다른 게스트 것(받는 사람 것은 뺌, 다른 판 게스트에게는 빈 묶음). 빠진 주인 = 그 기체 다 없앰 |
/// | Assembly | 양쪽 | <see cref="AssemblyWire"/> — 조립(장착 칸 + 개체 상태). 판(rev)이 오르면 다시 보냄 |
/// | Want | 게스트 → 호스트, 호스트 → 주인 게스트 | <see cref="WantWire"/> — 모르는 조립 판을 달라 |
/// | Hit | 호스트 → 주인 게스트 | <see cref="HitWire"/> — 호스트 쪽 비춤 기체가 맞은 것(맞은 맥락 전부). 주인이 깎는다 |
/// | Condition | 호스트 → 주인 게스트 | <see cref="ConditionWire"/> — 호스트 쪽 비춤 기체에 걸린 상태이상. 주인이 건다 |
/// | Fire | 주인 → 호스트 → 다른 게스트, 호스트 → 게스트 | <see cref="FireWire"/> — 쏜 발 하나(<see cref="ShotWire"/>). 호스트 = 비춤 무기로 판정, 게스트 = 보이기만 |
///
/// 사격(D-5): 주인이 쏘고 열을 센다(열은 자세로 표시만). 같은 판에서 내 기체가 쏜 발은 <see cref="PlayerRangedWeapon.NetShots"/>로 잡혀
/// 호스트가 아니면 내 화면에서도 보이기만 한다(<see cref="ProjectileLaunchData.visualOnly"/>). 판정은 호스트 하나.
///
/// 자세 <see cref="PoseSeconds"/>마다, 조립 확인 <see cref="AssemblySeconds"/>마다. 소식이 <see cref="StaleSeconds"/> 넘게 없으면 그 주인 기체를 없앤다
/// (호스트 = 게스트별 마지막 자세 시각, 게스트 = 묶음에서 주인별로 마지막 본 시각 <c>s_ownerSeen</c>).
/// 넉백은 넘기지 않는다 — 기체는 안 밀린다(<see cref="DamageCastEffector"/>는 EnemyMoveController만 민다).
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
    private const byte KindCondition = 5;
    private const byte KindFire = 6;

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

    /// <summary>
    /// 맞은 것 하나 — 주인 쪽 <see cref="Health.ApplyDamage"/>가 혼자 때와 같게 굴도록 판정이 채운 것을 다 싣는다.
    /// 자리(맞은 점·장갑 점)는 기체 기준 차이로(비춤과 주인 기체 자리가 조금 다르다). origin(Agent)은 못 싣는다 — 주인 쪽엔 그 적이 없다(null = 처치 알림·화상 출처 없음).
    /// bossPart는 안 싣는다 — 기체에는 보스 부위가 없다.
    /// </summary>
    [Serializable]
    public sealed class HitWire
    {
        public int k;
        public float d;
        public int part;
        public bool c, sc;           // 치명·초치명
        public float dx, dy;         // 방향
        public bool hp; public float px, py;  // 맞은 점(기체 기준)
        public bool ap; public float apx, apy; // 장갑 점(기체 기준)
        public bool sh;              // 원형 실드 원에 맞음
        public int ps = -1;          // 파츠 실드 칸(EquipSlotType), -1 = 없음
        public float inc = -1f;      // 입사각 — 음수 = 모름(도탄 안 굴림), 0 = 정면
        public float nx, ny;         // 표면 법선
        public DamageProfile pf;

        public static HitWire From(int key, in DamageData data, Vector2 basePosition)
        {
            Vector2 hit = data.hitPoint - basePosition;
            Vector2 armor = data.armorPoint - basePosition;
            return new HitWire
            {
                k = key, d = data.damage, part = (int)data.hitPart, c = data.isCritical, sc = data.isSuperCritical,
                dx = data.direction.x, dy = data.direction.y,
                hp = data.hasHitPoint, px = hit.x, py = hit.y,
                ap = data.hasArmorPoint, apx = armor.x, apy = armor.y,
                sh = data.hitShield, ps = data.partShield != null ? (int)data.partShield.Slot : -1,
                inc = data.incidence, nx = data.surfaceNormal.x, ny = data.surfaceNormal.y,
                pf = data.profile,
            };
        }

        /// <param name="findShield">주인 기체에서 그 칸의 파츠 실드. 없으면 null.</param>
        public DamageData ToData(Vector2 basePosition, Func<EquipSlotType, PartShield> findShield)
        {
            return new DamageData
            {
                damage = d, isCritical = c, isSuperCritical = sc,
                hitPart = (EquipSlotType)part,
                direction = new Vector2(dx, dy),
                hasHitPoint = hp, hitPoint = hp ? basePosition + new Vector2(px, py) : Vector2.zero,
                hasArmorPoint = ap, armorPoint = ap ? basePosition + new Vector2(apx, apy) : Vector2.zero,
                hitShield = sh,
                partShield = ps >= 0 && findShield != null ? findShield((EquipSlotType)ps) : null,
                incidence = inc, surfaceNormal = new Vector2(nx, ny),
                profile = pf,
            };
        }
    }

    [Serializable]
    public sealed class ConditionWire
    {
        public int k;
        public int t;   // ConditionType
        public int lv;
        public float du;
    }

    /// <summary>쏜 발 하나 — 주인·기체·팔 + 발 값.</summary>
    [Serializable]
    public sealed class FireWire
    {
        public long o;
        public int k;
        public int s;   // EquipSlotType
        public ShotWire shot = new();
    }

    #endregion

    /// <summary>무기 → 선. 세션 동안 <see cref="PlayerRangedWeapon.NetShots"/>에 꽂힌다.</summary>
    private sealed class Shots : PlayerRangedWeapon.INetShots
    {
        public bool TryClaim(PlayerRangedWeapon weapon, int shotIndex, out int seed, out bool visualOnly)
        {
            seed = 0;
            visualOnly = false;

            NetworkManager nm = s_manager;
            if (nm == null || !s_channel.IsRegistered || (!nm.IsServer && !nm.IsConnectedClient)) return false;
            if (!InWorld) return false; // 같은 판이 아니다(혼자 필드 등) — 그 컴퓨터가 판정
            if (nm.IsServer && nm.ConnectedClientsIds.Count <= 1) return false; // 게스트 없는 호스트 = 혼자와 같음(보낼 곳 없음)

            // 적 메카 — 호스트만 쏜다(게스트 비춤은 AI가 없다). 보이기는 NetWorldTransport가 보낸다.
            if (weapon != null && weapon.Owner is Enemy)
                return nm.IsServer && NetWorldTransport.TryClaimEnemyShot(weapon, shotIndex, out seed);

            if (weapon == null || !(weapon.Owner is Player mecha) || mecha.IsRemoteView) return false;

            seed = ShotRandom.SeedOf(nm.LocalClientId, mecha.GetInstanceID(), (int)weapon.Slot, shotIndex);
            visualOnly = !nm.IsServer;
            return true;
        }

        public void Send(PlayerRangedWeapon weapon, ShotWire shot)
        {
            NetworkManager nm = s_manager;
            if (weapon != null && weapon.Owner is Enemy) { NetWorldTransport.SendEnemyShot(weapon, shot); return; }
            if (nm == null || weapon == null || !(weapon.Owner is Player mecha)) return;

            FireWire wire = new() { o = (long)nm.LocalClientId, k = mecha.GetInstanceID(), s = (int)weapon.Slot, shot = shot };
            string json = JsonUtility.ToJson(wire);

            if (!nm.IsServer)
            {
                s_channel.Send(nm, NetworkManager.ServerClientId, KindFire, json);
                return;
            }

            SendToGuests(nm, json, NetworkManager.ServerClientId);
        }
    }

    private static readonly Shots s_shots = new();

    // 호스트: 같은 판의 게스트 전부에게(뺄 사람 하나).
    private static void SendToGuests(NetworkManager nm, string json, ulong except)
    {
        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ulong to = ids[i];
            if (to == NetworkManager.ServerClientId || to == except || !NetWorldTransport.HostSharesWith(to)) continue;
            s_channel.Send(nm, to, KindFire, json);
        }
    }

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
    private static int s_revCounter; // 판은 이 컴퓨터 전체에서 오르기만 — 목록을 비웠다 다시 채워도 같은 판이 다시 안 나온다
    private static float s_nextPose;
    private static float s_nextAssembly;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_manager = null;
        s_revCounter = 0;
        s_channel.Unregister();
        PlayerRangedWeapon.NetShots = null;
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
        PlayerRangedWeapon.NetShots = s_shots;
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
            PlayerRangedWeapon.NetShots = null;
        }

        ClearState();
        NetMechaView.DestroyAll();
    }

    /// <summary>호스트: 게스트가 나갔다 — 그 사람 기체를 없앤다(다음 묶음에서 다른 게스트도 뺀다).</summary>
    public static void HandleClientLeft(ulong clientId)
    {
        s_channel.Forget(clientId);
        s_remote.Remove(clientId);
        ForgetOwner(clientId);
    }

    // 주인 하나를 잊는다 — 비춤·조립·요청 시각·본 시각.
    private static void ForgetOwner(ulong owner)
    {
        s_ownerSeen.Remove(owner);
        RemoveAssemblies(owner);
        NetMechaView.DestroyAll(owner);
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

    /// <summary>이 컴퓨터가 기체를 세우고 비출 수 있는 곳 — 씬이 다 열렸고 협동 판(호스트: 주둔지·필드, 게스트: 호스트와 같은 판)이다.</summary>
    private static bool InWorld => !SceneFlow.IsLoading && MechaSpawner.Current != null && NetWorldTransport.InSharedWorld;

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
            if (!InWorld) NetMechaView.DestroyAll();
            DropStaleSeen(now);
        }
    }

    // 1초에 한 번 — 내 기체 목록을 맞추고, 조립이 바뀐 것은 판을 올린다(게스트는 호스트로 보낸다).
    private static void RefreshLocal(NetworkManager nm)
    {
        if (!InWorld)
        {
            if (nm.IsServer) RemoveAssemblies(nm.LocalClientId);
            s_local.Clear();
            return;
        }

        s_scratchKeys.Clear();
        foreach (KeyValuePair<int, LocalMecha> kv in s_local)
            if (kv.Value.mecha == null || kv.Value.mecha.IsRemoteView) s_scratchKeys.Add(kv.Key);
        for (int i = 0; i < s_scratchKeys.Count; i++)
        {
            s_local.Remove(s_scratchKeys[i]);
            if (nm.IsServer) s_assemblies.Remove(Pair(nm.LocalClientId, s_scratchKeys[i])); // 없어진 내 기체
        }

        foreach (Player mecha in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsRemoteView) continue;
            int key = mecha.GetInstanceID();
            if (!s_local.TryGetValue(key, out LocalMecha entry)) s_local[key] = entry = new LocalMecha { mecha = mecha };

            AssemblyWire wire = CaptureAssembly(mecha, nm.LocalClientId, key);
            string signature = SignatureOf(wire);
            if (signature == entry.signature) continue;

            entry.signature = signature;
            entry.rev = ++s_revCounter;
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
        if (!InWorld) return list;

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

        if (!InWorld) NetMechaView.DestroyAll();

        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ulong to = ids[i];
            if (to == NetworkManager.ServerClientId) continue;

            // 호스트와 다른 판의 게스트에게는 빈 묶음(그쪽 비춤을 비운다). 같은 판이면 나 + 같은 판의 다른 게스트.
            PoseBundle bundle = new();
            if (NetWorldTransport.HostSharesWith(to))
            {
                bundle.owners.Add(mine);
                foreach (KeyValuePair<ulong, OwnerPoses> kv in s_remote)
                    if (kv.Key != to && now - kv.Value.at <= StaleSeconds && NetWorldTransport.HostSharesWith(kv.Key)) bundle.owners.Add(kv.Value.list);
            }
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
            ForgetOwner(s_scratchOwners[i]); // 돌아오면 Want로 다시 받는다
        }
    }

    // 게스트: 호스트 묶음이 끊겼다(호스트 로딩·멈춤) — 오래 못 본 주인의 기체를 없앤다.
    private static void DropStaleSeen(float now)
    {
        s_scratchOwners.Clear();
        foreach (KeyValuePair<ulong, float> kv in s_ownerSeen)
            if (now - kv.Value > StaleSeconds) s_scratchOwners.Add(kv.Key);
        for (int i = 0; i < s_scratchOwners.Count; i++) ForgetOwner(s_scratchOwners[i]);
    }

    // 그 주인의 조립과 조립 요청 시각.
    private static void RemoveAssemblies(ulong owner)
    {
        List<ulong> drop = new();
        foreach (ulong pair in s_assemblies.Keys)
            if (pair >> 32 == owner) drop.Add(pair);
        for (int i = 0; i < drop.Count; i++) s_assemblies.Remove(drop[i]);

        drop.Clear();
        foreach (ulong pair in s_wantAt.Keys)
            if (pair >> 32 == owner) drop.Add(pair);
        for (int i = 0; i < drop.Count; i++) s_wantAt.Remove(drop[i]);
    }

    /// <summary>호스트: 비추는 기체가 맞았다 — 주인에게 넘긴다(<see cref="NetMechaView"/>가 <see cref="Health.Ignores"/>에서 부른다).</summary>
    public static void ForwardHit(ulong owner, int key, DamageData data, Vector2 basePosition)
    {
        if (!CanForward(owner, out NetworkManager nm) || data.damage <= 0f) return;
        s_channel.Send(nm, owner, KindHit, JsonUtility.ToJson(HitWire.From(key, data, basePosition)));
    }

    /// <summary>호스트: 비추는 기체에 상태이상이 걸렸다 — 주인에게 넘긴다(<see cref="AgentConditionEffector.Ignores"/>).</summary>
    public static void ForwardCondition(ulong owner, int key, ConditionType type, int level, float duration)
    {
        if (!CanForward(owner, out NetworkManager nm) || type == ConditionType.None) return;
        s_channel.Send(nm, owner, KindCondition, JsonUtility.ToJson(new ConditionWire { k = key, t = (int)type, lv = level, du = duration }));
    }

    private static bool CanForward(ulong owner, out NetworkManager nm)
    {
        nm = s_manager;
        return nm != null && nm.IsServer && owner != NetworkManager.ServerClientId && nm.ConnectedClients.ContainsKey(owner);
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
                case KindCondition: ReceiveCondition(nm, sender, JsonUtility.FromJson<ConditionWire>(json)); break;
                case KindFire: ReceiveFire(nm, sender, JsonUtility.FromJson<FireWire>(json)); break;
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
            if (!NetWorldTransport.HostSharesWith(sender)) { NetMechaView.DestroyAll(sender); return; } // 다른 판 — 세우지 않는다
            ApplyOwner(nm, list, now); // 중계는 다음 묶음에서(BroadcastBundles)
            return;
        }

        if (sender != NetworkManager.ServerClientId) return;
        PoseBundle bundle = JsonUtility.FromJson<PoseBundle>(json);
        if (bundle == null) return;

        if (!InWorld)
        {
            NetMechaView.DestroyAll();
            return;
        }

        List<ulong> present = new();
        for (int i = 0; i < bundle.owners.Count; i++)
        {
            PoseList list = bundle.owners[i];
            if (list == null || (ulong)list.o == nm.LocalClientId) continue;
            present.Add((ulong)list.o);
            s_ownerSeen[(ulong)list.o] = now;
            ApplyOwner(nm, list, now);
        }

        // 묶음에 없는 주인 = 나갔거나 다른 판 — 주인을 먼저 모으고 지운다(지우는 동안 목록이 줄어든다).
        List<ulong> gone = new();
        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = 0; i < views.Count; i++)
            if (views[i] != null && !present.Contains(views[i].Owner) && !gone.Contains(views[i].Owner)) gone.Add(views[i].Owner);
        foreach (ulong owner in s_ownerSeen.Keys)
            if (!present.Contains(owner) && !gone.Contains(owner)) gone.Add(owner);
        for (int i = 0; i < gone.Count; i++) ForgetOwner(gone[i]);
    }

    // 한 주인의 기체 목록을 이 컴퓨터에 맞춘다 — 없는 것은 세우고, 판이 바뀐 것은 다시 세우고, 빠진 것은 없앤다.
    private static void ApplyOwner(NetworkManager nm, PoseList list, float receivedAt)
    {
        if (list == null) return;
        ulong owner = (ulong)list.o;
        if (owner == nm.LocalClientId) return;

        if (!InWorld) return;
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

        List<NetMechaView> drop = new();
        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = 0; i < views.Count; i++)
        {
            NetMechaView v = views[i];
            if (v != null && v.Owner == owner && !s_scratchKeys.Contains(v.Key)) drop.Add(v);
        }
        for (int i = 0; i < drop.Count; i++)
        {
            s_assemblies.Remove(Pair(owner, drop[i].Key));
            drop[i].Discard();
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

        Player mecha;
        Player.SpawningRemoteView = true; // Awake부터 비춤 — 조립·보호 중에도 거르기가 먹게
        try { mecha = spawner.Spawn(record, position); }
        finally { Player.SpawningRemoteView = false; }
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

        Player mecha = entry.mecha;
        health.ApplyDamage(hit.ToData(mecha.transform.position, slot => FindPartShield(mecha, slot)));
    }

    private static PartShield FindPartShield(Player mecha, EquipSlotType slot)
    {
        PartShield[] shields = mecha.GetComponentsInChildren<PartShield>();
        for (int i = 0; i < shields.Length; i++)
            if (shields[i] != null && shields[i].Slot == slot) return shields[i];
        return null;
    }

    // 게스트: 호스트 쪽에서 내 기체에 상태이상이 걸렸다.
    private static void ReceiveCondition(NetworkManager nm, ulong sender, ConditionWire wire)
    {
        if (wire == null || nm.IsServer || sender != NetworkManager.ServerClientId) return;
        if (!s_local.TryGetValue(wire.k, out LocalMecha entry) || entry.mecha == null) return;

        AgentConditionEffector conditions = entry.mecha.GetCompo<AgentConditionEffector>();
        if (conditions != null) conditions.AddCondition((ConditionType)wire.t, wire.lv, wire.du);
    }

    // 쏜 발 — 호스트: 게스트 것을 그 비춤 무기로 판정하고 다른 게스트에게 넘긴다. 게스트: 남의 발을 보이기만.
    private static void ReceiveFire(NetworkManager nm, ulong sender, FireWire wire)
    {
        if (wire == null || wire.shot == null) return;

        if (nm.IsServer)
        {
            if (sender == NetworkManager.ServerClientId) return;
            wire.o = (long)sender; // 남의 이름으로 쏜 것은 믿지 않는다
        }
        else if (sender != NetworkManager.ServerClientId) return;

        ulong owner = (ulong)wire.o;
        if (owner == nm.LocalClientId) return;
        if (!wire.shot.Sanitize()) { Debug.LogWarning($"[NetMecha] {owner}의 발 — 값이 깨져 버림"); return; }

        if (nm.IsServer && !NetWorldTransport.HostSharesWith(owner)) return; // 다른 판에서 쏜 발

        // 중계는 판정과 상관없이(호스트가 그 기체를 아직 못 세웠어도 다른 게스트는 세웠을 수 있다).
        if (nm.IsServer) SendToGuests(nm, JsonUtility.ToJson(wire), owner);

        if (!InWorld) return;
        NetMechaView view = NetMechaView.Find(owner, wire.k);
        if (view == null || view.Mecha == null) return;

        PlayerHandController hands = view.Mecha.GetCompo<PlayerHandController>();
        if (hands == null || !(hands.Get((EquipSlotType)wire.s) is PlayerRangedWeapon weapon)) return;

        weapon.FireRemote(wire.shot, visualOnly: !nm.IsServer);
    }

    #endregion
}
