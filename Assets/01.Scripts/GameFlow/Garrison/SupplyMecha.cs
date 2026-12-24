using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>보급 기체</b> — 출격할 수 있는 기체가 하나도 없을 때 센터타워 창(<see cref="PopupCenterTower"/>)·조립기(<see cref="AssemblyStation"/>)에서 무료로 받는다. 횟수 제한 없음.
///
/// | | |
/// |---|---|
/// | 구성 | <see cref="GarrisonLoadoutSO.SupplyMecha"/>(새 게임 구성의 칸) — 보급형 코어·헌터(왼팔)·추진체 + 소구경 탄 60 |
/// | 조건 | 주둔지 · 씬의 기체(탄 것 포함)·격납 기록·건너온 기록 어디에도 "코어 + 팔 무기"가 없음(<see cref="CanSortie(Player)"/>) |
/// | 창고 | 쓸 만한 부품이 창고에 있어도 준다 — 조건은 기체만 본다 |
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

        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsDead && CanSortie(mecha)) return false;

        return true;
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
        Player mecha = MechaSpawner.Current.Spawn(MechaRecord.FromLoadout(Loadout), FindClearPosition(origin, Clearance), leftover);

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
