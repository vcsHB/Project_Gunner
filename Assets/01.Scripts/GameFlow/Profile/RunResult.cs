using System.Collections.Generic;

/// <summary>
/// 한 판의 결과. 필드를 떠나는 순간(<see cref="PlayerPilot.LeaveScene"/>) 적고, 주둔지의 결과 화면(<see cref="PanelRunResult"/>)이 한 번 보여 준다.
///
/// | | <see cref="Items"/> | <see cref="Kept"/> |
/// |---|---|---|
/// | 탈출 | 들고 나온 적재함 (<see cref="Gained"/> = 그중 이번 판에 얻은 것) | — |
/// | 파괴 | 잃은 것 — 장착 파츠 + 도중에 부서진 파츠 + 적재함 | 안전 슬롯(창고로 옮겨진다) |
///
/// 도중에 부서져 떨어진 파츠(<see cref="MechaPartHealth.LostParts"/>)는 탈출해도 잃은 것이다 — <see cref="LostParts"/>에 따로 적고, 파괴면 <see cref="Items"/>에도 넣는다.
/// 그 가치는 잃는 순간 잰 값(개체가 이미 지워져 모듈을 다시 못 읽는다). 지금 장착·적재함에 같은 개체가 있으면(되찾음) 빼고 센다.
///
/// 스택을 복사해 둔 것뿐이다 — 표시용. 아이템의 주인은 바뀌지 않는다.
/// 파괴면 잃은 것의 재료 가치(<see cref="LostValue"/>, <see cref="ItemValue"/>)도 적는다. 저장하지 않는다(한 번 보고 버림).
/// </summary>
public class RunResult
{
    public bool Extracted { get; private set; }

    /// <summary>판이 끝난 까닭 한 줄(협동 — 호스트가 필드를 떠나 탈출 처리 등). 보통은 null.</summary>
    public string Note { get; set; }

    /// <summary>필드에 있던 시간(초).</summary>
    public float Duration { get; private set; }

    public List<ItemStack> Items { get; } = new();

    public List<ItemStack> Kept { get; } = new();

    /// <summary>도중에 부서져 잃은 파츠(탈출·파괴 모두). 파괴면 <see cref="Items"/>에도 들어 있다.</summary>
    public List<ItemStack> LostParts { get; } = new();

    /// <summary>잃은 것의 재료 가치 — 재료별 합(<see cref="ItemValue"/>). 파괴 = <see cref="Items"/> 전부, 탈출 = <see cref="LostParts"/>만. 보급형 부품은 0.</summary>
    public List<ItemStack> LostValue { get; } = new();

    public int LostValueTotal => ItemValue.Total(LostValue);

    /// <summary>이번 판에 잡은 보스(<see cref="BaseState.RunBossKillLog"/>의 사본).</summary>
    public List<BossKillEntry> BossKills { get; } = new();

    /// <summary>이번 판에 끝낸 의뢰(<see cref="ContractService.RunLog"/>).</summary>
    public List<ContractOutcome> Contracts { get; } = new();

    /// <summary>
    /// 탈출했을 때, 들고 나온 것 중 <b>이번 판에 얻은 것</b>. 출격할 때의 적재함(<see cref="Capture"/>의 departure)과 비교한다 —
    /// 개체는 출격 때 없던 개체, 겹치는 것은 출격 때보다 늘어난 만큼. 새 아이템 강조(<see cref="HighlightType.NewItem"/>)가 이걸 찍는다.
    /// </summary>
    public List<ItemStack> Gained { get; } = new();

    /// <summary>이번 출격에 쓴 프로토타입 모듈 이름(없으면 null)과 남은 출격 수(0 = 소진되어 사라짐).</summary>
    public string PrototypeName { get; set; }
    public int PrototypeLeft { get; set; }

    /// <summary>개체 번호를 뗀다 — 레지스트리를 비우고 다시 읽을 때(게스트가 필드에서 끊겨 돌아옴) 남의 개체를 가리키지 않게. 이름·개수만 남는다.</summary>
    public void DetachInstances()
    {
        Detach(Items);
        Detach(Kept);
        Detach(LostParts);
        Detach(Gained);
    }

    private static void Detach(List<ItemStack> stacks)
    {
        for (int i = 0; i < stacks.Count; i++)
        {
            ItemStack stack = stacks[i];
            stack.instanceId = 0;
            stacks[i] = stack;
        }
    }

    /// <param name="departure">출격할 때의 적재함. 없으면(필드에서 바로 시작) 전부 얻은 것으로 본다.</param>
    public static RunResult Capture(Agent mecha, bool extracted, float duration, IReadOnlyList<ItemStack> departure = null)
    {
        RunResult result = new() { Extracted = extracted, Duration = duration };
        if (mecha == null) return result;

        InventoryController inventory = mecha.GetCompo<InventoryController>();
        EquipmentController equipment = mecha.GetCompo<EquipmentController>();

        if (!extracted)
        {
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

        if (extracted)
            CollectGained(result.Items, departure, result.Gained);
        else
            for (int i = 0; i < result.Items.Count; i++) ItemValue.Add(result.Items[i], result.LostValue);

        CollectLostParts(mecha, equipment, inventory, result);

        return result;
    }

    // 도중에 부서진 파츠. 가치는 잃는 순간 잰 것을 더한다. 되찾은 개체(지금 장착·적재함·안전 슬롯에 있음)는 잃은 게 아니다.
    private static void CollectLostParts(Agent mecha, EquipmentController equipment, InventoryController inventory, RunResult result)
    {
        MechaPartHealth parts = mecha.GetCompo<MechaPartHealth>();
        if (parts == null) return;

        IReadOnlyList<MechaPartHealth.LostPart> lost = parts.LostParts;
        for (int i = 0; i < lost.Count; i++)
        {
            ItemStack stack = lost[i].Stack;
            if (stack.IsEmpty || IsHeld(stack.instanceId, equipment, inventory)) continue;

            result.LostParts.Add(stack);
            if (!result.Extracted) result.Items.Add(stack);

            List<ItemStack> value = lost[i].Value;
            for (int v = 0; v < value.Count; v++) ItemValue.AddAmount(value[v], result.LostValue);
        }
    }

    // instanceId 비교라 판 중간에 ItemInstanceRegistry.ClearExcept가 돌아 Id가 다시 쓰이면 엉뚱한 것을 "되찾음"으로 볼 수 있다.
    // 지금은 ClearExcept가 판 사이에만 돌아 생기지 않는다 — 판 중간에 부르게 되면 여기를 다시 볼 것.
    private static bool IsHeld(uint instanceId, EquipmentController equipment, InventoryController inventory)
    {
        if (instanceId == 0) return false; // 개체 없는 스택은 가릴 수 없다 — 잃은 것으로 센다

        if (equipment != null)
        {
            for (int i = 0; i < MechaRecord.Slots.Length; i++)
                if (equipment.GetStack(MechaRecord.Slots[i]).instanceId == instanceId) return true;
        }

        return inventory != null && (Contains(inventory.Inventory, instanceId) || Contains(inventory.SafeSlot, instanceId));
    }

    private static bool Contains(Inventory inventory, uint instanceId)
    {
        if (inventory == null) return false;

        for (int i = 0; i < inventory.Capacity; i++)
            if (inventory[i].instanceId == instanceId) return true;

        return false;
    }

    private static void CollectGained(List<ItemStack> now, IReadOnlyList<ItemStack> departure, List<ItemStack> into)
    {
        HashSet<uint> departedInstances = new();
        Dictionary<uint, int> departedCounts = new();

        if (departure != null)
        {
            for (int i = 0; i < departure.Count; i++)
            {
                ItemStack stack = departure[i];
                if (stack.IsEmpty) continue;

                if (stack.instanceId != 0) departedInstances.Add(stack.instanceId);
                else departedCounts[stack.itemId] = (departedCounts.TryGetValue(stack.itemId, out int c) ? c : 0) + stack.count;
            }
        }

        Dictionary<uint, int> nowCounts = new();
        for (int i = 0; i < now.Count; i++)
        {
            ItemStack stack = now[i];

            if (stack.instanceId != 0)
            {
                if (!departedInstances.Contains(stack.instanceId)) into.Add(stack);
                continue;
            }

            nowCounts[stack.itemId] = (nowCounts.TryGetValue(stack.itemId, out int c) ? c : 0) + stack.count;
        }

        foreach (KeyValuePair<uint, int> pair in nowCounts)
        {
            int before = departedCounts.TryGetValue(pair.Key, out int c) ? c : 0;
            if (pair.Value > before) into.Add(new ItemStack(pair.Key, pair.Value - before));
        }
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
