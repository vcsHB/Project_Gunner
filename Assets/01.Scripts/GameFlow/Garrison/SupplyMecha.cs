using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>보급 기체</b> — 출격할 수 있는 기체가 하나도 없을 때 센터타워 창(<see cref="PopupCenterTower"/>)·조립기(<see cref="AssemblyStation"/>)에서 무료로 받는다. 횟수 제한 없음.
///
/// | | |
/// |---|---|
/// | 구성 | <see cref="GarrisonLoadoutSO.SupplyMecha"/>(새 게임 구성의 칸) — 보급형 코어·헌터(왼팔)·추진체 + 소구경 탄 60 |
/// | 조건 | 주둔지 · 씬의 기체(탄 것 포함)·격납 기록·건너온 기록 어디에도 "코어 + 팔 무기"가 없음(<see cref="CanSortie(Player)"/>) · <b>플레이어 무기가 어디에도 없음</b>(기체 칸·적재함·기록·두 창고, <see cref="HasAnyWeapon"/>) |
/// | 창고 | 쓸 만한 부품이 창고에 있어도 준다 — 조건은 기체만 본다 |
/// | 탄 | 채워 주기 — 구성의 탄 수 − 이미 가진 수(창고·적재함), 0 아래면 안 줌 |
///
/// 무기·탄 조건 = 받고 → 총·탄을 창고로 빼고 → 내리면 다시 뜨는 농사를 막는다.
/// 보급형 코어는 조건에 안 넣는다 — 코어 칸은 잠겨 있어 무기 없이 남은 보급형 기체가 영영 막을 수 있다(헌터를 다른 코어로 옮겨 잃은 경우).
///
/// 보급형 부품은 재료 구성이 비어 있다 — 분해·잃은 가치·수리비 0, 제작 목록에 안 뜸(<see cref="ItemValue"/>).
/// 두 번 눌러도 한 대 — 받은 기체가 곧 출격 가능한 기체라 조건이 꺼진다.
/// </summary>
public static class SupplyMecha
{
    private const float Clearance = 2.5f;

    public static MechaLoadoutSO Loadout => GarrisonLoadoutSO.NewGame != null ? GarrisonLoadoutSO.NewGame.SupplyMecha : null;

    /// <summary>지금 받을 수 있나 — 버튼을 보일지.</summary>
    public static bool IsAvailable()
    {
        if (!SceneFlow.IsInGarrison || SceneFlow.IsLoading) return false;
        if (Loadout == null || MechaSpawner.Current == null) return false;

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return false;

        PlayerProfile profile = pilot.Profile;
        if (profile.Sortie != null && CanSortie(profile.Sortie)) return false;
        for (int i = 0; i < profile.Hangar.Count; i++)
            if (CanSortie(profile.Hangar[i])) return false;

        // TODO(멀티): 씬의 기체를 주인(로컬 조종사) 것만 거른다. 지금은 씬의 모든 기체를 센다.
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsDead && CanSortie(mecha)) return false;

        return !HasAnyWeapon(profile);
    }

    /// <summary>플레이어 무기(<see cref="PlayerWeaponDataSO"/>)가 어디든 있나 — 기지·개인 창고, 격납·건너온 기록(장착·적재함), 씬 기체(장착·적재함).</summary>
    public static bool HasAnyWeapon(PlayerProfile profile)
    {
        if (BaseState.Current != null && HasWeapon(BaseState.Current.Storage)) return true;
        if (profile != null)
        {
            if (HasWeapon(profile.Storage) || HasWeapon(profile.Sortie)) return true;
            for (int i = 0; i < profile.Hangar.Count; i++)
                if (HasWeapon(profile.Hangar[i])) return true;
        }

        // TODO(멀티): 주인 것만.
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead) continue;

            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            if (equipment != null)
                for (int s = 0; s < MechaRecord.Slots.Length; s++)
                    if (equipment.Get(MechaRecord.Slots[s]) is PlayerWeaponDataSO) return true;

            InventoryController cargo = mecha.GetCompo<InventoryController>();
            if (cargo != null && HasWeapon(cargo.Inventory)) return true;
        }

        return false;
    }

    private static bool HasWeapon(Inventory inventory)
    {
        if (inventory == null) return false;
        for (int i = 0; i < inventory.Capacity; i++)
        {
            ItemStack stack = inventory[i];
            if (!stack.IsEmpty && stack.Resolve() is PlayerWeaponDataSO) return true;
        }

        return false;
    }

    private static bool HasWeapon(MechaRecord record)
    {
        if (record == null) return false;
        for (int s = 0; s < MechaRecord.Slots.Length; s++)
            if (record.GetEquipped(MechaRecord.Slots[s]).Resolve() is PlayerWeaponDataSO) return true;
        for (int i = 0; i < record.Cargo.Count; i++)
            if (record.Cargo[i].Resolve() is PlayerWeaponDataSO) return true;
        return false;
    }

    /// <summary>가진 수 — 기지·개인 창고 + 씬 기체(장착·적재함) + 격납·건너온 기록(장착·적재함).</summary>
    public static int Owns(PlayerProfile profile, uint itemId)
    {
        int total = BaseState.Current != null ? BaseState.Current.Storage.CountOf(itemId) : 0;
        if (profile == null) return total;

        total += profile.Storage.CountOf(itemId);
        if (profile.Sortie != null) total += CountIn(profile.Sortie, itemId);
        for (int i = 0; i < profile.Hangar.Count; i++) total += CountIn(profile.Hangar[i], itemId);

        // TODO(멀티): 주인 것만.
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead) continue;

            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            if (equipment != null)
                for (int s = 0; s < MechaRecord.Slots.Length; s++)
                    if (equipment.Get(MechaRecord.Slots[s]) is ItemDataSO data && data.Id == itemId) total++;

            InventoryController cargo = mecha.GetCompo<InventoryController>();
            if (cargo != null && cargo.Inventory != null) total += cargo.Inventory.CountOf(itemId);
        }

        return total;
    }

    private static int CountIn(MechaRecord record, uint itemId)
    {
        if (record == null) return 0;

        int total = 0;
        for (int s = 0; s < MechaRecord.Slots.Length; s++)
        {
            ItemStack stack = record.GetEquipped(MechaRecord.Slots[s]);
            if (stack.itemId == itemId) total += stack.count;
        }

        for (int i = 0; i < record.Cargo.Count; i++)
            if (record.Cargo[i].itemId == itemId) total += record.Cargo[i].count;

        return total;
    }

    /// <summary>출격할 수 있는 기체 — 코어와 팔 무기(도구 말고) 하나 이상. 탄은 따지지 않는다(창고에서 싣는다).</summary>
    public static bool CanSortie(Player mecha)
    {
        EquipmentController equipment = mecha != null ? mecha.GetCompo<EquipmentController>() : null;
        if (equipment == null || equipment.Get(EquipSlotType.Core) == null) return false;

        return equipment.Get(EquipSlotType.ArmLeft) is PlayerWeaponDataSO || equipment.Get(EquipSlotType.ArmRight) is PlayerWeaponDataSO;
    }

    public static bool CanSortie(MechaRecord record)
    {
        if (record == null || !record.HasCore) return false;

        return record.GetEquipped(EquipSlotType.ArmLeft).Resolve() is PlayerWeaponDataSO
               || record.GetEquipped(EquipSlotType.ArmRight).Resolve() is PlayerWeaponDataSO;
    }

    /// <summary>보급 기체를 <paramref name="origin"/> 근처 빈자리에 세운다(타지 않는다). 조건이 아니면 null.</summary>
    public static Player Grant(Vector2 origin)
    {
        if (!IsAvailable()) return null;

        PlayerPilot pilot = PlayerPilot.Local;
        List<ItemStack> leftover = new();
        PlayerProfile profile = pilot.Profile;
        MechaRecord record = MechaRecord.FromLoadout(Loadout, (item, count) => Mathf.Max(0, count - Owns(profile, item.Id)));
        Player mecha = MechaSpawner.Current.Spawn(record, FindClearPosition(origin, Clearance), leftover);

        for (int i = 0; i < leftover.Count; i++)
            StorageRoute.Store(leftover[i], pilot.Profile, markNew: false);

        if (mecha != null) Toast.Show(Localization.Get("ui.supply.granted", "보급 기체가 섰습니다"));
        return mecha;
    }

    /// <summary>다른 기체와 <paramref name="clearance"/> 떨어진 자리. 겹치면 옆으로 비켜 찾고, 못 찾으면 <paramref name="origin"/>.</summary>
    public static Vector2 FindClearPosition(Vector2 origin, float clearance)
    {
        Player[] mechas = Object.FindObjectsByType<Player>(FindObjectsSortMode.None);

        for (int step = 0; step < 12; step++)
        {
            float side = step % 2 == 0 ? 1f : -1f;
            Vector2 candidate = origin + Vector2.right * (side * ((step + 1) / 2) * clearance);

            bool clear = true;
            for (int i = 0; i < mechas.Length && clear; i++)
                clear = ((Vector2)mechas[i].transform.position - candidate).sqrMagnitude >= clearance * clearance;

            if (clear) return candidate;
        }

        return origin;
    }
}
