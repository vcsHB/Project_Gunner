using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 부서져 떨어져 나간 <b>부위 조각</b> 자리에 잔해 적재함(<see cref="LootContainer"/>)을 만든다. 유닛 루트(<see cref="MechaPartHealth"/>와 같은 오브젝트)에 붙인다. 적·플레이어 공통.
///
/// 부서진 파츠는 사라진다(<see cref="MechaPartHealth"/>). 대신 그 자리에 잔해가 남고, <b>그 부위 계열의 특수 부품</b>(<see cref="SalvageDataSO"/>)이 확률로 들어 있다
/// 팔(무기 슬롯) = 무기, 추진체 = 추진, 코어 = 코어. 부위를 노려 부수는 이유다. 파츠가 통째로 돌아오지는 않는다.
/// <b>적의 부위만</b> — 플레이어 기체의 부위 잔해는 비어 있다(자기 파츠를 부숴 특수 부품을 만드는 길을 막는다).
/// 비지 않은 동안 남고, 비면 <see cref="LootContainer"/>의 규칙대로 흐려져 사라진다. 아무것도 안 나오면 만들지 않는다(조각 그림만 흐려진다).
///
/// <b>게임 쪽이다</b> — 부위 파괴(<see cref="MechaPartHealth.OnPartDestroyedEvent"/>)를 직접 듣는다. 연출(<see cref="PartBreakFeedback"/>)과 누가 먼저 듣는지에 기대지 않는다:
/// 연출이 나중이면 <see cref="TryTakeSpawned"/>로 가져가고, 먼저였으면 <see cref="OnSpawnedEvent"/>로 받아 만들어 둔 조각을 붙인다.
/// 굴림·튕기는 자리는 <see cref="GameRandom.World"/>다(전리품·판정 위치는 월드를 만드는 판정). 기체 전체의 잔해는 <see cref="WreckLoot"/>가 따로 맡는다.
/// </summary>
public class PartWreckLoot : MonoBehaviour, IAgentComponent
{
    [Tooltip("부위가 부서졌을 때 그 계열 특수 부품이 나올 확률.")]
    [SerializeField, Range(0f, 1f)] private float _salvageChance = 0.5f;

    [Tooltip("나오는 특수 부품의 등급. 지역 위협이 더한다(RegionThreat.SalvageTier).")]
    [SerializeField, Range(1, 3)] private int _salvageTier = 1;

    /// <summary>부위 잔해 적재함을 만들었다(부위, 적재함). 연출이 조각 그림을 붙인다 — 연출이 먼저 들었을 때의 길.</summary>
    public event Action<EquipSlotType, LootContainer> OnSpawnedEvent;

    private Agent _owner;
    private EquipmentController _equipment;
    private MechaPartHealth _parts;
    private MechaAssembler _assembler;

    // 이번 프레임에 만든 잔해 — 연출이 같은 이벤트 안에서 가져간다.
    private readonly Dictionary<EquipSlotType, LootContainer> _fresh = new();
    private int _freshFrame = -1;

    private static readonly List<ItemStack> s_buffer = new();

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _equipment = _owner.GetCompo<EquipmentController>();
        _assembler = _owner.GetCompo<MechaAssembler>();
        _parts = _owner.GetCompo<MechaPartHealth>();

        if (_parts != null) _parts.OnPartDestroyedEvent += HandlePartDestroyed;
    }

    public void Dispose()
    {
        if (_parts != null) _parts.OnPartDestroyedEvent -= HandlePartDestroyed;
    }

    /// <summary>이 부위에 이번 프레임 만든 잔해가 있으면 넘긴다(한 번만). 연출이 조각 그림을 붙인다.</summary>
    public bool TryTakeSpawned(EquipSlotType slot, out LootContainer container)
    {
        container = null;
        if (_freshFrame != Time.frameCount || !_fresh.Remove(slot, out container)) return false;
        return container != null;
    }

    /// <summary>협동 게스트: 호스트가 보낸 거울 적재함을 이 부위 것으로 내놓는다 — 부위 파괴 연출과 같은 프레임에(<see cref="NetWorldTransport"/>).</summary>
    public void OfferSpawned(EquipSlotType slot, LootContainer container)
    {
        if (container == null) return;
        if (_freshFrame != Time.frameCount) _fresh.Clear();
        _freshFrame = Time.frameCount;
        _fresh[slot] = container;
        OnSpawnedEvent?.Invoke(slot, container);
    }

    // 이 순간에는 부서진 파츠가 아직 슬롯에 있다(MechaPartHealth.OnPartDestroyedEvent 안).
    private void HandlePartDestroyed(EquipSlotType slot)
    {
        if (_owner is not Enemy enemy || !enemy.DropsPartSalvage) return; // 플레이어 부위·하이브 증원은 비어 있다
        if (enemy.IsRemoteView) return; // 협동 비춤 — 잔해는 호스트가 만들어 보낸다

        ItemDataSO part = _equipment != null ? _equipment.Get(slot) : null;
        Transform mount = _assembler != null ? _assembler.GetMountPoint(slot) : null;
        if (part == null || mount == null) return;

        s_buffer.Clear();
        Roll(slot, s_buffer);

        // 자리는 항상 굴린다 — 호출 횟수가 결과에 따라 달라지지 않게.
        Vector2 start = mount.position;
        Vector2 outward = start - (Vector2)_owner.transform.position;
        if (outward.sqrMagnitude < 0.0001f) outward = GameRandom.World.InsideUnitCircle();
        if (outward.sqrMagnitude < 0.0001f) outward = Vector2.up;
        outward.Normalize();

        float angle = GameRandom.World.Range(-30f, 30f);
        float speed = GameRandom.World.Range(LootWreckSpawner.PartSpeedMin, LootWreckSpawner.PartSpeedMax);
        Vector2 velocity = LootWreckSpawner.Rotate(outward, angle) * speed;

        LootContainer container = LootWreckSpawner.Spawn($"Wreck_{slot}", start, velocity, s_buffer);
        if (container != null)
        {
            if (_freshFrame != Time.frameCount) _fresh.Clear();
            _freshFrame = Time.frameCount;
            _fresh[slot] = container;
            OnSpawnedEvent?.Invoke(slot, container);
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
