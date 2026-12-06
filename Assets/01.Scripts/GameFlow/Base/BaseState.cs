using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>주둔지 상태</b> — 플레이어 한 명의 것이 아니라 <b>기지 하나의 것</b>(2026-11-30, 공유 기지).
/// 판 밖 상태(<see cref="PlayerProfile"/>)에서 떼어 냈다. 플레이어마다 다른 것(창고·격납고·탄 기체)은 그쪽에 남는다.
///
/// | | 무엇 |
/// |---|---|
/// | <see cref="Seed"/> | 기지 맵의 시드. 자원 블록 배치, 나중에는 적 전초기지 자리까지 |
/// | <see cref="Nodes"/> | 캔 자원 블록(생성 순번 → 남은 개수) |
/// | <see cref="Buildings"/> | 건물 — 자리·레벨·걸린 공사 |
/// | <see cref="DroneCount"/> | 건설 드론 수 = 한 번에 할 수 있는 공사 수 |
/// | <see cref="LastSeenUtc"/> | 마지막으로 본 시각. 다시 들어올 때 꺼진 동안을 잰다(<see cref="WorldClock"/>) |
///
/// <b>공사 = 계획 → 드론.</b> 짓기·업그레이드·헐기 모두 계획(<see cref="Plan"/>)으로 줄을 서고, 빈 드론이 계획 순서대로 맡는다.
/// 드론이 끝낸 <b>그 시각</b>에 다음 것을 시작한다(지금이 아니라) — 꺼져 있던 동안 여러 공사가 줄줄이 끝났어도 시각만으로 정확히 따라잡는다.
/// 드론의 비행·빔은 표현(<see cref="ConstructionDrone"/>)이다. 시간은 여기가 잰다 — 기지 씬이 없어도(필드에 있어도) 공사는 끝난다.
///
/// 지금은 프로세스에 하나(<see cref="Current"/>). 멀티에서는 호스트가 들고 손님은 받아 본다 — 플레이어별 상태가 아니라 정적이어도 된다(RULES).
/// 저장은 M7 — 모양은 그대로 저장할 수 있게 둔다(값과 시각만).
/// </summary>
public sealed class BaseState
{
    /// <summary>처음 드론 수. 늘리는 방법(건물·업그레이드)은 나중에 — 임시값.</summary>
    public const int StartDroneCount = 2;

    /// <summary>건물이 바뀌었다 — 계획됨·공사 시작·레벨 오름·계획 취소.</summary>
    public static event Action<BuildingRecord> OnBuildingChangedEvent;

    /// <summary>건물이 기록에서 사라졌다(헐기 완료·짓기 계획 취소).</summary>
    public static event Action<BuildingRecord> OnBuildingRemovedEvent;

    /// <summary>제작소의 대기열·출고함이 바뀌었다(건물 번호).</summary>
    public static event Action<int> OnFabricationChangedEvent;

    private static BaseState s_current;

    public static BaseState Current => s_current ??= new BaseState(Environment.TickCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_current = null;
        OnBuildingChangedEvent = null;
        OnBuildingRemovedEvent = null;
        OnFabricationChangedEvent = null;
    }

    private readonly Dictionary<int, TimerHandle> _timers = new();
    private int _nextBuildingId = 1;
    private long _nextOrder = 1;

    public BaseState(int seed)
    {
        Seed = seed;
        LastSeenUtc = WorldClock.Now;
        WorldClock.OnSuspendingEvent += () => LastSeenUtc = WorldClock.Now;
    }

    public int Seed { get; }

    /// <summary>캔 자원 블록(생성 순번 → 남은 개수). 캔 것만 적힌다. 다 캔 것은 0 — 잔해로 다시 선다.</summary>
    public Dictionary<int, int> Nodes { get; } = new();

    public List<BuildingRecord> Buildings { get; } = new();

    public int DroneCount { get; private set; } = StartDroneCount;

    public double LastSeenUtc { get; set; }

    /// <summary>제작소 상태(건물 번호 → 대기열·출고함). 제작소가 처음 쓰일 때 생긴다.</summary>
    public Dictionary<int, FabricatorState> Fabricators { get; } = new();

    /// <summary>그 건물의 제작소 상태. 없으면 만든다 — 동시 제작 수는 건물 레벨.</summary>
    public FabricatorState GetFabricator(int buildingId)
    {
        if (Fabricators.TryGetValue(buildingId, out FabricatorState fab)) return fab;

        BuildingRecord record = Find(buildingId);
        fab = new FabricatorState(buildingId, () => OnFabricationChangedEvent?.Invoke(buildingId))
        {
            Slots = record != null ? record.level : 0,
        };

        Fabricators[buildingId] = fab;
        return fab;
    }

    /// <summary>출고함을 밖에서 바꿨다(받기) — 창을 다시 그리게.</summary>
    internal static void NotifyFabricationChanged(int buildingId) => OnFabricationChangedEvent?.Invoke(buildingId);

    public FabricatorState FindFabricator(int buildingId) => Fabricators.TryGetValue(buildingId, out FabricatorState fab) ? fab : null;

    /// <summary>기지가 붙잡고 있는 아이템 인스턴스(출고함). 새 판에 레지스트리를 비울 때 남긴다.</summary>
    public void CollectInstanceIds(ICollection<uint> into)
    {
        foreach (FabricatorState fab in Fabricators.Values)
            fab.CollectInstanceIds(into);
    }

    public BuildingRecord Find(int id)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].id == id) return Buildings[i];

        return null;
    }

    public int WorkingCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].IsWorking) n++;
            return n;
        }
    }

    public int WaitingCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].IsWaiting) n++;
            return n;
        }
    }

    #region 계획

    /// <summary>처음부터 서 있는 건물(조립기 등)을 다 지은 채로 적는다. 공사 없음.</summary>
    public BuildingRecord AddBuilt(int dataId, Vector2Int cell, int level)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, cell = cell, level = Mathf.Max(1, level) };
        Buildings.Add(record);
        return record;
    }

    /// <summary>그 종류의 건물 중 다 지은 가장 높은 레벨. 없으면 0.</summary>
    public int HighestLevel(int dataId)
    {
        int best = 0;
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId && Buildings[i].level > best) best = Buildings[i].level;
        return best;
    }

    public bool Has(int dataId)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId) return true;
        return false;
    }

    /// <summary>새 건물의 짓기 계획. 값 확인·지불·격자는 부르는 쪽(<see cref="BaseBuilder"/>).</summary>
    public BuildingRecord PlanBuild(int dataId, Vector2Int cell, double seconds)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, cell = cell };
        Buildings.Add(record);

        Plan(record, BuildJobType.Build, seconds);
        return record;
    }

    /// <summary>있는 건물에 공사를 건다(업그레이드·헐기). 이미 공사가 걸려 있으면 false.</summary>
    public bool Plan(BuildingRecord record, BuildJobType job, double seconds)
    {
        if (record == null || job == BuildJobType.None || record.HasJob) return false;

        record.job = job;
        record.jobSeconds = Math.Max(0, seconds);
        record.jobStartUtc = 0;
        record.jobEndUtc = 0;
        record.jobOrder = _nextOrder++;
        record.jobPlannedUtc = WorldClock.Now;

        OnBuildingChangedEvent?.Invoke(record);
        Dispatch(WorldClock.Now);
        return true;
    }

    /// <summary>계획을 거둔다. 처음 짓기 계획이면 기록째 사라진다. 비용 되돌리기는 부르는 쪽.</summary>
    public bool CancelPlan(BuildingRecord record)
    {
        if (record == null || !record.HasJob) return false;

        BuildJobType job = record.job;
        CancelTimer(record.id);
        ClearJob(record);

        if (job == BuildJobType.Build && record.level == 0) RemoveRecord(record);
        else OnBuildingChangedEvent?.Invoke(record);

        // 드론 하나가 비었다.
        Dispatch(WorldClock.Now);
        return true;
    }

    #endregion

    #region 드론

    /// <summary>빈 드론에 기다리는 공사를 맡긴다. <paramref name="startUtc"/>는 드론이 빈 시각 — 끝난 공사의 끝 시각이 다음 공사의 시작이다.</summary>
    private void Dispatch(double startUtc)
    {
        int free = DroneCount - WorkingCount;

        while (free > 0)
        {
            BuildingRecord next = NextWaiting();
            if (next == null) return;

            // 드론이 빈 시각과 계획한 시각 중 늦은 쪽 — 계획하기 전으로 거슬러 시작하지 않는다.
            next.jobStartUtc = Math.Max(startUtc, next.jobPlannedUtc);
            next.jobEndUtc = next.jobStartUtc + next.jobSeconds;
            free--;

            OnBuildingChangedEvent?.Invoke(next);
            Arm(next);
        }
    }

    private BuildingRecord NextWaiting()
    {
        BuildingRecord best = null;
        for (int i = 0; i < Buildings.Count; i++)
        {
            BuildingRecord r = Buildings[i];
            if (r.IsWaiting && (best == null || r.jobOrder < best.jobOrder)) best = r;
        }

        return best;
    }

    /// <summary>불러온 뒤(M7) 공사 타이머를 다시 건다. 끝 시각이 지난 것은 다음 프레임에 끝나고, 그 시각부터 다음 공사가 이어진다.</summary>
    public void ResumeTimers()
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].IsWorking) Arm(Buildings[i]);

        Dispatch(WorldClock.Now);

        foreach (FabricatorState fab in Fabricators.Values)
            fab.ResumeTimers();
    }

    /// <summary>[치트] 드론 수를 바꾼다.</summary>
    public void SetDroneCount(int count)
    {
        DroneCount = Mathf.Max(0, count);
        Dispatch(WorldClock.Now);
    }

    /// <summary>[치트] 하는 중인 공사를 지금 끝낸다.</summary>
    public void FinishNow(BuildingRecord record)
    {
        if (record != null && record.IsWorking) Complete(record);
    }

    /// <summary>[치트] 하는 중·기다리는 공사를 전부 지금 끝낸다.</summary>
    public void FinishAll()
    {
        for (int guard = 0; guard < 1000; guard++)
        {
            BuildingRecord working = null;
            for (int i = 0; i < Buildings.Count && working == null; i++)
                if (Buildings[i].IsWorking) working = Buildings[i];

            if (working == null)
            {
                if (NextWaiting() == null || DroneCount <= 0) return;
                Dispatch(WorldClock.Now);
                continue;
            }

            working.jobEndUtc = Math.Min(working.jobEndUtc, WorldClock.Now);
            Complete(working);
        }
    }

    private void Arm(BuildingRecord record)
    {
        CancelTimer(record.id);

        int id = record.id;
        _timers[id] = WorldClock.Schedule(record.jobEndUtc, () =>
        {
            _timers.Remove(id);
            BuildingRecord target = Find(id);
            if (target != null && target.IsWorking) Complete(target);
        });
    }

    private void Complete(BuildingRecord record)
    {
        CancelTimer(record.id);

        double freedAt = record.jobEndUtc;
        BuildJobType job = record.job;
        ClearJob(record);

        if (job == BuildJobType.Demolish)
        {
            RemoveRecord(record);
        }
        else
        {
            record.level++;

            // 제작소가 올랐다 — 자리가 늘었으니 기다리던 제작을 그 시각부터 넣는다.
            if (Fabricators.TryGetValue(record.id, out FabricatorState fab))
            {
                fab.Slots = record.level;
                fab.Dispatch(freedAt);
                OnFabricationChangedEvent?.Invoke(record.id);
            }

            OnBuildingChangedEvent?.Invoke(record);
        }

        Dispatch(freedAt);
    }

    #endregion

    private static void ClearJob(BuildingRecord record)
    {
        record.job = BuildJobType.None;
        record.jobSeconds = 0;
        record.jobStartUtc = 0;
        record.jobEndUtc = 0;
        record.jobOrder = 0;
        record.jobPlannedUtc = 0;
    }

    private void RemoveRecord(BuildingRecord record)
    {
        if (!Buildings.Remove(record)) return;

        CancelTimer(record.id);

        // 헐기 계획은 제작소가 비어 있어야 걸린다(BaseBuilder). 짓기 계획 취소는 레벨 0이라 제작이 없다 — 여기서는 타이머만 거둔다.
        if (Fabricators.TryGetValue(record.id, out FabricatorState fab))
        {
            fab.CancelAllTimers();
            Fabricators.Remove(record.id);
        }

        OnBuildingRemovedEvent?.Invoke(record);
    }

    private void CancelTimer(int id)
    {
        if (_timers.Remove(id, out TimerHandle handle)) WorldClock.Cancel(handle);
    }
}
