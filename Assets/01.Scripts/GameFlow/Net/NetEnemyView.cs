using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 협동 게스트 쪽 적 하나 — 호스트 적을 비춘다(<see cref="NetWorldTransport"/>). 판단·피해·전리품은 호스트에만.
///
/// | 무엇 | 어떻게 |
/// |---|---|
/// | 자리 | 받은 자세를 <see cref="NetMechaView.InterpDelay"/> 늦게 보간. 몸은 Kinematic(<see cref="EnemyMoveController.BecomeRemoteView"/>) |
/// | 판단 | <see cref="EnemyAIController.BecomeRemoteView"/> — 꺼짐. 조준만 받는다(<see cref="EnemyAIController.RemoteAim"/>) |
/// | 체력 | 자세의 값(<see cref="Health.SetRange"/>). 피해·상태이상은 무시(<see cref="Health.Ignores"/>) — 맞은 연출은 호스트가 보낸 것(<see cref="Health.PlayRemoteHit"/>) |
/// | 스스로 도는 것 | 자폭·수리 오라·잠복의 Update를 끈다(잠복은 자세 플래그로) |
/// </summary>
public class NetEnemyView : MonoBehaviour
{
    private const float MaxExtrapolate = 0.25f;
    private const int MaxSamples = 8;

    private struct Sample
    {
        public float time;
        public Vector2 position;
        public Vector2 velocity;
    }

    private static readonly Dictionary<int, NetEnemyView> s_byId = new();
    private static readonly List<NetEnemyView> s_scratch = new();

    public static int Count => s_byId.Count;

    private readonly List<Sample> _samples = new();

    private Enemy _enemy;
    private Rigidbody2D _rigidbody;
    private EnemyAIController _ai;
    private EnemyMoveController _move;
    private Health _health;
    private UnitBurrow _burrow;
    private UnitWeapon[] _weapons;

    /// <summary>호스트 쪽 적 번호(호스트 컴퓨터 안에서만 뜻이 있다).</summary>
    public int Id { get; private set; }

    public Enemy Enemy => _enemy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_byId.Clear();

    public static NetEnemyView Find(int id) => s_byId.TryGetValue(id, out NetEnemyView view) && view != null ? view : null;

    /// <summary>번호 목록(호스트 자세 묶음)에 없는 비춤을 없앤다.</summary>
    public static void DestroyMissing(HashSet<int> keep)
    {
        s_scratch.Clear();
        foreach (KeyValuePair<int, NetEnemyView> kv in s_byId)
            if (!keep.Contains(kv.Key)) s_scratch.Add(kv.Value);
        for (int i = 0; i < s_scratch.Count; i++) s_scratch[i]?.Discard();
        s_scratch.Clear();
    }

    public static void DestroyAll()
    {
        s_scratch.Clear();
        s_scratch.AddRange(s_byId.Values);
        for (int i = 0; i < s_scratch.Count; i++) s_scratch[i]?.Discard();
        s_scratch.Clear();
        s_byId.Clear();
    }

    /// <summary>호스트가 보낸 적 하나를 세운다. 같은 번호가 있으면 그것을 돌려준다.</summary>
    public static NetEnemyView Spawn(int id, UnitDataSO data, Vector2 position, float facing, int threat, IReadOnlyList<MechaLoadoutSO.Entry> entries)
    {
        NetEnemyView existing = Find(id);
        if (existing != null) return existing;

        Enemy enemy = Enemy.CreateRemote(data, position, threat, entries);
        if (enemy == null) return null;

        NetEnemyView view = enemy.gameObject.AddComponent<NetEnemyView>();
        view.Begin(id, enemy, facing);
        return view;
    }

    private void Begin(int id, Enemy enemy, float facing)
    {
        Id = id;
        _enemy = enemy;
        _rigidbody = GetComponent<Rigidbody2D>();
        _ai = enemy.GetCompo<EnemyAIController>();
        _move = enemy.GetCompo<EnemyMoveController>();
        _health = enemy.GetCompo<Health>();
        _burrow = enemy.GetCompo<UnitBurrow>();
        _weapons = GetComponentsInChildren<UnitWeapon>(true);

        _ai?.BecomeRemoteView();
        _move?.BecomeRemoteView();
        _move?.ApplyRemote(facing, 1f, Vector2.zero, true);

        if (_rigidbody != null)
        {
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.linearVelocity = Vector2.zero;
            _rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        if (_health != null)
        {
            _health.Ignores = _ => true;
            _health.HoldWreck = true; // 부서짐은 호스트 Despawn(w)에서
        }
        AgentConditionEffector conditions = enemy.GetCompo<AgentConditionEffector>();
        if (conditions != null) conditions.Ignores = (_, _, _) => !_applyingCondition;

        UnitDetonator detonator = enemy.GetCompo<UnitDetonator>();
        if (detonator != null) detonator.enabled = false;
        UnitRepairAura aura = enemy.GetCompo<UnitRepairAura>();
        if (aura != null) aura.enabled = false;
        if (_burrow != null) _burrow.enabled = false;

        s_byId[id] = this;
    }

    private bool _applyingCondition;

    /// <summary>자세 하나(<see cref="NetWorldTransport"/>가 정수에서 풀었다).</summary>
    public void Push(in NetWorldTransport.EnemyPose pose, float receivedAt)
    {
        Sample sample = new() { time = receivedAt, position = pose.position, velocity = pose.velocity };
        if (_samples.Count == 0) Snap(sample.position);
        _samples.Add(sample);
        while (_samples.Count > MaxSamples) _samples.RemoveAt(0);

        if (_move != null) _move.ApplyRemote(pose.facing, pose.hover, pose.velocity);
        if (_ai != null) _ai.RemoteAim = pose.hasAim ? pose.aim : (Vector2?)null;

        if (_health != null && !_health.IsDead && pose.maxHealth > 0 && pose.health > 0)
            _health.SetRange(pose.maxHealth, pose.health);

        if (_burrow != null && !pose.burrowed) _burrow.Emerge();
    }

    private void Snap(Vector2 position)
    {
        transform.position = position;
        if (_rigidbody != null) _rigidbody.position = position;
    }

    private void FixedUpdate()
    {
        if (_samples.Count == 0 || _rigidbody == null) return;
        _rigidbody.MovePosition(Sampled(Time.unscaledTime - NetMechaView.InterpDelay));
    }

    private Vector2 Sampled(float at)
    {
        Sample first = _samples[0];
        if (at <= first.time) return first.position;

        for (int i = 0; i < _samples.Count - 1; i++)
        {
            Sample a = _samples[i];
            Sample b = _samples[i + 1];
            if (at > b.time) continue;

            float span = b.time - a.time;
            float t = span > 0.0001f ? (at - a.time) / span : 1f;
            return Vector2.Lerp(a.position, b.position, t);
        }

        Sample last = _samples[_samples.Count - 1];
        return last.position + last.velocity * Mathf.Min(at - last.time, MaxExtrapolate);
    }

    #region 호스트가 보낸 일

    /// <summary>호스트에서 맞았다 — 연출만.</summary>
    public void PlayHit(DamageData data)
    {
        if (_health != null) _health.PlayRemoteHit(data);
    }

    /// <summary>호스트에서 죽었다 — 떠 있으면 추락. 부서짐은 <see cref="Despawn"/>(w)를 기다린다(<see cref="Health.HoldWreck"/>).</summary>
    public void Die()
    {
        if (_health != null && !_health.IsDead) _health.Kill(true);
    }

    /// <summary>호스트에서 사라졌다. <paramref name="wrecked"/>면 부서지는 연출과 함께(추락 중이어도 지금).</summary>
    public void Despawn(bool wrecked)
    {
        if (wrecked && _health != null && !_health.IsWrecked)
        {
            s_byId.Remove(Id);
            _health.ForceWreck(); // Enemy.HandleWrecked가 몸을 치운다(비춤은 전리품을 안 굴린다)
            if (this != null && gameObject != null) Destroy(gameObject);
            return;
        }

        Discard();
    }

    public void AddCondition(ConditionType type, int level, float duration)
    {
        AgentConditionEffector conditions = _enemy != null ? _enemy.GetCompo<AgentConditionEffector>() : null;
        if (conditions == null) return;

        _applyingCondition = true;
        try { conditions.AddCondition(type, level, duration); }
        finally { _applyingCondition = false; }
    }

    public void SetPhase(int weapon, UnitWeaponPhase phase, float duration)
    {
        if (_weapons == null || weapon < 0 || weapon >= _weapons.Length || _weapons[weapon] == null) return;
        _weapons[weapon].SetPhase(phase, duration);
    }

    public void FireUnit(int weapon, Vector2 origin, Vector2 aim, IReadOnlyList<float> angles, int muzzle)
    {
        if (_weapons == null || weapon < 0 || weapon >= _weapons.Length || _weapons[weapon] == null) return;
        _weapons[weapon].FireRemote(origin, aim, angles, muzzle);
    }

    /// <summary>조립 적의 팔 무기 한 발(보이기만).</summary>
    public void FireHand(EquipSlotType slot, ShotWire shot)
    {
        HandController hands = _enemy != null ? _enemy.GetCompo<EnemyHandController>() : null;
        PlayerRangedWeapon weapon = hands != null ? hands.Get(slot) as PlayerRangedWeapon : null;
        if (weapon != null) weapon.FireRemote(shot, true);
    }

    public void BreakPart(EquipSlotType slot, bool quiet = false)
    {
        MechaPartHealth parts = _enemy != null ? _enemy.GetCompo<MechaPartHealth>() : null;
        if (parts == null) return;
        if (quiet) parts.BreakQuietly(slot);
        else parts.TryAbsorb(slot, float.MaxValue);
    }

    #endregion

    /// <summary>연출 없이 없앤다.</summary>
    public void Discard()
    {
        s_byId.Remove(Id);
        if (this != null && gameObject != null) Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (s_byId.TryGetValue(Id, out NetEnemyView view) && view == this) s_byId.Remove(Id);
    }

    /// <summary>번호 모으기(검사용).</summary>
    public static void CollectIds(List<int> into)
    {
        into.Clear();
        into.AddRange(s_byId.Keys);
    }
}
