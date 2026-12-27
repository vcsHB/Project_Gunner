/// <summary>
/// <b>어느 창고로 가나</b>. 창고는 둘이다.
///
/// | 창고 | 무엇 | 누구 것 |
/// |---|---|---|
/// | 기지 창고 <see cref="BaseState.Storage"/> | 기지 물자 — 재료·탄약·수리 키트(<see cref="ItemDataSO.IsBaseStock"/>) | 공용. 센터타워(맵에 하나)의 창고 |
/// | 개인 창고 <see cref="PlayerProfile.Storage"/> | 장비·모듈·특수 부품 | 플레이어 |
///
/// 벨트·출고함 받기·귀환한 짐·시작 구성이 전부 여기를 거친다. 비용은 두 창고를 함께 보는 지갑(<see cref="CostWallet"/>, <see cref="WalletOf"/>)으로 낸다.
/// 손으로 옮길 때는 두 창고가 서로의 것을 받지 않는다(<see cref="Inventory.Filter"/>).
/// </summary>
public static class StorageRoute
{
    public static bool IsBaseStock(uint itemId)
    {
        ItemDataSO data = ItemDatabaseSO.Instance != null ? ItemDatabaseSO.Instance.Get(itemId) : null;
        return data != null && data.IsBaseStock;
    }

    /// <summary>이 아이템이 갈 창고. 개인 것인데 주인이 없으면 null.</summary>
    public static Inventory For(uint itemId, PlayerProfile owner)
        => IsBaseStock(itemId) ? BaseState.Current.Storage : owner?.Storage;

    /// <summary>비용 지갑 — 기지 창고 + 그 사람의 개인 창고. 기지 물자는 기지 창고에서, 특수 부품 등은 개인 창고에서 낸다.</summary>
    public static CostWallet WalletOf(PlayerProfile owner)
        => new(BaseState.Current.Storage, owner?.Storage, owner != null ? owner.Id : 0);

    /// <summary>이 화면 주인의 지갑. 조종권이 없으면 기지 창고만.</summary>
    public static CostWallet LocalWallet => WalletOf(PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null);

    /// <summary>
    /// 맞는 창고에 넣는다. 넣지 못하고 <b>남은 것</b>을 돌려준다(빈 스택 = 전부 들어감). 들어간 것에 새 아이템 표시.
    /// </summary>
    public static ItemStack Store(ItemStack stack, PlayerProfile owner, bool markNew = true)
    {
        if (stack.IsEmpty) return ItemStack.Empty;

        Inventory into = For(stack.itemId, owner);
        if (into == null) return stack;

        if (stack.HasInstance)
        {
            if (!into.AddStack(stack)) return stack;
            if (markNew) Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
            return ItemStack.Empty;
        }

        int left = into.Add(stack.itemId, stack.count);
        BaseCommands.MirrorStored(into, stack.itemId, stack.count - left); // 게스트면 호스트 창고로도
        if (markNew && left < stack.count) Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
        return left <= 0 ? ItemStack.Empty : new ItemStack(stack.itemId, left);
    }

    /// <summary>
    /// 귀환한 기체의 적재함을 창고로 내린다(지휘 모드). <b>출격 보급품(탄약·수리 키트, <see cref="ItemDataSO.StaysInCargo"/>)은 남긴다</b> — 필드에서 적재함에서 쓰고, 다음 출격에 그대로 들고 간다.
    /// 창고가 차서 못 내린 것은 적재함에 그대로 둔다.
    /// </summary>
    public static void UnloadCargo(Player mecha, PlayerProfile owner)
    {
        InventoryController controller = mecha != null ? mecha.GetCompo<InventoryController>() : null;
        Inventory cargo = controller != null ? controller.Inventory : null;
        if (cargo == null) return;

        for (int i = 0; i < cargo.Capacity; i++)
        {
            ItemStack stack = cargo[i];
            if (stack.IsEmpty) continue;

            ItemDataSO data = ItemDatabaseSO.Instance != null ? ItemDatabaseSO.Instance.Get(stack.itemId) : null;
            if (data != null && data.StaysInCargo) continue;

            ItemStack left = Store(stack, owner);
            cargo.SetAt(i, left);
        }
    }

    /// <summary>기지 창고의 칸 거르개 — 기지 물자만.</summary>
    public static string BaseOnly(ItemStack stack)
        => IsBaseStock(stack.itemId) ? null : Localization.Get("ui.storage.baseOnly", "기지 창고에는 재료·탄약만 둡니다");

    /// <summary>개인 창고의 칸 거르개 — 기지 물자는 받지 않는다.</summary>
    public static string PersonalOnly(ItemStack stack)
        => IsBaseStock(stack.itemId) ? Localization.Get("ui.storage.personalOnly", "재료·탄약은 기지 창고로 갑니다") : null;
}
