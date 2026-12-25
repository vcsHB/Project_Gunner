using System.Collections.Generic;

/// <summary>
/// 모듈 칸이 있는 아이템 데이터. 무기(<see cref="PlayerWeaponDataSO"/>)와 파츠(<see cref="PartDataSO"/>).
/// 호환 판정(<see cref="ModuleDataSO.GetIncompatibleReason"/>)과 공방 UI가 이걸로 칸을 본다.
/// </summary>
public interface IModuleHostData
{
    IReadOnlyList<ModuleSlotType> ModuleSlots { get; }
    bool HasSlot(ModuleSlotType slot);
}
