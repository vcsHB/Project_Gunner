using UnityEngine;

/// <summary>
/// 날개 잃은 몸의 기우뚱·흔들림(<see cref="WingFlight"/>). 그리기만 — 위치·방향 판정은 <see cref="EnemyMoveController"/>.
/// 대상(<see cref="_body"/>, 몸 그림 묶음)을 잃은 날개 쪽으로 조금 밀고 그쪽 축으로 납작하게(기울어 보이게), 좌우로 흔든다.
/// 부서진 날개 아래 분사 FX(<see cref="ParticleSystem"/>)는 끈다 — 추력이 없다.
/// 흔들림 박자는 연출이라 시드를 쓰지 않는다(시각만, 판정 없음).
/// </summary>
public class WingFlightFeedback : MonoBehaviour
{
    [Tooltip("흔들 그림 묶음(Head/Visual). 띄우기(UnitHoverFeedback)가 옮기는 것과 다른 Transform이어야 한다.")]
    [SerializeField] private Transform _body;

    [SerializeField, Min(0f)] private float _leanOffset = 0.15f;
    [Tooltip("기운 쪽 축 납작함(1 = 안 함).")]
    [SerializeField, Range(0.5f, 1f)] private float _leanSquash = 0.9f;

    [SerializeField, Min(0f)] private float _wobbleAngle = 5f;
    [SerializeField, Min(0f)] private float _wobbleFrequency = 1.6f;
    [Tooltip("떨어질 때 흔들림 배율.")]
    [SerializeField, Min(1f)] private float _fallWobbleScale = 3f;

    private WingFlight _flight;
    private EnemyMoveController _move;
    private Vector3 _basePosition;
    private Vector3 _baseScale;
    private Quaternion _baseRotation;
    private float _phase;
    private float _strength;

    private void Start()
    {
        Agent owner = GetComponentInParent<Agent>();
        _flight = owner != null ? owner.GetCompo<WingFlight>() : null;
        _move = owner != null ? owner.GetCompo<EnemyMoveController>() : null;

        if (_body != null)
        {
            _basePosition = _body.localPosition;
            _baseScale = _body.localScale;
            _baseRotation = _body.localRotation;
        }

        _phase = Random.value * 10f;
        if (_flight != null) _flight.OnFlightChangedEvent += HandleFlightChanged;
        HandleFlightChanged();
    }

    private void OnDestroy()
    {
        if (_flight != null) _flight.OnFlightChangedEvent -= HandleFlightChanged;
    }

    private void HandleFlightChanged()
    {
        if (_flight == null) return;
        // 부서진 날개의 분사를 끈다.
        for (int i = 0; i < _flight.Wings.Count; i++)
        {
            BossPart wing = _flight.Wings[i];
            if (wing == null || !wing.IsBroken) continue;
            ParticleSystem[] systems = wing.GetComponentsInChildren<ParticleSystem>(true);
            for (int k = 0; k < systems.Length; k++) systems[k].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private bool _applied;

    private void LateUpdate()
    {
        if (_flight == null || _body == null) return;

        float lost = 1f - _flight.Thrust01;
        float target = _flight.IsFalling ? _fallWobbleScale : (lost > 0f ? 1f : 0f);
        _strength = Mathf.MoveTowards(_strength, target, Time.deltaTime * 2f);

        // 0이면 손대지 않는다 — 같은 몸을 만지는 다른 연출을 덮지 않게. 꺼지는 순간 한 번만 되돌린다.
        if (_strength <= 0f)
        {
            if (!_applied) return;
            _applied = false;
            _body.localPosition = _basePosition;
            _body.localScale = _baseScale;
            _body.localRotation = _baseRotation;
            return;
        }

        _applied = true;

        // 몸 그림(_body)의 부모 = 바라보기 기준이 아니면 방향이 틀어진다 — Lean은 VisualRoot 로컬.
        Vector2 lean = _flight.Lean;
        Transform frame = _move != null && _move.VisualRoot != null ? _move.VisualRoot : _body.parent;
        Vector3 leanInParent = _body.parent != null && frame != null
            ? _body.parent.InverseTransformDirection(frame.TransformDirection(lean))
            : (Vector3)lean;

        float t = Time.time * _wobbleFrequency * Mathf.PI * 2f + _phase;
        float wobble = Mathf.Sin(t) + 0.5f * Mathf.Sin(t * 2.3f);   // 고르지 않게
        float settle = Mathf.Min(_strength, 1f);

        _body.localPosition = _basePosition + leanInParent * (_leanOffset * settle) + leanInParent * (0.04f * wobble * _strength);
        _body.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, wobble * _wobbleAngle * _strength);

        // 기운 축(Lean)으로 납작하게 — 대충 축 성분으로.
        float squash = Mathf.Lerp(1f, _leanSquash, settle);
        Vector3 s = _baseScale;
        s.x *= Mathf.Lerp(1f, squash, Mathf.Abs(lean.x));
        s.y *= Mathf.Lerp(1f, squash, Mathf.Abs(lean.y));
        _body.localScale = s;
    }
}
