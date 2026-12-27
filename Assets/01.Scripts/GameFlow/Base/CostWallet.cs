using System.Collections.Generic;

/// <summary>
/// <b>비용 지갑</b> — 기지 창고 + 한 사람의 개인 창고. 비용에 가공재(공용)와 특수 부품(개인)이 섞이므로,
/// 아이템마다 <see cref="StorageRoute.For"/>와 같은 규칙으로 어느 창고에서 낼지 정한다. 두 창고를 합쳐 세지 않는다.
///
/// 비용을 받는 API(건설·제작·수리·조립)는 전부 <see cref="Inventory"/> 대신 이것을 받는다 — 경로는 하나.
/// 만들기: <see cref="StorageRoute.WalletOf"/>, 로컬은 <see cref="StorageRoute.LocalWallet"/>. 치트처럼 임시 창고 하나로 낼 때는 <see cref="Single"/>.
/// </summary>
public sealed class CostWallet
{
    /// <summary>기지 물자(<see cref="ItemDataSO.IsBaseStock"/>)를 내는 창고.</summary>
    public Inventory Shared { get; }

    /// <summary>개인 물자(특수 부품 등)를 내는 창고. 없을 수 있다.</summary>
    public Inventory Personal { get; }

    /// <summary>지갑의 주인. 작업에 "건 사람"으로 남긴다. 0 = 없음(치트).</summary>
    public int OwnerId { get; }

    public CostWallet(Inventory shared, Inventory personal, int ownerId)
    {
        Shared = shared;
        Personal = personal;
        OwnerId = ownerId;
    }

    /// <summary>창고 하나로 둘 다 낸다(치트의 공짜 창고).</summary>
    public static CostWallet Single(Inventory inventory) => new(inventory, inventory, 0);

    public Inventory For(uint itemId) => StorageRoute.IsBaseStock(itemId) ? Shared : Personal;

    public int CountOf(uint itemId)
    {
        Inventory from = For(itemId);
        return from != null ? from.CountOf(itemId) : 0;
    }

    public bool Has(uint itemId, int count)
    {
        if (count <= 0) return true;
        Inventory from = For(itemId);
        return from != null && from.Has(itemId, count);
    }

    /// <summary>뺀다. 빼지 못하고 남은 개수를 돌려준다(<see cref="Inventory.Remove"/>와 같다).</summary>
    public int Remove(uint itemId, int count)
    {
        Inventory from = For(itemId);
        if (from == null) return count;
        int left = from.Remove(itemId, count);
        BaseCommands.MirrorSpent(from, itemId, count - left); // 게스트면 호스트 창고에서도
        return left;
    }

    /// <summary>넣는다. 못 넣은 개수를 돌려준다.</summary>
    public int Add(uint itemId, int count)
    {
        Inventory into = For(itemId);
        if (into == null) return count;
        int left = into.Add(itemId, count);
        BaseCommands.MirrorStored(into, itemId, count - left); // 게스트면 호스트 창고로도
        return left;
    }

    public bool CanAfford(IReadOnlyList<ItemAmount> cost)
    {
        if (cost == null) return true;
        for (int i = 0; i < cost.Count; i++)
            if (cost[i].IsValid && !Has(cost[i].item.Id, cost[i].count)) return false;
        return true;
    }

    public bool CanAfford(IReadOnlyList<ItemStack> cost)
    {
        if (cost == null) return true;
        for (int i = 0; i < cost.Count; i++)
            if (!cost[i].IsEmpty && !Has(cost[i].itemId, cost[i].count)) return false;
        return true;
    }

    /// <summary>다 낼 수 있을 때만 한꺼번에 뺀다.</summary>
    public bool TryPay(IReadOnlyList<ItemAmount> cost)
    {
        if (!CanAfford(cost)) return false;
        if (cost == null) return true;
        for (int i = 0; i < cost.Count; i++)
            if (cost[i].IsValid) Remove(cost[i].item.Id, cost[i].count);
        return true;
    }

    /// <summary>
    /// 돌려준다. 창고가 차서 넘친 것은 <b>센터타워 출고함</b>으로. 타워가 없을 때만 남은 것을 돌려준다(빈 스택 = 다 들어감) — 부르는 쪽이 떨어뜨린다.
    /// </summary>
    public ItemStack Refund(uint itemId, int count)
    {
        if (count <= 0) return ItemStack.Empty;

        int left = Add(itemId, count);
        if (left <= 0) return ItemStack.Empty;

        ItemStack rest = new(itemId, left);

        // 게스트의 출고함은 거울이라 덮인다 — 넘친 것도 호스트로 보내 호스트 쪽 Refund가 출고함에 둔다.
        if (BaseCommands.IsRemote && For(itemId) == Shared && BaseState.Current != null && Shared == BaseState.Current.Storage)
        {
            BaseCommands.MirrorStored(Shared, itemId, left);
            return ItemStack.Empty;
        }

        CenterTower core = CenterTower.Current;
        if (core != null && core.Building != null && core.Building.Record != null && BaseState.Current != null)
        {
            BaseState.Current.GetOutput(core.Building.Record.id).Add(rest);
            return ItemStack.Empty;
        }

        return rest;
    }
}
