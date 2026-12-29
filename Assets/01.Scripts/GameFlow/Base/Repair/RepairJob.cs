using System;
using System.Collections.Generic;

/// <summary>
/// 수리 시설에 걸린 수리 하나 — 값과 시각만(저장 단위). 기지 상태(<see cref="BaseState.Repairs"/>)가 건물 번호로 든다. 시설 하나에 한 대.
///
/// 기체는 <b>코어 개체 번호</b>로 가리킨다 — 기체 오브젝트는 씬과 함께 사라지고(격납 기록으로 남는다) 코어는 기체마다 하나다.
/// 끝나면 적어 둔 개체들(<see cref="instanceIds"/>)의 내구도를 가득 채운다 — 씬이 없어도(다른 기체로 나가 있어도) 끝난다.
/// </summary>
[Serializable]
public sealed class RepairJob
{
    public int buildingId;

    /// <summary>건 사람(<see cref="PlayerProfile.Id"/>). 비용을 냈고, 중단할 수 있고, 돌려받는다.</summary>
    public int ownerId;

    /// <summary>수리 중인 기체(의 코어 개체). 이 기체는 끝날 때까지 시설에 묶인다.</summary>
    public uint coreInstanceId;

    /// <summary>고칠 파츠 개체(코어 포함) — 걸 때 깎여 있던 것.</summary>
    public List<uint> instanceIds = new();

    /// <summary>걸 때의 내구도(<see cref="instanceIds"/>와 같은 순서). 중단하면 여기서부터 진행분만 채운다.</summary>
    public List<int> startDurability = new();

    /// <summary>시각은 전부 UTC 밀리초(<see cref="WorldClock"/>).</summary>
    public long durationMs;
    public long startMs;
    public long endMs;

    /// <summary>걸 때 낸 재료.</summary>
    public List<ItemStack> paid = new();

    public float Progress => WorldClock.Progress(startMs, endMs);

    /// <summary>지금까지 흐른 시간(밀리초, 0 ~ <see cref="durationMs"/>). 정수 — 중단 계산이 쓴다.</summary>
    public long ElapsedMs(long nowMs) => Math.Clamp(nowMs - startMs, 0L, Math.Max(0L, durationMs));
}

/// <summary>
/// 기체 한 대의 수리 견적 — 무엇을 고치고 얼마가 드나. <b>정수로 계산한다</b>(RULES).
///
/// 비용 = 파츠마다, 재료 구성(<see cref="ItemDataSO.Composition"/>)의 재료마다 <c>올림(수량 × 잃은 내구도 ÷ 10000)</c> — 조금 깎여도 재료마다 1개는 든다.
/// 대상 = 장착된 코어·팔·추진체 중 깎인 것. 부서진 파츠는 이미 슬롯에 없다.
/// 코어에 개체가 없으면(옛 스택) 기체를 가리킬 수 없어 견적이 비어 있다.
/// </summary>
public sealed class RepairQuote
{
    public uint CoreInstanceId { get; private set; }

    public List<uint> InstanceIds { get; } = new();

    /// <summary>견적을 낸 때의 내구도(<see cref="InstanceIds"/>와 같은 순서).</summary>
    public List<int> Durability { get; } = new();

    /// <summary>재료별로 합친 비용.</summary>
    public List<ItemStack> Cost { get; } = new();

    /// <summary>잃은 내구도의 합(만분율, 파츠 수만큼 더한 것). 수리 시간이 이걸 따른다.</summary>
    public int LostTotal { get; private set; }

    public bool IsNeeded => InstanceIds.Count > 0;

    /// <summary>가장 닳은 파츠의 내구도(%, 0~100). 고칠 곳이 없으면 100. 체력이 가득해도 내구도는 닳아 있을 수 있다 — 수리 글에 같이 적는다.</summary>
    public int LowestPercent { get; private set; } = 100;

    public void Clear()
    {
        LowestPercent = 100;
        CoreInstanceId = 0;
        InstanceIds.Clear();
        Durability.Clear();
        Cost.Clear();
        LostTotal = 0;
    }

    /// <summary>이 기체의 견적을 새로 낸다.</summary>
    public void Build(EquipmentController equipment)
    {
        Clear();
        if (equipment == null) return;

        CoreInstanceId = equipment.GetStack(EquipSlotType.Core).instanceId;
        if (CoreInstanceId == 0) return;

        for (int s = 0; s < MechaRecord.Slots.Length; s++)
        {
            ItemStack stack = equipment.GetStack(MechaRecord.Slots[s]);
            if (stack.IsEmpty || stack.instanceId == 0) continue;
            if (!ItemInstanceRegistry.TryGet(stack.instanceId, out ItemInstance instance) || !instance.HasDurability) continue;

            int lost = instance.MaxDurability - instance.Durability;
            if (lost <= 0) continue;

            InstanceIds.Add(stack.instanceId);
            Durability.Add(instance.Durability);
            LostTotal += lost;
            LowestPercent = Math.Min(LowestPercent, instance.MaxDurability > 0 ? instance.Durability * 100 / instance.MaxDurability : 0);

            AddCostOf(instance.Data, lost, 1, Cost);
        }
    }

    /// <summary>
    /// 개체 하나의 수리 비용을 <paramref name="into"/>에 더한다 — 재료마다 <c>올림(수량 × 잃은 내구도 × 배율 ÷ 10000)</c>. 정수만.
    /// 시설 수리(배율 1)와 낱개 즉시 수리(<see cref="ItemRepair"/>)가 같은 식을 쓴다.
    /// 재료 목록이 없는 것(시제품 등)은 고철로 — <c>올림(<see cref="ScrapPerGrade"/> × 등급 × 잃은 내구도 × 배율 ÷ 10000)</c>, 최소 1.
    /// 보급형 부품(<see cref="SupplyMecha.IsSupplyPart"/>)만 무료 — 보급 기체는 기체에 묶여 낱개 수리에 안 나온다.
    /// </summary>
    public static void AddCostOf(ItemDataSO data, int lost, int multiplier, List<ItemStack> into)
    {
        if (data == null || lost <= 0 || multiplier <= 0) return;

        bool any = false;
        IReadOnlyList<ItemAmount> composition = data.Composition;
        for (int i = 0; i < composition.Count; i++)
        {
            ItemAmount entry = composition[i];
            if (!entry.IsValid || !entry.item.IsRegistered) continue;

            long scaled = (long)entry.count * lost * multiplier;
            int count = (int)((scaled + ItemInstance.DurabilityMax - 1) / ItemInstance.DurabilityMax);
            if (count > 0) { AddCost(into, entry.item.Id, count); any = true; }
        }

        // 보급형 부품은 구성을 일부러 비웠다 — 보급 기체 수리는 무료(10-2). 고철은 그 밖(시제품 등)만.
        if (any || SupplyMecha.IsSupplyPart(data.Id)) return;

        int grade = Math.Max(1, (int)data.ItemGrade);
        long scrapScaled = (long)ScrapPerGrade * grade * lost * multiplier;
        int scrap = Math.Max(1, (int)((scrapScaled + ItemInstance.DurabilityMax - 1) / ItemInstance.DurabilityMax));
        AddCost(into, ScrapId, scrap);
    }

    /// <summary>재료 목록 없는 장비의 수리 재료 — 고철(<c>Item_Material_Scrap</c>). 아이템 Id는 재사용하지 않으므로 고정.</summary>
    public const uint ScrapId = 7003;

    /// <summary>재료 없는 장비를 통째로(내구도 0→가득) 고치는 데 드는 고철, 등급 1당. 시설 배율 1 기준.</summary>
    public const int ScrapPerGrade = 3;

    public bool CanPay(CostWallet payer)
    {
        for (int i = 0; i < Cost.Count; i++)
            if (payer == null || !payer.Has(Cost[i].itemId, Cost[i].count)) return false;

        return true;
    }

    /// <summary>수리 시간(밀리초). 잃은 만큼 — 파츠 하나를 통째로 고치는 데 <paramref name="perPartMs"/>. 레벨이 오르면 나눠진다.</summary>
    public long DurationMs(long perPartMs, long minMs, int level)
    {
        long ms = (long)LostTotal * perPartMs / ItemInstance.DurabilityMax;
        ms = Math.Max(minMs, ms) / Math.Max(1, level);
        return Math.Max(1L, ms);
    }

    private static void AddCost(List<ItemStack> cost, uint itemId, int count)
    {
        for (int i = 0; i < cost.Count; i++)
        {
            if (cost[i].itemId != itemId) continue;

            cost[i] = new ItemStack(itemId, cost[i].count + count);
            return;
        }

        cost.Add(new ItemStack(itemId, count));
    }
}
