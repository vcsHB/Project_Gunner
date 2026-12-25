using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기체에 무엇이 달렸고, 그게 무슨 효과인가. <b>장비 슬롯이 실제 효과를 갖는 유일한 지점이다.</b>
///
/// 두 가지를 한 컴포넌트에 둔다 — 진입할 때 <b>채우고</b>, 그 변화를 스탯에 <b>반영한다.</b>
/// 나누지 않은 이유는 같은 이벤트의 생산자와 소비자이기 때문이다. 둘 다
/// <see cref="EquipmentController"/> 없이는 의미가 없고, 한쪽만 붙은 기체는 성립하지 않는다.
///
/// <b>회전은 여기 없다.</b> 그건 표현이고(<see cref="MechaRotationController"/>),
/// 회전만 필요한 유닛이 실제로 생긴다.
///
/// 비주얼(프리팹 생성)도 여기서 하지 않는다. 스탯과 프리팹 생성을 한 클래스가 들면,
/// 프리팹이 없는 파츠에서 스탯까지 같이 빠진다.
/// </summary>
[RequireAgentComponent(typeof(AgentStatus))]
[RequireAgentComponent(typeof(EquipmentController))]
public class MechaPartController : MonoBehaviour, IAgentComponent
{
    /// <summary>
    /// modifier의 origin. <b>슬롯마다 다른 객체여야 한다.</b>
    ///
    /// PartDataSO 자신을 origin으로 쓰면 같은 파츠를 두 슬롯에 달았을 때
    /// 한쪽을 빼는 순간 양쪽 modifier가 같이 걷힌다. origin은 참조 동일성으로 비교되기 때문이다.
    /// </summary>
    private sealed class SlotOrigin
    {
        private readonly EquipSlotType _slot;

        public SlotOrigin(EquipSlotType slot) => _slot = slot;

        public override string ToString() => $"MechaPart:{_slot}";
    }

    /// <summary>진입할 때 기체를 채우는 설정. 인스펙터에서 한 블록으로 접힌다.</summary>
    [Serializable]
    public class LoadoutSettings
    {
        [Tooltip("격납고에서 넘어온 구성이 없을 때 쓸 기본값. 디버그용이다.")]
        public MechaLoadoutSO defaultLoadout;

        [Tooltip("새 판으로 취급해 월드 상태를 되돌린다. " +
                 "이걸 켠 것이 씬에 둘 이상이면 서로의 아이템 인스턴스를 지운다.")]
        public bool resetWorldState = true;

        [Tooltip("켜면 매번 같은 시드로 시작한다. 재현이 필요한 테스트에 쓴다.")]
        public bool useFixedSeed;

        public int seed;
    }

    /// <summary>
    /// 에디터 테스트 출격 구성(<c>LoadoutBootstrap</c>만 넣는다). 있으면 플레이어 기체의 에셋 기본값보다 우선한다.
    /// 빌드에서는 늘 null — 정적이어도 플레이어별 상태가 아니다.
    /// </summary>
    public static MechaLoadoutSO PendingLoadout { get; set; }

    [SerializeField] private LoadoutSettings _loadout = new();

    private readonly Dictionary<EquipSlotType, SlotOrigin> _origins = new();

    // 파츠 모듈(11-3). 장착된 개체의 모듈 변경을 듣고, 동작 모듈은 기체 밑에 띄운다.
    private readonly Dictionary<EquipSlotType, ModdableItemInstance> _hooked = new();
    private readonly Dictionary<EquipSlotType, Action<ModuleSlotType, ModuleDataSO>> _hookHandlers = new();
    private readonly Dictionary<EquipSlotType, List<MechaModuleBehaviour>> _behaviours = new();

    private Agent _owner;
    private AgentStatus _status;

    // 구성이 이미 정해졌는가. Start가 스포너의 구성을 덮어쓰지 않게 막는다.
    private bool _resolved;
    private EquipmentController _equipment;

    /// <summary>지금 달려 있는 코어. 조준점·조준 거리를 읽을 쪽이 쓴다. 없으면 null.</summary>
    public CoreDataSO Core => _equipment != null ? _equipment.Get<CoreDataSO>(EquipSlotType.Core) : null;

    /// <summary>지금 적용된 구성. 없으면 null.</summary>
    public MechaLoadoutSO AppliedLoadout { get; private set; }

    public void Initialize(Agent owner)
    {
        _owner = owner;
    }

    public void AfterInitialize()
    {
        _status = _owner.GetCompo<AgentStatus>();
        _equipment = _owner.GetCompo<EquipmentController>();

        if (_status == null || _equipment == null)
        {
            Debug.LogError("[MechaPart] AgentStatus 또는 EquipmentController가 없습니다.", this);
            return;
        }

        _equipment.OnEquipChangedEvent += HandleEquipChanged;

        // 컴포넌트 초기화 순서는 보장되지 않는다. 구독보다 먼저 장착된 것이 있으면
        // 이벤트를 놓치므로 현재 상태를 한 번 훑는다.
        SyncAll();
    }

    public void Dispose()
    {
        if (_equipment != null)
            _equipment.OnEquipChangedEvent -= HandleEquipChanged;

        foreach (EquipSlotType slot in new List<EquipSlotType>(_hooked.Keys))
            Unhook(slot);

        foreach (EquipSlotType slot in new List<EquipSlotType>(_behaviours.Keys))
            DespawnBehaviours(slot);

        if (_status != null)
        {
            foreach (SlotOrigin origin in _origins.Values)
                _status.RemoveModifiers(origin);
        }

        _origins.Clear();
    }

    #region 스탯 반영

    private void SyncAll()
    {
        foreach (EquipSlotType slot in Enum.GetValues(typeof(EquipSlotType)))
        {
            if (slot == EquipSlotType.None) continue;

            ItemStack stack = _equipment.GetStack(slot);
            if (stack.IsEmpty) continue;

            HandleEquipChanged(slot, stack);
        }
    }

    private void HandleEquipChanged(EquipSlotType slot, ItemStack stack)
    {
        Unhook(slot);
        Reapply(slot, stack);
        Hook(slot, stack.ResolveInstance() as ModdableItemInstance);
    }

    /// <summary>
    /// 그 칸의 파츠 스탯 + 끼운 모듈의 기체 스탯(<see cref="ModuleDataSO.AgentDeltas"/>)을 같은 origin으로 다시 건다.
    /// 무기 칸은 PartDataSO가 아니라 여기서 아무것도 안 한다(무기 모듈은 ModdingController).
    /// </summary>
    private void Reapply(EquipSlotType slot, ItemStack stack)
    {
        SlotOrigin origin = GetOrigin(slot);

        // 해제든 교체든 이전 것을 먼저 걷어낸다. 교체에서 빼먹으면 조용히 중첩된다.
        _status.RemoveModifiers(origin);
        DespawnBehaviours(slot);

        PartDataSO part = stack.Resolve<PartDataSO>();
        if (part == null) return;

        IReadOnlyList<AgentStatDelta> deltas = part.Deltas;
        for (int i = 0; i < deltas.Count; i++)
            ApplyDelta(deltas[i], origin, part);

        if (stack.ResolveInstance() is not ModdableItemInstance moddable) return;

        foreach (ModuleDataSO module in moddable.Modules.Values)
        {
            if (module == null) continue;

            IReadOnlyList<AgentStatDelta> moduleDeltas = module.AgentDeltas;
            for (int i = 0; i < moduleDeltas.Count; i++)
                ApplyDelta(moduleDeltas[i], origin, module);

            SpawnBehaviour(slot, module);
        }
    }

    private void Hook(EquipSlotType slot, ModdableItemInstance instance)
    {
        if (instance == null) return;

        Action<ModuleSlotType, ModuleDataSO> handler = (_, _) => Reapply(slot, _equipment.GetStack(slot));
        instance.OnModuleChangedEvent += handler;

        _hooked[slot] = instance;
        _hookHandlers[slot] = handler;
    }

    private void Unhook(EquipSlotType slot)
    {
        if (_hooked.TryGetValue(slot, out ModdableItemInstance instance) && _hookHandlers.TryGetValue(slot, out Action<ModuleSlotType, ModuleDataSO> handler))
            instance.OnModuleChangedEvent -= handler;

        _hooked.Remove(slot);
        _hookHandlers.Remove(slot);
    }

    private void SpawnBehaviour(EquipSlotType slot, ModuleDataSO module)
    {
        if (module.MechaBehaviourPrefab == null) return;

        MechaModuleBehaviour behaviour = Instantiate(module.MechaBehaviourPrefab, transform);
        behaviour.name = $"Module_{slot}_{module.name}";
        behaviour.OnAttached(_owner, module);

        if (!_behaviours.TryGetValue(slot, out List<MechaModuleBehaviour> list))
        {
            list = new List<MechaModuleBehaviour>();
            _behaviours[slot] = list;
        }

        list.Add(behaviour);
    }

    private void DespawnBehaviours(EquipSlotType slot)
    {
        if (!_behaviours.TryGetValue(slot, out List<MechaModuleBehaviour> list)) return;

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == null) continue;
            list[i].OnDetached();
            Destroy(list[i].gameObject);
        }

        list.Clear();
    }

    /// <summary>그 칸에 떠 있는 동작 모듈. 확인·테스트용.</summary>
    public IReadOnlyList<MechaModuleBehaviour> BehavioursAt(EquipSlotType slot)
        => _behaviours.TryGetValue(slot, out List<MechaModuleBehaviour> list) ? list : Array.Empty<MechaModuleBehaviour>();

    private SlotOrigin GetOrigin(EquipSlotType slot)
    {
        if (_origins.TryGetValue(slot, out SlotOrigin origin)) return origin;

        origin = new SlotOrigin(slot);
        _origins[slot] = origin;

        return origin;
    }

    private void ApplyDelta(AgentStatDelta delta, SlotOrigin origin, ItemDataSO part)
    {
        if (!delta.IsValid) return;

        StatusBase status = _status.GetStatus(delta.type);

        switch (status)
        {
            case Status<float> floatStatus:
                floatStatus.AddModifier(origin, delta.value, delta.mode);
                break;

            case Status<int> intStatus:
                // Status<int>의 modifier 값이 int라서 비율이 0으로 잘린다. 조용히 틀리느니 거부한다.
                if (delta.mode == ModifierMode.Percent)
                {
                    Debug.LogWarning(
                        $"[MechaPart] {part.DisplayName}의 {delta.type}에 Percent를 쓸 수 없습니다. " +
                        "정수 스탯이라 비율이 잘립니다. Additive로 주세요.", part);
                    return;
                }

                intStatus.AddModifier(origin, Mathf.RoundToInt(delta.value), delta.mode);
                break;

            default:
                Debug.LogWarning(
                    $"[MechaPart] {part.DisplayName}의 {delta.type}은 수치 스탯이 아니라 적용할 수 없습니다.", part);
                break;
        }
    }

    #endregion

    #region 진입할 때 채우기

    /// <summary>
    /// AfterInitialize가 아니라 Start에서 적용한다.
    /// 컴포넌트 초기화 순서는 보장되지 않아서, AfterInitialize에서 장착하면
    /// 아직 구독하지 않은 컴포넌트가 장착 이벤트를 통째로 놓친다.
    /// Start는 모든 Awake(= Agent의 초기화 전체)가 끝난 뒤다.
    /// </summary>
    private void Start()
    {
        // 스폰하는 쪽이 이미 넣어줬으면 덮지 않는다. 적은 스포너가 굴려서 넘긴다.
        if (_resolved) return;

        // 월드 리셋은 <b>진입 시점에만</b> 일어난다. SetLoadout은 "구성을 바꾼다"지
        // "새 판을 시작한다"가 아니다 — 적이 스폰될 때마다 레지스트리를 비우면 안 된다.
        if (_loadout.resetWorldState)
            ResetWorldState();

        ApplyLoadout(ResolveStartLoadout());
    }

    /// <summary>
    /// 진입 구성. <b>격납고가 넘긴 것은 플레이어 것이다</b> —
    /// 정적이라 적까지 읽으면 적이 플레이어의 기체를 입고 나온다.
    /// 적 구성은 스포너가 <see cref="ApplyEntries"/>로 넘긴다.
    /// </summary>
    private MechaLoadoutSO ResolveStartLoadout()
    {
        if (PendingLoadout != null && _owner is Player) return PendingLoadout;

        return _loadout.defaultLoadout;
    }

    /// <summary>
    /// 기록된 기체로 시작한다 — 씬을 건너온 기체(<see cref="PlayerPilot"/>). Start보다 <b>먼저</b> 불러야 한다(씬이 열린 직후).
    /// 기본 구성 대신 이걸 입히고, 첫 출격과 같이 월드 상태를 되돌린다. 기록이 붙잡은 인스턴스는 판 밖 상태라 남는다 —
    /// 그래서 기록을 비우는 건 입힌 <b>뒤</b>다(부르는 쪽).
    /// </summary>
    /// <param name="resetWorld">씬에 들어온 기체 하나만 true. 격납고에서 다시 세우는 기체·조립기가 세우는 기체는 false —
    /// 하나를 세울 때마다 레지스트리를 비우면 먼저 세운 기체의 인스턴스가 날아간다.</param>
    public void BeginFromRecord(MechaRecord record, List<ItemStack> leftover = null, bool resetWorld = true)
    {
        if (resetWorld && _loadout.resetWorldState)
            ResetWorldState();

        _resolved = true;
        AppliedLoadout = null;

        record?.ApplyTo(_owner, leftover);
    }

    /// <summary>밖에서 구성을 넣는다. 스포너·격납고가 쓴다.</summary>
    public void SetLoadout(MechaLoadoutSO loadout) => ApplyLoadout(loadout);

    private void ApplyLoadout(MechaLoadoutSO loadout)
    {
        AppliedLoadout = loadout;

        if (loadout == null)
        {
            _resolved = true;
            return;
        }

        ApplyEntries(loadout.Entries, loadout.CargoItems, loadout);
    }

    /// <summary>
    /// 에셋이 아닌 곳에서 만든 구성을 적용한다. 런타임에 굴린 조합
    /// (<see cref="MechaLoadoutTableSO"/>)이 이 경로로 들어온다.
    /// </summary>
    public void ApplyEntries(
        IReadOnlyList<MechaLoadoutSO.Entry> entries,
        IReadOnlyList<MechaLoadoutSO.Cargo> cargo,
        UnityEngine.Object context = null)
    {
        _resolved = true;

        if (_equipment == null)
        {
            Debug.LogError("[Loadout] EquipmentController가 없어 구성을 적용할 수 없습니다.", this);
            return;
        }

        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
                Equip(entries[i], context);
        }

        LoadCargo(cargo, context);
    }

    /// <summary>
    /// 적재함을 채운다. 장착보다 <b>나중</b>이어야 한다 —
    /// 적재 칸 수가 파츠 스탯(InventorySize)을 따라가므로, 먼저 실으면 칸이 모자란다.
    /// </summary>
    private void LoadCargo(IReadOnlyList<MechaLoadoutSO.Cargo> cargo, UnityEngine.Object context)
    {
        if (cargo == null || cargo.Count == 0) return;

        InventoryController controller = _owner.GetCompo<InventoryController>();
        if (controller == null || controller.Inventory == null)
        {
            Debug.LogWarning("[Loadout] 적재할 인벤토리가 없습니다.", this);
            return;
        }

        for (int i = 0; i < cargo.Count; i++)
        {
            if (!cargo[i].IsValid) continue;

            Load(controller.Inventory, cargo[i], context);
        }
    }

    private void Load(Inventory inventory, MechaLoadoutSO.Cargo cargo, UnityEngine.Object context)
    {
        // 개체 상태가 있는 아이템은 겹쳐지지 않으므로 한 칸에 하나씩 넣는다.
        if (cargo.item.RequiresInstance)
        {
            for (int i = 0; i < cargo.count; i++)
            {
                ItemStack stack = ItemInstanceRegistry.CreateStack(cargo.item);

                if (stack.IsEmpty || !inventory.AddStack(stack))
                {
                    Debug.LogWarning($"[Loadout] {cargo.item.DisplayName}을 다 싣지 못했습니다.", context);
                    return;
                }
            }

            return;
        }

        int left = inventory.Add(cargo.item.Id, cargo.count);

        if (left > 0)
            Debug.LogWarning($"[Loadout] 적재 칸이 모자라 {cargo.item.DisplayName} {left}개를 못 실었습니다.", context);
    }

    private void Equip(MechaLoadoutSO.Entry entry, UnityEngine.Object context)
    {
        if (!entry.IsValid) return;

        if (!entry.item.CanEquipTo(entry.slot))
        {
            Debug.LogWarning(
                $"[Loadout] {entry.item.DisplayName}은 {entry.slot} 슬롯에 들어가지 않습니다.", context);
            return;
        }

        // 무기처럼 개체 상태가 있는 아이템은 인스턴스를 만들어야 모딩·내구도가 붙는다.
        // CreateStack이 RequiresInstance를 보고 알아서 갈라준다.
        ItemStack stack = ItemInstanceRegistry.CreateStack(entry.item);
        if (stack.IsEmpty)
        {
            Debug.LogWarning(
                $"[Loadout] {entry.item.DisplayName}을 만들지 못했습니다. " +
                "ItemDatabase에 등록되어 있는지 확인하세요.", context);
            return;
        }

        _equipment.Equip(entry.slot, stack);
    }

    /// <summary>
    /// 새 판(리스폰). 월드 상태를 지우고 진입 구성을 다시 입힌다. <see cref="RunController"/>가 부른다.
    /// <paramref name="keepInstances"/>는 살아남는 아이템(안전 슬롯)의 인스턴스 — 레지스트리에서 지우면 개량·내구도가 날아간다.
    /// 장비·적재함을 비우는 건 부르는 쪽이 먼저 한다.
    /// </summary>
    public void StartNewRun(IReadOnlyCollection<uint> keepInstances)
    {
        ResetWorldState(keepInstances);
        ApplyLoadout(ResolveStartLoadout());
    }

    /// <summary>
    /// 이전 판의 흔적을 지운다. ItemInstanceRegistry는 정적이라
    /// 플레이 모드를 나가도 살아남는다.
    ///
    /// 첫 출격(<see cref="Start"/>)과 새 판(<see cref="StartNewRun"/>) 두 곳에서만 불린다.
    /// </summary>
    private void ResetWorldState(IReadOnlyCollection<uint> keepInstances = null)
    {
        // 판 밖 상태(창고·격납고)가 붙잡은 인스턴스는 판이 바뀌어도 산다.
        HashSet<uint> keep = keepInstances != null ? new HashSet<uint>(keepInstances) : new HashSet<uint>();
        PlayerPilot.CollectPersistentInstances(keep);

        ItemInstanceRegistry.ClearExcept(keep);
        GameRandom.Reseed(_loadout.useFixedSeed ? _loadout.seed : Environment.TickCount);
    }

    #endregion
}
