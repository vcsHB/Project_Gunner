/// <summary>
/// 대상을 향해 간다. 벽·구렁이 막으면 길 지도를 따라 돌아간다(<see cref="FieldPaths"/>).
///
/// 시키는 쪽(<see cref="IEnemyDirector"/> — 습격·전초기지)이 있으면 그쪽이 준 방향으로 간다. 길찾기는 거기 있다.
/// </summary>
public class EnemyChaseState : EnemyState
{
    public EnemyChaseState(EnemyAIController ai) : base(ai) { }

    public override void Exit() => Ai.Move.Stop();

    public override void Tick(float deltaTime)
    {
        if (Ai.Director != null)
        {
            if (Ai.HasTarget && Ai.CanHitTarget && Ai.DistanceToTarget <= Ai.AttackRange)
            {
                Ai.ChangeState(EnemyStateType.Attack);
                return;
            }

            UnityEngine.Vector2 march = Ai.Director.MarchDirection(Ai);
            if (march.sqrMagnitude > 0.0001f) Ai.Move.Move(march);
            else Ai.Move.Stop();
            return;
        }

        if (!Ai.HasTarget)
        {
            Ai.ChangeState(EnemyStateType.Idle);
            return;
        }

        // 쫓는 동안 무리에 경보를 이어 준다 — 대열에 남은 동료가 따라온다.
        Ai.Squad?.Alert();

        float distance = Ai.DistanceToTarget;

        // 놓치는 거리가 탐지 거리보다 넓다. 같은 값이면 경계에서 쫓았다 멈췄다 한다.
        if (distance > Ai.LoseRange)
        {
            Ai.ChangeState(EnemyStateType.Idle);
            return;
        }

        // 사정권이어도 벽 너머면 계속 다가간다.
        if (distance <= Ai.AttackRange && Ai.SeesTarget)
        {
            Ai.ChangeState(EnemyStateType.Attack);
            return;
        }

        // 소대 호위는 대상이 아니라 대장 앞 자리로 간다 — 곧장 갈 수 있을 때만. 막히면 길 지도로 대상 쪽.
        if (Ai.Squad != null && Ai.Squad.Screens(Ai))
        {
            UnityEngine.Vector2 me = Ai.transform.position;
            UnityEngine.Vector2 spot = Ai.Squad.ScreenSpot(Ai, Ai.TargetPosition);
            if (!MapGrid.IsBlocked(me, spot))
            {
                UnityEngine.Vector2 to = spot - me;
                if (to.sqrMagnitude > ScreenTolerance * ScreenTolerance) Ai.Move.Move(to);
                else
                {
                    Ai.Move.Stop();
                    Ai.Move.LookAt(Ai.DirectionToTarget);
                }

                return;
            }
        }

        Ai.Move.Move(Ai.PathDirection);
    }

    private const float ScreenTolerance = 0.35f;
}
