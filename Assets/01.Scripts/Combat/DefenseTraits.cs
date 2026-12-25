using System;
using UnityEngine;

/// <summary>장갑 등급. 값은 저장(에셋)에 숫자로 남는다 — 뒤에만 추가.</summary>
public enum ArmorClass
{
    Light = 0,
    Heavy = 1,
}

/// <summary>
/// 장갑(파츠 HP) 특성. 파츠 데이터(<see cref="EquipableItemDataSO.Armor"/>) · 유닛 데이터(<see cref="UnitDataSO"/>)의 기본값.
/// 모듈로 바꾸는 길은 모딩 일반화 때.
/// </summary>
[Serializable]
public struct ArmorTraits
{
    public ArmorClass armorClass;

    [Tooltip("작열이 걸리지 않는다.")]
    public bool fireproof;

    [Tooltip("둥근 갑각 — 탄 직격이면 입사각과 상관없이 도탄을 굴린다(폭발·근접은 그대로 없음).")]
    public bool deflective;
}

/// <summary>실드 특성. 원형 실드는 코어(<see cref="CoreDataSO"/>)·유닛 데이터가, 파츠 자체 실드는 <see cref="PartShield"/>가 든다.</summary>
[Serializable]
public struct ShieldTraits
{
    [Tooltip("화염의 실드 배수를 1로 깎는다.")]
    public bool fireResistant;

    [Tooltip("외부출력 반사 — 에너지 탄은 관통 0, 실드 배수 0.5, 튕김 연출.")]
    public bool reflective;
}

/// <summary>피해 규칙의 고정값. 탄마다 다른 값은 <see cref="DamageProfile"/>.</summary>
public static class DamageRules
{
    /// <summary>표면 법선과 탄이 날아온 쪽 사이 각이 이 이상이면 도탄을 굴린다(도).</summary>
    public const float RicochetAngle = 60f;

    public const float LightRicochetFactor = 0.5f;
    public const float HeavyRicochetFactor = 1.5f;

    /// <summary>반사 실드가 에너지 탄에 거는 실드 배수.</summary>
    public const float ReflectiveShieldMultiplier = 0.5f;

    /// <summary>작열 — 지금의 화상 상태이상.</summary>
    public const int BurnLevel = 1;
    public const float BurnDuration = 3f;

    public static float RicochetFactor(ArmorClass armor) => armor == ArmorClass.Heavy ? HeavyRicochetFactor : LightRicochetFactor;
}
