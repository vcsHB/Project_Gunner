using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 무기 한 정의 개체 상태. 모듈과 개량의 <b>주인</b>이다.
///
/// 인벤토리에 들어있는(오브젝트가 없는) 무기도 모딩할 수 있어야 해서, 상태를 여기 둔다.
/// 살아있는 PlayerWeaponBase는 이 상태를 따라가기만 한다. (ModController가 그 역할)
///
/// 모듈 칸은 <see cref="ModdableItemInstance"/>가 갖는다.
/// </summary>
public class WeaponItemInstance : ModdableItemInstance
{
    /// <summary>(개량 경로, 새 단계)</summary>
    public event Action<UpgradeSO, int> OnUpgradeChangedEvent;

    /// <summary>쓰기로 고른 탄종이 바뀌었을 때. 없으면 null.</summary>
    public event Action<AmmoDataSO> OnAmmoChangedEvent;

    private readonly Dictionary<UpgradeSO, int> _upgrades = new();

    private uint _loadedAmmoId;

    public PlayerWeaponDataSO WeaponData => Data as PlayerWeaponDataSO;

    public IReadOnlyDictionary<UpgradeSO, int> Upgrades => _upgrades;

    /// <summary>
    /// 레지스트리에 등록하지 않는 임시 개체. 테스트용으로 직접 스폰한 무기 등에 쓴다.
    /// 이게 없으면 그런 무기는 모딩이 아예 불가능해진다.
    /// </summary>
    public static WeaponItemInstance CreateDetached(PlayerWeaponDataSO data)
    {
        WeaponItemInstance instance = new();
        if (data != null)
            instance.ItemId = data.Id;

        return instance;
    }

    #region Upgrades

    /// <summary>걸려있지 않으면 0.</summary>
    public int GetUpgradeLevel(UpgradeSO upgrade)
        => upgrade != null && _upgrades.TryGetValue(upgrade, out int level) ? level : 0;

    public bool IsUpgradeAllowed(UpgradeSO upgrade)
        => upgrade != null && WeaponData != null && WeaponData.CanUpgrade(upgrade);

    public bool CanLevelUp(UpgradeSO upgrade)
        => IsUpgradeAllowed(upgrade) && GetUpgradeLevel(upgrade) < upgrade.MaxLevel;

    public bool TryLevelUp(UpgradeSO upgrade)
        => CanLevelUp(upgrade) && SetUpgradeLevel(upgrade, GetUpgradeLevel(upgrade) + 1);

    /// <summary>단계를 직접 지정한다. 0이면 해제. 세이브 복원에도 이걸 쓴다.</summary>
    public bool SetUpgradeLevel(UpgradeSO upgrade, int level)
    {
        if (!IsUpgradeAllowed(upgrade))
        {
            Debug.LogWarning($"[WeaponInstance] {WeaponData?.DisplayName}은 {upgrade?.UpgradeName} 개량을 할 수 없습니다.");
            return false;
        }

        level = Mathf.Clamp(level, 0, upgrade.MaxLevel);
        if (GetUpgradeLevel(upgrade) == level) return true;

        if (level == 0)
            _upgrades.Remove(upgrade);
        else
            _upgrades[upgrade] = level;

        OnUpgradeChangedEvent?.Invoke(upgrade, level);
        return true;
    }

    #endregion

    #region Ammo

    // 탄창은 없다. 적재함에서 바로 당겨 쓰므로 잔탄은 저장할 것이 없다.
    // 여기 남는 것은 "무슨 탄을 쓰기로 했나" 하나다 —
    // 무기를 인벤토리에 넣었다 빼도 고른 탄종은 유지되어야 하고, 세이브에도 들어간다.

    /// <summary>쓰기로 고른 탄종의 아이템 Id. 0이면 적재함에서 알아서 고른다.</summary>
    public uint LoadedAmmoId => _loadedAmmoId;

    public AmmoDataSO LoadedAmmo => AmmoDataSO.Find(_loadedAmmoId);

    /// <summary>탄종을 지정한다. 0이면 자동 선택으로 되돌린다. 세이브 복원도 이 길을 쓴다.</summary>
    public void SetLoadedAmmo(uint ammoItemId)
    {
        if (_loadedAmmoId == ammoItemId) return;

        _loadedAmmoId = ammoItemId;

        OnAmmoChangedEvent?.Invoke(LoadedAmmo);
    }

    #endregion
}
