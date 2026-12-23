using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞은 대상에 피해를 준다. 피해량·치명타와 함께 <b>어디에 어떻게 맞았나</b>를 채운다 — 실드·장갑 분배는 <see cref="Health.ApplyDamage"/>가 한다.
///
/// | 맞은 곳 | 채우는 것 |
/// |---|---|
/// | 원형 실드 원 | <see cref="DamageData.hitShield"/> + 탄이 온 선을 따라 실드 안쪽의 <b>첫 파츠</b>(없으면 코어) → <see cref="DamageData.hitPart"/>·<see cref="DamageData.armorPoint"/> |
/// | 파츠 히트박스 | 그 파츠의 자체 실드(<see cref="PartShield"/>), 투사체면 입사각·표면 법선(도탄) |
/// </summary>
public class DamageCastEffector : MonoBehaviour, ICastEffector
{
    [SerializeField] private float _damageMultiplier = 1f;
    [SerializeField] private bool _canSuperCritical = true;

    [Tooltip("Owner가 없을 때(스탯 없는 함정 등) 사용할 고정 데미지")]
    [SerializeField] private float _fallbackDamage = 10f;

    // 실드 안쪽을 훑는 간격(월드). 팔 히트박스 폭보다 충분히 작게.
    private const float InnerStep = 0.06f;

    private static readonly List<HitBox> s_hitBoxes = new();

    private CasterBase _caster;
    private bool _isProjectile;

    public void Initialize()
    {
        _caster = GetComponentInParent<CasterBase>();
        _isProjectile = _caster is ProjectileCaster;
    }

    public void Cast(in CastHit hit)
    {
        IDamageable damageable = hit.Target.Damageable;
        if (damageable == null) return;

        Agent owner = _caster != null ? _caster.Owner : null;

        Vector2 origin = _caster != null ? _caster.HitOrigin : (Vector2)transform.position;
        Vector2 direction = _caster != null
            ? _caster.GetHitDirection(hit)
            : (hit.Position - origin).normalized;

        // 대상 표면에서 공격이 온 쪽의 점. 피격 이펙트가 여기서 터진다.
        // 출발점이 콜라이더 안이면(밀착 사격) ClosestPoint가 출발점을 그대로 준다 — 그래도 대상 위다.
        Vector2 point = hit.Collider != null ? hit.Collider.ClosestPoint(origin) : hit.Position;

        DamageData damageData = BuildDamageData(owner, direction).WithHitPoint(point);
        damageData.damage *= _damageMultiplier * hit.DamageMultiplier;
        damageData.incidence = -1f;

        HitBox hitBox = hit.HitBox;
        damageData.hitPart = hitBox != null ? hitBox.Part : EquipSlotType.Core;
        damageData.bossPart = hitBox != null && !hitBox.IsShield ? hitBox.BossPart : null;

        if (hitBox != null && hitBox.IsShield)
        {
            damageData.hitShield = true;
            float depth = hit.Collider != null ? hit.Collider.bounds.size.magnitude : 4f;
            damageData.hitPart = FindPartBehind(hit.Target, point, direction, depth, out Vector2 armorPoint);
            damageData.armorPoint = armorPoint;
            damageData.hasArmorPoint = true;
        }
        else
        {
            if (hitBox != null) damageData.partShield = hitBox.FindPartShield();

            // 도탄은 날아온 탄만 — 폭발·근접은 "비스듬히"가 없다.
            if (_isProjectile && hit.Collider != null && direction.sqrMagnitude > Mathf.Epsilon)
                MeasureIncidence(hit.Collider, direction, ref damageData);
        }

        damageable.ApplyDamage(damageData);
        ApplyKnockback(hit.Target, direction);
    }

    // 위력에 실린 넉백 — 피해와 같은 한 번의 맞음이라 여기서 같이 건다. 움직이는 적만 밀린다(기체·건물·고정 포탑은 안 밀림).
    private void ApplyKnockback(TargetBase target, Vector2 direction)
    {
        if (_caster == null || !_caster.Power.HasValue) return;

        float distance = _caster.Power.Value.knockback;
        if (distance <= 0f || target == null || target.Owner == null || direction.sqrMagnitude <= Mathf.Epsilon) return;

        EnemyMoveController mover = target.Owner.GetCompo<EnemyMoveController>();
        if (mover != null) mover.Push(direction.normalized, distance);
    }

    /// <summary>
    /// 실드 원에 들어온 자리에서 탄 방향으로 훑어 처음 닿는 파츠 히트박스. 없으면 코어(본체).
    /// 레이어 마스크 없이 그 대상의 히트박스만 점으로 검사한다 — 대상 밖은 볼 일이 없다.
    /// </summary>
    private static EquipSlotType FindPartBehind(TargetBase target, Vector2 entry, Vector2 direction, float depth, out Vector2 armorPoint)
    {
        armorPoint = entry;
        if (target == null || direction.sqrMagnitude <= Mathf.Epsilon) return EquipSlotType.Core;

        Transform root = target.Owner != null ? target.Owner.transform : target.transform;
        root.GetComponentsInChildren(false, s_hitBoxes);

        Vector2 dir = direction.normalized;
        int steps = Mathf.Clamp(Mathf.CeilToInt(depth / InnerStep), 1, 200);

        for (int s = 0; s <= steps; s++)
        {
            Vector2 p = entry + dir * (s * InnerStep);

            for (int i = 0; i < s_hitBoxes.Count; i++)
            {
                HitBox box = s_hitBoxes[i];
                if (box.IsShield || box.Target != target) continue;

                Collider2D col = box.GetComponent<Collider2D>();
                if (col == null || !col.enabled || !col.OverlapPoint(p)) continue;

                armorPoint = p;
                s_hitBoxes.Clear();
                return box.Part;
            }
        }

        s_hitBoxes.Clear();
        return EquipSlotType.Core;
    }

    /// <summary>입사각 = 훑기가 닿은 자리의 표면 법선과 탄이 온 쪽 사이의 각. 투사체 캐스터만 안다.</summary>
    private void MeasureIncidence(Collider2D collider, Vector2 direction, ref DamageData data)
    {
        if (_caster is not ProjectileCaster projectile) return;
        if (!projectile.TryGetSurfaceNormal(collider, out Vector2 normal)) return;

        normal.Normalize();
        data.surfaceNormal = normal;
        data.incidence = Vector2.Angle(-direction, normal);
    }

    private DamageData BuildDamageData(Agent owner, Vector2 direction)
    {
        // 발사자가 위력을 실어 보냈으면 그게 우선이다.
        // 무기 스탯과 탄종 차이는 Agent 스탯에 들어있지 않아서, 이걸 무시하면 전부 사라진다.
        if (_caster != null && _caster.Power.HasValue)
        {
            CastPower power = _caster.Power.Value;

            DamageData data = DamageHandler.CalculateDamage(power.damage, power.criticalRate, _canSuperCritical)
                .WithSource(owner, direction);
            data.profile = power.profile;
            return data;
        }

        if (owner != null && owner.AgentStatus != null)
            return DamageHandler.CalculateDamage(owner, direction, _canSuperCritical);

        return DamageHandler.CalculateDamage(_fallbackDamage, 0f, false)
            .WithSource(owner, direction);
    }
}
