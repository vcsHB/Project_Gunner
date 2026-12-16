using System.Collections.Generic;

/// <summary>
/// 개체 상태(모듈·개량)를 WeaponStatus에 반영하는 규칙.
///
/// 살아있는 무기(ModdingController)와 UI 미리보기가 같은 결과를 내야 하므로
/// 계산을 여기 한 곳에 모은다.
/// </summary>
public static class WeaponStatusBuilder
{
    /// <summary>
    /// 장착하지 않은 무기의 최종 스탯을 계산한다. 상세 정보 표시용.
    /// </summary>
    public static WeaponStatus Build(WeaponItemInstance instance)
    {
        PlayerWeaponDataSO data = instance != null ? instance.WeaponData : null;
        if (data == null) return null;

        WeaponStatus status = new(data.Stats);
        ApplyAll(status, instance);

        return status;
    }

    /// <summary>
    /// 미리보기 — 개량 하나의 단계를 바꾸거나(<paramref name="upgrade"/>, <paramref name="upgradeLevel"/>) 모듈 칸 하나를 바꿨을 때(<paramref name="moduleSlot"/>, <paramref name="module"/> — null이면 뺀 것).
    /// 개체는 건드리지 않는다. 계산 규칙은 <see cref="ApplyAll"/>와 같다.
    /// </summary>
    public static WeaponStatus BuildPreview(WeaponItemInstance instance, UpgradeSO upgrade, int upgradeLevel,
        ModuleSlotType moduleSlot = ModuleSlotType.None, ModuleDataSO module = null)
    {
        PlayerWeaponDataSO data = instance != null ? instance.WeaponData : null;
        if (data == null) return null;

        WeaponStatus status = new(data.Stats);

        foreach (KeyValuePair<UpgradeSO, int> pair in instance.Upgrades)
            if (pair.Key != upgrade) ApplyUpgrade(status, pair.Key, pair.Value);
        if (upgrade != null) ApplyUpgrade(status, upgrade, upgradeLevel);

        foreach (KeyValuePair<ModuleSlotType, ModuleDataSO> pair in instance.Modules)
            if (moduleSlot == ModuleSlotType.None || pair.Key != moduleSlot) ApplyModule(status, pair.Value);
        if (moduleSlot != ModuleSlotType.None) ApplyModule(status, module);

        ApplyAmmo(status, instance.LoadedAmmo);
        return status;
    }

    public static void ApplyAll(WeaponStatus status, WeaponItemInstance instance)
    {
        if (status == null || instance == null) return;

        foreach (KeyValuePair<UpgradeSO, int> pair in instance.Upgrades)
            ApplyUpgrade(status, pair.Key, pair.Value);

        foreach (KeyValuePair<ModuleSlotType, ModuleDataSO> pair in instance.Modules)
            ApplyModule(status, pair.Value);

        // 장전된 탄약도 성능의 일부다. 빼고 계산하면 UI가 실제와 다른 수치를 보여준다.
        ApplyAmmo(status, instance.LoadedAmmo);
    }

    public static void ApplyModule(WeaponStatus status, ModuleDataSO module)
    {
        if (status == null || module == null) return;

        IReadOnlyList<WeaponStatDelta> deltas = module.Deltas;
        for (int i = 0; i < deltas.Count; i++)
            ApplyDelta(status, deltas[i], module);
    }

    /// <summary>
    /// 장전된 탄종의 성능 차이를 반영한다. 모듈과 같은 규칙이고 origin은 탄약 SO 자신이다.
    /// 탄종을 바꾸기 전에 이전 탄약을 Remove해야 한다.
    /// </summary>
    public static void ApplyAmmo(WeaponStatus status, AmmoDataSO ammo)
    {
        if (status == null || ammo == null) return;

        IReadOnlyList<WeaponStatDelta> deltas = ammo.Deltas;
        for (int i = 0; i < deltas.Count; i++)
            ApplyDelta(status, deltas[i], ammo);
    }

    /// <summary>
    /// 개량 단계는 누적이 아니라 교체다. 부르기 전에 이전 단계를 걷어내야 한다.
    /// </summary>
    public static void ApplyUpgrade(WeaponStatus status, UpgradeSO upgrade, int level)
    {
        if (status == null || upgrade == null || level <= 0) return;

        WeaponUpgradeLevel data = upgrade.GetLevel(level);
        if (data == null) return;

        for (int i = 0; i < data.deltas.Count; i++)
            ApplyDelta(status, data.deltas[i], upgrade);
    }

    /// <summary>origin이 건 modifier를 전부 걷어낸다.</summary>
    public static void Remove(WeaponStatus status, object origin)
    {
        if (status == null || origin == null) return;

        status.RemoveModifiers(origin);
    }

    private static void ApplyDelta(WeaponStatus status, WeaponStatDelta delta, object origin)
    {
        if (!delta.IsValid) return;

        Status<float> stat = status.Get(delta.type);
        if (stat == null) return;

        stat.AddModifier(origin, delta.value, delta.mode);
    }
}
