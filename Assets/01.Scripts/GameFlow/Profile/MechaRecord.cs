using System.Collections.Generic;

/// <summary>
/// 기체 한 대를 <b>오브젝트 없이</b> 적어 둔 것. 씬이 바뀌어도(주둔지 ↔ 필드), 격납고에 세워 둬도 이걸로 다시 세운다.
///
/// 적는 것은 아이템 스택뿐이다 — 장착(슬롯별)·적재함·안전 슬롯. 손상·개량·내구도는 스택이 가리키는
/// 인스턴스(<see cref="ItemInstance"/>)에 이미 있다(<see cref="ItemInstance.Durability"/>). 그래서 인스턴스를 레지스트리에서 지우면 안 된다 —
/// <see cref="CollectInstanceIds"/>가 지키는 목록에 넣는다.
///
/// 실드·전력·연료·상태이상은 적지 않는다 — 판마다 차서 시작한다.
/// 세이브도 이 모양을 그대로 쓴다: (슬롯, itemId, instanceId) + 인스턴스 상태.
/// </summary>
public class MechaRecord
{
    /// <summary>적고 다시 입히는 순서. <b>코어가 먼저</b> — 팔·추진체 소켓과 적재 칸 수가 코어에 달려 있다.</summary>
    public static readonly EquipSlotType[] Slots =
    {
        EquipSlotType.Core,
        EquipSlotType.ArmLeft,
        EquipSlotType.ArmRight,
        EquipSlotType.Booster,
        EquipSlotType.Prototype,
    };

    private readonly Dictionary<EquipSlotType, ItemStack> _equipped = new();
    private readonly List<ItemStack> _cargo = new();
    private readonly List<ItemStack> _safeSlot = new();

    public IReadOnlyList<ItemStack> Cargo => _cargo;
    public IReadOnlyList<ItemStack> SafeSlot => _safeSlot;

    /// <summary>세워 둔 자리(격납). 씬을 건너는 기체는 쓰지 않는다 — 도착 지점에 선다.</summary>
    public UnityEngine.Vector2 Position { get; set; }

    /// <summary>코어 하나만 든 기록. 조립기가 새 기체를 세울 때 쓴다(팔·추진체는 주둔지에서 끼운다).</summary>
    public static MechaRecord WithCore(ItemStack core)
    {
        MechaRecord record = new();
        if (!core.IsEmpty) record._equipped[EquipSlotType.Core] = core;
        return record;
    }

    /// <summary>출격 구성(<see cref="MechaLoadoutSO"/>)대로 새 기록을 만든다 — 파츠마다 새 인스턴스. 주둔지 시작 구성(<see cref="GarrisonLoadoutSO"/>)이 쓴다.</summary>
    /// <paramref name="cargoCount"/> = 적재물 수를 바꾼다(아이템, 구성 수 → 줄 수). 0 이하면 그 줄을 뺀다. 보급 기체의 탄 채워 주기가 쓴다.
    public static MechaRecord FromLoadout(MechaLoadoutSO loadout, System.Func<ItemDataSO, int, int> cargoCount = null)
    {
        MechaRecord record = new();
        if (loadout == null) return record;

        foreach (MechaLoadoutSO.Entry entry in loadout.Entries)
            if (entry.IsValid) record._equipped[entry.slot] = ItemInstanceRegistry.CreateStack(entry.item);

        foreach (MechaLoadoutSO.Cargo cargo in loadout.CargoItems)
        {
            if (!cargo.IsValid) continue;

            int count = cargoCount != null ? cargoCount(cargo.item, cargo.count) : cargo.count;
            if (count <= 0) continue;

            if (cargo.item.RequiresInstance)
                for (int i = 0; i < count; i++) record._cargo.Add(ItemInstanceRegistry.CreateStack(cargo.item));
            else
                record._cargo.Add(new ItemStack(cargo.item.Id, count));
        }

        return record;
    }

    public bool HasCore => !GetEquipped(EquipSlotType.Core).IsEmpty;

    public ItemStack GetEquipped(EquipSlotType slot)
        => _equipped.TryGetValue(slot, out ItemStack stack) ? stack : ItemStack.Empty;

    /// <summary>지금 기체를 적는다. 기체는 건드리지 않는다.</summary>
    public static MechaRecord Capture(Agent mecha)
    {
        MechaRecord record = new();
        if (mecha == null) return record;

        record.Position = mecha.transform.position;

        EquipmentController equipment = mecha.GetCompo<EquipmentController>();
        if (equipment != null)
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                ItemStack stack = equipment.GetStack(Slots[i]);
                if (!stack.IsEmpty) record._equipped[Slots[i]] = stack;
            }
        }

        InventoryController inventory = mecha.GetCompo<InventoryController>();
        if (inventory != null)
        {
            CopyNonEmpty(inventory.Inventory, record._cargo);
            CopyNonEmpty(inventory.SafeSlot, record._safeSlot);
        }

        return record;
    }

    /// <summary>
    /// 이 기록대로 기체를 입힌다. 기체는 <b>비어 있어야 한다</b>(장비·적재함·안전 슬롯) — 남아 있던 것은 덮어쓰지 않고 그 위에 더한다.
    /// 적재함은 장착 <b>뒤에</b> 싣는다 — 칸 수가 파츠 스탯을 따른다. 못 실은 것은 돌려준다(부르는 쪽이 창고로).
    /// </summary>
    public void ApplyTo(Agent mecha, List<ItemStack> leftover = null)
    {
        if (mecha == null) return;

        EquipmentController equipment = mecha.GetCompo<EquipmentController>();
        if (equipment != null)
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                ItemStack stack = GetEquipped(Slots[i]);
                if (!stack.IsEmpty && !equipment.Equip(Slots[i], stack))
                    leftover?.Add(stack);
            }
        }

        InventoryController inventory = mecha.GetCompo<InventoryController>();
        Load(inventory != null ? inventory.Inventory : null, _cargo, leftover);
        Load(inventory != null ? inventory.SafeSlot : null, _safeSlot, leftover);
    }

    /// <summary>이 기록이 붙잡고 있는 인스턴스. 새 판에 레지스트리를 비울 때 남긴다.</summary>
    public void CollectInstanceIds(ICollection<uint> into)
    {
        foreach (ItemStack stack in _equipped.Values)
            AddId(stack, into);

        for (int i = 0; i < _cargo.Count; i++) AddId(_cargo[i], into);
        for (int i = 0; i < _safeSlot.Count; i++) AddId(_safeSlot[i], into);
    }

    /// <summary>[스냅샷] 값만 담는다.</summary>
    public MechaSnapshot ToSnapshot()
    {
        MechaSnapshot s = new() { position = Position };
        foreach (KeyValuePair<EquipSlotType, ItemStack> kv in _equipped)
        {
            s.slots.Add((int)kv.Key);
            s.equipped.Add(kv.Value);
        }

        s.cargo.AddRange(_cargo);
        s.safe.AddRange(_safeSlot);
        return s;
    }

    /// <summary>[스냅샷] 되살린다. <paramref name="remap"/> = 개체 번호 바꿔 끼우기.</summary>
    public static MechaRecord FromSnapshot(MechaSnapshot s, System.Func<ItemStack, ItemStack> remap)
    {
        MechaRecord record = new() { Position = s.position };
        for (int i = 0; i < s.slots.Count && i < s.equipped.Count; i++) record._equipped[(EquipSlotType)s.slots[i]] = remap(s.equipped[i]);
        for (int i = 0; i < s.cargo.Count; i++) record._cargo.Add(remap(s.cargo[i]));
        for (int i = 0; i < s.safe.Count; i++) record._safeSlot.Add(remap(s.safe[i]));
        return record;
    }

    private static void CopyNonEmpty(Inventory from, List<ItemStack> into)
    {
        if (from == null) return;

        for (int i = 0; i < from.Capacity; i++)
        {
            if (!from[i].IsEmpty) into.Add(from[i]);
        }
    }

    private static void Load(Inventory into, List<ItemStack> stacks, List<ItemStack> leftover)
    {
        for (int i = 0; i < stacks.Count; i++)
        {
            ItemStack stack = stacks[i];

            if (into == null)
            {
                leftover?.Add(stack);
                continue;
            }

            if (stack.HasInstance)
            {
                if (!into.AddStack(stack)) leftover?.Add(stack);
                continue;
            }

            // 겹치는 것은 일부만 들어갈 수 있다. 남은 개수만 돌려준다.
            int left = into.Add(stack.itemId, stack.count);
            if (left > 0) leftover?.Add(new ItemStack(stack.itemId, left));
        }
    }

    private static void AddId(ItemStack stack, ICollection<uint> into)
    {
        if (!stack.IsEmpty && stack.instanceId != 0) into.Add(stack.instanceId);
    }
}
