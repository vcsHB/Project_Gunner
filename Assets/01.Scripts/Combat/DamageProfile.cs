using System;
using UnityEngine;

/// <summary>피해 속성. 실드 특성(발화 저항·반사)과 장갑 특성(내화)이 이것으로 갈린다.</summary>
public enum DamageElement
{
    Kinetic = 0,
    Explosive = 1,
    Fire = 2,
    Energy = 3,
}

/// <summary>
/// 탄 한 발이 실드·장갑을 어떻게 깎는가. 순서·식은 <see cref="Health.ApplyDamage"/>, 수치 표는 docs/arch/combat.md.
///
/// | 값 | 뜻 |
/// |---|---|
/// | <see cref="shieldPenetration"/> | 실드를 지나 장갑으로 가는 비율 p. 실드 (1−p) / 장갑 p |
/// | <see cref="ricochetChance"/> | 장갑 직격이 비스듬하면(<see cref="DamageRules.RicochetAngle"/> 이상) 튕길 확률. 장갑 등급이 곱해진다 |
/// | 장갑 배수 | 경장갑·중장갑에 들어가는 몫의 배수 |
/// | <see cref="shieldMultiplier"/> | 실드가 받는 몫의 배수. 화염이면 발화 저항 실드에서 1로 깎인다 |
/// | <see cref="ignites"/> | 장갑에 실제로 피해를 주면 작열(<see cref="ConditionType.Burn"/>). 내화면 없음 |
///
/// 플레이어 무기는 실드 관통·도탄을 <b>무기 스탯</b>(<see cref="WeaponStatType.ShieldPenetration"/>·<see cref="WeaponStatType.RicochetChance"/>)에서 덮어쓴다 —
/// 탄 델타·모듈·개량이 같은 길로 바꾸게. 나머지는 탄(<see cref="AmmoDataSO"/>)이나 무기의 프로필.
///
/// <see cref="valid"/>가 false인 기본 struct(프로필을 모르는 피해)는 <see cref="Legacy"/>로 읽는다 — 옛 규칙(실드가 통째로 막음)과 같다.
/// </summary>
[Serializable]
public struct DamageProfile
{
    public DamageElement element;

    [Range(0f, 1f)] public float shieldPenetration;
    [Range(0f, 1f)] public float ricochetChance;

    [Min(0f)] public float lightArmorMultiplier;
    [Min(0f)] public float heavyArmorMultiplier;
    [Min(0f)] public float shieldMultiplier;

    [Tooltip("장갑에 피해를 주면 작열을 건다(내화 장갑이면 안 걸림).")]
    public bool ignites;

    // 인스펙터·기본 struct와 구별한다. 프리셋으로 만든 값만 true.
    [HideInInspector] public bool valid;

    public static DamageProfile Create(DamageElement element, float shieldPenetration, float ricochetChance,
        float light, float heavy, float shield = 1f, bool ignites = false)
        => new()
        {
            element = element,
            shieldPenetration = shieldPenetration,
            ricochetChance = ricochetChance,
            lightArmorMultiplier = light,
            heavyArmorMultiplier = heavy,
            shieldMultiplier = shield,
            ignites = ignites,
            valid = true,
        };

    /// <summary>프로필을 모르는 피해. 실드가 다 받고(관통 0), 튕기지 않고, 배수 없음.</summary>
    public static DamageProfile Legacy => Create(DamageElement.Kinetic, 0f, 0f, 1f, 1f);

    /// <summary>소구경 일반탄. 실탄 무기·적 총기의 기본.</summary>
    public static DamageProfile Kinetic => Create(DamageElement.Kinetic, 0.10f, 0.35f, 1f, 0.7f);

    /// <summary>폭발(유탄 기준). 미사일은 관통을 올려 쓴다.</summary>
    public static DamageProfile Explosive => Create(DamageElement.Explosive, 0.40f, 0f, 1f, 0.9f);

    /// <summary>안에서 생기는 피해(작열 틱 등) — 실드를 거치지 않고 본체로.</summary>
    public static DamageProfile Internal => Create(DamageElement.Fire, 1f, 0f, 1f, 1f);

    public DamageProfile Resolved => valid ? this : Legacy;

    public float ArmorMultiplier(ArmorClass armor) => armor == ArmorClass.Heavy ? heavyArmorMultiplier : lightArmorMultiplier;
}
