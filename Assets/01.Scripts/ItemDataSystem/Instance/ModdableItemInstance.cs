using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모듈 칸을 가진 개체 — 무기(<see cref="WeaponItemInstance"/>)와 파츠(<see cref="PartItemInstance"/>).
/// 칸 목록은 데이터(<see cref="IModuleHostData"/>)가, 끼운 모듈은 여기가 갖는다.
/// 모듈 칸도 IItemSlotContainer라서 인벤토리에서 모듈을 끌어다 놓는 게 그대로 동작한다.
/// 저장은 <see cref="InstanceSnapshot.modules"/>(Id 목록) 하나 — 무기·파츠 같은 필드.
/// </summary>
public abstract class ModdableItemInstance : ItemInstance, IItemSlotContainer
{
    /// <summary>(슬롯, 새 모듈). 떼면 두 번째가 null.</summary>
    public event Action<ModuleSlotType, ModuleDataSO> OnModuleChangedEvent;

    private readonly Dictionary<ModuleSlotType, ModuleDataSO> _modules = new();

    public IReadOnlyDictionary<ModuleSlotType, ModuleDataSO> Modules => _modules;

    /// <summary>이 개체의 칸 목록. 데이터가 없으면 null.</summary>
    public IReadOnlyList<ModuleSlotType> ModuleSlots => (Data as IModuleHostData)?.ModuleSlots;

    #region Modules

    public ModuleDataSO GetModule(ModuleSlotType slot)
        => _modules.TryGetValue(slot, out ModuleDataSO module) ? module : null;

    public bool CanAttach(ModuleDataSO module) => string.IsNullOrEmpty(GetAttachBlockReason(module));

    /// <summary>못 끼우는 이유. 끼울 수 있으면 빈 문자열. UI 툴팁에 그대로 쓴다.</summary>
    public string GetAttachBlockReason(ModuleDataSO module)
    {
        if (module == null) return "모듈이 없습니다.";

        string reason = module.GetIncompatibleReason(Data);
        if (!string.IsNullOrEmpty(reason)) return reason;

        // modifier를 모듈 SO로 식별하므로 같은 모듈이 두 칸에 들어가면 해제가 꼬인다.
        foreach (KeyValuePair<ModuleSlotType, ModuleDataSO> pair in _modules)
        {
            if (pair.Value == module && pair.Key != module.Slot)
                return "같은 모듈이 이미 장착되어 있습니다.";
        }

        return string.Empty;
    }

    public bool AttachModule(ModuleDataSO module)
    {
        string reason = GetAttachBlockReason(module);
        if (!string.IsNullOrEmpty(reason))
        {
            Debug.LogWarning($"[ModdableInstance] {module?.DisplayName} 장착 불가 - {reason}");
            return false;
        }

        if (GetModule(module.Slot) == module) return true;

        _modules[module.Slot] = module;
        OnModuleChangedEvent?.Invoke(module.Slot, module);
        return true;
    }

    public bool DetachModule(ModuleSlotType slot)
    {
        if (!_modules.Remove(slot)) return false;

        OnModuleChangedEvent?.Invoke(slot, null);
        return true;
    }

    #endregion

    #region IItemSlotContainer

    // slotKey는 (int)ModuleSlotType 이다.

    public ItemStack Peek(int slotKey)
    {
        ModuleDataSO module = GetModule((ModuleSlotType)slotKey);

        return module != null ? new ItemStack(module.Id, 1) : ItemStack.Empty;
    }

    public bool CanAccept(int slotKey, ItemStack stack, out string reason)
    {
        reason = string.Empty;

        ModuleSlotType slot = (ModuleSlotType)slotKey;
        if (slot == ModuleSlotType.None)
        {
            reason = "없는 슬롯입니다.";
            return false;
        }

        ModuleDataSO module = stack.Resolve<ModuleDataSO>();
        if (module == null)
        {
            reason = "모듈이 아닙니다.";
            return false;
        }

        if (module.Slot != slot)
        {
            reason = $"{ItemText.ModuleSlotName(slot)} 칸에 들어가는 모듈이 아닙니다.";
            return false;
        }

        reason = GetAttachBlockReason(module);
        return string.IsNullOrEmpty(reason);
    }

    // 모듈 교체가 필드에서 막히는 건 격납고 UI에서만 모듈 칸을 보여주는 것으로 지킨다.
    public bool CanTake(int slotKey, out string reason)
    {
        reason = string.Empty;
        return true;
    }

    public ItemStack Take(int slotKey, int count)
    {
        ModuleSlotType slot = (ModuleSlotType)slotKey;

        ModuleDataSO module = GetModule(slot);
        if (module == null) return ItemStack.Empty;

        return DetachModule(slot) ? new ItemStack(module.Id, 1) : ItemStack.Empty;
    }

    public ItemStack Place(int slotKey, ItemStack stack)
    {
        if (!CanAccept(slotKey, stack, out _)) return stack;

        // 이미 차 있으면 여기서 밀어내지 않는다. 교환은 ItemTransfer가 순서를 맞춰서 처리한다.
        if (GetModule((ModuleSlotType)slotKey) != null) return stack;

        if (!AttachModule(stack.Resolve<ModuleDataSO>())) return stack;

        // 모듈 칸은 한 개만 받는다. 여러 개를 들고 왔으면 나머지는 돌려준다.
        stack.count -= 1;
        return stack.count <= 0 ? ItemStack.Empty : stack;
    }

    #endregion
}
