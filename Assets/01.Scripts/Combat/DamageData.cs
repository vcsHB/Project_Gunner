using UnityEngine;

public struct DamageData
{
    public float damage;
    public bool isCritical;
    public bool isSuperCritical;

    public Agent origin;

    /// <summary>공격이 나아가던 방향(공격자 → 대상). 투사체면 비행 방향이다.</summary>
    public Vector2 direction;

    /// <summary>맞은 지점(대상 콜라이더 표면). <see cref="hasHitPoint"/>가 false면 의미 없다 — 지속 피해처럼 "어디"가 없는 피해.</summary>
    public Vector2 hitPoint;
    public bool hasHitPoint;

    /// <summary>
    /// 맞은 부위. <see cref="EquipSlotType.None"/>/<see cref="EquipSlotType.Core"/>는 본체다 — 본체 체력(<see cref="Health"/>)이 받는다.
    /// 팔·추진체면 <see cref="MechaPartHealth"/>가 먼저 받는다. 히트박스의 위치(어느 소켓 아래인가)로 정해진다.
    /// </summary>
    public EquipSlotType hitPart;

    /// <summary>보스 부위(다리·팔)에 맞았으면 그 부위 — 장갑을 지난 피해를 먼저 받는다(<see cref="BossPart.TryAbsorb"/>). 아니면 null.</summary>
    public BossPart bossPart;

    /// <summary>실드·장갑을 어떻게 깎나. 기본 struct(<see cref="DamageProfile.valid"/> false)면 옛 규칙.</summary>
    public DamageProfile profile;

    // ── 판정이 채운다(DamageCastEffector) ──

    /// <summary>원형 실드 원에 맞았다. 장갑 몫은 <see cref="hitPart"/>(탄 선상 첫 파츠)가 받는다.</summary>
    public bool hitShield;

    /// <summary>맞은 파츠에 자체 실드가 있으면 그것. 원형 실드가 없을 때만 쓴다.</summary>
    public PartShield partShield;

    /// <summary>장갑 직격의 입사각(표면 법선 ↔ 탄이 온 쪽, 도). 음수면 모름 — 도탄을 굴리지 않는다.</summary>
    public float incidence;

    /// <summary>장갑 직격 자리의 표면 법선(바깥쪽). 튕김 연출의 반사 방향을 낸다. <see cref="incidence"/>가 음수면 의미 없다.</summary>
    public Vector2 surfaceNormal;

    /// <summary>장갑 몫이 들어간 자리. 원형 실드를 지나 안쪽 파츠에 맞았으면 그 파츠 위. 없으면 <see cref="hitPoint"/>.</summary>
    public Vector2 armorPoint;
    public bool hasArmorPoint;

    // ── Health가 피격 이벤트 직전에 채운다. 연출이 읽는다 ──

    /// <summary>실드(원형·파츠)가 받은 양.</summary>
    public float shieldDamage;

    /// <summary>장갑(파츠 HP·본체)이 받은 양 — 방어력 계산 뒤.</summary>
    public float armorDamage;

    /// <summary>실드만 받았다(장갑 몫 0). 피격 연출이 재질을 고르는 데 쓴다.</summary>
    public bool blockedByShield;

    /// <summary>장갑에서 튕겼다 — 장갑 몫 0, 연출만.</summary>
    public bool ricocheted;

    /// <summary>앞 방패가 정면 탄을 막았다(<see cref="Health.GuardFacing"/>). <see cref="ricocheted"/>도 켜진다 — 튕김 연출.</summary>
    public bool guarded;

    /// <summary>반사 실드가 에너지 탄을 튕겼다 — 연출만.</summary>
    public bool reflected;

    /// <summary>
    /// 계산이 끝난 데미지에 발사자/방향 정보를 붙인다.
    /// </summary>
    public DamageData WithSource(Agent origin, Vector2 direction)
    {
        this.origin = origin;
        this.direction = direction;
        return this;
    }

    public DamageData WithHitPoint(Vector2 point)
    {
        hitPoint = point;
        hasHitPoint = true;
        return this;
    }
}
