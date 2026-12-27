using UnityEngine;

/// <summary>
/// 기체 치트. 정식 장착 경로(<see cref="ItemInstanceRegistry.CreateStack"/> → <see cref="EquipmentController.Equip(EquipSlotType, ItemStack)"/>)만 부른다.
/// 시험 무기 = <c>Item_PlayerWeapon_PartBreaker</c>(1010) — 드롭·상점·제작 목록 어디에도 없다. 같은 무기를 단 템플릿 <c>08.SO/Mecha/Loadout_PartBreak</c>.
/// </summary>
internal static class MechaCheats
{
    private const string Category = "기체";
    private const uint PartBreakerId = 1010;

    [CheatInfo(Category)]
    private static string Info()
    {
        Player mecha = Target();
        if (mecha == null) return "대상 기체 없음";

        EquipmentController eq = mecha.GetCompo<EquipmentController>();
        if (eq == null) return mecha.name;

        return $"{mecha.name}{(mecha == PlayerPilot.LocalMecha ? " (탑승)" : " (세워 둠)")} · 좌 {NameOf(eq, EquipSlotType.ArmLeft)} · 우 {NameOf(eq, EquipSlotType.ArmRight)}";
    }

    [Cheat(Category, "시험 무기 장착(부위 파괴)", Order = 0,
        Tooltip = "지금 기체(탑승 중, 아니면 화면 가운데에 가까운 내 기체)의 좌·우 무기를 시험 파괴포로. 빼낸 무기는 개인 창고로")]
    private static void EquipPartBreaker()
    {
        Player mecha = Target();
        if (mecha == null) { Debug.LogWarning("[Cheat] 대상 기체가 없다."); return; }

        EquipmentController eq = mecha.GetCompo<EquipmentController>();
        if (eq == null) { Debug.LogWarning("[Cheat] 장비 컨트롤러가 없다."); return; }

        ItemDataSO weapon = ItemDatabaseSO.Instance.Get(PartBreakerId);
        if (weapon == null) { Debug.LogWarning($"[Cheat] 시험 무기({PartBreakerId})가 데이터베이스에 없다."); return; }

        // 뺄 무기가 창고에 다 들어가는지 먼저 — 못 넣으면 무기를 잃는다.
        int needed = NeedsStorage(eq, EquipSlotType.ArmLeft, weapon) + NeedsStorage(eq, EquipSlotType.ArmRight, weapon);
        if (needed > 0)
        {
            PlayerPilot pilot = PlayerPilot.Local;
            if (pilot == null) { Debug.LogWarning("[Cheat] 로컬 파일럿이 없어 뺀 무기를 둘 곳이 없다 — 중단."); return; }
            if (EmptySlots(pilot.Profile.Storage) < needed) { Debug.LogWarning($"[Cheat] 개인 창고 빈 칸이 {needed}개 필요하다 — 중단."); return; }
        }

        EquipArm(eq, EquipSlotType.ArmLeft, weapon);
        EquipArm(eq, EquipSlotType.ArmRight, weapon);
    }

    private static int NeedsStorage(EquipmentController eq, EquipSlotType slot, ItemDataSO weapon)
    {
        ItemStack old = eq.GetStack(slot);
        return old.IsEmpty || old.itemId == weapon.Id || SupplyMecha.IsSupplyPart(old.itemId) ? 0 : 1;
    }

    private static int EmptySlots(Inventory inv)
    {
        int n = 0;
        for (int i = 0; i < inv.FillLimit; i++)
            if (inv[i].IsEmpty) n++;
        return n;
    }

    private static void EquipArm(EquipmentController eq, EquipSlotType slot, ItemDataSO weapon)
    {
        ItemStack old = eq.GetStack(slot);
        if (!old.IsEmpty && old.itemId == weapon.Id) return;

        if (!eq.Equip(slot, ItemInstanceRegistry.CreateStack(weapon))) return;

        // 보급형 부품은 창고로 가지 않는다(보급 기체 것).
        PlayerPilot pilot = PlayerPilot.Local;
        if (old.IsEmpty || pilot == null || SupplyMecha.IsSupplyPart(old.itemId)) return;
        if (!pilot.Profile.Storage.AddStack(old))
            Debug.LogWarning($"[Cheat] 개인 창고가 차서 {old.Resolve()?.DisplayName}을 버렸다.");
    }

    // 탑승 중이면 그 기체. 아니면(주둔지 탑뷰) 화면 가운데에 가장 가까운 내 기체.
    private static Player Target()
    {
        if (PlayerPilot.LocalMecha != null) return PlayerPilot.LocalMecha;

        Camera cam = Camera.main;
        Vector2 center = cam != null ? (Vector2)cam.transform.position : Vector2.zero;

        Player best = null;
        float bestSqr = float.MaxValue;
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead || mecha.IsRemoteView) continue;

            float sqr = ((Vector2)mecha.transform.position - center).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = mecha; }
        }

        return best;
    }

    private static string NameOf(EquipmentController eq, EquipSlotType slot)
    {
        ItemDataSO data = eq.GetStack(slot).Resolve();
        return data != null ? data.DisplayName : "-";
    }
}
