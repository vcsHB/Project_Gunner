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

        Ai.Move.Move(Ai.PathDirection);
    }
}
