using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 연구소의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다. 건물 창의 "열기"로 연구 창(<see cref="PanelResearch"/>).
///
/// 연구는 <b>기지 공용</b>(<see cref="BaseState.Research"/>) — 어느 연구소에서 걸든 같은 상태. 이건 창구다.
/// 동시 연구 수 = 다 지은 연구소 레벨의 합(<see cref="Slots"/>). 필요 연구소 레벨 = 가장 높은 연구소 레벨.
/// </summary>
[RequireComponent(typeof(Building))]
public class ResearchLab : MonoBehaviour, IInteractable, IBuildingActivity
{
    public static event Action<ResearchLab> OnOpenRequestedEvent;

    [Tooltip("상호작용 거리를 재는 곳. 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    private Building _building;

    public Building Building => _building;

    public static ResearchState State => BaseState.Current.Research;

    public Vector2 InteractPosition => _interactPoint != null ? _interactPoint.position : transform.position;
    public string InteractLabel => Localization.Get("ui.interact.research", "연구");

    /// <summary>연구가 돌고 있다(작동 그림). 연구는 기지 전체 것이라 도는 연구소가 다 같이 움직인다.</summary>
    public bool IsBusy => State.Jobs.Count > 0 && !State.IsPaused;

    private void Awake() => _building = GetComponent<Building>();

    private void OnEnable() => InteractableRegistry.Register(this);
    private void OnDisable() => InteractableRegistry.Unregister(this);

    public bool CanInteract(Agent who) => who is Player mecha && mecha.Pilot == PlayerPilot.Local && _building != null && _building.IsOperational;

    public void Interact(Agent who) => Open();

    public void Open() => OnOpenRequestedEvent?.Invoke(this);

    private int DataId => _building != null && _building.Data != null ? _building.Data.Id : 0;

    /// <summary>동시 연구 수 = 다 지은 연구소 레벨의 합.</summary>
    public int Slots => BaseState.Current.SumLevels(DataId);

    /// <summary>가장 높은 연구소 레벨.</summary>
    public int LabLevel => BaseState.Current.HighestLevel(DataId);

    /// <summary>못 거는 까닭. 걸 수 있으면 null.</summary>
    public string BlockReason(TechNodeSO node, CostWallet payer)
    {
        if (node == null) return Localization.Get("ui.research.unavailable", "연구할 수 없습니다");

        ResearchState state = State;
        int next = state.LevelOf(node) + 1;
        TechLevel level = node.GetLevel(next);
        if (level == null) return Localization.Get("ui.workshop.maxed", "최대 단계");
        if (state.FindJob(node.Id) != null) return Localization.Get("ui.research.running", "연구 중");

        IReadOnlyList<TechPrereq> prereqs = node.Prereqs;
        for (int i = 0; i < prereqs.Count; i++)
        {
            TechPrereq p = prereqs[i];
            if (p.node != null && state.LevelOf(p.node) < Mathf.Max(1, p.level))
                return string.Format(Localization.Get("ui.research.needPrereq", "선행: {0} {1}"), p.node.DisplayName, Mathf.Max(1, p.level));
        }

        if (node.IsBarrier && TechEffects.CountOpenedBefore(node) < node.BarrierCount)
            return string.Format(Localization.Get("ui.research.barrier", "앞 줄 {0}/{1} 열기"), TechEffects.CountOpenedBefore(node), node.BarrierCount);

        if (LabLevel < level.requiredLabLevel)
            return string.Format(Localization.Get("ui.fab.needLevel", "{0} 레벨 {1} 필요"), _building.Data.DisplayName, level.requiredLabLevel);
        if (state.Jobs.Count >= Slots) return Localization.Get("ui.workshop.busy", "자리가 없습니다");
        if (payer == null || !payer.CanAfford(level.cost)) return Localization.Get("ui.base.cost", "재료가 모자랍니다");

        return null;
    }

    public bool StartResearch(TechNodeSO node, CostWallet payer, out string reason)
    {
        reason = BlockReason(node, payer);
        if (reason != null) return false;

        ResearchState state = State;
        int next = state.LevelOf(node) + 1;
        TechLevel level = node.GetLevel(next);

        ResearchJob job = new()
        {
            nodeId = node.Id,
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

        state.Start(job);
        return true;
    }

    /// <summary>연구를 거둔다 — 낸 것을 돌려준다(창고가 차면 센터타워 출고함·발밑).</summary>
    public bool Cancel(ResearchJob job, CostWallet payer)
    {
        if (job == null || !State.Remove(job)) return false;

        for (int i = 0; i < job.paid.Count; i++)
        {
            ItemStack left = payer != null ? payer.Refund(job.paid[i].itemId, job.paid[i].count) : job.paid[i];
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, InteractPosition);
        }

        return true;
    }
}
