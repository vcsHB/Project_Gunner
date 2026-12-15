using UnityEngine;

/// <summary>
/// 건설 드론 — <b>표현</b>. 상태의 드론(<see cref="BaseState.Drones"/>, 2026-12-16)을 그대로 따라 그린다.
/// 떠난 시각 ~ 도착 시각 동안 직선으로 날고, 도착하면 건물 위를 돌며 빔. 쉬면 그 자리에 떠 있다.
/// 시간은 상태가 정한다(비행 포함, 꺼진 동안과 같은 식) — 그림이 앞서거나 늦지 않는다. 궤도 진입 같은 튐은 부드럽게 따라간다.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class ConstructionDrone : MonoBehaviour
{
    [Tooltip("일하는 건물 위에서 도는 반지름.")]
    [SerializeField, Min(0f)] private float _orbitRadius = 1.2f;

    [SerializeField, Min(0f)] private float _orbitSpeed = 1.4f;

    [Tooltip("그림이 목표 자리를 따라가는 빠르기(클수록 바로).")]
    [SerializeField, Min(1f)] private float _follow = 14f;

    [SerializeField] private float _bobAmplitude = 0.08f;

    private LineRenderer _beam;
    private BaseBuilder _builder;
    private int _index;
    private float _phase;

    private void Awake()
    {
        _beam = GetComponent<LineRenderer>();
        _beam.positionCount = 2;
        _beam.useWorldSpace = true;
        _beam.enabled = false;
    }

    /// <summary>상태 드론 번호와 떠도는 위상(드론끼리 겹치지 않게). 연출 값이라 판정 난수를 쓰지 않는다.</summary>
    public void Setup(BaseBuilder builder, int index, float phase)
    {
        _builder = builder;
        _index = index;
        _phase = phase;
        Snap();
    }

    /// <summary>따라가지 않고 지금 자리로(씬을 다시 열었을 때).</summary>
    public void Snap()
    {
        if (TryDestination(out Vector3 destination, out _)) transform.position = destination;
    }

    private void Update()
    {
        if (!TryDestination(out Vector3 destination, out Building working))
        {
            _beam.enabled = false;
            return;
        }

        transform.position = Vector3.Lerp(transform.position, destination, 1f - Mathf.Exp(-_follow * Time.deltaTime));
        UpdateBeam(working);
    }

    private bool TryDestination(out Vector3 destination, out Building working)
    {
        destination = transform.position;
        working = null;

        BaseState state = BaseState.Current;
        if (_builder == null || state == null || _index >= state.Drones.Count) return false;

        DroneState drone = state.Drones[_index];
        long now = WorldClock.NowMs;
        Vector3 bob = new(0f, Mathf.Sin(Time.time * 3f + _phase) * _bobAmplitude, 0f);
        Vector3 at = _builder.HalfCellToWorld(drone.x, drone.y);

        if (drone.IsBusy && now < drone.arriveMs)
        {
            Vector3 from = _builder.HalfCellToWorld(drone.fromX, drone.fromY);
            float t = drone.arriveMs > drone.departMs ? Mathf.Clamp01((float)(now - drone.departMs) / (drone.arriveMs - drone.departMs)) : 1f;
            destination = Vector3.Lerp(from, at, t) + bob;
            return true;
        }

        if (drone.IsBusy)
        {
            working = _builder.FindSpawned(drone.jobId);
            if (working != null) at = working.WorkPoint.position;

            float a = Time.time * _orbitSpeed + _phase;
            destination = at + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * _orbitRadius + bob;
            return true;
        }

        destination = at + new Vector3(Mathf.Cos(_phase), Mathf.Sin(_phase), 0f) * 0.6f + bob;
        return true;
    }

    private void UpdateBeam(Building working)
    {
        bool on = working != null && working.IsWorking;

        _beam.enabled = on;
        if (!on) return;

        _beam.SetPosition(0, transform.position);
        _beam.SetPosition(1, working.WorkPoint.position);

        // 깜빡임 — 시간 기반 연출.
        float w = 0.05f + Mathf.Abs(Mathf.Sin(Time.time * 25f + _phase)) * 0.04f;
        _beam.startWidth = w;
        _beam.endWidth = w * 0.5f;
    }
}
