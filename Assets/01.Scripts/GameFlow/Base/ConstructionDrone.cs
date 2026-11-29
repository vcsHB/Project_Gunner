using UnityEngine;

/// <summary>
/// 건설 드론 — <b>표현</b>. 공사의 시간은 기지 상태(<see cref="BaseState"/>)가 재고, 이건 맡은 건물로 날아가 빔을 쏘는 모습만.
/// 그래서 날아가는 시간이 공사 시간을 늘리지 않는다 — 꺼져 있던 동안의 공사와 같은 규칙으로 끝나야 해서.
///
/// 맡은 게 없으면 정박지(<see cref="BaseBuilder"/>의 드론 정박지) 둘레를 떠돈다.
/// 씬을 다시 열었을 때 이미 하는 중인 공사는 그 자리에서 바로 시작한다(<see cref="Assign"/>의 <c>snap</c>).
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class ConstructionDrone : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float _speed = 8f;

    [Tooltip("일하는 건물 위에서 도는 반지름.")]
    [SerializeField, Min(0f)] private float _orbitRadius = 1.2f;

    [SerializeField, Min(0f)] private float _orbitSpeed = 1.4f;

    [Tooltip("이만큼 가까워지면 빔을 쏜다.")]
    [SerializeField, Min(0f)] private float _beamRange = 2.5f;

    [SerializeField] private float _bobAmplitude = 0.08f;

    private LineRenderer _beam;
    private Transform _dock;
    private Building _target;
    private float _phase;

    public Building Target => _target;
    public bool IsBusy => _target != null;

    private void Awake()
    {
        _beam = GetComponent<LineRenderer>();
        _beam.positionCount = 2;
        _beam.useWorldSpace = true;
        _beam.enabled = false;
    }

    /// <summary>정박지와 떠도는 위상(드론끼리 겹치지 않게). 연출 값이라 판정 난수를 쓰지 않는다.</summary>
    public void Setup(Transform dock, float phase)
    {
        _dock = dock;
        _phase = phase;
    }

    /// <summary>맡긴다. <paramref name="snap"/>이면 날아가지 않고 그 자리에서 시작.</summary>
    public void Assign(Building target, bool snap)
    {
        _target = target;
        if (snap && target != null) transform.position = Destination();
    }

    public void Release()
    {
        _target = null;
        _beam.enabled = false;
    }

    private void Update()
    {
        // 맡은 건물이 파괴됐다(헐기 완료·취소) — 참조는 남았는데 유니티 null.
        if (!ReferenceEquals(_target, null) && _target == null) Release();

        Vector3 destination = Destination();
        transform.position = Vector3.MoveTowards(transform.position, destination, _speed * Time.deltaTime);

        UpdateBeam();
    }

    private Vector3 Destination()
    {
        float t = Time.time * _orbitSpeed + _phase;
        Vector3 bob = new(0f, Mathf.Sin(Time.time * 3f + _phase) * _bobAmplitude, 0f);

        if (_target != null)
        {
            Vector3 center = _target.WorkPoint.position;
            return center + new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f) * _orbitRadius + bob;
        }

        Vector3 dock = _dock != null ? _dock.position : transform.position;
        return dock + new Vector3(Mathf.Cos(_phase), Mathf.Sin(_phase), 0f) * 0.6f + bob;
    }

    private void UpdateBeam()
    {
        bool on = _target != null && _target.IsWorking
            && (transform.position - _target.WorkPoint.position).sqrMagnitude <= _beamRange * _beamRange;

        _beam.enabled = on;
        if (!on) return;

        _beam.SetPosition(0, transform.position);
        _beam.SetPosition(1, _target.WorkPoint.position);

        // 깜빡임 — 시간 기반 연출.
        float w = 0.05f + Mathf.Abs(Mathf.Sin(Time.time * 25f + _phase)) * 0.04f;
        _beam.startWidth = w;
        _beam.endWidth = w * 0.5f;
    }
}
