using System;
using UnityEngine;

/// <summary>
/// SO에 들어가는 무기 기본 스탯. 인스펙터에서 읽기 좋게 이름 있는 필드로 둔다.
/// 스탯을 추가하려면 WeaponStatType에 값을 넣고, 여기에 필드와 Get 분기를 함께 추가할 것.
/// </summary>
[Serializable]
public class WeaponStatDefaults
{
    [Header("공통")]
    public float damage = 10f;
    public float attackCooltime = 0.2f;
    public float range = 10f;

    [Tooltip("조준점을 플레이어에서 얼마나 멀리 둘 수 있는지. 스코프가 늘린다. range와는 별개다.")]
    public float aimRange = 6f;
    public float maxTargetCount = 1f;
    public float criticalRate = 0f;

    [Header("과열")]
    [Tooltip("한 발에 오르는 열. 0이면 이 무기는 열을 쓰지 않는다.")]
    public float heatPerShot = 0f;

    [Tooltip("이 값을 채우면 overheatLockTime 동안 잠긴다.")]
    public float heatCapacity = 100f;

    [Tooltip("초당 식는 양. 잠긴 동안에는 식지 않고, 풀릴 때 한 번에 비워진다.")]
    public float heatCooling = 35f;

    [Tooltip("과열로 잠기는 시간(초). 0이면 잠기지 않고 열만 비워진다.")]
    public float overheatLockTime = 2f;

    // 폐기 — 탄창도 재장전도 없다. WeaponStatType이 인덱스를 쓰므로 자리만 남겨 둔다.
    [HideInInspector] public float magazineSize = 30f;
    [HideInInspector] public float reloadTime = 1.5f;

    [Header("조작감")]
    public float recoil = 1f;

    [Tooltip("탄이 퍼지는 각도(도). 전체 폭이고 좌우로 절반씩 갈라진다.")]
    public float spread = 0f;

    public float burstCount = 3f;

    [Tooltip("점사 안에서 발과 발 사이 간격(초). attackCooltime은 묶음이 끝난 뒤의 쿨이다.")]
    public float burstInterval = 0.06f;

    [Header("투사체")]
    public float projectileCount = 1f;
    public float projectileSpeed = 20f;
    public float penetration = 0f;
    public float chargeTime = 0f;

    [Header("타격")]
    public float explosionRadius = 0f;
    public float knockback = 0f;

    [Header("실드·장갑")]
    [Tooltip("실드를 지나 장갑으로 가는 비율(0~1). 소구경 실탄 0.1, 에너지 0.85.")]
    public float shieldPenetration = 0.1f;

    [Tooltip("장갑 직격이 비스듬할 때(60° 이상) 튕길 확률(0~1). 장갑 등급이 곱해진다. 소구경 실탄 0.35, 에너지 0.")]
    public float ricochetChance = 0.35f;

    public float Get(WeaponStatType type)
    {
        switch (type)
        {
            case WeaponStatType.Damage: return damage;
            case WeaponStatType.AttackCooltime: return attackCooltime;
            case WeaponStatType.Range: return range;
            case WeaponStatType.MaxTargetCount: return maxTargetCount;
            case WeaponStatType.CriticalRate: return criticalRate;

            case WeaponStatType.MagazineSize: return magazineSize;
            case WeaponStatType.ReloadTime: return reloadTime;

            case WeaponStatType.Recoil: return recoil;
            case WeaponStatType.Spread: return spread;
            case WeaponStatType.BurstCount: return burstCount;

            case WeaponStatType.ProjectileCount: return projectileCount;
            case WeaponStatType.ProjectileSpeed: return projectileSpeed;
            case WeaponStatType.Penetration: return penetration;
            case WeaponStatType.ChargeTime: return chargeTime;

            case WeaponStatType.ExplosionRadius: return explosionRadius;
            case WeaponStatType.Knockback: return knockback;

            case WeaponStatType.BurstInterval: return burstInterval;
            case WeaponStatType.AimRange: return aimRange;

            case WeaponStatType.HeatPerShot: return heatPerShot;
            case WeaponStatType.HeatCapacity: return heatCapacity;
            case WeaponStatType.HeatCooling: return heatCooling;
            case WeaponStatType.OverheatLockTime: return overheatLockTime;

            case WeaponStatType.ShieldPenetration: return shieldPenetration;
            case WeaponStatType.RicochetChance: return ricochetChance;
        }

        return 0f;
    }
}
