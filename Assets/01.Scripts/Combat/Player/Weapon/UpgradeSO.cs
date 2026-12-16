using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
public class WeaponUpgradeLevel
{
    [Tooltip("이 단계에서의 최종 변화량. 아래 단계의 값을 누적하지 않는다.")]
    public List<WeaponStatDelta> deltas = new();

    [Tooltip("이 단계로 올리는 비용 — 지갑(가공재 = 기지 창고, 특수 부품 = 개인 창고).")]
    public List<ItemAmount> cost = new();

    [Tooltip("작업장에서 걸리는 실제 초. 꺼도 흐른다.")]
    [Min(0f)] public float seconds = 60f;

    [Tooltip("이 레벨 이상의 작업장에서만.")]
    [Min(1)] public int requiredLevel = 1;

    /// <summary>"피해량 +10%, 냉각 +20%" — 스탯 이름은 <see cref="ItemText.StatName(WeaponStatType)"/>.</summary>
    public string BuildDescription()
    {
        StringBuilder builder = new();

        for (int i = 0; i < deltas.Count; i++)
        {
            WeaponStatDelta d = deltas[i];
            if (!d.IsValid) continue;

            if (builder.Length > 0) builder.Append(", ");
            string sign = d.value >= 0f ? "+" : string.Empty;
            builder.Append(ItemText.StatName(d.type)).Append(' ')
                   .Append(d.mode == ModifierMode.Percent ? $"{sign}{d.value * 100f:0.#}%" : $"{sign}{d.value:0.##}");
        }

        return builder.ToString();
    }
}

/// <summary>
/// 무기 개량 경로 하나. 모듈과 달리 갈아끼우는 게 아니라 무기 자체를 단계별로 손보는 것이다.
///
/// 각 단계의 deltas는 "그 단계에서의 최종 값"이다. 누적이 아니다.
/// 2단계를 적용하면 1단계 효과는 걷히고 2단계 값만 남는다.
/// (누적으로 하면 3단계쯤에서 실제 수치가 얼마인지 아무도 모르게 된다)
///
/// 어떤 무기가 어떤 개량을 할 수 있는지는 PlayerWeaponDataSO가 정한다.
/// 단계마다 비용·시간·작업장 레벨(<see cref="WeaponUpgradeLevel"/>) — 작업장(<see cref="Workshop"/>)이 건다.
///
/// <b>Id는 재사용 금지</b>(RULES 식별자). 저장·스냅샷은 Id로 적는다. 전역 조회 = <see cref="Find"/>(<c>Resources/Upgrades</c>).
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/WeaponUpgrade")]
public class UpgradeSO : ScriptableObject
{
    public const string ResourcesFolder = "Upgrades";

    [Tooltip("재사용 금지. 1부터.")]
    [SerializeField, Min(1)] private int _id = 1;
    [SerializeField] private string _upgradeName;
    [SerializeField] private string _nameKey;
    [SerializeField, TextArea] private string _description;
    [SerializeField] private List<WeaponUpgradeLevel> _levels = new();

    [Tooltip("연구 없이 걸 수 있는 단계. 그 위는 연구(TechEffectType.Upgrade)가 연다.")]
    [SerializeField, Min(0)] private int _freeLevel = 2;

    public int Id => _id;
    public int FreeLevel => _freeLevel;
    public string UpgradeName => string.IsNullOrEmpty(_upgradeName) ? name : _upgradeName;
    public string DisplayName => string.IsNullOrEmpty(_nameKey) ? UpgradeName : Localization.Get(_nameKey, UpgradeName);
    public string Description => _description;

    public int MaxLevel => _levels.Count;

    /// <summary>단계는 1부터. 범위를 벗어나면 null.</summary>
    public WeaponUpgradeLevel GetLevel(int level)
        => level >= 1 && level <= _levels.Count ? _levels[level - 1] : null;

    #region 전역 조회

    private static Dictionary<int, UpgradeSO> s_byId;

    /// <summary>Id로 찾는다. 없으면 null. 처음 부를 때 <c>Resources/Upgrades</c>를 읽고, Id가 겹치면 경고한다.</summary>
    public static UpgradeSO Find(int id)
    {
        if (id <= 0) return null;
        EnsureTable();
        return s_byId.TryGetValue(id, out UpgradeSO upgrade) ? upgrade : null;
    }

    public static IEnumerable<UpgradeSO> All
    {
        get { EnsureTable(); return s_byId.Values; }
    }

    private static void EnsureTable()
    {
        if (s_byId != null) return;

        s_byId = new Dictionary<int, UpgradeSO>();
        UpgradeSO[] all = Resources.LoadAll<UpgradeSO>(ResourcesFolder);
        for (int i = 0; i < all.Length; i++)
        {
            if (s_byId.TryGetValue(all[i]._id, out UpgradeSO other))
            {
                Debug.LogWarning($"[UpgradeSO] Id {all[i]._id} 중복 — {other.name} / {all[i].name}. 뒤의 것은 조회되지 않는다.", all[i]);
                continue;
            }

            s_byId[all[i]._id] = all[i];
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_byId = null;

    #endregion
}
