using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 칸 기반 인벤토리. MonoBehaviour가 아니라 순수 로직이라 테스트와 저장이 쉽다.
/// UI는 OnSlotChangedEvent만 구독하면 된다.
/// </summary>
public class Inventory : IItemSlotContainer
{
    public event Action<int> OnSlotChangedEvent;

    /// <summary>칸 수 자체가 바뀌었을 때. UI는 전체를 다시 그려야 한다.</summary>
    public event Action OnCapacityChangedEvent;

    private ItemStack[] _slots;

    public Inventory(int capacity)
    {
        _slots = new ItemStack[Mathf.Max(1, capacity)];
    }

    public int Capacity => _slots.Length;

    /// <summary>찬 칸 수.</summary>
    public int UsedSlots
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _slots.Length; i++) if (!_slots[i].IsEmpty) n++;
            return n;
        }
    }

    /// <summary>
    /// 코드가 채우는 경로(<see cref="Add"/>·<see cref="AddStack"/>·<see cref="CanAdd"/>·<see cref="FindEmptySlot"/>·<see cref="CanAccept"/>)가 쓰는 칸 수.
    /// 줄어들 예정인 적재함(<see cref="InventoryController"/>가 프레임 끝까지 미룸)은 잘릴 칸에 새로 넣지 않는다. 기본 = 전부.
    /// </summary>
    public int FillLimit
    {
        get => Mathf.Min(_fillLimit, _slots.Length);
        set => _fillLimit = Mathf.Max(1, value);
    }

    private int _fillLimit = int.MaxValue;

    /// <summary>
    /// 보기만 하는 칸들. 드래그·놓기·꺼내기(<see cref="IItemSlotContainer"/> 경로)가 전부 막힌다 — 결과 화면의 "잃은 것"처럼
    /// 이미 내 것이 아닌 스택을 늘어놓을 때. 코드에서 채우는 <see cref="AddStack"/>·<see cref="SetAt"/>은 막지 않는다.
    /// </summary>
    public bool IsReadOnly { get; set; }

    /// <summary>필드 적재함(잔해·상자) 칸 — 적재함끼리는 바로 못 옮긴다(<see cref="ItemTransfer.CanMove"/>, 내 적재함을 거친다). <see cref="LootContainer"/>가 켠다.</summary>
    public bool IsLootBox { get; set; }

    public static string ReadOnlyReason => Localization.Get("ui.inventory.readonly", "꺼낼 수 없습니다");

    /// <summary>
    /// 받을 수 있는 아이템을 가린다 — 못 받으면 이유, 받으면 null. 비우면 가리지 않는다.
    /// 손으로 옮기는 경로(<see cref="CanAccept"/>·<see cref="ItemTransfer.QuickMove"/>)만 본다 — 코드가 채우는 <see cref="Add"/>·<see cref="AddStack"/>은 부르는 쪽이 맞는 곳을 고른다(<see cref="StorageRoute"/>).
    /// </summary>
    public Func<ItemStack, string> Filter { get; set; }

    /// <summary>한 칸에 겹치는 수 배율(겹치는 아이템만). 기지 창고 = 20(재료 50 → 1000). 적재함 등은 1.</summary>
    public int StackScale { get; set; } = 1;

    /// <summary>이 아이템을 받는 칸인가(<see cref="Filter"/>).</summary>
    public bool Accepts(ItemStack stack, out string reason)
    {
        reason = Filter != null && !stack.IsEmpty ? Filter(stack) : null;
        if (reason == null) { reason = string.Empty; return true; }
        return false;
    }

    /// <summary>
    /// 칸 수를 바꾼다. 가방을 끼고 빼는 식으로 스탯이 변할 때 호출한다.
    ///
    /// 줄어들면 잘려나간 칸의 아이템을 남은 칸으로 밀어 넣고,
    /// 그래도 못 넣은 것은 overflow에 담아 돌려준다. 조용히 지우지 않는다.
    /// </summary>
    public void Resize(int newCapacity, List<ItemStack> overflow = null)
    {
        newCapacity = Mathf.Max(1, newCapacity);
        if (newCapacity == _slots.Length) return;

        ItemStack[] old = _slots;
        int keep = Mathf.Min(old.Length, newCapacity);

        _slots = new ItemStack[newCapacity];
        Array.Copy(old, _slots, keep);

        for (int i = keep; i < old.Length; i++)
        {
            if (old[i].IsEmpty) continue;

            ItemStack left = PlaceAnywhere(old[i]);
            if (!left.IsEmpty)
                overflow?.Add(left);
        }

        OnCapacityChangedEvent?.Invoke();
    }

    /// <summary>빈 자리를 찾아 넣고 남은 것을 반환한다.</summary>
    private ItemStack PlaceAnywhere(ItemStack stack)
    {
        for (int i = 0; i < _slots.Length && !stack.IsEmpty; i++)
            stack = Place(i, stack);

        return stack;
    }

    public ItemStack this[int index] => IsValidIndex(index) ? _slots[index] : ItemStack.Empty;

    /// <summary>
    /// 개체 상태를 가진 아이템을 넣는다. 겹칠 수 없으므로 빈 칸이 하나 필요하다.
    /// 인스턴스가 없는 스택을 넘기면 Add로 넘긴다.
    /// </summary>
    public bool AddStack(ItemStack stack)
    {
        if (stack.IsEmpty) return false;

        if (!stack.HasInstance)
            return Add(stack.itemId, stack.count) == 0;

        int limit = FillLimit;
        for (int i = 0; i < limit; i++)
        {
            if (!_slots[i].IsEmpty) continue;

            _slots[i] = new ItemStack(stack.itemId, 1, stack.instanceId);
            OnSlotChangedEvent?.Invoke(i);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 넣을 수 있는 만큼 넣고 <b>넣지 못하고 남은 개수</b>를 반환한다.
    /// 0이면 전부 들어간 것이다.
    /// </summary>
    public int Add(uint itemId, int count)
    {
        if (itemId == 0 || count <= 0) return count;

        // 개체 상태가 있는 아이템은 인스턴스를 잃어버리게 되므로 이 경로로 들어오면 안 된다.
        if (RequiresInstance(itemId))
        {
            Debug.LogError($"[Inventory] Id {itemId}는 개체 상태를 갖는 아이템입니다. AddStack을 쓰세요.");
            return count;
        }

        int maxStack = GetMaxStack(itemId);
        int limit = FillLimit;

        // 이미 있는 칸부터 채워야 칸이 헤프게 소모되지 않는다.
        for (int i = 0; i < limit && count > 0; i++)
        {
            if (_slots[i].itemId != itemId || _slots[i].count >= maxStack) continue;

            int space = maxStack - _slots[i].count;
            int moved = Mathf.Min(space, count);

            _slots[i].count += moved;
            count -= moved;
            OnSlotChangedEvent?.Invoke(i);
        }

        for (int i = 0; i < limit && count > 0; i++)
        {
            if (!_slots[i].IsEmpty) continue;

            int moved = Mathf.Min(maxStack, count);

            _slots[i] = new ItemStack(itemId, moved);
            count -= moved;
            OnSlotChangedEvent?.Invoke(i);
        }

        return count;
    }

    /// <summary>제거하지 못하고 남은 개수를 반환한다. 0이면 전부 제거된 것이다.</summary>
    public int Remove(uint itemId, int count)
    {
        if (itemId == 0 || count <= 0) return count;

        // 뒤에서부터 빼야 앞쪽 칸의 배치가 덜 흔들린다.
        for (int i = _slots.Length - 1; i >= 0 && count > 0; i--)
        {
            if (_slots[i].itemId != itemId) continue;

            int moved = Mathf.Min(_slots[i].count, count);

            _slots[i].count -= moved;
            count -= moved;

            if (_slots[i].count <= 0)
                _slots[i] = ItemStack.Empty;

            OnSlotChangedEvent?.Invoke(i);
        }

        return count;
    }

    public bool RemoveAt(int index, int count)
    {
        if (!IsValidIndex(index) || _slots[index].IsEmpty || count <= 0) return false;
        if (_slots[index].count < count) return false;

        _slots[index].count -= count;
        if (_slots[index].count <= 0)
            _slots[index] = ItemStack.Empty;

        OnSlotChangedEvent?.Invoke(index);
        return true;
    }

    public bool SetAt(int index, ItemStack stack)
    {
        if (!IsValidIndex(index)) return false;

        _slots[index] = stack.count <= 0 ? ItemStack.Empty : stack;
        OnSlotChangedEvent?.Invoke(index);
        return true;
    }

    public int CountOf(uint itemId)
    {
        int total = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i].itemId == itemId)
                total += _slots[i].count;
        }

        return total;
    }

    public bool Has(uint itemId, int count = 1) => CountOf(itemId) >= count;

    /// <summary>넣을 여유가 있는지. 실제로 넣지는 않는다.</summary>
    public bool CanAdd(uint itemId, int count)
    {
        if (itemId == 0 || count <= 0) return false;

        int maxStack = GetMaxStack(itemId);
        int space = 0;
        int limit = FillLimit;

        for (int i = 0; i < limit; i++)
        {
            if (_slots[i].IsEmpty)
                space += maxStack;
            else if (_slots[i].itemId == itemId)
                space += maxStack - _slots[i].count;

            if (space >= count) return true;
        }

        return false;
    }

    public bool Swap(int a, int b)
    {
        if (!IsValidIndex(a) || !IsValidIndex(b) || a == b) return false;

        (_slots[a], _slots[b]) = (_slots[b], _slots[a]);

        OnSlotChangedEvent?.Invoke(a);
        OnSlotChangedEvent?.Invoke(b);
        return true;
    }

    public void Clear()
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i].IsEmpty) continue;

            _slots[i] = ItemStack.Empty;
            OnSlotChangedEvent?.Invoke(i);
        }
    }

    #region IItemSlotContainer

    public ItemStack Peek(int slotKey) => this[slotKey];

    /// <summary>첫 빈 칸. 없으면 -1. 분할한 것을 내려놓을 자리를 찾는다.</summary>
    public int FindEmptySlot()
    {
        int limit = FillLimit;
        for (int i = 0; i < limit; i++)
        {
            if (_slots[i].IsEmpty) return i;
        }

        return -1;
    }

    public bool CanTake(int slotKey, out string reason)
    {
        if (IsReadOnly)
        {
            reason = ReadOnlyReason;
            return false;
        }

        reason = string.Empty;
        return IsValidIndex(slotKey);
    }

    public bool CanAccept(int slotKey, ItemStack stack, out string reason)
    {
        reason = string.Empty;

        if (IsReadOnly)
        {
            reason = ReadOnlyReason;
            return false;
        }

        if (!IsValidIndex(slotKey) || slotKey >= FillLimit)
        {
            reason = "없는 칸입니다.";
            return false;
        }

        if (stack.IsEmpty)
        {
            reason = "빈 아이템입니다.";
            return false;
        }

        // 일반 인벤토리 칸은 종류를 가리지 않는다. 창고처럼 가리는 곳만 Filter를 단다.
        return Accepts(stack, out reason);
    }

    public ItemStack Take(int slotKey, int count)
    {
        if (IsReadOnly || !IsValidIndex(slotKey) || count <= 0) return ItemStack.Empty;

        ItemStack slot = _slots[slotKey];
        if (slot.IsEmpty) return ItemStack.Empty;

        // 개체 상태가 있는 아이템은 쪼갤 수 없다. 인스턴스가 하나뿐이기 때문이다.
        count = slot.HasInstance ? slot.count : Mathf.Clamp(count, 1, slot.count);

        ItemStack taken = new(slot.itemId, count, slot.instanceId);

        slot.count -= count;
        _slots[slotKey] = slot.count <= 0 ? ItemStack.Empty : slot;
        OnSlotChangedEvent?.Invoke(slotKey);

        return taken;
    }

    public ItemStack Place(int slotKey, ItemStack stack)
    {
        if (IsReadOnly || !IsValidIndex(slotKey) || stack.IsEmpty) return stack;

        ItemStack slot = _slots[slotKey];
        int maxStack = GetMaxStack(stack.itemId);

        if (slot.IsEmpty)
        {
            int moved = stack.HasInstance ? 1 : Mathf.Min(maxStack, stack.count);

            _slots[slotKey] = new ItemStack(stack.itemId, moved, stack.instanceId);
            OnSlotChangedEvent?.Invoke(slotKey);

            stack.count -= moved;
            return stack.count <= 0 ? ItemStack.Empty : stack;
        }

        // 다른 아이템이거나 개체 아이템끼리면 겹칠 수 없다.
        if (!slot.CanMergeWith(stack)) return stack;

        int space = maxStack - slot.count;
        if (space <= 0) return stack;

        int merged = Mathf.Min(space, stack.count);

        slot.count += merged;
        _slots[slotKey] = slot;
        OnSlotChangedEvent?.Invoke(slotKey);

        stack.count -= merged;
        return stack.count <= 0 ? ItemStack.Empty : stack;
    }

    #endregion

    private bool IsValidIndex(int index) => index >= 0 && index < _slots.Length;

    // 등록되지 않은 아이템은 겹치지 않는 것으로 본다.
    private int GetMaxStack(uint itemId)
    {
        if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(itemId, out ItemDataSO data)) return 1;

        return data.MaxStackCount > 1 ? data.MaxStackCount * Mathf.Max(1, StackScale) : data.MaxStackCount;
    }

    private static bool RequiresInstance(uint itemId)
    {
        if (ItemDatabaseSO.Instance == null) return false;

        return ItemDatabaseSO.Instance.TryGet(itemId, out ItemDataSO data) && data.RequiresInstance;
    }
}
