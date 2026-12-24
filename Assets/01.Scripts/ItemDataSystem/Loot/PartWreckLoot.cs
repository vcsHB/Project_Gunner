using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 부서져 떨어져 나간 <b>부위 조각</b>에 적재함(<see cref="LootContainer"/>)을 단다. 유닛 루트(<see cref="PartBreakFeedback"/>와 같은 오브젝트)에 붙인다. 적·플레이어 공통.
///
/// 부서진 파츠는 사라진다(<see cref="MechaPartHealth"/>). 대신 그 자리에 잔해가 남고, <b>그 부위 계열의 특수 부품</b>(<see cref="SalvageDataSO"/>)이 확률로 들어 있다
/// 팔(무기 슬롯) = 무기, 추진체 = 추진, 코어 = 코어. 부위를 노려 부수는 이유다. 파츠가 통째로 돌아오지는 않는다.
/// <b>적의 부위만</b> — 플레이어 기체의 부위 잔해는 비어 있다(자기 파츠를 부숴 특수 부품을 만드는 길을 막는다).
/// 비지 않은 동안 남고, 비면 <see cref="LootContainer"/>의 규칙대로 흐려져 사라진다. 아무것도 안 나오면 조각은 원래대로 흐려진다.
///
/// 굴림은 <see cref="GameRandom.World"/>다(전리품은 월드를 만드는 판정). 기체 전체의 잔해는 <see cref="WreckLoot"/>가 따로 맡는다.
/// </summary>
public class PartWreckLoot : MonoBehaviour
{
    [Tooltip("부위가 부서졌을 때 그 계열 특수 부품이 나올 확률.")]
    [SerializeField, Range(0f, 1f)] private float _salvageChance = 0.5f;

    [Tooltip("나오는 특수 부품의 등급. 지역 위협이 더한다(RegionThreat.SalvageTier).")]
    [SerializeField, Range(1, 3)] private int _salvageTier = 1;

    private Agent _owner;
    private PartBreakFeedback _visual;
    private EquipmentController _equipment;

    private static readonly List<ItemStack> s_buffer = new();

    private void Start()
    {
        _owner = GetComponentInParent<Agent>();
        _visual = GetComponent<PartBreakFeedback>();
        _equipment = _owner != null ? _owner.GetCompo<EquipmentController>() : null;

        if (_visual != null)
            _visual.OnPartWreckSpawnedEvent += HandlePartWreckSpawned;
        else
            Debug.LogWarning($"[PartWreckLoot] {name}에 PartBreakFeedback이 없어 부위 잔해를 만들 수 없습니다.", this);
    }

    private void OnDestroy()
    {
        if (_visual != null)
            _visual.OnPartWreckSpawnedEvent -= HandlePartWreckSpawned;
    }

    // 이 순간에는 부서진 파츠가 아직 슬롯에 있다(MechaPartHealth.OnPartDestroyedEvent 안).
    private void HandlePartWreckSpawned(EquipSlotType slot, GameObject debris)
    {
        if (_owner is not Enemy enemy || !enemy.DropsPartSalvage) return; // 플레이어 부위·하이브 증원은 비어 있다

        ItemDataSO part = _equipment != null ? _equipment.Get(slot) : null;
        if (part == null) return;

        s_buffer.Clear();
        Roll(slot, s_buffer);

        if (s_buffer.Count > 0)
        {
            PartDebris pieces = debris.GetComponent<PartDebris>();
            if (pieces != null) pieces.MakePersistent();

            debris.AddComponent<LootContainer>().Fill(s_buffer);
        }

        s_buffer.Clear();
    }

    private void Roll(EquipSlotType slot, List<ItemStack> results)
    {
        // 확률은 항상 굴린다 — 호출 횟수가 달라지면 이후 굴림이 어긋난다(UnitDataSO.RollLoot와 같은 규칙).
        bool hit = GameRandom.World.Value < _salvageChance;

        int threat = _owner is Enemy enemy ? enemy.Threat : RegionThreat.Min;
        SalvageDataSO salvage = SalvageDataSO.Find(FamilyOf(slot), RegionThreat.SalvageTier(_salvageTier, threat));
        if (hit && salvage != null && salvage.IsRegistered) results.Add(new ItemStack(salvage.Id, 1));
    }

    private static SalvageFamilyType FamilyOf(EquipSlotType slot) => slot switch
    {
        EquipSlotType.Core => SalvageFamilyType.Core,
        EquipSlotType.Booster => SalvageFamilyType.Propulsion,
        _ => SalvageFamilyType.Weapon, // 팔 — 무기·도구
    };
}
