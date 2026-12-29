using UnityEngine;

/// <summary>
/// 대상이 없거나 탐지 범위 밖이다.
///
/// | | 하는 일 |
/// |---|---|
/// | 혼자 | 서 있는다 |
/// | 편대 대장 | 집(스폰 자리) 근처의 지점을 골라 느리게 순찰하고, 닿으면 잠깐 쉰다 |
/// | 소대 대장(고리 있음) | 순찰 고리(<see cref="SquadPatrolRoute"/>)를 차례로 돈다. 놓친 뒤엔 가장 가까운 지점부터 |
/// | 편대 나머지 | 대장 뒤 대열 자리를 따라간다. 자리에 있으면 대장이 보는 쪽을 본다 |
///
/// 대상을 보면(벽에 안 가리고 탐지 거리 안) 쫓는다. 편대면 <b>동료가 본 것도 본 것</b>이다 — 경보(<see cref="EnemySquad.IsAlerted"/>) 중이고
/// 대상이 놓치는 거리 안이면 같이 간다.
/// </summary>
public class EnemyIdleState : EnemyState
{
    // 이 안이면 대열 자리에 닿은 것으로 본다(유닛).
    private const float SlotTolerance = 0.2f;

    // 이만큼 떨어지면 전속으로 따라잡는다(유닛). 그 안에서는 거리에 비례해 늦춘다 — 자리에서 떨지 않게.
    private const float CatchUpDistance = 1.5f;

    private const float WaypointTolerance = 0.6f;

    private Vector2 _waypoint;
    private bool _hasWaypoint;
    private float _pauseLeft;
    private float _waypointLeft;

    // 순찰 지점 하나에 쓰는 최대 시간(초).
    private const float WaypointTimeout = 8f;

    public EnemyIdleState(EnemyAIController ai) : base(ai) { }

    public override void Enter()
    {
        Ai.Move.Stop();

        _hasWaypoint = false;
        _pauseLeft = 0f;
        _routeLeft = WaypointTimeout;

        // 쫓다 놓쳤으면 고리의 가장 가까운 지점부터 다시 돈다.
        EnemySquad squad = Ai.Squad;
        if (squad != null && squad.Route != null && squad.IsLeader(Ai))
        {
            squad.RouteIndex = squad.Route.NearestIndex(Ai.transform.position);
            _routeLeft = RouteLegTimeout(Ai.transform.position, squad.Route.Points[squad.RouteIndex % squad.Route.Points.Count]);
        }
    }

    private float _routeLeft;

    // 고리 한 구간에 쓰는 최대 시간 — 거리 / 순찰 속도 × 2 + 2초(돌아가는 길 여유). 짧아도 WaypointTimeout.
    // 편대용 고정 8초로는 느린 대장(엘리트 순찰 1.2/s)이 반경 12 고리의 한 변을 못 가 점을 건너뛴다.
    private float RouteLegTimeout(Vector2 from, Vector2 to)
    {
        float speed = Mathf.Max(0.3f, Ai.Move.MaxSpeed * Ai.PatrolSpeed);
        return Mathf.Max(WaypointTimeout, Vector2.Distance(from, to) / speed * 2f + 2f);
    }

    // 고리 — 지점을 차례로 돈다. 몇 지점마다 잠깐 선다. 막혀 못 닿으면 다음 지점.
    private void TickRoute(EnemySquad squad, SquadPatrolRoute route, float deltaTime)
    {
        if (_pauseLeft > 0f)
        {
            _pauseLeft -= deltaTime;
            Ai.Move.Stop();
            return;
        }

        int index = squad.RouteIndex % route.Points.Count;
        Vector2 me = Ai.transform.position;
        Vector2 to = route.Points[index] - me;

        _routeLeft -= deltaTime;
        if (to.magnitude <= WaypointTolerance || _routeLeft <= 0f)
        {
            squad.RouteIndex = (index + 1) % route.Points.Count;
            _routeLeft = RouteLegTimeout(route.Points[index], route.Points[squad.RouteIndex]);

            if (squad.RouteIndex % route.PauseEvery == 0)
            {
                _pauseLeft = Ai.RollPatrolPause();
                Ai.Move.Stop();
            }
            return;
        }

        Ai.Move.Move(route.DirectionTo(index, me), Ai.PatrolSpeed);
    }

    public override void Tick(float deltaTime)
    {
        // 시키는 쪽이 있으면 탐지 거리와 무관하게 움직인다.
        if (Ai.Director != null)
        {
            Ai.ChangeState(EnemyStateType.Chase);
            return;
        }

        if (ShouldEngage())
        {
            Ai.Squad?.Alert();
            Ai.ChangeState(EnemyStateType.Chase);
            return;
        }

        EnemySquad squad = Ai.Squad;
        if (squad == null) return;

        if (squad.IsLeader(Ai)) TickPatrol(squad, deltaTime);
        else TickFollow(squad);
    }

    /// <summary>필드 판 시작 뒤 이 시간(초) 동안 먼저 덤비지 않는다 — 착지하자마자 드론 선공 막기.
    /// 판 시계(<see cref="HiveAlert.ElapsedMs"/>) 기준 — 로딩·기체 착지 전·훈련(시계 멈춤 = 고요 없음)은 안 셈. 경계가 없는 씬만 씬 시간.</summary>
    public const float EntryCalmSeconds = 15f;

    /// <summary>고요 중에도 이 안(몸 가장자리 거리)이면 덤빈다.</summary>
    public const float EntryCalmCloseRange = 4f;

    private static bool IsEntryCalm
    {
        get
        {
            if (FieldMap.Current == null) return false;
            HiveAlert alert = HiveAlert.Current;
            if (alert == null) return Time.timeSinceLevelLoad < EntryCalmSeconds;
            return !alert.Suppressed && alert.ElapsedMs < (long)(EntryCalmSeconds * 1000f);
        }
    }

    private bool ShouldEngage()
    {
        if (!Ai.HasTarget) return false;

        float distance = Ai.DistanceToTarget;

        // 진입 직후 고요(R-2) — 판 시작 뒤 EntryCalmSeconds 동안 맵 적은 먼저 덤비지 않는다. 맞았거나(체력 깎임) 바짝 붙으면 예외. 동료 경보는 아래에서 그대로.
        if (IsEntryCalm && distance > EntryCalmCloseRange && Ai.Owner != null && Ai.Owner.AgentHealth != null
            && Ai.Owner.AgentHealth.Normalized >= 1f && !(Ai.Squad != null && Ai.Squad.IsAlerted))
            return false;

        if (distance <= Ai.DetectRange && Ai.SeesTarget) return true;

        return Ai.Squad != null && Ai.Squad.IsAlerted && distance <= Ai.LoseRange;
    }

    private void TickPatrol(EnemySquad squad, float deltaTime)
    {
        if (squad.Route != null)
        {
            TickRoute(squad, squad.Route, deltaTime);
            return;
        }

        float patrolRadius = squad.PatrolRadiusFor(Ai);
        if (patrolRadius <= 0f)
        {
            Ai.Move.Stop();
            return;
        }

        if (_pauseLeft > 0f)
        {
            _pauseLeft -= deltaTime;
            Ai.Move.Stop();
            return;
        }

        if (!_hasWaypoint)
        {
            if (!TryPickWaypoint(squad.Home, patrolRadius))
            {
                _pauseLeft = Ai.RollPatrolPause();
                Ai.Move.Stop();
                return;
            }

            _hasWaypoint = true;
            _waypointLeft = WaypointTimeout;
        }

        // 서로 밀려 영영 못 닿는 자리면 다시 고른다.
        _waypointLeft -= deltaTime;
        if (_waypointLeft <= 0f)
        {
            _hasWaypoint = false;
            return;
        }

        Vector2 to = _waypoint - (Vector2)Ai.transform.position;
        if (to.magnitude <= WaypointTolerance)
        {
            _hasWaypoint = false;
            _pauseLeft = Ai.RollPatrolPause();
            Ai.Move.Stop();
            return;
        }

        Ai.Move.Move(to, Ai.PatrolSpeed);
    }

    /// <summary>곧장 갈 수 있는 순찰 지점. 집이 벽 너머면(쫓다가 멀리 왔다) 지금 자리 둘레에서 고른다.</summary>
    private bool TryPickWaypoint(Vector2 home, float patrolRadius)
    {
        const int Tries = 6;
        MapGrid grid = MapGrid.Current;
        Vector2 me = Ai.transform.position;
        Vector2 center = MapGrid.IsBlocked(me, home) ? me : home;
        bool flying = Ai.Move.Locomotion != EnemyLocomotion.Walk;

        for (int i = 0; i < Tries; i++)
        {
            // 순찰 지점은 판정(어디서 마주치나)에 영향을 준다 — 시드 난수.
            float angle = GameRandom.Combat.Range(0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(GameRandom.Combat.Value) * patrolRadius;
            _waypoint = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

            if (grid == null) return true;
            if (!grid.OverlapsWall(_waypoint, Ai.Move.WallRadius) && FieldPaths.IsClear(grid, me, _waypoint, Ai.Move.WallRadius, flying)) return true;
        }

        return false;
    }

    private void TickFollow(EnemySquad squad)
    {
        Vector2 slot = squad.FormationSlot(Ai, squad.SpacingFor(Ai));

        // 대열 자리가 벽 너머면 벽 앞까지.
        EnemyAIController front = squad.Leader;
        if (front != null) slot = MapGrid.ClipLine(front.transform.position, slot);
        Vector2 to = slot - (Vector2)Ai.transform.position;
        float distance = to.magnitude;

        if (distance <= SlotTolerance)
        {
            Ai.Move.Stop();

            EnemyAIController leader = squad.Leader;
            if (leader != null) Ai.Move.LookAt(leader.Move.FacingDirection);
            return;
        }

        // 대장이 가는 만큼은 기본으로 따라 간다 — 거리만 보면 늘 한 걸음 뒤처진 자리에서 맞춰진다.
        EnemyAIController lead = squad.Leader;
        float leaderPace = lead != null && Ai.Move.MaxSpeed > 0.01f ? lead.Move.Velocity.magnitude / Ai.Move.MaxSpeed : 0f;

        Ai.Move.Move(to, Mathf.Clamp01(distance / CatchUpDistance + leaderPace));
    }
}
