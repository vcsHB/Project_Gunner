using System;
using System.Collections.Generic;

/// <summary>
/// <b>출고함</b> — 건물이 내놓은 것이 쌓이는 곳(2026-12-06 공통화). 기지 상태(<see cref="BaseState.Outputs"/>)가 건물 번호로 든다.
///
/// | 쓰는 건물 | 넣는 것 |
/// |---|---|
/// | 제작소 | 다 만든 것 |
/// | 출격 코어 | 주인의 창고가 차서 못 들어간 것 |
/// | 자동 채굴기(다음) | 캔 자원 |
///
/// 꺼내는 길은 둘 — 플레이어가 와서 받기(<see cref="TakeInto"/>), 벨트가 꺼내 가기(다음). 둘 다 여기만 본다.
/// 값만 든다(저장 단위). 개체 상태가 있는 것(파츠)은 하나씩 따로, 나머지는 같은 아이템끼리 합친다.
/// </summary>
public sealed class OutputBin
{
    private readonly Action _changed;

    internal OutputBin(int buildingId, Action changed)
    {
        BuildingId = buildingId;
        _changed = changed;
    }

    public int BuildingId { get; }

    public List<ItemStack> Items { get; } = new();

    public int Count => Items.Count;
    public bool IsEmpty => Items.Count == 0;

    /// <summary>넣는다. 개수만 있는 것은 같은 아이템 칸에 합친다.</summary>
    public void Add(ItemStack stack)
    {
        if (stack.IsEmpty) return;

        if (!stack.HasInstance)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].HasInstance || Items[i].itemId != stack.itemId) continue;

                Items[i] = new ItemStack(stack.itemId, Items[i].count + stack.count);
                _changed?.Invoke();
                return;
            }
        }

        Items.Add(stack);
        _changed?.Invoke();
    }

    /// <summary>
    /// 창고로 옮긴다. <paramref name="index"/> &lt; 0이면 전부. 다 옮겼으면 true — 창고가 차면 남은 것은 그대로 둔다.
    /// 파츠(개체 상태)는 칸 하나를 통째로(개수를 나눌 수 없다).
    /// </summary>
    public bool TakeInto(Inventory into, int index = -1)
    {
        if (into == null) return false;

        bool all = true;
        bool moved = false;

        for (int i = Items.Count - 1; i >= 0; i--)
        {
            if (index >= 0 && i != index) continue;

            ItemStack stack = Items[i];

            if (stack.HasInstance)
            {
                if (into.AddStack(stack))
                {
                    Items.RemoveAt(i);
                    moved = true;
                    Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
                }
                else all = false;

                continue;
            }

            int left = into.Add(stack.itemId, stack.count);
            if (left <= 0) Items.RemoveAt(i);
            else
            {
                Items[i] = new ItemStack(stack.itemId, left);
                all = false;
            }

            if (left < stack.count)
            {
                moved = true;
                Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
            }
        }

        if (moved) _changed?.Invoke();
        return all;
    }

    /// <summary>앞 칸에서 하나를 꺼낸다(벨트). 개수만 있는 것은 1개, 파츠는 칸째. 비었으면 false.</summary>
    public bool TakeOne(out ItemStack taken)
    {
        taken = default;
        if (Items.Count == 0) return false;

        ItemStack first = Items[0];
        if (first.HasInstance || first.count <= 1)
        {
            Items.RemoveAt(0);
            taken = first;
        }
        else
        {
            Items[0] = new ItemStack(first.itemId, first.count - 1);
            taken = new ItemStack(first.itemId, 1);
        }

        _changed?.Invoke();
        return true;
    }

    public void CollectInstanceIds(ICollection<uint> into)
    {
        for (int i = 0; i < Items.Count; i++)
            if (!Items[i].IsEmpty && Items[i].instanceId != 0) into.Add(Items[i].instanceId);
    }
}
