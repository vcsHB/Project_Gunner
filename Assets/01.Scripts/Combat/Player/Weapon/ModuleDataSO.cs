using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 무기·파츠에 끼우는 모듈. 대부분은 스탯만 바꾸므로 데이터만으로 끝난다.
/// 무기 모듈 → <see cref="Deltas"/>(무기 스탯, ModdingController), 파츠 모듈 → <see cref="AgentDeltas"/>(기체 스탯, MechaPartController).
/// 동작이 필요한 모듈만 behaviour 프리팹을 채운다 — 무기는 <see cref="BehaviourPrefab"/>, 파츠는 <see cref="MechaBehaviourPrefab"/>.
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/ModuleData")]
public class ModuleDataSO : ItemDataSO
{
    [Header("Module Settings")]
    [SerializeField] private ModuleSlotType _slot = ModuleSlotType.None;

    [Tooltip("무기 모듈만. 비워두면 모든 무기에 호환된다. 스코프처럼 특정 무기 전용이면 여기에 지정.")]
    [SerializeField] private List<PlayerWeaponCategory> _allowedCategories = new();

    [Header("Stats")]
    [Tooltip("무기 스탯. 무기 칸 모듈이 쓴다.")]
    [SerializeField] private List<WeaponStatDelta> _deltas = new();

    [Tooltip("기체 스탯. 파츠 칸(코어·추진체) 모듈이 쓴다. 정수 스탯(InventorySize)은 Additive만.")]
    [SerializeField] private List<AgentStatDelta> _agentDeltas = new();

    [Header("Fire Mode")]
    [Tooltip("이 모듈이 추가로 열어주는 발사 모드. 점사 전환 모듈 같은 것.")]
    [SerializeField] private List<WeaponFireMode> _addFireModes = new();

    [Header("Behaviour")]
    [Tooltip("무기 모듈 중 동작이 필요한 것만. 비어있으면 스탯만 적용된다.")]
    [SerializeField] private ModuleBehaviour _behaviourPrefab;

    [Tooltip("파츠 모듈 중 동작이 필요한 것만. 기체 밑에 붙는다.")]
    [SerializeField] private MechaModuleBehaviour _mechaBehaviourPrefab;

    public ModuleSlotType Slot => _slot;
    public IReadOnlyList<WeaponStatDelta> Deltas => _deltas;
    public IReadOnlyList<AgentStatDelta> AgentDeltas => _agentDeltas;
    public IReadOnlyList<WeaponFireMode> AddFireModes => _addFireModes;
    public ModuleBehaviour BehaviourPrefab => _behaviourPrefab;
    public MechaModuleBehaviour MechaBehaviourPrefab => _mechaBehaviourPrefab;

    public bool IsCompatible(ItemDataSO host) => string.IsNullOrEmpty(GetIncompatibleReason(host));

    /// <summary>UI에 왜 못 끼우는지 보여주기 위한 것. 끼울 수 있으면 빈 문자열.</summary>
    public string GetIncompatibleReason(ItemDataSO host)
    {
        if (host is not IModuleHostData slots) return "모듈을 끼울 수 없는 아이템입니다.";
        if (_slot == ModuleSlotType.None) return "슬롯이 지정되지 않은 모듈입니다.";
        if (!slots.HasSlot(_slot)) return $"{ItemText.ModuleSlotName(_slot)} 칸이 없습니다.";

        // 비어있으면 카테고리 제한 없음. 파츠에는 카테고리가 없다.
        if (host is PlayerWeaponDataSO weapon && _allowedCategories.Count > 0 && !_allowedCategories.Contains(weapon.Category))
            return $"{weapon.Category} 무기에는 끼울 수 없습니다.";

        return string.Empty;
    }
}
