using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 제작 건물의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다. 건물 창의 "열기"로 제작 창(<see cref="PanelFabricator"/>)을 연다.
/// <b>파츠 제작소와 가공소가 같은 코드</b>다 — 제작법 목록(<see cref="_recipes"/>)만 다르다.
///
/// | 하는 일 | |
/// |---|---|
/// | 제작 걸기(<see cref="Enqueue"/>) | 재료를 창고에서 바로 낸다. 대기열은 <see cref="FabricatorState.QueueCapacity"/>까지 |
/// | 제작 취소(<see cref="Cancel"/>) | 낸 재료를 돌려준다 — 하는 중이던 것도 |
/// | 반복(<see cref="ToggleRepeat"/>) | 한 제작법을 끝날 때마다 다시 건다. 가공소가 쓴다 |
/// | 받기(<see cref="Collect"/>) | 출고함(<see cref="OutputBin"/>) → 창고. 창고가 차면 남은 것은 출고함에 그대로 |
///
/// 상태(대기열·출고함·시각)는 기지 상태(<see cref="BaseState.GetFabricator"/>)에 있다 — 씬이 없어도 제작은 끝난다. 이건 창구다.
/// 짓는 중(레벨 0)에는 열리지 않는다. 동시 제작 수 = 레벨.
/// </summary>
[RequireComponent(typeof(Building))]
public class Fabricator : MonoBehaviour, IInteractable, IBeltSource, IBuildingActivity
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

    /// <summary>도는 주문이 있다(작동 그림).</summary>
    public bool IsBusy
    {
        get
        {
            FabricatorState state = State;
            if (state == null) return false;
            foreach (FabricationJob job in state.Queue)
                if (job.IsWorking) return true;
            return false;
        }
    }

    private void Awake() => _building = GetComponent<Building>();

    private void OnEnable() => InteractableRegistry.Register(this);
    private void OnDisable() => InteractableRegistry.Unregister(this);

    public bool CanInteract(Agent who) => who is Player mecha && mecha.Pilot == PlayerPilot.Local && _building != null && _building.IsOperational;

    public void Interact(Agent who) => Open();

    /// <summary>제작 창을 연다 — E(타고 있을 때) 또는 건물 창의 버튼(지휘 모드).</summary>
    public void Open() => OnOpenRequestedEvent?.Invoke(this);

    public RecipeSO FindRecipe(int id)
    {
        for (int i = 0; i < _recipes.Count; i++)
            if (_recipes[i] != null && _recipes[i].Id == id) return _recipes[i];

        return null;
    }

    public bool CanEnqueue(RecipeSO recipe, CostWallet payer, out string reason)
    {
        reason = null;
        FabricatorState state = State;

        if (recipe == null || recipe.Output == null || state == null) { reason = Localization.Get("ui.fab.unavailable", "만들 수 없습니다"); return false; }
        if (TechEffects.IsLocked(recipe, out TechNodeSO tech)) { reason = TechEffects.NeedText(tech); return false; }
        if (Level < recipe.RequiredLevel) { reason = string.Format(Localization.Get("ui.fab.needLevel", "{0} 레벨 {1} 필요"), _building.Data.DisplayName, recipe.RequiredLevel); return false; }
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
    public bool Enqueue(RecipeSO recipe, CostWallet payer, out string reason)
    {
        if (!CanEnqueue(recipe, payer, out reason)) return false;

        FabricationJob job = new()
        {
            recipeId = recipe.Id,
            outputItemId = recipe.Output.Id,
            outputCount = recipe.OutputCount,
            durationMs = TechEffects.ApplyCraftTime(WorldClock.SecondsToMs(recipe.Seconds)), // 연구 감소는 걸 때(진행 중인 것은 그대로)
            ownerId = payer.OwnerId,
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

    /// <summary>
    /// 반복 켜기/끄기. 같은 제작법이면 끈다. 켜면 대기열에 없을 때 하나 바로 건다.
    /// 반복은 끝날 때마다 같은 것을 다시 걸고(<see cref="FabricatorState"/>), 재료가 모자라 멈추면 이 건물이 1초마다 다시 시도한다.
    /// </summary>
    public void ToggleRepeat(RecipeSO recipe, CostWallet payer)
    {
        FabricatorState state = State;
        if (state == null || recipe == null) return;

        if (state.RepeatRecipeId == recipe.Id) { state.SetRepeat(0, 0); return; }

        state.SetRepeat(recipe.Id, payer != null ? payer.OwnerId : 0);
        Refill();
    }

    private float _refillTimer;

    private void Update()
    {
        _refillTimer -= Time.unscaledDeltaTime;
        if (_refillTimer > 0f) return;
        _refillTimer = 1f;
        Refill();
    }

    // 반복 제작법이 대기열에 없으면(처음 켰을 때·재료가 모자라 멈췄을 때) 건다.
    private void Refill()
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 다시 건다
        FabricatorState state = State;
        if (state == null || state.RepeatRecipeId == 0 || state.HasQueued(state.RepeatRecipeId)) return;
        if (_building == null || !_building.IsOperational) return;

        RecipeSO recipe = FindRecipe(state.RepeatRecipeId);
        if (recipe == null) { state.SetRepeat(0, 0); return; }

        CostWallet wallet = StorageRoute.WalletOf(PlayerDirectory.Find(state.RepeatOwnerId));
        state.RepeatStalled = !Enqueue(recipe, wallet, out _);
    }

    /// <summary>제작을 거둔다. 낸 재료는 돌려준다 — 창고가 차면 제작소 앞에 떨어뜨린다.</summary>
    public bool Cancel(FabricationJob job, CostWallet payer)
    {
        FabricatorState state = State;
        if (state == null || job == null || !state.Remove(job)) return false;

        for (int i = 0; i < job.paid.Count; i++)
        {
            ItemStack stack = job.paid[i];
            ItemStack left = payer != null ? payer.Refund(stack.itemId, stack.count) : stack;
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, InteractPosition);
        }

        return true;
    }

    /// <summary>출고함에서 받는다 — 장비는 <paramref name="owner"/>의 개인 창고, 물자는 기지 창고. index &lt; 0이면 전부. 다 받았으면 true(창고가 차면 일부만).</summary>
    public bool Collect(int index, PlayerProfile owner)
    {
        FabricatorState state = State;
        return state != null && state.Output.TakeInto(owner, index);
    }
}
