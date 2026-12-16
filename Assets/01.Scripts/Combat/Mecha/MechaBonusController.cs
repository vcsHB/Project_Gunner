using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파츠 밖에서 기체 전체에 붙는 수치 — 플레이어 기체만.
///
/// | 출처 | 기체 수치 | 무기 수치(두 팔) |
/// |---|---|---|
/// | 연구(<see cref="TechEffects"/>) | 여기 | 여기 |
/// | 프로토타입 모듈 | <see cref="MechaPartController"/>(파츠와 같은 길) | 여기(<see cref="PrototypeModuleDataSO.WeaponDeltas"/>) |
///
/// 무기 수치는 무기 오브젝트의 <see cref="PlayerWeaponBase.Status"/>에 origin을 나눠 건다 — 손이 바뀌거나(<see cref="HandController.OnHandChangedEvent"/>)
/// 연구 단계가 바뀌면(<see cref="ResearchState.OnLevelsChangedEvent"/>) 다시 건다.
/// 툴팁·작업장 미리보기(<see cref="WeaponStatusBuilder"/>)에는 들어가지 않는다 — 무기 개체의 수치만 보인다.
/// </summary>
[RequireAgentComponent(typeof(AgentStatus))]
public class MechaBonusController : MonoBehaviour, IAgentComponent
{
    private sealed class Origin
    {
        private readonly string _name;
        public Origin(string name) => _name = name;
        public override string ToString() => _name;
    }

    private readonly Origin _research = new("Bonus:Research");
    private readonly Origin _prototype = new("Bonus:Prototype");

    private readonly List<PlayerWeaponBase> _weapons = new();

    private Agent _owner;
    private AgentStatus _status;
    private HandController _hands;
    private EquipmentController _equipment;

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _status = _owner.GetCompo<AgentStatus>();
        _hands = _owner.GetCompo<HandController>();
        _equipment = _owner.GetCompo<EquipmentController>();

        ResearchState.OnLevelsChangedEvent += Refresh;
        if (_hands != null) _hands.OnHandChangedEvent += HandleHandChanged;
        if (_equipment != null) _equipment.OnEquipChangedEvent += HandleEquipChanged;

        Refresh();
    }

    public void Dispose()
    {
        ResearchState.OnLevelsChangedEvent -= Refresh;
        if (_hands != null) _hands.OnHandChangedEvent -= HandleHandChanged;
        if (_equipment != null) _equipment.OnEquipChangedEvent -= HandleEquipChanged;

        _status?.RemoveModifiers(_research);
        ClearWeapons();
    }

    private void HandleHandChanged(EquipSlotType slot, HandActionBase hand) => RefreshWeapons();

    private void HandleEquipChanged(EquipSlotType slot, ItemStack stack)
    {
        if (slot == EquipSlotType.Prototype) RefreshWeapons();
    }

    private bool Applies => _owner is Player;

    private void Refresh()
    {
        if (_status == null) return;

        _status.RemoveModifiers(_research);
        if (Applies)
        {
            IReadOnlyList<AgentStatDelta> deltas = TechEffects.AgentDeltas;
            for (int i = 0; i < deltas.Count; i++) ApplyAgent(deltas[i]);
        }

        RefreshWeapons();
    }

    private void ApplyAgent(AgentStatDelta delta)
    {
        switch (_status.GetStatus(delta.type))
        {
            case Status<float> f:
                f.AddModifier(_research, delta.value, delta.mode);
                break;
            case Status<int> n when delta.mode == ModifierMode.Additive:
                n.AddModifier(_research, Mathf.RoundToInt(delta.value), delta.mode);
                break;
            default:
                Debug.LogWarning($"[MechaBonus] 연구 수치 {delta.type}({delta.mode})는 걸 수 없다 — 정수 스탯은 Additive만.");
                break;
        }
    }

    private void RefreshWeapons()
    {
        ClearWeapons();
        if (!Applies || _hands == null) return;

        PrototypeModuleDataSO proto = _equipment != null ? _equipment.GetStack(EquipSlotType.Prototype).Resolve<PrototypeModuleDataSO>() : null;
        IReadOnlyList<WeaponStatDelta> research = TechEffects.WeaponDeltas;

        for (int i = 0; i < _hands.MountCount; i++)
        {
            if (_hands.HandAt(i) is not PlayerWeaponBase weapon || weapon.Status == null) continue;

            _weapons.Add(weapon);
            for (int d = 0; d < research.Count; d++) Apply(weapon.Status, research[d], _research);
            if (proto != null)
                for (int d = 0; d < proto.WeaponDeltas.Count; d++) Apply(weapon.Status, proto.WeaponDeltas[d], _prototype);
        }
    }

    private static void Apply(WeaponStatus status, WeaponStatDelta delta, object origin)
    {
        if (!delta.IsValid) return;
        status.Get(delta.type)?.AddModifier(origin, delta.value, delta.mode);
    }

    private void ClearWeapons()
    {
        for (int i = 0; i < _weapons.Count; i++)
        {
            WeaponStatus status = _weapons[i] != null ? _weapons[i].Status : null;
            if (status == null) continue;
            status.RemoveModifiers(_research);
            status.RemoveModifiers(_prototype);
        }

        _weapons.Clear();
    }
}
