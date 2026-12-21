using System;
using System.Collections.Generic;

/// <summary>걸어 둔 개량 하나 — 값과 시각만(저장 단위). 무기 개체를 들고 있다(창고에서 빠진 채).</summary>
[Serializable]
public sealed class UpgradeJob
{
    /// <summary>개량하는 무기(개체 스택). 끝나거나 취소되면 출고함으로.</summary>
    public ItemStack weapon;

    public int upgradeId;

    /// <summary>끝나면 될 단계.</summary>
    public int targetLevel;

    public long durationMs;
    public long startMs;
    public long endMs;

    /// <summary>건 사람(<see cref="PlayerProfile.Id"/>). 취소 환불은 이 사람의 지갑으로.</summary>
    public int ownerId;

    /// <summary>걸 때 낸 것(취소하면 돌려준다).</summary>
    public List<ItemStack> paid = new();

    public float Progress => WorldClock.Progress(startMs, endMs);
}

/// <summary>
/// 작업장 하나의 상태 — 진행 중 개량들. 기지 상태(<see cref="BaseState.Workshops"/>)가 건물 번호로 든다. 씬이 없어도 끝난다.
/// 대기열 없음 — 자리(= 작업장 레벨)가 있을 때만 걸리고 건 즉시 시작한다. 끝 시각에 단계 +1, 무기는 출고함(<see cref="OutputBin"/>)으로.
/// </summary>
public sealed class WorkshopState
{
    private readonly Dictionary<UpgradeJob, TimerHandle> _timers = new();
    private readonly Action _changed;

    internal WorkshopState(int buildingId, OutputBin output, Action changed)
    {
        BuildingId = buildingId;
        Output = output;
        _changed = changed;
    }

    public int BuildingId { get; }

    public List<UpgradeJob> Jobs { get; } = new();

    public OutputBin Output { get; }

    /// <summary>동시 개량 수 = 작업장 레벨(짓는 중이면 0).</summary>
    public int Slots { get; internal set; }

    public bool HasFreeSlot => Jobs.Count < Slots;

    public bool IsEmpty => Jobs.Count == 0 && Output.IsEmpty;

    /// <summary>이 무기 개체가 개량 중인가.</summary>
    public bool IsUpgrading(uint instanceId)
    {
        for (int i = 0; i < Jobs.Count; i++)
            if (Jobs[i].weapon.instanceId == instanceId) return true;
        return false;
    }

    internal void Start(UpgradeJob job)
    {
        job.startMs = WorldClock.NowMs;
        job.endMs = job.startMs + job.durationMs;
        Jobs.Add(job);
        Arm(job);
        _changed?.Invoke();
    }

    internal bool Remove(UpgradeJob job)
    {
        if (!Jobs.Remove(job)) return false;

        CancelTimer(job);
        _changed?.Invoke();
        return true;
    }

    /// <summary>불러온 뒤. 타이머를 다시 건다(지난 것은 다음 프레임에 끝난다).</summary>
    internal void ResumeTimers()
    {
        for (int i = 0; i < Jobs.Count; i++) Arm(Jobs[i]);
    }

    /// <summary>[치트] 전부 지금 끝낸다.</summary>
    internal void FinishAll()
    {
        while (Jobs.Count > 0) Complete(Jobs[0]);
        _changed?.Invoke();
    }

    private void Arm(UpgradeJob job)
    {
        CancelTimer(job);
        _timers[job] = WorldClock.Schedule(job.endMs, () =>
        {
            _timers.Remove(job);
            if (Jobs.Contains(job)) Complete(job);
            _changed?.Invoke();
        });
    }

    private void Complete(UpgradeJob job)
    {
        CancelTimer(job);
        Jobs.Remove(job);

        // 단계 = 교체(누적 아님). 개량 에셋이 사라졌으면 단계 없이 무기만 돌려준다.
        UpgradeSO upgrade = UpgradeSO.Find(job.upgradeId);
        if (upgrade != null && job.weapon.ResolveInstance() is WeaponItemInstance weapon)
            weapon.SetUpgradeLevel(upgrade, job.targetLevel);

        Output.Add(job.weapon);
    }

    private void CancelTimer(UpgradeJob job)
    {
        if (_timers.Remove(job, out TimerHandle handle)) WorldClock.Cancel(handle);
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
        for (int i = 0; i < Jobs.Count; i++)
        {
            Jobs[i].startMs += shiftMs;
            Jobs[i].endMs += shiftMs;
        }

        ResumeTimers();
        _changed?.Invoke();
    }

    internal void CancelAllTimers()
    {
        foreach (TimerHandle handle in _timers.Values) WorldClock.Cancel(handle);
        _timers.Clear();
    }

    public void CollectInstanceIds(ICollection<uint> into)
    {
        for (int i = 0; i < Jobs.Count; i++)
            if (Jobs[i].weapon.instanceId != 0) into.Add(Jobs[i].weapon.instanceId);
    }
}
