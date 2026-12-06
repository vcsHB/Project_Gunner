using UnityEngine;

/// <summary>
/// 수리 드론 — <b>표현</b>. 수리 시설(<see cref="RepairBay"/>)의 자식. 수리 중이면 묶인 기체 둘레를 돌며 빔을 쏘고, 아니면 시설 위에서 떠돈다.
/// 시간은 기지 상태가 잰다 — 날아가는 시간이 수리를 늦추지 않는다(<see cref="ConstructionDrone"/>와 같은 규칙).
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class RepairDrone : MonoBehaviour
{
    [SerializeField] private RepairBay _bay;

    [Tooltip("쉴 때 떠 있는 자리. 비우면 시설 가운데.")]
    [SerializeField] private Transform _rest;

    [SerializeField, Min(0.1f)] private float _speed = 6f;
    [SerializeField, Min(0f)] private float _orbitRadius = 1.1f;
    [SerializeField, Min(0f)] private float _orbitSpeed = 1.8f;
    [SerializeField, Min(0f)] private float _beamRange = 2.2f;
    [SerializeField] private float _bobAmplitude = 0.08f;

    private LineRenderer _beam;
    private Transform _restPoint;

    private void Awake()
    {
        _beam = GetComponent<LineRenderer>();
        _beam.positionCount = 2;
        _beam.useWorldSpace = true;
        _beam.enabled = false;

        if (_bay == null) _bay = GetComponentInParent<RepairBay>();
        _restPoint = _rest != null ? _rest : _bay != null ? _bay.transform : transform.parent;
    }

    // 시설의 자식이라 헐리면 같이 사라진다. 위치는 월드 좌표로 옮긴다.
    private void LateUpdate()
    {
        if (_bay == null) return;

        Player target = _bay.Job != null ? _bay.Held : null;
        Vector3 destination = Destination(target);
        transform.position = Vector3.MoveTowards(transform.position, destination, _speed * Time.deltaTime);

        bool on = target != null && (transform.position - target.transform.position).sqrMagnitude <= _beamRange * _beamRange;
        _beam.enabled = on;
        if (!on) return;

        _beam.SetPosition(0, transform.position);
        _beam.SetPosition(1, target.transform.position);

        float w = 0.05f + Mathf.Abs(Mathf.Sin(Time.time * 22f)) * 0.04f;
        _beam.startWidth = w;
        _beam.endWidth = w * 0.5f;
    }

    private Vector3 Destination(Player target)
    {
        Vector3 bob = new(0f, Mathf.Sin(Time.time * 3f) * _bobAmplitude, 0f);

        if (target != null)
        {
            float t = Time.time * _orbitSpeed;
            return target.transform.position + new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f) * _orbitRadius + bob;
        }

        Vector3 rest = _restPoint != null ? _restPoint.position : transform.position;
        return rest + bob;
    }
}
