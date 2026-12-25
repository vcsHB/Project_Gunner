using System.Collections.Generic;

/// <summary>
/// 아이템의 <b>재료 가치</b> — 결과 화면의 "잃은 가치"(<see cref="RunResult.LostValue"/>). 정수.
///
/// 근거는 수리 견적(<see cref="RepairQuote"/>)과 같은 재료 구성(<see cref="ItemDataSO.Composition"/>) 하나 — 따로 가격표를 두지 않는다.
///
/// | 아이템 | 가치 |
/// |---|---|
/// | 구성이 있음(파츠·무기·모듈·고철) | 구성 × 개수. 무기에 꽂힌 모듈도 더한다 |
/// | 구성 없음 + 재료·특수 부품 | 그 자체 × 개수 |
/// | 구성 없음 그 밖(탄·보급형 부품·수리 키트) | 0 |
///
/// 개량 단계에 든 재료는 넣지 않는다(개체에 남은 재료가 아니다).
/// </summary>
public static class ItemValue
{
    /// <summary><paramref name="stack"/>의 가치를 재료별로 <paramref name="into"/>에 더한다(같은 재료는 한 칸).</summary>
    public static void Add(ItemStack stack, List<ItemStack> into)
    {
        if (stack.IsEmpty || into == null) return;

        ItemDataSO data = stack.Resolve();
        if (data == null) return;

        AddData(data, stack.count, into);

        if (stack.instanceId != 0 && ItemInstanceRegistry.TryGet(stack.instanceId, out ItemInstance instance) && instance is ModdableItemInstance moddable)
        {
            foreach (KeyValuePair<ModuleSlotType, ModuleDataSO> pair in moddable.Modules)
                if (pair.Value != null) AddData(pair.Value, 1, into);
        }
    }

    /// <summary>이미 잰 가치 한 칸(재료, 개수)을 <paramref name="into"/>에 더한다.</summary>
    public static void AddAmount(ItemStack amount, List<ItemStack> into)
    {
        if (amount.IsEmpty || into == null) return;
        AddTo(into, amount.itemId, amount.count);
    }

    /// <summary>재료 개수의 합.</summary>
    public static int Total(List<ItemStack> value)
    {
        int total = 0;
        for (int i = 0; i < value.Count; i++) total += value[i].count;
        return total;
    }

    private static void AddData(ItemDataSO data, int count, List<ItemStack> into)
    {
        IReadOnlyList<ItemAmount> composition = data.Composition;
        if (composition.Count > 0)
        {
            for (int i = 0; i < composition.Count; i++)
            {
                ItemAmount entry = composition[i];
                if (entry.IsValid && entry.item.IsRegistered) AddTo(into, entry.item.Id, entry.count * count);
            }
            return;
        }

        if (data is MaterialDataSO || data is SalvageDataSO) AddTo(into, data.Id, count);
    }

    private static void AddTo(List<ItemStack> into, uint itemId, int count)
    {
        if (count <= 0) return;

        for (int i = 0; i < into.Count; i++)
        {
            if (into[i].itemId != itemId) continue;
            into[i] = new ItemStack(itemId, into[i].count + count);
            return;
        }

        into.Add(new ItemStack(itemId, count));
    }
}
