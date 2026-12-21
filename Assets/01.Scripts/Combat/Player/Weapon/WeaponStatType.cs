/// <summary>
/// 무기 스탯 종류. 모든 무기가 전부 갖고 있고, 안 쓰는 값은 그냥 참조하지 않는다.
/// 모듈과 개량이 어느 스탯을 건드릴지 지목하는 키로 쓴다.
///
/// WeaponStatus가 이 값을 배열 인덱스로 쓰므로 값이 0부터 빈틈없이 이어져야 한다.
/// 중간에 끼워 넣지 말고 뒤에 추가할 것.
/// </summary>
public enum WeaponStatType
{
    // 기본값이 조용히 Damage가 되지 않도록 0은 비워둔다.
    None = 0,

    Damage,
    AttackCooltime,
    Range,
    MaxTargetCount,
    CriticalRate,

    // 폐기 — 탄창도 재장전도 없다. WeaponStatus가 배열 인덱스로 쓰므로 자리만 비워 둔다.
    // 값을 지우면 뒤의 스탯이 전부 한 칸씩 밀려 저장된 개량이 엉뚱한 스탯에 붙는다.
    MagazineSize,
    ReloadTime,

    Recoil,
    Spread,
    BurstCount,

    ProjectileCount,
    ProjectileSpeed,
    Penetration,
    ChargeTime,

    ExplosionRadius,
    Knockback,

    // 점사 안에서 발과 발 사이 간격. AttackCooltime은 점사 한 묶음이 끝난 뒤의 쿨이다.
    BurstInterval,

    // 조준점을 플레이어에서 얼마나 멀리 둘 수 있는가. Range(탄이 날아가는 거리)와는 별개다.
    // 스코프가 이걸 늘린다 — 탄의 사거리는 그대로 두고 조준만 멀리 보게 할 수 있다.
    AimRange,

    // 과열 — 재장전이 비운 자리. 발당 상승, 용량, 초당 냉각, 넘쳤을 때 잠기는 시간.
    // HeatPerShot이나 HeatCapacity가 0이면 열을 쓰지 않는 무기로 본다.
    HeatPerShot,
    HeatCapacity,
    HeatCooling,
    OverheatLockTime,

    // 피해 계산(2026-12-18) — 실드를 지나 장갑으로 가는 비율(0~1), 장갑 직격이 비스듬할 때 튕길 확률(0~1).
    // 탄 델타·모듈·개량이 같은 길로 바꾼다. 나머지 피해 프로필(속성·배수)은 탄 데이터(DamageProfile).
    ShieldPenetration,
    RicochetChance,
}
