using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>보급 기체</b> — 출격할 수 있는 기체가 하나도 없을 때 센터타워 창(<see cref="PopupCenterTower"/>)·조립기(<see cref="AssemblyStation"/>)에서 무료로 받는다. 횟수 제한 없음.
///
/// | | |
/// |---|---|
/// | 구성 | <see cref="GarrisonLoadoutSO.SupplyMecha"/>(새 게임 구성의 칸) — 보급형 코어·헌터(왼팔)·추진체 + 소구경 탄 60 |
/// | 조건 | 주둔지 · 씬의 기체(탄 것 포함)·격납 기록·건너온 기록 어디에도 "코어 + 팔 무기"가 없음(<see cref="CanSortie(Player)"/>) — 이것 하나 |
/// | 부품 묶기 | 보급형 부품(<see cref="IsSupplyPart"/>)은 기체 칸에서 빼기·옮기기·바꾸기·버리기 불가, 다른 칸에 끼우기 불가(<see cref="EquipmentController.IsSupplyBound"/>) |
/// | 창고 | 쓸 만한 부품이 창고에 있어도 준다 — 조건은 기체만 본다 |
/// | 탄 | 채워 주기 — 구성의 탄 수 − 이미 가진 수(<see cref="Owns"/>: 창고·적재함·안전 슬롯·주둔지 바닥), 0 아래면 안 줌 |
///
/// 묶기 = 농사 막기(10-4 리뷰). 받은 기체는 부품을 못 빼니 늘 출격 가능 → 있는 동안 두 번째는 없다. 잃으면(필드 파괴·파츠 파괴) 다시 받는다 —
/// 창고에 뭐가 있든 갇히지 않는다. 앞서 쓴 "무기가 어디에도 없음" 조건은 바닥 버리기·안전 슬롯으로 새고, 코어 없이 무기만 있을 때 막아서 뺐다.
///
/// 보급형 부품은 재료 구성이 비어 있다 — 분해·잃은 가치·수리비 0, 제작 목록에 안 뜸(<see cref="ItemValue"/>).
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
            if (mecha != null && !mecha.IsDead && !mecha.IsRemoteView && CanSortie(mecha)) return false;

        return true;
    }

    /// <summary>보급 기체 구성의 장착 부품인가 — 보급형 코어·헌터·추진체. 기체 칸에 묶인다.</summary>
    public static bool IsSupplyPart(uint itemId)
    {
        MechaLoadoutSO loadout = Loadout;
        if (itemId == 0 || loadout == null) return false;

        IReadOnlyList<MechaLoadoutSO.Entry> entries = loadout.Entries;
        for (int i = 0; i < entries.Count; i++)
            if (entries[i].IsValid && entries[i].item.Id == itemId) return true;
        return false;
    }

    /// <summary>가진 수 — 기지·개인 창고 + 씬 기체(장착·적재함·안전 슬롯) + 격납·건너온 기록(장착·적재함·안전 슬롯) + 주둔지 바닥 아이템.</summary>
    public static int Owns(PlayerProfile profile, uint itemId)
    {
        int total = BaseState.Current != null ? BaseState.Current.Storage.CountOf(itemId) : 0;
        if (profile == null) return total;

        total += profile.Storage.CountOf(itemId);
        if (profile.Sortie != null) total += CountIn(profile.Sortie, itemId);
        for (int i = 0; i < profile.Hangar.Count; i++) total += CountIn(profile.Hangar[i], itemId);

        // 남의 기체(비춤)는 뺀다.
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead || mecha.IsRemoteView) continue;

            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            if (equipment != null)
                for (int s = 0; s < MechaRecord.Slots.Length; s++)
                    if (equipment.Get(MechaRecord.Slots[s]) is ItemDataSO data && data.Id == itemId) total++;

            InventoryController cargo = mecha.GetCompo<InventoryController>();
            if (cargo != null && cargo.Inventory != null) total += cargo.Inventory.CountOf(itemId);
            if (cargo != null && cargo.SafeSlot != null) total += cargo.SafeSlot.CountOf(itemId);
        }

        // 바닥에 버린 것 — 버리고 받고 줍는 탄 농사 막기.
        foreach (WorldItem item in Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
            if (item != null && item.Stack.itemId == itemId) total += item.Stack.count;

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
        for (int i = 0; i < record.SafeSlot.Count; i++)
            if (record.SafeSlot[i].itemId == itemId) total += record.SafeSlot[i].count;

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
