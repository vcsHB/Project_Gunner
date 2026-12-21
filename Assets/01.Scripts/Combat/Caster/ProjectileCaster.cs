using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 날아가는 동안 지나온 경로를 훑는 캐스터.
///
/// 원형 질의만 하면 빠른 탄이 한 프레임에 적을 통째로 지나쳐 버린다(터널링).
/// 그래서 직전 위치에서 현재 위치까지를 CircleCast로 쓸어 담는다.
///
/// 관통 처리도 여기 있다. CasterBase의 중복 제거는 한 번의 Cast 안에서만 유효해서,
/// 프레임을 넘겨 같은 적을 다시 때리는 것은 막아주지 못한다.
/// </summary>
public class ProjectileCaster : CasterBase
{
    [Tooltip("탄의 굵기. 0에 가까울수록 정확하지만 빠른 탄이 얇은 적을 스쳐 지나가기 쉬워진다.")]
    [SerializeField] private float _radius = 0.08f;

    private readonly RaycastHit2D[] _sweepBuffer = new RaycastHit2D[MaxTargetCount];

    // 이미 맞힌 대상. 관통탄이 같은 적을 여러 프레임에 걸쳐 때리는 것을 막는다.
    private readonly HashSet<TargetBase> _hitTargets = new();

    private Vector2 _previousPosition;

    // 이번 프레임에 훑은 구간. 맞은 지점·방향을 여기서 구한다.
    // 캐스터 위치(이동이 끝난 뒤)를 기준으로 하면 탄이 이미 대상 중심을 지나쳐 방향이 뒤집힌다.
    private Vector2 _sweepStart;
    private Vector2 _sweepDirection = Vector2.right;

    // 이번 프레임 훑기 결과 수. 제자리 질의(첫 프레임)면 0 — 법선을 모른다.
    private int _sweepCount;

    public override Vector2 HitOrigin => _sweepStart;

    /// <summary>투사체는 비행 방향이 곧 피격 방향이다.</summary>
    public override Vector2 GetHitDirection(in CastHit hit) => _sweepDirection;

    public float Radius
    {
        get => _radius;
        set => _radius = Mathf.Max(0f, value);
    }

    /// <summary>
    /// 발사 직후에 부른다. 풀에서 재사용될 때 이전 판의 경로와 명중 기록이 남아있으면
    /// 첫 프레임에 엉뚱한 곳을 훑거나, 이미 맞힌 적을 영영 못 때리게 된다.
    /// </summary>
    public void ResetTrail()
    {
        _previousPosition = transform.position;
        _sweepStart = _previousPosition;
        _sweepDirection = transform.right;
        _hitTargets.Clear();
        _sweepCount = 0;
        Power = null;
    }

    protected override int CastTarget(ContactFilter2D filter, Collider2D[] buffer)
    {
        Vector2 current = transform.position;
        Vector2 delta = current - _previousPosition;
        float distance = delta.magnitude;

        _sweepStart = _previousPosition;
        _previousPosition = current;

        // 아직 움직이지 않았으면(발사 첫 프레임) 제자리 원형 질의로 대신한다.
        if (distance <= Mathf.Epsilon)
        {
            _sweepCount = 0;
            return Physics2D.OverlapCircle(current, _radius, filter, buffer);
        }

        _sweepDirection = delta / distance;

        int count = Physics2D.CircleCast(
            current - delta, _radius, delta / distance, filter, _sweepBuffer, distance);

        count = Mathf.Min(count, buffer.Length);
        _sweepCount = count;
        for (int i = 0; i < count; i++)
            buffer[i] = _sweepBuffer[i].collider;

        return count;
    }

    /// <summary>
    /// 이번 프레임 훑기에서 이 콜라이더에 닿은 자리의 표면 법선(바깥쪽). 도탄 입사각을 잰다.
    /// 제자리 질의였거나 이 콜라이더가 없으면 false.
    /// </summary>
    public bool TryGetSurfaceNormal(Collider2D collider, out Vector2 normal)
    {
        for (int i = 0; i < _sweepCount; i++)
        {
            if (_sweepBuffer[i].collider != collider) continue;

            normal = _sweepBuffer[i].normal;
            return normal.sqrMagnitude > 1e-6f;
        }

        normal = Vector2.zero;
        return false;
    }

    /// <summary>절대 맞히지 않는 대상. 맞는 몸이 있는 탄(미사일)이 자기 몸을 맞히지 않게 한다 — 편 설정과 상관없이.</summary>
    public TargetBase IgnoredTarget { get; set; }

    protected override bool CanAffect(TargetBase target) => target != IgnoredTarget && !_hitTargets.Contains(target);

    protected override void AfterCast(IReadOnlyList<CastHit> hits)
    {
        for (int i = 0; i < hits.Count; i++)
            _hitTargets.Add(hits[i].Target);
    }
}
