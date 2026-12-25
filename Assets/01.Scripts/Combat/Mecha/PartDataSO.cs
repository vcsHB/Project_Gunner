using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기체를 구성하는 파츠. 코어·추진체가 여기서 파생된다.
/// 팔에 다는 무기는 <see cref="PlayerWeaponDataSO"/>라 이 계보에 속하지 않는다 —
/// 무기는 자기 스탯 체계(WeaponStatus)가 따로 있다.
///
/// 스탯은 여기(데이터)에, 비주얼과 소켓은 프리팹에 둔다.
/// <b>프리팹이 없어도 스탯은 적용되어야 한다.</b> 아트가 안 나온 파츠로도 밸런스를 봐야 한다.
/// </summary>
public abstract class PartDataSO : EquipableItemDataSO, IModuleHostData
{
    [Header("Module Slots")]
    [Tooltip("모듈 칸. 코어는 CoreSystem, 추진체는 BoosterNozzle. 보급형·적 파츠는 비운다.")]
    [SerializeField] private List<ModuleSlotType> _moduleSlots = new();

    [Header("Part Stats")]
    [Tooltip("장착하면 기체 스탯에 붙는 변화. 해제하면 그대로 걷힌다.")]
    [SerializeField] private List<AgentStatDelta> _deltas = new();

    [Header("Part View")]
    [Tooltip("기체에 붙을 비주얼 프리팹. 비워두면 스탯만 적용되고 모양은 바뀌지 않는다. " +
             "아트가 아직 없는 파츠로도 밸런스를 볼 수 있어야 한다.")]
    [SerializeField] private MechaPartView _viewPrefab;

    public IReadOnlyList<AgentStatDelta> Deltas => _deltas;
    public MechaPartView ViewPrefab => _viewPrefab;

    public IReadOnlyList<ModuleSlotType> ModuleSlots => _moduleSlots;
    public bool HasSlot(ModuleSlotType slot) => _moduleSlots.Contains(slot);

    // 모듈을 들 수 있어야 해서 개체가 모듈 칸을 갖는다. 칸이 없는 파츠도 같은 타입 — 저장 형식이 하나로 남는다.
    public override ItemInstance CreateRuntimeInstance() => new PartItemInstance();
}
