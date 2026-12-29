using System.Collections.Generic;
using System.Text;

/// <summary>
/// 낱개 즉시 수리 — 기체에 <b>끼워져 있지 않은</b> 깎인 장비(창고·적재함 칸)를 그 자리에서 가득 채운다. 우클릭 메뉴 "수리"(<see cref="ItemContextActions"/>).
///
/// | 조건 | |
/// |---|---|
/// | 기지 | <see cref="SceneFlow.IsInBase"/>(주둔지·확보 지역) — 그 밖의 필드는 R + 키트(부위 체력)만 |
/// | 시설 | 돌아가는 수리 시설(<see cref="RepairBay"/>)이 하나라도 있다. 비어 있을 필요는 없다(시설의 시간 작업과 따로) |
/// | 칸 | 장착 칸(<see cref="EquipmentController"/>)이 아니다 — 끼운 파츠는 시설 수리(시간 작업)로 |
/// | | 파츠 안 모듈 칸(<see cref="ModdableItemInstance"/>)도 아니다 — 모듈은 개체 번호가 없어 지금도 빠지지만, 생겨도 끼운 채로는 안 고친다 |
///
/// 비용 = 시설 견적 식(<see cref="RepairQuote.AddCostOf"/>) × <see cref="InstantMultiplier"/> — 기다리지 않는 값. 정수. 지갑은 로컬(<see cref="StorageRoute.LocalWallet"/>).
/// </summary>
public static class ItemRepair
{
    /// <summary>즉시 수리 배율. 시설(배율 1, 시간 작업)보다 비싸야 떼었다 고치고 다시 끼우는 우회가 이득이 아니다.</summary>
    public const int InstantMultiplier = 2;

    /// <summary>이 칸의 아이템이 낱개 수리 대상인가(깎인 장비, 장착 칸 아님). 시설·주둔지 조건은 보지 않는다.</summary>
    public static bool IsCandidate(IItemSlotContainer container, ItemStack stack, out ItemInstance instance)
    {
        instance = null;
        if (container == null || container is EquipmentController || container is ModdableItemInstance || stack.IsEmpty || stack.instanceId == 0) return false;
        if (!ItemInstanceRegistry.TryGet(stack.instanceId, out instance) || !instance.HasDurability) return false;
        return instance.Durability < instance.MaxDurability;
    }

    /// <summary>즉시 수리 비용.</summary>
    public static void Quote(ItemInstance instance, List<ItemStack> cost)
    {
        cost.Clear();
        if (instance == null) return;
        RepairQuote.AddCostOf(instance.Data, instance.MaxDurability - instance.Durability, InstantMultiplier, cost);
    }

    public static bool AnyBay()
    {
        foreach (RepairBay bay in UnityEngine.Object.FindObjectsByType<RepairBay>(UnityEngine.FindObjectsSortMode.None))
            if (bay != null && bay.Building != null && bay.Building.Record != null && bay.Building.IsOperational) return true;
        return false;
    }

    /// <summary>할 수 있으면 null, 아니면 이유.</summary>
    public static string Check(List<ItemStack> cost, CostWallet wallet)
    {
        if (!SceneFlow.IsInBase) return Localization.Get("ui.item.action.repair.garrison", "기지에서만");
        if (!AnyBay()) return Localization.Get("ui.item.action.repair.noBay", "수리 시설 없음");
        if (wallet == null || !wallet.CanAfford(cost)) return Localization.Get("ui.repair.cost", "재료가 모자랍니다");
        return null;
    }

    /// <summary>내고 가득 채운다. 그 사이 조건이 바뀌었으면 아무것도 하지 않는다.</summary>
    public static bool TryRepair(IItemSlotContainer container, int slotKey, CostWallet wallet)
    {
        if (container == null) return false;
        if (!IsCandidate(container, container.Peek(slotKey), out ItemInstance instance)) return false;

        List<ItemStack> cost = new();
        Quote(instance, cost);
        if (Check(cost, wallet) != null) return false;

        for (int i = 0; i < cost.Count; i++)
            wallet.Remove(cost[i].itemId, cost[i].count);

        instance.RepairFull();
        Toast.Show(Localization.Format("ui.item.action.repair.done", "{0} 수리 완료", instance.Data != null ? instance.Data.DisplayName : "?"));
        return true;
    }

    /// <summary>메뉴 줄 글 — "수리 · 구리 3 · 납 2".</summary>
    public static string Label(List<ItemStack> cost)
    {
        StringBuilder sb = new(ItemText.Label("action.repair", "수리"));
        for (int i = 0; i < cost.Count; i++)
        {
            ItemDataSO data = cost[i].Resolve();
            sb.Append(" · ").Append(data != null ? data.DisplayName : "?").Append(' ').Append(cost[i].count);
        }
        return sb.ToString();
    }
}
