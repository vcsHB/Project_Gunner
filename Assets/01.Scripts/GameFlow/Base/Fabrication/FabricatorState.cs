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

    /// <summary>걸 때 낸 재료(취소하면 돌려준다).</summary>
    public List<ItemStack> paid = new();

    public bool IsWorking => endMs > 0;
    public float Progress => IsWorking ? WorldClock.Progress(startMs, endMs) : 0f;
}

/// <summary>
/// 제작소 하나의 상태 — 대기열과 출고함. 기지 상태(<see cref="BaseState.Fabricators"/>)가 건물 번호로 든다.
///
/// 시간 규칙은 건설과 같다(<see cref="BaseState"/>): 끝 시각을 적고, <b>한 줄이 끝난 그 시각에 다음 것을 시작</b>한다.
/// 꺼져 있던 동안 여러 개가 줄줄이 끝나도 시각만으로 맞다. 동시에 만드는 수 = 제작소 레벨.
/// 완성품은 <b>출고함</b>에 쌓인다 — 플레이어가 와서 받는다(2026-12-01). 나중에 컨베이어·도관이 출고함에서 꺼내 기지 코어로 옮긴다.
/// </summary>
public sealed class FabricatorState
{
    public const int QueueCapacity = 8;

    private readonly Dictionary<FabricationJob, TimerHandle> _timers = new();
    private readonly Action _changed;
    private long _nextOrder = 1;

    internal FabricatorState(int buildingId, Action changed)
    {
        BuildingId = buildingId;
        _changed = changed;
    }

    public int BuildingId { get; }

    public List<FabricationJob> Queue { get; } = new();

    /// <summary>다 만든 것. 개체 상태가 있는 것(파츠)은 하나씩 따로 든다.</summary>
    public List<ItemStack> Output { get; } = new();

    /// <summary>동시에 만드는 수. 제작소 레벨(짓는 중이면 0).</summary>
    public int Slots { get; internal set; }

    public bool IsEmpty => Queue.Count == 0 && Output.Count == 0;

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

    internal void Enqueue(FabricationJob job)
    {
        job.order = _nextOrder++;
        job.plannedMs = WorldClock.NowMs;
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

    /// <summary>불러온 뒤(M7). 하는 중인 것의 타이머를 다시 건다.</summary>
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

        if (dispatch) Dispatch(job.endMs);
    }

    private void CancelTimer(FabricationJob job)
    {
        if (_timers.Remove(job, out TimerHandle handle)) WorldClock.Cancel(handle);
    }

    internal void CancelAllTimers()
    {
        foreach (TimerHandle handle in _timers.Values) WorldClock.Cancel(handle);
        _timers.Clear();
    }

    public void CollectInstanceIds(ICollection<uint> into)
    {
        for (int i = 0; i < Output.Count; i++)
            if (!Output[i].IsEmpty && Output[i].instanceId != 0) into.Add(Output[i].instanceId);
    }
}
