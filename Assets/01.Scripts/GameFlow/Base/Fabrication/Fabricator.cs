using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파츠 제작소의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다(2026-12-01). 다가가 E로 제작 창(<see cref="PanelFabricator"/>)을 연다.
///
/// | 하는 일 | |
/// |---|---|
/// | 제작 걸기(<see cref="Enqueue"/>) | 재료를 창고에서 바로 낸다. 대기열은 <see cref="FabricatorState.QueueCapacity"/>까지 |
/// | 제작 취소(<see cref="Cancel"/>) | 낸 재료를 돌려준다 — 하는 중이던 것도 |
/// | 받기(<see cref="Collect"/>) | 출고함 → 창고. 창고가 차면 남은 것은 출고함에 그대로 |
///
/// 상태(대기열·출고함·시각)는 기지 상태(<see cref="BaseState.GetFabricator"/>)에 있다 — 씬이 없어도 제작은 끝난다. 이건 창구다.
/// 짓는 중(레벨 0)에는 열리지 않는다. 동시 제작 수 = 레벨.
/// </summary>
[RequireComponent(typeof(Building))]
public class Fabricator : MonoBehaviour, IInteractable
{
    /// <summary>창을 열어 달라.</summary>
    public static event Action<Fabricator> OnOpenRequestedEvent;

    [SerializeField] private List<RecipeSO> _recipes = new();

    [Tooltip("상호작용 거리를 재는 곳(건물 앞쪽 가장자리). 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    private Building _building;

    public Building Building => _building;
    public IReadOnlyList<RecipeSO> Recipes => _recipes;
    public int Level => _building != null ? _building.Level : 0;

    /// <summary>기지 상태의 제작소. 건물 기록이 아직 없으면 null.</summary>
    public FabricatorState State =>
        _building != null && _building.Record != null ? BaseState.Current.GetFabricator(_building.Record.id) : null;

    public Vector2 InteractPosition => _interactPoint != null ? _interactPoint.position : transform.position;
    public string InteractLabel => Localization.Get("ui.interact.fabricate", "제작");

    private void Awake() => _building = GetComponent<Building>();

    private void OnEnable() => InteractableRegistry.Register(this);
    private void OnDisable() => InteractableRegistry.Unregister(this);

    public bool CanInteract(Agent who) => who is Player mecha && mecha.Pilot == PlayerPilot.Local && _building != null && _building.IsOperational;

    public void Interact(Agent who) => OnOpenRequestedEvent?.Invoke(this);

    public RecipeSO FindRecipe(int id)
    {
        for (int i = 0; i < _recipes.Count; i++)
            if (_recipes[i] != null && _recipes[i].Id == id) return _recipes[i];

        return null;
    }

    public bool CanEnqueue(RecipeSO recipe, Inventory payer, out string reason)
    {
        reason = null;
        FabricatorState state = State;

        if (recipe == null || recipe.Output == null || state == null) { reason = Localization.Get("ui.fab.unavailable", "만들 수 없습니다"); return false; }
        if (Level < recipe.RequiredLevel) { reason = string.Format(Localization.Get("ui.fab.needLevel", "제작소 레벨 {0} 필요"), recipe.RequiredLevel); return false; }
        if (state.Queue.Count >= FabricatorState.QueueCapacity) { reason = Localization.Get("ui.fab.queueFull", "대기열이 가득 찼습니다"); return false; }

        IReadOnlyList<ItemAmount> inputs = recipe.Inputs;
        for (int i = 0; i < inputs.Count; i++)
        {
            if (!inputs[i].IsValid) continue;
            if (payer == null || !payer.Has(inputs[i].item.Id, inputs[i].count)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return false; }
        }

        return true;
    }

    /// <summary>제작을 건다. 재료는 지금 낸다.</summary>
    public bool Enqueue(RecipeSO recipe, Inventory payer, out string reason)
    {
        if (!CanEnqueue(recipe, payer, out reason)) return false;

        FabricationJob job = new()
        {
            recipeId = recipe.Id,
            outputItemId = recipe.Output.Id,
            outputCount = recipe.OutputCount,
            durationMs = WorldClock.SecondsToMs(recipe.Seconds),
        };

        IReadOnlyList<ItemAmount> inputs = recipe.Inputs;
        for (int i = 0; i < inputs.Count; i++)
        {
            if (!inputs[i].IsValid) continue;

            payer.Remove(inputs[i].item.Id, inputs[i].count);
            job.paid.Add(new ItemStack(inputs[i].item.Id, inputs[i].count));
        }

        State.Enqueue(job);
        return true;
    }

    /// <summary>제작을 거둔다. 낸 재료는 돌려준다 — 창고가 차면 제작소 앞에 떨어뜨린다.</summary>
    public bool Cancel(FabricationJob job, Inventory payer)
    {
        FabricatorState state = State;
        if (state == null || job == null || !state.Remove(job)) return false;

        for (int i = 0; i < job.paid.Count; i++)
        {
            ItemStack stack = job.paid[i];
            int left = payer != null ? payer.Add(stack.itemId, stack.count) : stack.count;
            if (left > 0) WorldItemSpawner.Spawn(new ItemStack(stack.itemId, left), InteractPosition);
        }

        return true;
    }

    /// <summary>출고함에서 받는다. index &lt; 0이면 전부. 다 받았으면 true(창고가 차면 일부만).</summary>
    public bool Collect(int index, Inventory into)
    {
        FabricatorState state = State;
        if (state == null || into == null) return false;

        bool all = true;
        for (int i = state.Output.Count - 1; i >= 0; i--)
        {
            if (index >= 0 && i != index) continue;

            ItemStack stack = state.Output[i];

            // 파츠(개체 상태)는 칸 하나를 통째로 — 개수를 나눌 수 없다.
            if (stack.HasInstance)
            {
                if (into.AddStack(stack)) { state.Output.RemoveAt(i); Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack)); }
                else all = false;
                continue;
            }

            int left = into.Add(stack.itemId, stack.count);
            if (left <= 0) state.Output.RemoveAt(i);
            else
            {
                state.Output[i] = new ItemStack(stack.itemId, left);
                all = false;
            }

            if (left < stack.count) Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
        }

        BaseStateNotify();
        return all;
    }

    private void BaseStateNotify()
    {
        if (_building != null && _building.Record != null) BaseState.NotifyFabricationChanged(_building.Record.id);
    }
}
