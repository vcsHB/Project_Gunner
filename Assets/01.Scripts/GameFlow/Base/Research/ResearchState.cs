using System;
using System.Collections.Generic;

/// <summary>걸어 둔 연구 하나 — 값과 시각만(저장 단위).</summary>
[Serializable]
public sealed class ResearchJob
{
    public int nodeId;

    /// <summary>끝나면 될 단계.</summary>
    public int targetLevel;

    public long durationMs;
    public long startMs;
    public long endMs;

    /// <summary>건 사람(<see cref="PlayerProfile.Id"/>). 취소 환불은 이 사람의 지갑으로.</summary>
    public int ownerId;

    public List<ItemStack> paid = new();

    public float Progress => WorldClock.Progress(startMs, endMs);
}

/// <summary>
/// 기지의 연구 — <b>기지 공용</b>(누가 열든 기지 전체). <see cref="BaseState.Research"/>.
/// 노드 Id → 단계, 진행 중 작업. 대기열 없음 — 자리(연구소 레벨 합, <see cref="ResearchLab.Slots"/>)가 있을 때만 걸리고 건 즉시 시작.
/// 끝 시각에 단계 +1 → <see cref="TechEffects"/> 다시 계산. 연구소를 헐어도 연 단계는 남는다.
/// </summary>
public sealed class ResearchState
{
    /// <summary>연구 단계가 바뀌었다(끝남·치트·불러오기). 작업만 바뀐 것은 <see cref="OnJobsChangedEvent"/>.</summary>
    public static event Action OnLevelsChangedEvent;

    /// <summary>작업이 걸렸다·거뒀다·끝났다.</summary>
    public static event Action OnJobsChangedEvent;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnLevelsChangedEvent = null;
        OnJobsChangedEvent = null;
    }

    private readonly Dictionary<ResearchJob, TimerHandle> _timers = new();

    /// <summary>노드 Id → 연 단계. 0이면 적지 않는다.</summary>
    public Dictionary<int, int> Levels { get; } = new();

    public List<ResearchJob> Jobs { get; } = new();

    public int LevelOf(int nodeId) => Levels.TryGetValue(nodeId, out int level) ? level : 0;

    public int LevelOf(TechNodeSO node) => node != null ? LevelOf(node.Id) : 0;

    public ResearchJob FindJob(int nodeId)
    {
        for (int i = 0; i < Jobs.Count; i++)
            if (Jobs[i].nodeId == nodeId) return Jobs[i];
        return null;
    }

    internal void Start(ResearchJob job)
    {
        job.startMs = WorldClock.NowMs;
        job.endMs = job.startMs + job.durationMs;
        Jobs.Add(job);
        Arm(job);
        OnJobsChangedEvent?.Invoke();
    }

    internal bool Remove(ResearchJob job)
    {
        if (!Jobs.Remove(job)) return false;

        CancelTimer(job);
        OnJobsChangedEvent?.Invoke();
        return true;
    }

    /// <summary>[치트·불러오기] 단계를 바로 정한다. 0이면 지운다.</summary>
    public void SetLevel(int nodeId, int level, bool notify = true)
    {
        if (level <= 0) Levels.Remove(nodeId);
        else Levels[nodeId] = level;

        if (notify) NotifyLevels();
    }

    /// <summary>[치트] 전부 지운다(작업도 — 환불 없음).</summary>
    public void Clear()
    {
        CancelAllTimers();
        Jobs.Clear();
        Levels.Clear();
        NotifyLevels();
        OnJobsChangedEvent?.Invoke();
    }

    internal void NotifyJobs() => OnJobsChangedEvent?.Invoke();

    internal void NotifyLevels()
    {
        TechEffects.Invalidate();
        OnLevelsChangedEvent?.Invoke();
    }

    internal void ResumeTimers()
    {
        for (int i = 0; i < Jobs.Count; i++) Arm(Jobs[i]);
    }

    /// <summary>[치트] 진행 중인 것을 지금 끝낸다.</summary>
    internal void FinishAll()
    {
        if (Jobs.Count == 0) return;

        while (Jobs.Count > 0) Complete(Jobs[0]);
        NotifyLevels();
        OnJobsChangedEvent?.Invoke();
    }

    private void Arm(ResearchJob job)
    {
        CancelTimer(job);
        _timers[job] = WorldClock.Schedule(job.endMs, () =>
        {
            _timers.Remove(job);
            if (!Jobs.Contains(job)) return;

            Complete(job);
            NotifyLevels();
            OnJobsChangedEvent?.Invoke();
        });
    }

    private void Complete(ResearchJob job)
    {
        CancelTimer(job);
        Jobs.Remove(job);

        // 단계는 올리기만 한다(치트로 이미 더 올라가 있으면 그대로).
        if (LevelOf(job.nodeId) < job.targetLevel) Levels[job.nodeId] = job.targetLevel;
    }

    private void CancelTimer(ResearchJob job)
    {
        if (_timers.Remove(job, out TimerHandle handle)) WorldClock.Cancel(handle);
    }

    /// <summary>도는 연구소가 하나도 없어 멈춘 시각. 0 = 도는 중.</summary>
    public long PausedMs { get; internal set; }

    public bool IsPaused => PausedMs > 0;

    /// <summary>마지막 연구소가 부서졌다 — 타이머만 거둔다.</summary>
    internal void Pause(long nowMs)
    {
        if (IsPaused) return;

        PausedMs = nowMs;
        CancelAllTimers();
        OnJobsChangedEvent?.Invoke();
    }

    /// <summary>연구소가 다시 돈다 — 멈춘 만큼 밀고 이어 간다.</summary>
    internal void Resume(long atMs)
    {
        if (!IsPaused) return;

        long shift = Math.Max(0L, atMs - PausedMs);
        PausedMs = 0;
        for (int i = 0; i < Jobs.Count; i++)
        {
            Jobs[i].startMs += shift;
            Jobs[i].endMs += shift;
        }

        ResumeTimers();
        OnJobsChangedEvent?.Invoke();
    }

    internal void CancelAllTimers()
    {
        foreach (TimerHandle handle in _timers.Values) WorldClock.Cancel(handle);
        _timers.Clear();
    }
}
