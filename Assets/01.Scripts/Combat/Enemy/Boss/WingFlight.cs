using System;
using UnityEngine;

/// <summary>
/// 날개로 뜨는 보스(선회자). 날개 = <see cref="BossPart"/>(<see cref="BossController"/>의 부위 목록에도 들어 있어야 한다 — 부서짐 전송이 그 비트로 간다).
/// 날개마다 추력 몫(정수 <see cref="_thrustPerWing"/>). 남은 추력 비율 r로 속도·선회·고도가 정해진다.
/// r &lt; <see cref="_fallBelow"/>/전체 이면 <b>추락</b> — 무적인 채 나선으로 떨어지고 땅에 닿을 때 부서진다(죽음 원인 = 추락).
/// 쏠림 방향·회전은 잃은 날개 배치(같은 쪽 / 대각)에서 정해진다 — 무작위 없음, 호스트·비춤이 같은 마스크로 같은 결과.
/// 판정(추락 시작·죽음)은 호스트. 비춤은 부서진 비트를 받아 같은 절차로 떨어지고(고도·연출만), 죽음은 호스트 소식으로.
/// </summary>
public class WingFlight : MonoBehaviour, IAgentComponent
{
    [Tooltip("날개 부위. 몸(바라보는 기준) 쪽 위치로 왼쪽·오른쪽·앞·뒤를 판단한다.")]
    [SerializeField] private BossPart[] _wings;

    [Tooltip("날개마다 몸 쪽 자리(VisualRoot 로컬). 편집할 때 프리팹 배치에서 채운다(OnValidate) — 실행 중 흔들림·띄우기가 판정에 섞이지 않게.")]
    [SerializeField] private Vector2[] _wingLocal;

    [SerializeField, Min(1)] private int _thrustPerWing = 1;

    [Tooltip("남은 추력이 이것보다 작으면 떨어진다. 날개 4·몫 1이면 3 → 둘 잃으면 추락.")]
    [SerializeField, Min(1)] private int _fallBelow = 3;

    [Header("추력을 잃은 동안(비율 r)")]
    [Tooltip("속도 = 1 - 이 값 × (1 - r). 1.2면 날개 하나 잃을 때 -30%.")]
    [SerializeField, Min(0f)] private float _speedLossPerThrust = 1.2f;
    [Tooltip("선회 배율 = r^이 값.")]
    [SerializeField, Min(0f)] private float _turnExponent = 2f;
    [Tooltip("잃은 쪽으로 쏠리는 속도(유닛/초).")]
    [SerializeField, Min(0f)] private float _leanDrift = 0.6f;

    [Header("추락")]
    [SerializeField, Min(0.1f)] private float _fallDuration = 2.6f;
    [Tooltip("같은 쪽 둘을 잃었다 — 크게 미끄러지며 천천히 돈다.")]
    [SerializeField, Min(0f)] private float _sideDrift = 2.2f;
    [SerializeField, Min(0f)] private float _sideSpin = 120f;
    [Tooltip("대각 둘을 잃었다 — 제자리에서 팽이처럼 돈다.")]
    [SerializeField, Min(0f)] private float _diagonalDrift = 0.6f;
    [SerializeField, Min(0f)] private float _diagonalSpin = 300f;

    /// <summary>추력·쏠림이 바뀌었다(날개 부서짐·추락 시작).</summary>
    public event Action OnFlightChangedEvent;

    private Agent _owner;
    private EnemyMoveController _move;
    private Health _health;
    private Agent _lastBreaker;   // 마지막으로 날개를 부순 쪽 — 추락 사망 처치 반응
    private int _creditedMask;    // 부순 쪽을 이미 적은 날개 비트

    public System.Collections.Generic.IReadOnlyList<BossPart> Wings => _wings ?? Array.Empty<BossPart>();

    public int TotalThrust => (_wings?.Length ?? 0) * _thrustPerWing;
    public int AliveThrust { get; private set; }

    /// <summary>남은 추력 비율(0~1).</summary>
    public float Thrust01 => TotalThrust > 0 ? (float)AliveThrust / TotalThrust : 1f;

    public bool IsFalling { get; private set; }

    /// <summary>잃은 날개 쪽(몸 로컬, 길이 1). 다 있으면 0.</summary>
    public Vector2 Lean { get; private set; }

    /// <summary>추락 회전(도/초). 연출이 흔들림 세기로 읽는다.</summary>
    public float FallSpin { get; private set; }

    public bool IsWing(BossPart part)
    {
        if (part == null || _wings == null) return false;
        return Array.IndexOf(_wings, part) >= 0;
    }

    private bool IsRemoteView => _owner is Enemy e && e.IsRemoteView;

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _move = _owner.GetCompo<EnemyMoveController>();
        _health = _owner.AgentHealth;
        _lastBreaker = null;
        _creditedMask = 0;
        if (_health != null) _health.OnDamagedEvent += HandleDamaged;

        if (_wings != null)
            for (int i = 0; i < _wings.Length; i++)
                if (_wings[i] != null) _wings[i].OnBrokenEvent += HandleWingBroken;

        Recalculate();
    }

    public void Dispose()
    {
        if (_wings != null)
            for (int i = 0; i < _wings.Length; i++)
                if (_wings[i] != null) _wings[i].OnBrokenEvent -= HandleWingBroken;

        if (_owner != null && _owner.AgentStatus != null) _owner.AgentStatus.MoveSpeed.RemoveModifier(this);
        if (_health != null)
        {
            _health.OnDamagedEvent -= HandleDamaged;
            _health.IsInvincible = false;
        }
        _lastBreaker = null;
        _creditedMask = 0;
    }

    // 부서짐(OnBrokenEvent)은 피해 이벤트보다 먼저 온다 — 막 부서진 날개의 첫 피해가 부순 쪽.
    private void HandleDamaged(DamageData data)
    {
        if (data.bossPart == null || !data.bossPart.IsBroken || _wings == null) return;

        int index = Array.IndexOf(_wings, data.bossPart);
        if (index < 0 || index >= 31 || (_creditedMask & (1 << index)) != 0) return;

        _creditedMask |= 1 << index;
        if (data.origin != null && data.origin != _owner) _lastBreaker = data.origin;
    }

    private void HandleWingBroken(BossPart wing) => Recalculate();

    private void Recalculate()
    {
        int alive = 0;
        Vector2 lost = Vector2.zero;
        int lostCount = 0;
        Vector2 firstLost = Vector2.zero;
        Vector2 secondLost = Vector2.zero;

        for (int i = 0; i < (_wings?.Length ?? 0); i++)
        {
            BossPart wing = _wings[i];
            if (wing == null) continue;
            if (!wing.IsBroken) { alive += _thrustPerWing; continue; }

            Vector2 at = LocalOf(i);
            if (lostCount == 0) firstLost = at;
            else if (lostCount == 1) secondLost = at;
            lost += at;
            lostCount++;
        }

        AliveThrust = alive;
        Lean = lost.sqrMagnitude > 0.0001f ? lost.normalized : Vector2.zero;

        if (_owner == null || _owner.IsDead || IsFalling) { OnFlightChangedEvent?.Invoke(); return; }

        float r = Thrust01;

        if (_move != null)
        {
            _move.TurnScale = Mathf.Pow(r, _turnExponent);
            _move.LocalDrift = r < 1f ? Lean * _leanDrift : Vector2.zero;
            // 비춤은 호스트가 보낸 고도 배율을 따른다.
            if (!IsRemoteView) _move.HoverTarget = r;
        }

        if (_owner.AgentStatus != null)
        {
            _owner.AgentStatus.MoveSpeed.RemoveModifier(this);
            if (r < 1f) _owner.AgentStatus.MoveSpeed.AddModifier(this, -Mathf.Min(0.9f, _speedLossPerThrust * (1f - r)), ModifierMode.Percent);
        }

        // 대각 = 둘이 왼·오른쪽도, 앞·뒤도 서로 다르다.
        bool diagonal = lostCount == 2 && firstLost.x * secondLost.x < 0f && firstLost.y * secondLost.y < 0f;
        if (AliveThrust < _fallBelow) BeginFall(diagonal, firstLost);
        OnFlightChangedEvent?.Invoke();
    }

    // 잃은 날개 배치 → 쏠림·회전. 같은 쪽(왼쪽 둘·오른쪽 둘·앞 둘·뒤 둘) = 크게 미끄러지며 그쪽으로 돈다, 대각 = 제자리 팽이.
    private void BeginFall(bool diagonal, Vector2 firstLost)
    {
        if (_move == null) return;

        float drift, spin;
        Vector2 driftDir;

        if (diagonal)
        {
            drift = _diagonalDrift;
            // 앞왼+뒤오(x·y 부호 다름) → 반시계, 앞오+뒤왼 → 시계.
            spin = firstLost.x * firstLost.y < 0f ? _diagonalSpin : -_diagonalSpin;
            driftDir = Vector2.up;
        }
        else
        {
            drift = _sideDrift;
            // 왼쪽 추력을 잃으면 왼쪽으로 돈다(반시계 +). 앞·뒤 둘이면 반시계.
            spin = Mathf.Abs(Lean.x) > 0.2f ? -Mathf.Sign(Lean.x) * _sideSpin : _sideSpin;
            driftDir = Lean == Vector2.zero ? Vector2.up : Lean;
        }

        bool remote = IsRemoteView;
        if (!_move.BeginFall(_fallDuration, driftDir, drift, spin, remote ? null : (Action)Impact)) return;

        IsFalling = true;
        FallSpin = spin;
        _move.LocalDrift = Vector2.zero;
        // 떨어지는 동안은 맞아도 안 죽는다 — 죽음은 땅에 닿을 때.
        if (!remote && _health != null) _health.IsInvincible = true;
    }

    private void Impact()
    {
        if (_health == null) return;
        _health.IsInvincible = false;
        bool wasDead = _health.IsDead;
        _health.Kill(false); // 이미 땅 — 다시 추락하지 않고 그 자리에서 부서진다(폭발·잔해)
        if (!wasDead && _health.IsDead && _lastBreaker != null) _lastBreaker.NotifyKill(_health);
    }

    // 직렬화된 자리. 비었으면(옛 프리팹) 지금 위치로 — 그땐 흔들림이 섞인다.
    private Vector2 LocalOf(int index)
    {
        if (_wingLocal != null && index < _wingLocal.Length) return _wingLocal[index];

        Transform root = _move != null && _move.VisualRoot != null ? _move.VisualRoot : transform;
        return root.InverseTransformPoint(_wings[index].transform.position);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        int total = TotalThrust;
        if (total > 0 && _fallBelow > total) _fallBelow = total; // 넘으면 태어나자마자 떨어진다

        if (Application.isPlaying || _wings == null) return;

        // 바라보는 기준(EnemyMoveController._visualRoot)이 있으면 그 로컬로.
        Transform root = transform;
        EnemyMoveController move = GetComponentInParent<EnemyMoveController>();
        if (move == null) move = GetComponentInChildren<EnemyMoveController>(true);
        if (move != null && move.VisualRoot != null) root = move.VisualRoot;

        if (_wingLocal == null || _wingLocal.Length != _wings.Length) _wingLocal = new Vector2[_wings.Length];
        for (int i = 0; i < _wings.Length; i++)
            if (_wings[i] != null) _wingLocal[i] = root.InverseTransformPoint(_wings[i].transform.position);
    }
#endif
}
