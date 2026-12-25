using UnityEngine;

/// <summary>
/// 앞 방패 — 바라보는 쪽(<see cref="EnemyMoveController.FacingDirection"/>) 앞 <see cref="_halfAngle"/> 안에서 온 탄 직격을 막는다.
/// 판정은 <see cref="Health.ApplyDamage"/>(3a)에 있고, 여기는 방향만 꽂는다. 옆·뒤로 돌거나, 폭발(물수리)·불길 작열(불개미)이 답.
/// 방패 그림은 <see cref="_plate"/> — 바라보는 쪽으로 같이 돈다(머리 아래에 두면 된다).
/// </summary>
[RequireAgentComponent(typeof(EnemyMoveController))]
public class UnitFrontGuard : MonoBehaviour, IAgentComponent
{
    [Tooltip("막는 반각(도). 60이면 앞 120°.")]
    [SerializeField, Range(10f, 90f)] private float _halfAngle = 60f;

    private Health _health;
    private EnemyMoveController _move;

    public float HalfAngle => _halfAngle;

    public void Initialize(Agent owner)
    {
        _health = owner.AgentHealth != null ? owner.AgentHealth : owner.GetCompo<Health>();
        _move = owner.GetCompo<EnemyMoveController>();
    }

    public void AfterInitialize()
    {
        if (_health == null || _move == null) return;

        _health.GuardHalfAngle = _halfAngle;
        _health.GuardFacing = Facing;
    }

    public void Dispose()
    {
        if (_health != null) _health.GuardFacing = null;
    }

    private Vector2 Facing() => _move != null && !_move.IsCrashing ? _move.FacingDirection : Vector2.zero;
}
