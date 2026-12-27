using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 작업장의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다. 건물 창의 "열기"로 작업장 창(<see cref="PanelWorkshop"/>).
///
/// | 하는 일 | |
/// |---|---|
/// | 모듈 끼우기·빼기 | 즉시. 모듈은 개인 창고에서 나오고 개인 창고로 돌아간다. 기체에 달린 무기·파츠도 된다 |
/// | 개량 걸기(<see cref="StartUpgrade"/>) | 비용 = 지갑. 무기는 개인 창고에서 빠져 작업에 들어간다. 자리 = 레벨, 대기열 없음 |
/// | 개량 취소(<see cref="Cancel"/>) | 비용을 돌려주고 무기는 출고함으로. 단계 그대로 |
/// | 받기(<see cref="Collect"/>) | 출고함 → 창고 |
///
/// 상태(개량·시각)는 기지 상태(<see cref="BaseState.GetWorkshop"/>) — 씬이 없어도 끝난다. 이건 창구다.
/// 모듈 = 무기·코어·추진체(<see cref="ModdableItemInstance"/> — 파츠는 <see cref="PartItemInstance"/>). 개량은 무기만(<see cref="WeaponItemInstance"/>).
/// </summary>
[RequireComponent(typeof(Building))]
public class Workshop : MonoBehaviour, IInteractable, IBeltSource, IBuildingActivity
{
    public static event Action<Workshop> OnOpenRequestedEvent;

    [Tooltip("상호작용 거리를 재는 곳. 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    private Building _building;

    public Building Building => _building;
    public int Level => _building != null ? _building.Level : 0;

    public WorkshopState State =>
        _building != null && _building.Record != null ? BaseState.Current.GetWorkshop(_building.Record.id) : null;

    public Vector2 InteractPosition => _interactPoint != null ? _interactPoint.position : transform.position;
    public string InteractLabel => Localization.Get("ui.interact.workshop", "작업장");

    /// <summary>개량 중인 무기가 있다(작동 그림).</summary>
    public bool IsBusy => State != null && State.Jobs.Count > 0;

    private void Awake() => _building = GetComponent<Building>();

    private void OnEnable() => InteractableRegistry.Register(this);
    private void OnDisable() => InteractableRegistry.Unregister(this);

    public bool CanInteract(Agent who) => who is Player mecha && mecha.Pilot == PlayerPilot.Local && _building != null && _building.IsOperational;

    public void Interact(Agent who) => Open();

    public void Open() => OnOpenRequestedEvent?.Invoke(this);

    #region 개량

    /// <summary>못 거는 까닭. 걸 수 있으면 null. <paramref name="onMecha"/> = 기체 팔에 달린 무기.</summary>
    public string UpgradeBlockReason(WeaponItemInstance weapon, UpgradeSO upgrade, CostWallet payer, bool onMecha)
    {
        WorkshopState state = State;
        if (state == null || weapon == null || upgrade == null || !weapon.IsUpgradeAllowed(upgrade))
            return Localization.Get("ui.workshop.unavailable", "개량할 수 없습니다");

        int next = weapon.GetUpgradeLevel(upgrade) + 1;
        WeaponUpgradeLevel level = upgrade.GetLevel(next);
        if (level == null) return Localization.Get("ui.workshop.maxed", "최대 단계");
        if (next > TechEffects.UpgradeCap(upgrade)) return TechEffects.NeedText(TechEffects.UpgradeUnlocker(upgrade, next));

        if (Level < level.requiredLevel)
            return string.Format(Localization.Get("ui.fab.needLevel", "{0} 레벨 {1} 필요"), _building.Data.DisplayName, level.requiredLevel);
        if (onMecha) return Localization.Get("ui.workshop.onMecha", "기체에서 내려야 개량");
        if (!state.HasFreeSlot) return Localization.Get("ui.workshop.busy", "자리가 없습니다");
        if (payer == null || !payer.CanAfford(level.cost)) return Localization.Get("ui.base.cost", "재료가 모자랍니다");

        return null;
    }

    /// <summary>개량을 건다 — <paramref name="personal"/>의 <paramref name="index"/> 칸 무기를 꺼내 작업에 넣고 비용을 낸다.</summary>
    public bool StartUpgrade(Inventory personal, int index, UpgradeSO upgrade, CostWallet payer, out string reason)
    {
        ItemStack stack = personal != null ? personal[index] : ItemStack.Empty;
        WeaponItemInstance weapon = stack.ResolveInstance() as WeaponItemInstance;

        reason = UpgradeBlockReason(weapon, upgrade, payer, onMecha: false);
        if (reason != null) return false;

        int next = weapon.GetUpgradeLevel(upgrade) + 1;
        WeaponUpgradeLevel level = upgrade.GetLevel(next);

        if (!personal.RemoveAt(index, stack.count)) { reason = Inventory.ReadOnlyReason; return false; }

        UpgradeJob job = new()
        {
            weapon = stack,
            upgradeId = upgrade.Id,
            targetLevel = next,
            durationMs = WorldClock.SecondsToMs(level.seconds),
            ownerId = payer.OwnerId,
        };

        for (int i = 0; i < level.cost.Count; i++)
        {
            if (!level.cost[i].IsValid) continue;
            payer.Remove(level.cost[i].item.Id, level.cost[i].count);
            job.paid.Add(new ItemStack(level.cost[i].item.Id, level.cost[i].count));
        }

        State.Start(job);
        return true;
    }

    /// <summary>개량을 거둔다 — 낸 것은 돌려주고(창고가 차면 센터타워 출고함·발밑), 무기는 출고함으로. 단계는 그대로.</summary>
    public bool Cancel(UpgradeJob job, CostWallet payer)
    {
        WorkshopState state = State;
        if (state == null || job == null || !state.Remove(job)) return false;

        for (int i = 0; i < job.paid.Count; i++)
        {
            ItemStack left = payer != null ? payer.Refund(job.paid[i].itemId, job.paid[i].count) : job.paid[i];
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, InteractPosition);
        }

        state.Output.Add(job.weapon);
        return true;
    }

    public bool Collect(int index, PlayerProfile owner)
    {
        WorkshopState state = State;
        return state != null && state.Output.TakeInto(owner, index);
    }

    #endregion

    #region 모듈 — 즉시

    /// <summary>
    /// 모듈을 끼운다 — <paramref name="personal"/>에서 하나 꺼낸다. 칸이 차 있으면 있던 것을 창고로 돌려보낸 뒤(자리가 없으면 막는다).
    /// </summary>
    public static bool AttachModule(ModdableItemInstance weapon, ModuleDataSO module, Inventory personal, out string reason)
    {
        reason = null;
        if (weapon == null || module == null || personal == null) { reason = Localization.Get("ui.workshop.unavailable", "개량할 수 없습니다"); return false; }
        if (!personal.Has(module.Id)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return false; }

        ModuleDataSO old = weapon.GetModule(module.Slot);
        if (old == module) return true;

        // 같은 모듈이 다른 칸에 있으면 못 끼운다(ModdableItemInstance 규칙). 있던 것을 빼기 전에 본다.
        if (old == null && !weapon.CanAttach(module)) { reason = weapon.GetAttachBlockReason(module); return false; }

        if (old != null)
        {
            // 하나 빼고 하나 넣으니 칸 수는 그대로일 수 있다 — 그래도 먼저 넣을 자리를 본다.
            if (!personal.CanAdd(old.Id, 1) && personal.CountOf(module.Id) > 1) { reason = Localization.Get("ui.storage.full", "창고가 찼습니다"); return false; }
            weapon.DetachModule(module.Slot);
        }

        if (!weapon.AttachModule(module))
        {
            if (old != null) weapon.AttachModule(old);
            reason = weapon.GetAttachBlockReason(module);
            return false;
        }

        personal.Remove(module.Id, 1);
        if (old != null && personal.Add(old.Id, 1) > 0)
            Debug.LogWarning($"[Workshop] {old.DisplayName}을 창고에 못 넣었다 — 자리 계산이 어긋났다.");

        return true;
    }

    /// <summary>모듈을 빼서 <paramref name="personal"/>로. 자리가 없으면 막는다.</summary>
    public static bool DetachModule(ModdableItemInstance weapon, ModuleSlotType slot, Inventory personal, out string reason)
    {
        reason = null;
        ModuleDataSO old = weapon != null ? weapon.GetModule(slot) : null;
        if (old == null || personal == null) return false;
        if (!personal.CanAdd(old.Id, 1)) { reason = Localization.Get("ui.storage.full", "창고가 찼습니다"); return false; }

        weapon.DetachModule(slot);
        personal.Add(old.Id, 1);
        return true;
    }

    #endregion
}
