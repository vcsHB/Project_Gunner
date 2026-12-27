using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 팔·추진체의 부위 체력. <b>코어 체력은 여기 없다</b> — 코어는 <see cref="Health"/>(AgentStatus.Health) 그대로이고,
/// 코어가 0이 되면 죽는다.
///
/// 피해 경로: 실드 → (실드가 0이면) 맞은 부위 → 그 부위가 없거나 이미 부서졌으면 본체.
/// <see cref="Health"/>가 방어력 계산 뒤에 <see cref="TryAbsorb"/>를 부른다. 넘친 피해는 버린다 — 실드와 같은 규칙.
///
/// 부서지면 —
/// <list type="bullet">
/// <item>그 부위의 히트박스를 끈다. 뒤에 있던 코어가 대신 맞는다.</item>
/// <item>팔: 그 무기를 막는다(<see cref="HandActionBase.SetDisabled"/>).</item>
/// <item>추진체: <see cref="OnPartDestroyedEvent"/>를 이동이 듣는다(활공·부스터 불가 + 감속).</item>
/// </list>
///
/// <b>부위 체력 = 아이템 내구도</b>(<see cref="ItemInstance.Durability"/>). 바뀔 때마다 써 넣고, 끼울 때 읽는다
/// 깎인 팔을 떼었다 다시 끼워도 깎인 채고, 탈출하면 그대로 다음 판에 간다. <b>코어</b>도 같다 — 기체 체력(<see cref="Health"/>)을 코어 아이템에 써 넣는다.
/// 새 파츠(새 인스턴스)는 가득 찬 채다.
///
/// <b>부서지면 그 파츠는 사라진다</b> — <see cref="OnPartDestroyedEvent"/>(아직 슬롯에 있다: 연출·잔해가 읽는다) 다음
/// 슬롯에서 빼고 개체를 지운다. 수리로 되살아나지 않는다. 수리(<see cref="Repair"/>)는 부서지지 않은 부위만 채운다.
/// </summary>
[RequireAgentComponent(typeof(EquipmentController))]
[RequireAgentComponent(typeof(MechaAssembler))]
[RequireAgentComponent(typeof(HandController), optional: true)]
public class MechaPartHealth : MonoBehaviour, IAgentComponent
{
    /// <summary>(부위, 현재, 최대)</summary>
    public event Action<EquipSlotType, float, float> OnPartHealthChangedEvent;
    /// <summary>부위가 부서졌다. <b>이 순간에는 아직 슬롯에 있다</b> — 듣는 쪽이 파츠를 읽을 수 있다. 끝나면 슬롯에서 빠진다.</summary>
    public event Action<EquipSlotType> OnPartDestroyedEvent;

    private static readonly EquipSlotType[] Parts =
    {
        EquipSlotType.ArmLeft,
        EquipSlotType.ArmRight,
        EquipSlotType.Booster,
    };

    private struct PartState
    {
        public float current;
        public float max;
        public bool destroyed;
    }

    /// <summary>켜면 부서진 파츠가 슬롯에 부서진 채 남는다 — 수리하면 되살아난다(주둔지에서 싸울 때).</summary>
    public bool KeepBrokenParts { get; set; }

    /// <summary><see cref="BreakQuietly"/> 중 — 부서짐 연출(<see cref="PartBreakFeedback"/>·흔들림)은 건너뛴다. 상태·슬롯 처리는 같다.</summary>
    public bool IsQuietBreak { get; private set; }

    /// <summary>연출 없이 부순다 — 늦게 들어온 게스트가 이미 부서진 부위를 맞출 때(<see cref="NetWorldTransport"/>).</summary>
    public void BreakQuietly(EquipSlotType slot)
    {
        IsQuietBreak = true;
        try { TryAbsorb(slot, float.MaxValue); }
        finally { IsQuietBreak = false; }
    }

    /// <summary>남은 부위를 전부 부순다(대파).</summary>
    public void BreakAll()
    {
        for (int i = 0; i < Parts.Length; i++) TryAbsorb(Parts[i], float.MaxValue);
    }

    private readonly PartState[] _states = new PartState[Parts.Length];

    // 지금 붙어 있는 파츠의 개체. 손상을 여기에 써 넣는다. 인스턴스 없는 옛 스택이면 null — 기록 없이 가득 찬 채로 다룬다.
    private readonly ItemInstance[] _instances = new ItemInstance[Parts.Length];
    private ItemInstance _coreInstance;

    /// <summary>부서져 잃은 파츠 하나 — 스택 복사와 그 재료 가치(<see cref="ItemValue"/>, 모듈 포함). 개체는 지워지니 가치는 잃는 순간 잰다.</summary>
    public class LostPart
    {
        public ItemStack Stack;
        public readonly List<ItemStack> Value = new();
    }

    // 이번 판에 부서져 잃은 파츠. 결과(RunResult.Capture)가 읽는다. ResetAll(새 판·풀 재사용)이 비운다. 기체마다 — 협동이면 각자.
    private readonly List<LostPart> _lostParts = new();

    /// <summary>이번 판에 부서져 슬롯에서 빠진 파츠. <see cref="ResetAll"/>이 비운다.</summary>
    public IReadOnlyList<LostPart> LostParts => _lostParts;

    private Agent _owner;
    private Health _health;
    private EquipmentController _equipment;
    private MechaAssembler _assembler;
    private HandController _hands;

    public IReadOnlyList<EquipSlotType> Slots => Parts;

    public void Initialize(Agent owner)
    {
        _owner = owner;
    }

    public void AfterInitialize()
    {
        _equipment = _owner.GetCompo<EquipmentController>();
        _assembler = _owner.GetCompo<MechaAssembler>();
        _hands = _owner.GetCompo<HandController>(true);
        _health = _owner.GetCompo<Health>();

        if (_health != null)
            _health.OnHealthChangedEvent += HandleCoreHealthChanged;

        if (_equipment != null)
            _equipment.OnEquipChangedEvent += HandleEquipChanged;

        // 몸이 다시 세워지거나 팔이 다시 만들어지면 새 히트박스가 켜진 채로 온다. 부서진 상태를 다시 입힌다.
        if (_assembler != null)
            _assembler.OnAssembledEvent += ApplyAllStates;

        if (_hands != null)
            _hands.OnHandChangedEvent += HandleHandChanged;

        for (int i = 0; i < Parts.Length; i++)
            ResetPart(i, _equipment != null ? _equipment.GetStack(Parts[i]) : default, keepWear: true);

        _coreInstance = _equipment != null ? ResolveInstance(_equipment.GetStack(EquipSlotType.Core)) : null;
    }

    public void Dispose()
    {
        if (_health != null)
            _health.OnHealthChangedEvent -= HandleCoreHealthChanged;

        if (_equipment != null)
            _equipment.OnEquipChangedEvent -= HandleEquipChanged;

        if (_assembler != null)
            _assembler.OnAssembledEvent -= ApplyAllStates;

        if (_hands != null)
            _hands.OnHandChangedEvent -= HandleHandChanged;
    }

    private static int IndexOf(EquipSlotType slot)
    {
        for (int i = 0; i < Parts.Length; i++)
        {
            if (Parts[i] == slot) return i;
        }

        return -1;
    }

    #region 조회

    public bool IsDestroyed(EquipSlotType slot)
    {
        int i = IndexOf(slot);
        return i >= 0 && _states[i].destroyed;
    }

    public float GetCurrent(EquipSlotType slot)
    {
        int i = IndexOf(slot);
        return i >= 0 ? _states[i].current : 0f;
    }

    public float GetMax(EquipSlotType slot)
    {
        int i = IndexOf(slot);
        return i >= 0 ? _states[i].max : 0f;
    }

    /// <summary>수리할 것이 남았는가 (깎인 부위가 하나라도).</summary>
    public bool IsDamaged
    {
        get
        {
            for (int i = 0; i < _states.Length; i++)
            {
                if (_states[i].max > 0f && _states[i].current < _states[i].max) return true;
            }

            return false;
        }
    }

    #endregion

    #region 피해 / 수리

    /// <summary>
    /// 그 부위가 피해를 받았으면 true. 부위 체력이 없거나(0) 이미 부서졌으면 false — 본체가 받는다.
    /// </summary>
    public bool TryAbsorb(EquipSlotType slot, float damage)
    {
        int i = IndexOf(slot);
        if (i < 0) return false;

        ref PartState state = ref _states[i];
        if (state.max <= 0f || state.destroyed) return false;

        state.current = Mathf.Max(0f, state.current - damage);
        RecordWear(i);
        OnPartHealthChangedEvent?.Invoke(slot, state.current, state.max);

        if (state.current <= 0f)
        {
            state.destroyed = true;
            ApplyState(i);
            OnPartDestroyedEvent?.Invoke(slot);
            if (!KeepBrokenParts) LosePart(i);
        }

        return true;
    }

    /// <summary>부서진 파츠를 슬롯에서 빼고 개체를 지운다. 잔해(재료 일부)는 <see cref="PartWreckLoot"/>(게임 쪽)가 <see cref="OnPartDestroyedEvent"/>를 듣고 남긴다.</summary>
    private void LosePart(int index)
    {
        if (_equipment == null) return;

        EquipSlotType slot = Parts[index];
        ItemStack stack = _equipment.GetStack(slot);
        if (stack.IsEmpty) return;

        // 결과 화면은 플레이어 기체만 본다 — 조립 적(Enemy_Test 등)까지 적으면 버려지는 할당만 는다.
        if (_owner is Player)
        {
            LostPart lost = new() { Stack = stack };
            ItemValue.Add(stack, lost.Value); // 개체를 지우기 전에 — 모듈이 개체에 있다
            _lostParts.Add(lost);
        }

        _instances[index] = null; // 다 닳은 기록(0)을 빈 슬롯 리셋이 덮어쓰지 않게 먼저 끊는다
        _equipment.Unequip(slot);

        if (stack.instanceId != 0)
            ItemInstanceRegistry.Release(stack.instanceId);
    }

    /// <summary>모든 부위를 같은 양만큼 채운다. 부서진 부위는 없다 — 부서지면 슬롯에서 빠진다.</summary>
    public void Repair(float amount)
    {
        if (amount <= 0f) return;

        for (int i = 0; i < Parts.Length; i++)
        {
            ref PartState state = ref _states[i];
            if (state.max <= 0f || state.destroyed || state.current >= state.max) continue;

            state.current = Mathf.Min(state.max, state.current + amount);
            RecordWear(i);
            OnPartHealthChangedEvent?.Invoke(Parts[i], state.current, state.max);
        }
    }

    /// <summary>
    /// 개체 내구도를 밖에서 바꿨다(수리 시설 — <see cref="BaseState.OnRepairEndedEvent"/>) — 부위 체력과 코어 체력을 다시 읽는다.
    /// </summary>
    public void ReloadDurability()
    {
        for (int i = 0; i < Parts.Length; i++)
            ResetPart(i, _equipment != null ? _equipment.GetStack(Parts[i]) : default, keepWear: true);

        if (_coreInstance != null && _health != null)
            _health.RestoreRatio(_coreInstance.DurabilityNormalized);
    }

    /// <summary>새 판·리스폰. 붙어 있는 파츠를 전부 가득 채운다 — 기록도 가득으로. 잃은 파츠 기록도 비운다.</summary>
    public void ResetAll()
    {
        _lostParts.Clear();

        for (int i = 0; i < Parts.Length; i++)
            ResetPart(i, _equipment != null ? _equipment.GetStack(Parts[i]) : default, keepWear: false);
    }

    #endregion

    #region 장착 / 상태 입히기

    /// <summary>부위가 갈렸다. 끼운 파츠가 기억하는 손상으로 시작한다 — 새 파츠면 가득.</summary>
    private void HandleEquipChanged(EquipSlotType slot, ItemStack stack)
    {
        if (slot == EquipSlotType.Core)
        {
            HandleCoreChanged(stack);
            return;
        }

        int i = IndexOf(slot);
        if (i < 0) return;

        ResetPart(i, stack, keepWear: true);
    }

    /// <param name="keepWear">true면 파츠가 기억하는 손상으로, false면 가득 채우고 그 기록도 가득으로 덮는다.</param>
    private void ResetPart(int index, ItemStack stack, bool keepWear)
    {
        EquipableItemDataSO data = stack.IsEmpty ? null : stack.Resolve<EquipableItemDataSO>();
        float max = data != null ? data.PartHealth : 0f;

        ItemInstance instance = ResolveInstance(stack);
        _instances[index] = instance;

        float ratio = keepWear && instance != null ? instance.DurabilityNormalized : 1f;
        float current = max * ratio;
        bool destroyed = max > 0f && current <= 0f;

        bool wasDestroyed = _states[index].destroyed;

        _states[index] = new PartState { current = current, max = max, destroyed = destroyed };
        RecordWear(index);
        ApplyState(index);

        OnPartHealthChangedEvent?.Invoke(Parts[index], current, max);

        // 다 닳은 파츠를 끼운 경우(정상 흐름에서는 부서지는 즉시 사라져 없다) — 부서진 채로 붙어 있게만 한다.
        // 장착 이벤트 안에서 다시 빼면 장착이 겹친다.
        if (destroyed && !wasDestroyed)
            OnPartDestroyedEvent?.Invoke(Parts[index]);
    }

    private static ItemInstance ResolveInstance(ItemStack stack)
        => !stack.IsEmpty && ItemInstanceRegistry.TryGet(stack.instanceId, out ItemInstance instance) ? instance : null;

    private void RecordWear(int index)
    {
        ItemInstance instance = _instances[index];
        if (instance == null) return;

        PartState state = _states[index];
        if (state.max > 0f) instance.SetDurabilityFrom(state.current, state.max);
    }

    // ── 코어 — 기체 체력을 코어 아이템에 남긴다 ──

    /// <summary>
    /// 코어가 갈렸다. 먼저 기록처를 새 코어로 바꾸고, 그 코어가 기억하는 비율로 체력을 맞춘다.
    /// 장착이 최대 체력을 바꾸는 것(<see cref="MechaPartController"/>)이 이보다 먼저든 나중이든 — <see cref="Health"/>는 최대치가 바뀌어도 비율을 지킨다.
    /// </summary>
    private void HandleCoreChanged(ItemStack stack)
    {
        _coreInstance = ResolveInstance(stack);

        if (_coreInstance != null && _health != null)
            _health.RestoreRatio(_coreInstance.DurabilityNormalized);
    }

    private void HandleCoreHealthChanged(float current, float max)
    {
        if (_coreInstance == null || max <= 0f) return;

        _coreInstance.SetDurabilityFrom(current, max);
    }

    private void HandleHandChanged(EquipSlotType slot, HandActionBase hand)
    {
        int i = IndexOf(slot);
        if (i >= 0) ApplyState(i);
    }

    private void ApplyAllStates()
    {
        for (int i = 0; i < Parts.Length; i++)
            ApplyState(i);
    }

    /// <summary>부서졌으면 그 부위의 히트박스를 끄고, 팔이면 무기를 막는다. 새 파츠가 끼워지면 되돌린다.</summary>
    private void ApplyState(int index)
    {
        EquipSlotType slot = Parts[index];
        bool destroyed = _states[index].destroyed;

        Transform mount = _assembler != null ? _assembler.GetMountPoint(slot) : null;
        if (mount != null)
        {
            foreach (HitBox hitBox in mount.GetComponentsInChildren<HitBox>(true))
            {
                if (hitBox.TryGetComponent(out Collider2D collider))
                    collider.enabled = !destroyed;
            }
        }

        HandActionBase hand = _hands != null ? _hands.Get(slot) : null;
        if (hand != null)
            hand.SetDisabled(destroyed);
    }

    #endregion
}
