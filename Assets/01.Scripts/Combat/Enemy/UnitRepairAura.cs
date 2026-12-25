using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 둘레 고치기 — <see cref="_interval"/>마다 반경 안의 같은 편(<see cref="FactionType.Enemy"/>) 기체 중 다친 것을 <see cref="_healPerTick"/>씩 고친다.
/// 자기 자신은 안 고친다(먼저 잡을 표적). 대상 찾기는 켜진 대상 목록(<see cref="TargetBase.Active"/>) — 물리 질의·레이어 없음.
/// 박자는 판 시간(<see cref="Time.deltaTime"/> 누적). 연출은 <see cref="OnPulseEvent"/>(고친 수)를 듣는다.
/// </summary>
public class UnitRepairAura : MonoBehaviour, IAgentComponent
{
    [SerializeField, Min(0.5f)] private float _radius = 6f;
    [SerializeField, Min(0.1f)] private float _interval = 1f;

    [Tooltip("한 번에 고치는 양(체력).")]
    [SerializeField, Min(0f)] private float _healPerTick = 14f;

    [Tooltip("한 번에 고치는 최대 수. 가까운 것부터.")]
    [SerializeField, Min(1)] private int _maxTargets = 4;

    /// <summary>고쳤다(고친 수). 고친 게 없으면 안 나간다.</summary>
    public event Action<int> OnPulseEvent;

    /// <summary>고친 기체 하나(맞은 쪽 연출용 — 초록 깜빡임 등).</summary>
    public event Action<Health> OnHealedEvent;

    public float Radius => _radius;
    public float HealPerTick => _healPerTick;

    /// <summary>지금까지 고친 총량(검증용).</summary>
    public float TotalHealed { get; private set; }

    private Agent _owner;
    private float _left;

    private static readonly List<Health> s_candidates = new();
    private static readonly List<float> s_distances = new();

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize() => _left = _interval;

    public void Dispose() { }

    private void Update()
    {
        if (_owner == null || _owner.IsDead) return;

        _left -= Time.deltaTime;
        if (_left > 0f) return;

        _left += _interval;
        Pulse();
    }

    /// <summary>한 번 고친다. 검증·치트도 이걸.</summary>
    public int Pulse()
    {
        s_candidates.Clear();
        s_distances.Clear();

        Vector2 me = transform.position;
        float r2 = _radius * _radius;
        IReadOnlyList<TargetBase> active = TargetBase.Active;

        for (int i = 0; i < active.Count; i++)
        {
            TargetBase t = active[i];
            if (t == null || t.Faction != FactionType.Enemy || t.Owner == null || t.Owner == _owner) continue;
            if (!t.IsAlive) continue;

            Health h = t.Owner.AgentHealth;
            if (h == null || h.IsDead || h.CurrentHealth >= h.MaxHealth) continue;
            if (s_candidates.Contains(h)) continue;

            float d2 = ((Vector2)t.transform.position - me).sqrMagnitude;
            if (d2 > r2) continue;

            // 가까운 순으로 끼운다.
            int at = 0;
            while (at < s_distances.Count && s_distances[at] <= d2) at++;
            s_candidates.Insert(at, h);
            s_distances.Insert(at, d2);
        }

        int healed = Mathf.Min(_maxTargets, s_candidates.Count);
        for (int i = 0; i < healed; i++)
        {
            Health h = s_candidates[i];
            float before = h.CurrentHealth;
            h.Heal(_healPerTick);
            TotalHealed += h.CurrentHealth - before;
            OnHealedEvent?.Invoke(h);
        }

        s_candidates.Clear();
        s_distances.Clear();

        if (healed > 0) OnPulseEvent?.Invoke(healed);
        return healed;
    }
}
