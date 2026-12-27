using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// 적 — 호스트가 돌리고 게스트는 비춘다. 머리 설명은 NetWorldTransport.cs.
public static partial class NetWorldTransport
{
    public const float PoseSeconds = 0.1f;
    private const float WantSeconds = 1f;

    private const byte KindSpawn = 1;
    private const byte KindPoses = 2;
    private const byte KindWant = 3;
    private const byte KindDespawn = 4;
    private const byte KindDead = 5;
    private const byte KindHits = 6;
    private const byte KindCondition = 7;
    private const byte KindUnitFire = 8;
    private const byte KindHandFire = 9;
    private const byte KindPhase = 10;
    private const byte KindPart = 11;
    private const byte KindBoss = 12;

    #region 선

    [Serializable]
    public sealed class EntryWire
    {
        public int s;   // EquipSlotType
        public uint id; // 아이템 Id
    }

    [Serializable]
    public sealed class SpawnWire
    {
        public int i;          // 호스트 쪽 적 번호
        public uint u;         // UnitDataSO Id
        public int t;          // 위협 등급
        public float x, y, f;  // 자리·바라보기
        public List<EntryWire> e = new();
        public bool d;         // 이미 죽었다(늦게 들어온 게스트 — 떠 있으면 추락, 부서짐은 Despawn을 기다린다)
    }

    /// <summary>자세 묶음 — 적마다 <see cref="PoseStride"/>개 정수(<see cref="PackPose"/>).</summary>
    [Serializable]
    public sealed class PoseBundleWire
    {
        public List<int> p = new();
    }

    [Serializable]
    public sealed class IdsWire
    {
        public List<int> ids = new();
    }

    [Serializable]
    public sealed class DespawnWire
    {
        public int i;
        public bool w; // 부서졌다(연출)
    }

    /// <summary>맞은 연출 하나 — 판정 맥락(<see cref="NetMechaTransport.HitWire"/>, 적 기준 자리) + 판정이 낸 결과.</summary>
    [Serializable]
    public sealed class HitFxWire
    {
        public NetMechaTransport.HitWire h = new();
        public float sd, ad;          // 실드·장갑 피해
        public bool bs, ri, gu, re;   // 실드에 막힘·도탄·가드·반사
        public int bp = -1;           // 보스 부위 순번(BossController.Parts), -1 없음 — 맞은 부위만 번쩍임

        public static HitFxWire From(int id, in DamageData data, Vector2 basePosition, int bossPart = -1) => new()
        {
            h = NetMechaTransport.HitWire.From(id, data, basePosition),
            sd = data.shieldDamage, ad = data.armorDamage,
            bs = data.blockedByShield, ri = data.ricocheted, gu = data.guarded, re = data.reflected,
            bp = bossPart,
        };

        public DamageData ToData(Vector2 basePosition, Func<EquipSlotType, PartShield> findShield, Func<int, BossPart> findBossPart = null)
        {
            DamageData data = h.ToData(basePosition, findShield);
            if (bp >= 0 && findBossPart != null) data.bossPart = findBossPart(bp);
            data.shieldDamage = sd;
            data.armorDamage = ad;
            data.blockedByShield = bs;
            data.ricocheted = ri;
            data.guarded = gu;
            data.reflected = re;
            return data;
        }
    }

    [Serializable]
    public sealed class HitBundleWire
    {
        public List<HitFxWire> list = new();
    }

    [Serializable]
    public sealed class UnitFireWire
    {
        public int i, w, m;        // 적·무기 순번·총구
        public float ox, oy, ax, ay;
        public List<float> a = new(); // 알갱이별 각도(도)
    }

    [Serializable]
    public sealed class HandFireWire
    {
        public int i, s;  // 적·팔 칸
        public ShotWire shot;
    }

    [Serializable]
    public sealed class PhaseWire
    {
        public int i, w, p; // 적·무기 순번·UnitWeaponPhase
        public float du;
    }

    [Serializable]
    public sealed class PartWire
    {
        public int i, s;
        public bool q; // 늦은 합류 맞춤 — 부서짐 연출 없이(MechaPartHealth.BreakQuietly)
    }

    /// <summary>보스 상태 — ph 페이즈·b 부서진 부위 비트(<see cref="BossController.BrokenMask"/>)·c 주저앉음·q 늦은 합류 맞춤(연출 없음)·f 날개 추락 진행(0~100, 옛 신호엔 없어 0).</summary>
    [Serializable]
    public sealed class BossWire
    {
        public int i, ph, b, f;
        public bool c, q;
    }

    /// <summary>풀린 자세 하나.</summary>
    public struct EnemyPose
    {
        public Vector2 position;
        public Vector2 velocity;
        public float facing;
        public bool hasAim;
        public Vector2 aim;
        public int health, maxHealth;
        public float hover;
        public bool burrowed;
    }

    public const int PoseStride = 11;
    private const int NoAim = 99999;

    /// <summary>자세 하나를 정수로 — 자리·속도 0.01, 각 0.1°, 체력 올림, 고도 배율 0.01.</summary>
    public static void PackPose(List<int> into, int id, in EnemyPose pose)
    {
        into.Add(id);
        into.Add(Mathf.RoundToInt(pose.position.x * 100f));
        into.Add(Mathf.RoundToInt(pose.position.y * 100f));
        into.Add(Mathf.RoundToInt(pose.velocity.x * 100f));
        into.Add(Mathf.RoundToInt(pose.velocity.y * 100f));
        into.Add(Mathf.RoundToInt(Mathf.Repeat(pose.facing, 360f) * 10f));
        into.Add(pose.hasAim ? Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(pose.aim.y, pose.aim.x) * Mathf.Rad2Deg, 360f) * 10f) : NoAim);
        into.Add(pose.health);
        into.Add(pose.maxHealth);
        into.Add(Mathf.RoundToInt(Mathf.Clamp01(pose.hover) * 100f));
        into.Add(pose.burrowed ? 1 : 0);
    }

    /// <returns>다 읽었으면 true(모자라면 false).</returns>
    public static bool UnpackPose(List<int> from, int offset, out int id, out EnemyPose pose)
    {
        pose = new EnemyPose();
        id = 0;
        if (from == null || offset < 0 || offset + PoseStride > from.Count) return false;

        id = from[offset];
        pose.position = new Vector2(from[offset + 1] * 0.01f, from[offset + 2] * 0.01f);
        pose.velocity = new Vector2(from[offset + 3] * 0.01f, from[offset + 4] * 0.01f);
        pose.facing = from[offset + 5] * 0.1f;
        int aim = from[offset + 6];
        pose.hasAim = aim != NoAim;
        if (pose.hasAim)
        {
            float r = aim * 0.1f * Mathf.Deg2Rad;
            pose.aim = new Vector2(Mathf.Cos(r), Mathf.Sin(r));
        }
        pose.health = from[offset + 7];
        pose.maxHealth = from[offset + 8];
        pose.hover = from[offset + 9] * 0.01f;
        pose.burrowed = (from[offset + 10] & 1) != 0;
        return true;
    }

    #endregion

    #region 호스트

    /// <summary>호스트가 세는 적 하나 — 구독을 쥐고 있다가 떼려고.</summary>
    private sealed class Tracked
    {
        public int id;
        public Enemy enemy;
        public Health health;
        public AgentConditionEffector conditions;
        public MechaPartHealth parts;
        public UnitWeapon[] weapons;
        public EnemyAIController ai;
        public EnemyMoveController move;
        public UnitBurrow burrow;
        public BossController boss;
        public string spawnJson;
        public bool wrecked;
        public WreckLoot wreckLoot;
        public PartWreckLoot partLoot;
        public Action<LootContainer> onWreckLoot;
        public Action<EquipSlotType, LootContainer> onPartLoot;

        public Action onDead, onWrecked;
        public Action<ConditionBase> onCondition;
        public Action<EquipSlotType> onPart;
        public Action<UnitWeaponPhase, float>[] onPhase;
        public Action<int> onBossPhase;
        public Action<bool> onBossCollapse;
        public Action<BossPart, Vector2> onBossPart;
    }

    private static readonly Dictionary<int, Tracked> s_tracked = new();
    private static readonly Dictionary<ulong, HashSet<int>> s_known = new(); // 게스트별 Spawn을 보낸 번호
    private static readonly List<int> s_scratchIds = new();
    private static readonly HitBundleWire s_hits = new();
    private static float s_nextPose;
    private static bool s_wasActive;

    // 게스트
    private static readonly HashSet<int> s_rosterScratch = new();
    private static readonly Dictionary<int, float> s_wantAt = new();
    private static readonly HashSet<int> s_deadIds = new(); // 죽음을 받았고 Despawn 전 — 다시 Want하지 않는다(유령 방지)
    private static float s_lastBundleAt = -1f;

    private static void ClearEnemies()
    {
        UntrackAll();
        s_known.Clear();
        s_hits.list.Clear();
        s_nextPose = 0f;
        s_wasActive = false;
        s_wantAt.Clear();
        s_deadIds.Clear();
        s_lastBundleAt = -1f;
    }

    private static void UntrackAll()
    {
        foreach (Tracked t in s_tracked.Values) Unsubscribe(t);
        s_tracked.Clear();
    }

    /// <summary>세는 적이면 그 기록(처음이면 구독을 건다). 호스트가 아니거나 게스트가 없으면 null.</summary>
    private static Tracked Track(Enemy enemy)
    {
        if (enemy == null || enemy.IsRemoteView || !HostActive(out _)) return null;

        int id = enemy.GetInstanceID();
        if (s_tracked.TryGetValue(id, out Tracked existing)) return existing;

        Tracked t = new()
        {
            id = id,
            enemy = enemy,
            health = enemy.GetCompo<Health>(),
            conditions = enemy.GetCompo<AgentConditionEffector>(),
            parts = enemy.GetCompo<MechaPartHealth>(),
            weapons = enemy.GetComponentsInChildren<UnitWeapon>(true),
            ai = enemy.GetCompo<EnemyAIController>(),
            move = enemy.GetCompo<EnemyMoveController>(),
            burrow = enemy.GetCompo<UnitBurrow>(),
            boss = enemy.GetComponentInChildren<BossController>(true),
            wreckLoot = enemy.GetCompo<WreckLoot>(),
            partLoot = enemy.GetCompo<PartWreckLoot>(),
        };
        t.spawnJson = JsonUtility.ToJson(CaptureSpawn(t));

        t.onDead = () => SendEvent(t, KindDead, JsonUtility.ToJson(new DespawnWire { i = t.id }));
        t.onWrecked = () => t.wrecked = true;
        if (t.health != null)
        {
            t.health.OnDeadEvent += t.onDead;
            t.health.OnWreckedEvent += t.onWrecked;
        }

        t.onCondition = c =>
        {
            if (c == null) return;
            SendEvent(t, KindCondition, JsonUtility.ToJson(new NetMechaTransport.ConditionWire { k = t.id, t = (int)c.Type, lv = c.Level, du = c.Duration }));
        };
        if (t.conditions != null) t.conditions.OnConditionAddedEvent += t.onCondition;

        t.onPart = slot => SendEvent(t, KindPart, JsonUtility.ToJson(new PartWire { i = t.id, s = (int)slot }));
        if (t.parts != null) t.parts.OnPartDestroyedEvent += t.onPart;

        // 잔해 적재함 — 출처(적·부위)를 적어 바로 보낸다. 부위/부서짐 소식보다 먼저 가야 게스트가 그림을 붙인다.
        t.onWreckLoot = c => NoteCrateSource(c, t.id, -1);
        t.onPartLoot = (slot, c) => NoteCrateSource(c, t.id, (int)slot);
        if (t.wreckLoot != null) t.wreckLoot.OnSpawnedEvent += t.onWreckLoot;
        if (t.partLoot != null) t.partLoot.OnSpawnedEvent += t.onPartLoot;

        t.onPhase = new Action<UnitWeaponPhase, float>[t.weapons.Length];
        for (int w = 0; w < t.weapons.Length; w++)
        {
            int index = w;
            t.onPhase[w] = (phase, duration) => SendEvent(t, KindPhase, JsonUtility.ToJson(new PhaseWire { i = t.id, w = index, p = (int)phase, du = duration }));
            t.weapons[w].OnPhaseChangedEvent += t.onPhase[w];
        }

        if (t.boss != null)
        {
            t.onBossPhase = _ => SendEvent(t, KindBoss, BossJson(t, false));
            t.onBossCollapse = _ => SendEvent(t, KindBoss, BossJson(t, false));
            t.onBossPart = (_, _) => SendEvent(t, KindBoss, BossJson(t, false));
            t.boss.OnPhaseChangedEvent += t.onBossPhase;
            t.boss.OnCollapseChangedEvent += t.onBossCollapse;
            t.boss.OnPartBrokenEvent += t.onBossPart;
        }

        s_tracked[id] = t;
        return t;
    }

    private static void Unsubscribe(Tracked t)
    {
        if (t.health != null)
        {
            t.health.OnDeadEvent -= t.onDead;
            t.health.OnWreckedEvent -= t.onWrecked;
        }
        if (t.conditions != null) t.conditions.OnConditionAddedEvent -= t.onCondition;
        if (t.parts != null) t.parts.OnPartDestroyedEvent -= t.onPart;
        if (t.wreckLoot != null) t.wreckLoot.OnSpawnedEvent -= t.onWreckLoot;
        if (t.partLoot != null) t.partLoot.OnSpawnedEvent -= t.onPartLoot;
        for (int w = 0; w < t.weapons.Length; w++)
            if (t.weapons[w] != null) t.weapons[w].OnPhaseChangedEvent -= t.onPhase[w];
        if (t.boss != null)
        {
            t.boss.OnPhaseChangedEvent -= t.onBossPhase;
            t.boss.OnCollapseChangedEvent -= t.onBossCollapse;
            t.boss.OnPartBrokenEvent -= t.onBossPart;
        }
    }

    private static string BossJson(Tracked t, bool quiet)
        => JsonUtility.ToJson(new BossWire { i = t.id, ph = t.boss.Phase, b = t.boss.BrokenMask, c = t.boss.IsCollapsed, q = quiet, f = t.boss.FallProgress100 });

    private static SpawnWire CaptureSpawn(Tracked t)
    {
        Enemy enemy = t.enemy;
        SpawnWire wire = new()
        {
            i = t.id,
            u = enemy.Data != null ? enemy.Data.Id : 0,
            t = enemy.Threat,
            x = enemy.transform.position.x,
            y = enemy.transform.position.y,
            f = t.move != null ? t.move.FacingAngle : 0f,
        };

        EquipmentController equipment = enemy.GetCompo<EquipmentController>();
        if (equipment == null) return wire;

        foreach (EquipSlotType slot in (EquipSlotType[])Enum.GetValues(typeof(EquipSlotType)))
        {
            if (slot == EquipSlotType.None) continue;
            ItemStack stack = equipment.GetStack(slot);
            if (!stack.IsEmpty) wire.e.Add(new EntryWire { s = (int)slot, id = stack.itemId });
        }

        return wire;
    }

    // 그 적의 Spawn을 아직 안 받은 게스트에게 먼저 보낸다 — 같은 선이라 뒤의 소식보다 먼저 닿는다.
    private static void EnsureSpawned(NetworkManager nm, ulong guest, Tracked t)
    {
        if (!s_known.TryGetValue(guest, out HashSet<int> known)) s_known[guest] = known = new HashSet<int>();
        if (!known.Add(t.id)) return;
        if (t.health != null && t.health.IsDead)
        {
            s_channel.Send(nm, guest, KindSpawn, DeadSpawnJson(t));
            return;
        }

        // 살아 있으면 지금 모습 — 잃은 부위는 장착에서 빠져 있다(LosePart). 걸린 상태이상·보스 상태를 뒤이어 맞춘다.
        s_channel.Send(nm, guest, KindSpawn, JsonUtility.ToJson(CaptureSpawn(t)));
        SendLateState(nm, guest, t);
    }

    // 늦게 들어온(또는 다시 Spawn 받는) 게스트 — 이미 걸린 상태이상(남은 시간)·안 떨어진 부서진 부위·보스 상태.
    private static void SendLateState(NetworkManager nm, ulong guest, Tracked t)
    {
        if (t.conditions != null)
        {
            IReadOnlyList<ConditionBase> list = t.conditions.Conditions;
            for (int i = 0; i < list.Count; i++)
            {
                ConditionBase c = list[i];
                if (c == null || c.IsFinished) continue;
                float du = c.IsPermanent ? c.Duration : c.RemainTime;
                s_channel.Send(nm, guest, KindCondition, JsonUtility.ToJson(new NetMechaTransport.ConditionWire { k = t.id, t = (int)c.Type, lv = c.Level, du = du }));
            }
        }

        if (t.parts != null && t.parts.KeepBrokenParts)
        {
            IReadOnlyList<EquipSlotType> slots = t.parts.Slots;
            for (int i = 0; i < slots.Count; i++)
                if (t.parts.IsDestroyed(slots[i]))
                    s_channel.Send(nm, guest, KindPart, JsonUtility.ToJson(new PartWire { i = t.id, s = (int)slots[i], q = true }));
        }

        // 조건 없이 — Spawn을 다시 받은 비춤이 지난 상태(주저앉음 등)를 남기지 않게.
        if (t.boss != null)
            s_channel.Send(nm, guest, KindBoss, BossJson(t, true));
    }

    private static string DeadSpawnJson(Tracked t)
    {
        SpawnWire wire = JsonUtility.FromJson<SpawnWire>(t.spawnJson);
        wire.d = true;
        return JsonUtility.ToJson(wire);
    }

    private static void SendEvent(Tracked t, byte kind, string json)
    {
        if (!HostActive(out NetworkManager nm) || !s_tracked.ContainsKey(t.id)) return;

        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
        {
            ulong to = ids[i];
            if (to == NetworkManager.ServerClientId || !HostSharesWith(to)) continue;
            EnsureSpawned(nm, to, t);
            s_channel.Send(nm, to, kind, json);
        }
    }

    // 호스트 적이 맞았다 — 모아서 틱마다 보낸다.
    private static void HandleAnyDamaged(Health health, DamageData data)
    {
        if (health == null || !(health.Owner is Enemy enemy) || enemy.IsRemoteView) return;
        Tracked t = Track(enemy);
        if (t == null) return;

        int bossPart = data.bossPart != null && t.boss != null ? t.boss.IndexOfPart(data.bossPart) : -1;
        s_hits.list.Add(HitFxWire.From(t.id, data, enemy.transform.position, bossPart));
    }

    private static void TickHostEnemies(NetworkManager nm, float now)
    {
        if (!HostActive(out _))
        {
            if (s_wasActive)
            {
                // 호스트가 더는 적을 보내지 않는다(씬 로딩·게스트 없음·자리 없음) — 추적을 비우고 빈 명단을 보낸다.
                // 빈 명단은 SendToGuests라 같은 판 게스트에게만 간다. 다른 자리의 게스트는 SharesWithHost가 거짓이 되며 제 쪽에서 비운다.
                s_wasActive = false;
                UntrackAll();
                s_known.Clear();
                s_hits.list.Clear();
                if (s_channel.IsRegistered) SendToGuests(nm, KindPoses, JsonUtility.ToJson(new PoseBundleWire()));
            }
            return;
        }

        s_wasActive = true;

        if (s_hits.list.Count > 0)
        {
            // 보내기 전에 그 적들을 각 게스트가 알게 한다.
            for (int i = 0; i < s_hits.list.Count; i++)
                if (s_tracked.TryGetValue(s_hits.list[i].h.k, out Tracked t)) EnsureAllGuests(nm, t);
            SendToGuests(nm, KindHits, JsonUtility.ToJson(s_hits));
            s_hits.list.Clear();
        }

        if (now < s_nextPose) return;
        s_nextPose = now + PoseSeconds;

        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && !all[i].IsRemoteView) Track(all[i]);

        // 사라진 적 — 부서졌으면 연출과 함께.
        s_scratchIds.Clear();
        foreach (KeyValuePair<int, Tracked> kv in s_tracked)
            if (kv.Value.enemy == null) s_scratchIds.Add(kv.Key);
        for (int i = 0; i < s_scratchIds.Count; i++)
        {
            Tracked gone = s_tracked[s_scratchIds[i]];
            Unsubscribe(gone);
            s_tracked.Remove(gone.id);
            foreach (HashSet<int> known in s_known.Values) known.Remove(gone.id);
            SendToGuests(nm, KindDespawn, JsonUtility.ToJson(new DespawnWire { i = gone.id, w = gone.wrecked }));
        }

        PoseBundleWire bundle = new();
        foreach (Tracked t in s_tracked.Values)
        {
            EnsureAllGuests(nm, t);
            PackPose(bundle.p, t.id, CapturePose(t));
        }

        SendToGuests(nm, KindPoses, JsonUtility.ToJson(bundle));
    }

    private static void EnsureAllGuests(NetworkManager nm, Tracked t)
    {
        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] != NetworkManager.ServerClientId && HostSharesWith(ids[i])) EnsureSpawned(nm, ids[i], t);
    }

    private static EnemyPose CapturePose(Tracked t)
    {
        Enemy enemy = t.enemy;
        EnemyPose pose = new()
        {
            position = enemy.transform.position,
            velocity = t.move != null ? t.move.Velocity : Vector2.zero,
            facing = t.move != null ? t.move.FacingAngle : 0f,
            hover = t.move != null ? t.move.HoverTarget : 1f,
            burrowed = t.burrow != null && t.burrow.State == UnitBurrow.BurrowState.Hidden,
        };

        if (t.ai != null && t.ai.enabled)
        {
            pose.hasAim = true;
            pose.aim = t.ai.AimDirection;
        }

        if (t.health != null)
        {
            pose.health = t.health.IsDead ? 0 : Mathf.Max(1, Mathf.CeilToInt(t.health.CurrentHealth));
            pose.maxHealth = Mathf.Max(1, Mathf.CeilToInt(t.health.MaxHealth));
        }

        return pose;
    }

    /// <summary>호스트 적의 팔 무기(<see cref="PlayerRangedWeapon"/>) 한 발을 협동 판정으로 잡는가 — <see cref="NetMechaTransport"/>의 사격 통로가 묻는다.</summary>
    public static bool TryClaimEnemyShot(PlayerRangedWeapon weapon, int shotIndex, out int seed)
    {
        seed = 0;
        if (weapon == null || !(weapon.Owner is Enemy enemy) || enemy.IsRemoteView) return false;
        Tracked t = Track(enemy);
        if (t == null) return false;

        seed = ShotRandom.SeedOf(NetworkManager.ServerClientId, t.id, (int)weapon.Slot, shotIndex);
        return true;
    }

    public static void SendEnemyShot(PlayerRangedWeapon weapon, ShotWire shot)
    {
        if (weapon == null || !(weapon.Owner is Enemy enemy)) return;
        if (!s_tracked.TryGetValue(enemy.GetInstanceID(), out Tracked t)) return;
        SendEvent(t, KindHandFire, JsonUtility.ToJson(new HandFireWire { i = t.id, s = (int)weapon.Slot, shot = shot }));
    }

    private sealed class UnitFire : UnitWeapon.INetFire
    {
        public List<float> Angles { get; } = new();

        public bool Wants(UnitWeapon weapon)
            => weapon != null && weapon.Owner is Enemy enemy && !enemy.IsRemoteView && Track(enemy) != null;

        public void Send(UnitWeapon weapon, Vector2 origin, Vector2 aim, List<float> angles, int muzzle)
        {
            if (!(weapon.Owner is Enemy enemy) || !s_tracked.TryGetValue(enemy.GetInstanceID(), out Tracked t)) return;

            int index = Array.IndexOf(t.weapons, weapon);
            if (index < 0) return;

            UnitFireWire wire = new() { i = t.id, w = index, m = muzzle, ox = origin.x, oy = origin.y, ax = aim.x, ay = aim.y };
            wire.a.AddRange(angles);
            SendEvent(t, KindUnitFire, JsonUtility.ToJson(wire));
        }
    }

    private static readonly UnitFire s_unitFire = new();

    #endregion

    #region 게스트

    private static void TickGuestEnemies(float now)
    {
        if (NetEnemyView.Count == 0) return;
        if (!SharesWithHost || (s_lastBundleAt >= 0f && now - s_lastBundleAt > StaleSeconds)) NetEnemyView.DestroyAll();
    }

    private static void ReceiveEnemy(NetworkManager nm, ulong sender, byte kind, string json)
    {
        if (nm.IsServer)
        {
            if (kind == KindWant && sender != NetworkManager.ServerClientId) ReceiveWant(sender, JsonUtility.FromJson<IdsWire>(json));
            return;
        }

        if (sender != NetworkManager.ServerClientId) return;

        if (!SharesWithHost)
        {
            NetEnemyView.DestroyAll();
            return;
        }

        switch (kind)
        {
            case KindSpawn: ReceiveSpawn(JsonUtility.FromJson<SpawnWire>(json)); break;
            case KindPoses: ReceivePoses(nm, JsonUtility.FromJson<PoseBundleWire>(json)); break;
            case KindDespawn:
            {
                DespawnWire wire = JsonUtility.FromJson<DespawnWire>(json);
                if (wire == null) break;
                s_deadIds.Remove(wire.i);
                NetEnemyView view = NetEnemyView.Find(wire.i);
                Enemy body = view != null ? view.Enemy : null;
                if (view != null) view.Despawn(wire.w);
                if (wire.w) OfferAnchor(body, wire.i, -1); // 거울 잔해 적재함에 잔해 그림을 붙인다(같은 프레임). 몸이 없어도 표는 지운다
                DropAnchors(wire.i);
                break;
            }
            case KindDead:
            {
                DespawnWire wire = JsonUtility.FromJson<DespawnWire>(json);
                if (wire == null) break;
                s_deadIds.Add(wire.i);
                NetEnemyView view = NetEnemyView.Find(wire.i);
                if (view != null) view.Die();
                break;
            }
            case KindHits: ReceiveHits(JsonUtility.FromJson<HitBundleWire>(json)); break;
            case KindCondition:
            {
                NetMechaTransport.ConditionWire wire = JsonUtility.FromJson<NetMechaTransport.ConditionWire>(json);
                NetEnemyView view = wire != null ? NetEnemyView.Find(wire.k) : null;
                if (view != null && wire.t > 0) view.AddCondition((ConditionType)wire.t, wire.lv, wire.du);
                break;
            }
            case KindUnitFire:
            {
                UnitFireWire wire = JsonUtility.FromJson<UnitFireWire>(json);
                NetEnemyView view = wire != null ? NetEnemyView.Find(wire.i) : null;
                if (view == null || wire.a == null) break;
                if (wire.a.Count > ShotWire.MaxPellets) wire.a.RemoveRange(ShotWire.MaxPellets, wire.a.Count - ShotWire.MaxPellets);
                view.FireUnit(wire.w, new Vector2(wire.ox, wire.oy), new Vector2(wire.ax, wire.ay), wire.a, wire.m);
                break;
            }
            case KindHandFire:
            {
                HandFireWire wire = JsonUtility.FromJson<HandFireWire>(json);
                NetEnemyView view = wire != null && wire.shot != null ? NetEnemyView.Find(wire.i) : null;
                if (view != null) view.FireHand((EquipSlotType)wire.s, wire.shot);
                break;
            }
            case KindPhase:
            {
                PhaseWire wire = JsonUtility.FromJson<PhaseWire>(json);
                NetEnemyView view = wire != null ? NetEnemyView.Find(wire.i) : null;
                if (view != null) view.SetPhase(wire.w, (UnitWeaponPhase)wire.p, wire.du);
                break;
            }
            case KindPart:
            {
                PartWire wire = JsonUtility.FromJson<PartWire>(json);
                NetEnemyView view = wire != null ? NetEnemyView.Find(wire.i) : null;
                if (view == null) break;
                view.BreakPart((EquipSlotType)wire.s, wire.q);
                OfferAnchor(view.Enemy, wire.i, wire.s);
                break;
            }
            case KindBoss:
            {
                BossWire wire = JsonUtility.FromJson<BossWire>(json);
                NetEnemyView view = wire != null ? NetEnemyView.Find(wire.i) : null;
                BossController boss = view != null ? view.GetComponentInChildren<BossController>(true) : null;
                if (boss != null) boss.ApplyRemote(wire.ph, wire.b, wire.c, wire.q, wire.f);
                break;
            }
            default: Debug.LogWarning($"[NetWorld] 모르는 종류 {kind}"); break;
        }
    }

    private static void ReceiveWant(ulong sender, IdsWire wire)
    {
        if (wire == null || wire.ids == null || !s_known.TryGetValue(sender, out HashSet<int> known)) return;
        for (int i = 0; i < wire.ids.Count; i++) known.Remove(wire.ids[i]); // 다음 자세 때 다시 보낸다
    }

    private static readonly List<MechaLoadoutSO.Entry> s_entryScratch = new();

    private static void ReceiveSpawn(SpawnWire wire)
    {
        if (wire == null || ItemDatabaseSO.Instance == null) return;
        if (!ItemDatabaseSO.Instance.TryGet(wire.u, out ItemDataSO item) || !(item is UnitDataSO unit))
        {
            Debug.LogWarning($"[NetWorld] 모르는 유닛 {wire.u}");
            return;
        }

        s_entryScratch.Clear();
        if (wire.e != null)
        {
            for (int i = 0; i < wire.e.Count; i++)
            {
                if (!ItemDatabaseSO.Instance.TryGet(wire.e[i].id, out ItemDataSO part) || !(part is EquipableItemDataSO equipable)) continue;
                s_entryScratch.Add(new MechaLoadoutSO.Entry { slot = (EquipSlotType)wire.e[i].s, item = equipable });
            }
        }

        if (s_deadIds.Contains(wire.i) && NetEnemyView.Find(wire.i) == null) return; // 죽은 뒤 늦게 온 Spawn — 유령을 세우지 않는다
        NetEnemyView view = NetEnemyView.Spawn(wire.i, unit, new Vector2(wire.x, wire.y), wire.f, wire.t, s_entryScratch);
        s_entryScratch.Clear();
        if (wire.d && view != null)
        {
            s_deadIds.Add(wire.i);
            view.Die();
        }
        s_wantAt.Remove(wire.i);
    }

    private static void ReceivePoses(NetworkManager nm, PoseBundleWire bundle)
    {
        if (bundle == null) return;

        float now = Time.unscaledTime;
        s_lastBundleAt = now;
        s_rosterScratch.Clear();
        IdsWire want = null;

        for (int offset = 0; UnpackPose(bundle.p, offset, out int id, out EnemyPose pose); offset += PoseStride)
        {
            s_rosterScratch.Add(id);
            NetEnemyView view = NetEnemyView.Find(id);
            if (view != null)
            {
                view.Push(pose, now);
                continue;
            }

            if (s_deadIds.Contains(id)) continue; // 죽어서 이미 부서진 비춤 — 다시 부르지 않는다
            if (s_wantAt.TryGetValue(id, out float at) && now - at < WantSeconds) continue;
            s_wantAt[id] = now;
            (want ??= new IdsWire()).ids.Add(id);
        }

        NetEnemyView.DestroyMissing(s_rosterScratch);
        s_deadIds.RemoveWhere(id => !s_rosterScratch.Contains(id));
        if (want != null) s_channel.Send(nm, NetworkManager.ServerClientId, KindWant, JsonUtility.ToJson(want));
    }

    private static void ReceiveHits(HitBundleWire bundle)
    {
        if (bundle == null || bundle.list == null) return;

        for (int i = 0; i < bundle.list.Count; i++)
        {
            HitFxWire hit = bundle.list[i];
            if (hit == null || hit.h == null) continue;
            NetEnemyView view = NetEnemyView.Find(hit.h.k);
            if (view == null) continue;

            NetEnemyView v = view;
            BossController boss = hit.bp >= 0 ? view.GetComponentInChildren<BossController>(true) : null;
            view.PlayHit(hit.ToData(view.transform.position, slot => FindShield(v, slot), boss != null ? (Func<int, BossPart>)boss.PartAt : null));
        }
    }

    private static PartShield FindShield(NetEnemyView view, EquipSlotType slot)
    {
        PartShield[] shields = view.GetComponentsInChildren<PartShield>(true);
        for (int i = 0; i < shields.Length; i++)
            if (shields[i].Slot == slot) return shields[i];
        return null;
    }

    #endregion
}
