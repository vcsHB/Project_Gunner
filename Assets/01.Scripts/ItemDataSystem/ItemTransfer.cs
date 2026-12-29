using UnityEngine;

/// <summary>
/// 칸에서 칸으로 아이템을 옮긴다. 병합·스왑·분할 규칙이 전부 여기 한 곳에 있다.
///
/// 어느 단계에서 실패하든 원래 자리로 되돌린다. 드래그 도중 아이템이 사라지는 게 제일 나쁘다.
/// </summary>
public static class ItemTransfer
{
    /// <summary>실제로 옮기지 않고 가능한지만 본다. 호버 피드백용.</summary>
    public static bool CanMove(IItemSlotContainer from, int fromKey,
        IItemSlotContainer to, int toKey, int count, out string reason)
    {
        reason = string.Empty;

        if (from == null || to == null)
        {
            reason = "컨테이너가 없습니다.";
            return false;
        }

        if (ReferenceEquals(from, to) && fromKey == toKey) return false;

        // 필드 적재함 ↔ 적재함 금지 — 협동 거울·병렬 창 사이에서 복제가 났다. 내 적재함을 거친다.
        if (!ReferenceEquals(from, to) && from is Inventory fromInv && to is Inventory toInv && fromInv.IsLootBox && toInv.IsLootBox)
        {
            reason = Localization.Get("ui.inventory.lootToLoot", "적재함끼리는 바로 못 옮깁니다 — 내 적재함을 거치세요");
            return false;
        }

        ItemStack source = from.Peek(fromKey);
        if (source.IsEmpty)
        {
            reason = "빈 칸입니다.";
            return false;
        }

        count = Mathf.Clamp(count, 1, source.count);

        if (!from.CanTake(fromKey, out reason)) return false;
        if (!to.CanAccept(toKey, source, out reason)) return false;

        ItemStack target = to.Peek(toKey);
        if (target.IsEmpty || target.CanMergeWith(source)) return true;

        // 다른 아이템이 있으면 자리를 바꿔야 하는데, 일부만 들고 있으면 남은 게 갈 곳이 없다.
        if (count < source.count)
        {
            reason = "나눠서 옮길 수 없는 자리입니다.";
            return false;
        }

        return from.CanAccept(fromKey, target, out reason);
    }

    /// <summary>
    /// count만큼 옮긴다. 전부 못 옮겨도 옮긴 게 있으면 true.
    /// </summary>
    public static bool Move(IItemSlotContainer from, int fromKey,
        IItemSlotContainer to, int toKey, int count)
    {
        if (!CanMove(from, fromKey, to, toKey, count, out _)) return false;

        ItemStack source = from.Peek(fromKey);
        count = Mathf.Clamp(count, 1, source.count);

        ItemStack target = to.Peek(toKey);
        bool needSwap = !target.IsEmpty && !target.CanMergeWith(source);

        ItemStack moving = from.Take(fromKey, count);
        if (moving.IsEmpty) return false;

        return needSwap
            ? Swap(from, fromKey, to, toKey, moving, target)
            : Merge(from, fromKey, to, toKey, moving);
    }

    /// <summary>전량 이동 + 자리 교환.</summary>
    private static bool Swap(IItemSlotContainer from, int fromKey,
        IItemSlotContainer to, int toKey, ItemStack moving, ItemStack target)
    {
        ItemStack swapped = to.Take(toKey, target.count);

        ItemStack rejected = to.Place(toKey, moving);
        if (!rejected.IsEmpty)
        {
            // 넣기 실패. 양쪽 다 원래대로 되돌린다.
            Rescue(to.Place(toKey, swapped), from, to);
            Rescue(from.Place(fromKey, rejected), from, to);
            return false;
        }

        ItemStack returned = from.Place(fromKey, swapped);
        if (returned.IsEmpty) return true;

        // CanMove에서 확인했지만, 교체 도중 칸 수가 바뀌는 식으로 자리가 사라질 수 있다. 잃지는 않는다.
        Rescue(returned, from, to);
        return true;
    }

    private static bool Merge(IItemSlotContainer from, int fromKey,
        IItemSlotContainer to, int toKey, ItemStack moving)
    {
        ItemStack leftover = to.Place(toKey, moving);
        if (leftover.IsEmpty) return true;

        // 칸이 꽉 차서 일부만 들어갔다. 나머지는 원래 자리로.
        Rescue(from.Place(fromKey, leftover), from, to);

        // 하나도 못 옮겼으면 실패로 본다.
        return leftover.count < moving.count;
    }

    /// <summary>
    /// 제자리로 못 돌아간 스택. 양쪽 중 적재함이 있으면 빈 데 넣고, 그래도 남으면 이 화면 조종권 발밑에 떨군다.
    /// 어디에도 못 두면 에러 — 조용히 사라지는 길은 없다.
    /// </summary>
    private static void Rescue(ItemStack stack, IItemSlotContainer from, IItemSlotContainer to)
    {
        if (stack.IsEmpty) return;

        if (TryAddAnywhere(from as Inventory, ref stack) || TryAddAnywhere(to as Inventory, ref stack))
            return;

        // 지휘 모드에서 세워 둔 기체를 들여다보는 중이면 그 기체 발밑(InventoryOwner). 탄 기체가 있으면 그것.
        Transform anchor = InventoryOwner.Current != null ? InventoryOwner.Current.transform
            : PlayerPilot.Local != null ? PlayerPilot.Local.transform : null;

        if (anchor != null)
        {
            Debug.LogWarning($"[ItemTransfer] 되돌릴 자리가 없어 발밑에 떨궜습니다. (아이템 {stack.itemId} x{stack.count})");
            WorldItemSpawner.Spawn(stack, anchor.position);
            return;
        }

        Debug.LogError($"[ItemTransfer] 되돌릴 자리도 떨굴 곳도 없습니다. (아이템 {stack.itemId} x{stack.count})");
    }

    private static bool TryAddAnywhere(Inventory inventory, ref ItemStack stack)
    {
        if (inventory == null) return false;

        if (stack.HasInstance)
        {
            if (!inventory.AddStack(stack)) return false;
            stack = ItemStack.Empty;
            return true;
        }

        int left = inventory.Add(stack.itemId, stack.count);
        stack = left > 0 ? new ItemStack(stack.itemId, left) : ItemStack.Empty;
        return stack.IsEmpty;
    }

    /// <summary>
    /// Shift+클릭. 칸 하나를 통째로 <paramref name="to"/> 적재함으로 — 겹칠 수 있는 데 먼저, 그다음 빈 칸.
    /// 다 못 넣으면 남은 것은 제자리에 남는다. 하나도 못 옮겼으면 false와 이유.
    /// </summary>
    public static bool QuickMove(IItemSlotContainer from, int fromKey, Inventory to, out string reason)
    {
        reason = string.Empty;
        if (from == null || to == null || ReferenceEquals(from, to)) return false;

        ItemStack source = from.Peek(fromKey);
        if (source.IsEmpty) return false;

        if (!from.CanTake(fromKey, out reason)) return false;
        if (!to.Accepts(source, out reason)) return false;

        ItemStack moving = from.Take(fromKey, source.count);
        if (moving.IsEmpty) return false;

        if (moving.HasInstance)
        {
            if (to.AddStack(moving)) return true;

            Rescue(from.Place(fromKey, moving), from, to);
            reason = Localization.Get("ui.inventory.full", "공간이 없습니다");
            return false;
        }

        int left = to.Add(moving.itemId, moving.count);
        if (left <= 0) return true;

        Rescue(from.Place(fromKey, new ItemStack(moving.itemId, left)), from, to);

        if (left < moving.count) return true;

        reason = Localization.Get("ui.inventory.full", "공간이 없습니다");
        return false;
    }

    /// <summary>
    /// Alt 드래그로 반을 떼어 갈 때 <b>떼어 가는</b> 개수. 홀수면 원래 칸에 큰 쪽이 남는다(5 → 2를 들고 3이 남는다).
    /// 1개짜리는 통째로 든다.
    /// </summary>
    public static int GetHalfCount(ItemStack stack)
        => stack.IsEmpty ? 0 : Mathf.Max(1, stack.count / 2);
}
