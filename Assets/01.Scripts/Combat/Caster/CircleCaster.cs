using UnityEngine;

public class CircleCaster : CasterBase
{
    [SerializeField] private float _radius = 1f;

    /// <summary>폭발 반경처럼 스탯에서 오는 값이면 발사 시점에 덮어쓴다.</summary>
    public float Radius
    {
        get => _radius;
        set => _radius = Mathf.Max(0f, value);
    }

    protected override int CastTarget(ContactFilter2D filter, Collider2D[] buffer)
        => Physics2D.OverlapCircle(transform.position, _radius, filter, buffer);

    /// <summary>반경 안의 설치 블록도 깎는다(<see cref="MapBlocks.DamageCircle"/>). 위력이 안 실렸으면 주인의 공격력.</summary>
    protected override void ApplyWorld(System.Collections.Generic.IReadOnlyList<CastHit> hits)
    {
        MapBlocks blocks = MapBlocks.Current;
        if (blocks == null || blocks.Count == 0) return;

        float damage = Power.HasValue ? Power.Value.damage
            : Owner != null && Owner.AgentStatus != null ? Owner.AgentStatus.Damage.TotalValue : 0f;
        blocks.DamageCircle(transform.position, _radius, damage, Owner);
    }

    /// <summary>벽 너머는 안 맞는다(폭발·근접).</summary>
    protected override bool CanAffect(TargetBase target) => !MapGrid.IsBodyHidden(HitOrigin, target.AimPosition);

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, _radius);
    }
#endif
}
