using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 프로토타입 모듈 — 기체의 <see cref="EquipSlotType.Prototype"/> 칸에 하나. 강한 효과지만 <b>출격 수</b>(<see cref="MaxSorties"/>)만큼 쓰고 사라진다.
///
/// | 효과 | 길 |
/// |---|---|
/// | 기체 수치 | <see cref="PartDataSO.Deltas"/> — 코어·추진체와 같은 길(<see cref="MechaPartController"/>) |
/// | 무기 수치 | <see cref="WeaponDeltas"/> — 두 팔 무기 전부(<see cref="MechaBonusController"/>) |
///
/// 남은 출격 수는 개체 상태(<see cref="PrototypeItemInstance"/>). 출격에서 돌아올 때 1 줄고(<see cref="PlayerPilot.LeaveScene"/>), 0이면 칸에서 사라진다.
/// 부위가 아니다 — 내구도·부위 체력 없음. 분해 불가(특수 부품 복제 방지). Id 대역 12000~12999.
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/PrototypeModuleData")]
public class PrototypeModuleDataSO : PartDataSO
{
    [Header("Prototype")]
    [Tooltip("두 팔 무기 전부에 붙는 변화.")]
    [SerializeField] private List<WeaponStatDelta> _weaponDeltas = new();

    [Tooltip("이만큼 출격하면 사라진다.")]
    [SerializeField, Min(1)] private int _maxSorties = 3;

    public IReadOnlyList<WeaponStatDelta> WeaponDeltas => _weaponDeltas;
    public int MaxSorties => _maxSorties;

    public override bool HasDurability => false;

    public override ItemInstance CreateRuntimeInstance() => new PrototypeItemInstance { RemainingSorties = _maxSorties };
}

/// <summary>프로토타입 모듈 개체 — 남은 출격 수.</summary>
public class PrototypeItemInstance : ItemInstance
{
    public int RemainingSorties { get; set; }

    /// <summary>출격 하나를 쓴다. 다 썼으면 true.</summary>
    public bool ConsumeSortie()
    {
        RemainingSorties = Mathf.Max(0, RemainingSorties - 1);
        return RemainingSorties <= 0;
    }
}
