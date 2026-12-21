using System;
using System.Collections.Generic;

/// <summary>걸어 둔 제작 하나 — 값과 시각만(저장 단위).</summary>
[Serializable]
public sealed class FabricationJob
{
    public int recipeId;

    /// <summary>결과 — 제작법을 다시 찾지 않아도 끝낼 수 있게 걸 때 적는다(씬 밖에서도 끝난다).</summary>
    public uint outputItemId;
    public int outputCount;

    /// <summary>만드는 데 드는 시간(밀리초). 시각은 전부 UTC 밀리초(<see cref="WorldClock"/>).</summary>
    public long durationMs;
    public long plannedMs;
    public long startMs;
    public long endMs;
    public long order;

    /// <summary>건 사람(<see cref="PlayerProfile.Id"/>). 취소 환불·반복 비용은 이 사람의 지갑으로. 0 = 기지 창고만.</summary>
    public int ownerId;

    /// <summary>걸 때 낸 재료(취소하면 돌려준다). 반복은 이것을 다시 낸다.</summary>
    public List<ItemStack> paid = new();

    public bool IsWorking => endMs > 0;
    public float Progress => IsWorking ? WorldClock.Progress(startMs, endMs) : 0f;
}

/// <summary>
/// 제작소 하나의 상태 — 대기열과 출고함. 기지 상태(<see cref="BaseState.Fabricators"/>)가 건물 번호로 든다.
///
/// 시간 규칙은 건설과 같다(<see cref="BaseState"/>): 끝 시각을 적고, <b>한 줄이 끝난 그 시각에 다음 것을 시작</b>한다.
/// 꺼져 있던 동안 여러 개가 줄줄이 끝나도 시각만으로 맞다. 동시에 만드는 수 = 제작소 레벨.
/// 완성품은 <b>출고함</b>(<see cref="OutputBin"/>, 기지 상태가 건물 번호로 드는 공통 출고함)에 쌓인다 — 플레이어가 와서 받거나 벨트가 꺼내 센터타워로 옮긴다.
/// </summary>
public sealed class FabricatorState
{
    public const int QueueCapacity = 8;

    private readonly Dictionary<FabricationJob, TimerHandle> _timers = new();
    private readonly Action _changed;
    private long _nextOrder = 1;

    internal FabricatorState(int buildingId, OutputBin output, Action changed)
    {
        BuildingId = buildingId;
        Output = output;
        _changed = changed;
    }

    public int BuildingId { get; }

    public List<FabricationJob> Queue { get; } = new();

    /// <summary>다 만든 것이 쌓이는 출고함(공통). 개체 상태가 있는 것(파츠)은 하나씩 따로 든다.</summary>
    public OutputBin Output { get; }

    /// <summary>동시에 만드는 수. 제작소 레벨(짓는 중이면 0).</summary>
    public int Slots { get; internal set; }

    public bool IsEmpty => Queue.Count == 0 && Output.IsEmpty;

    /// <summary>반복 중인 제작법(0 = 끔). 그 제작법이 끝나면 같은 것을 다시 건다 — 비용은 <see cref="RepeatOwnerId"/>의 지갑에서.</summary>
    public int RepeatRecipeId { get; private set; }
    public int RepeatOwnerId { get; private set; }

    /// <summary>반복이 비용을 못 내 멈춰 있다(재료가 들어오면 제작소가 다시 건다).</summary>
    public bool RepeatStalled { get; internal set; }

    internal void SetRepeat(int recipeId, int ownerId)
    {
        RepeatRecipeId = recipeId;
        RepeatOwnerId = recipeId != 0 ? ownerId : 0;
        RepeatStalled = false;
        _changed?.Invoke();
    }

    /// <summary>반복 제작법이 대기열에 있나.</summary>
    public bool HasQueued(int recipeId)
    {
        for (int i = 0; i < Queue.Count; i++)
            if (Queue[i].recipeId == recipeId) return true;
        return false;
    }

    public int WorkingCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Queue.Count; i++)
                if (Queue[i].IsWorking) n++;
            return n;
        }
    }

    internal void Enqueue(FabricationJob job) => Enqueue(job, WorldClock.NowMs);

    /// <summary><paramref name="plannedMs"/> = 건 시각. 반복은 앞 것이 끝난 시각으로 건다 — 꺼져 있던 동안에도 시각이 맞다.</summary>
    internal void Enqueue(FabricationJob job, long plannedMs)
    {
        job.order = _nextOrder++;
        job.plannedMs = plannedMs;
        job.startMs = 0;
        job.endMs = 0;
        Queue.Add(job);

        Dispatch(WorldClock.NowMs);
        _changed?.Invoke();
    }

    internal bool Remove(FabricationJob job)
    {
        if (!Queue.Remove(job)) return false;

        CancelTimer(job);
        Dispatch(WorldClock.NowMs);
        _changed?.Invoke();
        return true;
    }

    /// <summary>빈 자리에 기다리는 것을 넣는다. <paramref name="startMs"/> = 자리가 빈 시각.</summary>
    internal void Dispatch(long startMs)
    {
        int free = Slots - WorkingCount;

        while (free > 0)
        {
            FabricationJob next = null;
            for (int i = 0; i < Queue.Count; i++)
                if (!Queue[i].IsWorking && (next == null || Queue[i].order < next.order)) next = Queue[i];

            if (next == null) return;

            next.startMs = Math.Max(startMs, next.plannedMs);
            next.endMs = next.startMs + next.durationMs;
            free--;
            Arm(next);
        }
    }

    /// <summary>불러온 뒤. 하는 중인 것의 타이머를 다시 건다.</summary>
    internal void ResumeTimers()
    {
        for (int i = 0; i < Queue.Count; i++)
            if (Queue[i].IsWorking) Arm(Queue[i]);

        Dispatch(WorldClock.NowMs);
    }

    /// <summary>[치트] 하는 중·기다리는 것을 전부 지금 끝낸다(자리 수와 무관).</summary>
    internal void FinishAll()
    {
        while (Queue.Count > 0)
        {
            FabricationJob job = Queue[0];
            job.endMs = WorldClock.NowMs;
            Complete(job, dispatch: false);
        }

        _changed?.Invoke();
    }

    private void Arm(FabricationJob job)
    {
        CancelTimer(job);
        _timers[job] = WorldClock.Schedule(job.endMs, () =>
        {
            _timers.Remove(job);
            if (Queue.Contains(job)) Complete(job, dispatch: true);
            _changed?.Invoke();
        });
    }

    private void Complete(FabricationJob job, bool dispatch)
    {
        CancelTimer(job);
        Queue.Remove(job);

        ItemDataSO data = ItemDatabaseSO.Instance != null ? ItemDatabaseSO.Instance.Get(job.outputItemId) : null;
        if (data != null)
        {
            // 개체 상태가 있는 것은 하나씩 새로 만든다 — 내구도 가득.
            if (data.RequiresInstance)
                for (int i = 0; i < job.outputCount; i++) Output.Add(ItemInstanceRegistry.CreateStack(data));
            else
                Output.Add(new ItemStack(data.Id, job.outputCount));
        }

        if (dispatch && job.recipeId == RepeatRecipeId) TryRepeat(job);
        if (dispatch) Dispatch(job.endMs);
    }

    // 끝난 것과 같은 것을 다시 건다. 낸 재료(paid)가 곧 제작법의 비용이다 — 제작법 에셋을 다시 찾지 않는다.
    private void TryRepeat(FabricationJob done)
    {
        if (Queue.Count >= QueueCapacity) return;

        CostWallet wallet = StorageRoute.WalletOf(PlayerDirectory.Find(RepeatOwnerId));
        if (!wallet.CanAfford(done.paid)) { RepeatStalled = true; return; }

        FabricationJob next = new()
        {
            recipeId = done.recipeId,
            outputItemId = done.outputItemId,
            outputCount = done.outputCount,
            durationMs = done.durationMs,
            ownerId = RepeatOwnerId,
        };

        for (int i = 0; i < done.paid.Count; i++)
        {
            if (done.paid[i].IsEmpty) continue;
            wallet.Remove(done.paid[i].itemId, done.paid[i].count);
            next.paid.Add(done.paid[i]);
        }

        RepeatStalled = false;
        AppendWaiting(next, done.endMs);
    }

    // Enqueue는 Dispatch·변경 알림까지 한다. Complete 안에서는 뒤에 Dispatch가 이어지므로 줄에만 넣는다.
    private void AppendWaiting(FabricationJob job, long plannedMs)
    {
        job.order = _nextOrder++;
        job.plannedMs = plannedMs;
        job.startMs = 0;
        job.endMs = 0;
        Queue.Add(job);
    }

    private void CancelTimer(FabricationJob job)
    {
        if (_timers.Remove(job, out TimerHandle handle)) WorldClock.Cancel(handle);
    }

    /// <summary>[스냅샷] 다음 순번.</summary>
    internal long NextOrder { get => _nextOrder; set => _nextOrder = value; }

    /// <summary>[스냅샷] 반복 상태를 그대로(알림 없이).</summary>
    internal void RestoreRepeat(int recipeId, int ownerId, bool stalled)
    {
        RepeatRecipeId = recipeId;
        RepeatOwnerId = ownerId;
        RepeatStalled = stalled;
    }

    /// <summary>건물이 부서졌다 — 타이머만 거둔다. 시각은 그대로 두고 고칠 때 민다(<see cref="Resume"/>).</summary>
    internal void Pause()
    {
        CancelAllTimers();
        Slots = 0;
        _changed?.Invoke();
    }

    /// <summary>고쳤다 — 멈춘 만큼(<paramref name="shiftMs"/>) 밀고 다시 건다.</summary>
    internal void Resume(int slots, long shiftMs)
    {
        Slots = slots;
        for (int i = 0; i < Queue.Count; i++)
        {
            if (!Queue[i].IsWorking) continue;
            Queue[i].startMs += shiftMs;
            Queue[i].endMs += shiftMs;
        }

        ResumeTimers();
        _changed?.Invoke();
    }

    internal void CancelAllTimers()
    {
        foreach (TimerHandle handle in _timers.Values) WorldClock.Cancel(handle);
        _timers.Clear();
    }
}
