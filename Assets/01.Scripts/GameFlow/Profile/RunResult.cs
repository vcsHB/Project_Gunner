using System.Collections.Generic;

/// <summary>
/// 한 판의 결과. 필드를 떠나는 순간(<see cref="PlayerPilot.LeaveScene"/>) 적고, 주둔지의 결과 화면(<see cref="PanelRunResult"/>)이 한 번 보여 준다.
///
/// | | <see cref="Items"/> | <see cref="Kept"/> |
/// |---|---|---|
/// | 탈출 | 들고 나온 적재함 | — |
/// | 파괴 | 잃은 것 — 장착 파츠 + 적재함 | 안전 슬롯(창고로 옮겨진다) |
///
/// 스택을 복사해 둔 것뿐이다 — 표시용. 아이템의 주인은 바뀌지 않는다.
/// 아이템 가치·점수는 가치가 정해지면 여기에 더한다.
/// </summary>
public class RunResult
{
    public bool Extracted { get; private set; }

    /// <summary>필드에 있던 시간(초).</summary>
    public float Duration { get; private set; }

    public List<ItemStack> Items { get; } = new();

    public List<ItemStack> Kept { get; } = new();

    public static RunResult Capture(Agent mecha, bool extracted, float duration)
    {
        RunResult result = new() { Extracted = extracted, Duration = duration };
        if (mecha == null) return result;

        InventoryController inventory = mecha.GetCompo<InventoryController>();

        if (!extracted)
        {
            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            if (equipment != null)
            {
                for (int i = 0; i < MechaRecord.Slots.Length; i++)
                {
                    ItemStack stack = equipment.GetStack(MechaRecord.Slots[i]);
                    if (!stack.IsEmpty) result.Items.Add(stack);
                }
            }

            Copy(inventory != null ? inventory.SafeSlot : null, result.Kept);
        }

        Copy(inventory != null ? inventory.Inventory : null, result.Items);
        return result;
    }

    private static void Copy(Inventory from, List<ItemStack> into)
    {
        if (from == null) return;

        for (int i = 0; i < from.Capacity; i++)
        {
            if (!from[i].IsEmpty) into.Add(from[i]);
        }
    }
}
