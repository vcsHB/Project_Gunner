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
/// | <see cref="LastSeenMs"/> | 마지막으로 본 시각. 다시 들어올 때 꺼진 동안을 잰다(<see cref="WorldClock"/>) |
/// | <see cref="Fabricators"/> | 제작소의 대기열 |
/// | <see cref="Outputs"/> | 출고함(건물 번호 →) — 제작소·출격 코어·채굴기가 같이 쓴다 |
/// | <see cref="Repairs"/> | 수리 시설에 걸린 수리(시설마다 한 대) |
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

    /// <summary>제작소의 대기열이 바뀌었다(건물 번호). 출고함은 <see cref="OnOutputChangedEvent"/>.</summary>
    public static event Action<int> OnFabricationChangedEvent;

    /// <summary>출고함이 바뀌었다 — 들어옴·받음(건물 번호).</summary>
    public static event Action<int> OnOutputChangedEvent;

    /// <summary>수리가 걸렸다.</summary>
    public static event Action<RepairJob> OnRepairStartedEvent;

    /// <summary>수리가 끝났다(다 됐거나 중단). 개체 내구도는 이미 바뀌었다 — 씬에 그 기체가 있으면 다시 읽고 풀어 준다. (수리, 다 됐나)</summary>
    public static event Action<RepairJob, bool> OnRepairEndedEvent;

    private static BaseState s_current;

    public static BaseState Current => s_current ??= new BaseState(Environment.TickCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_current = null;
        OnBuildingChangedEvent = null;
        OnBuildingRemovedEvent = null;
        OnFabricationChangedEvent = null;
        OnOutputChangedEvent = null;
        OnRepairStartedEvent = null;
        OnRepairEndedEvent = null;
    }

    private readonly Dictionary<int, TimerHandle> _timers = new();
    private readonly Dictionary<int, TimerHandle> _repairTimers = new();
    private int _nextBuildingId = 1;
    private long _nextOrder = 1;

    public BaseState(int seed)
    {
        Seed = seed;
        LastSeenMs = WorldClock.NowMs;
        WorldClock.OnSuspendingEvent += () => LastSeenMs = WorldClock.NowMs;
    }

    public int Seed { get; }

    /// <summary>캔 자원 블록(생성 순번 → 남은 개수). 캔 것만 적힌다. 다 캔 것은 0 — 잔해로 다시 선다.</summary>
    public Dictionary<int, int> Nodes { get; } = new();

    public List<BuildingRecord> Buildings { get; } = new();

    public int DroneCount { get; private set; } = StartDroneCount;

    public long LastSeenMs { get; set; }

    /// <summary>제작소 상태(건물 번호 → 대기열). 제작소가 처음 쓰일 때 생긴다. 출고함은 <see cref="Outputs"/>에.</summary>
    public Dictionary<int, FabricatorState> Fabricators { get; } = new();

    /// <summary>그 건물의 제작소 상태. 없으면 만든다 — 동시 제작 수는 건물 레벨.</summary>
    public FabricatorState GetFabricator(int buildingId)
    {
        if (Fabricators.TryGetValue(buildingId, out FabricatorState fab)) return fab;

        BuildingRecord record = Find(buildingId);
        fab = new FabricatorState(buildingId, GetOutput(buildingId), () => OnFabricationChangedEvent?.Invoke(buildingId))
        {
            Slots = record != null ? record.level : 0,
        };

        Fabricators[buildingId] = fab;
        return fab;
    }

    public FabricatorState FindFabricator(int buildingId) => Fabricators.TryGetValue(buildingId, out FabricatorState fab) ? fab : null;

    #region 출고함

    /// <summary>출고함(건물 번호 →). 처음 쓰일 때 생기고, 건물이 기록에서 사라질 때 같이 사라진다.</summary>
    public Dictionary<int, OutputBin> Outputs { get; } = new();

    /// <summary>그 건물의 출고함. 없으면 만든다.</summary>
    public OutputBin GetOutput(int buildingId)
    {
        if (Outputs.TryGetValue(buildingId, out OutputBin bin)) return bin;

        bin = new OutputBin(buildingId, () => OnOutputChangedEvent?.Invoke(buildingId));
        Outputs[buildingId] = bin;
        return bin;
    }

    public OutputBin FindOutput(int buildingId) => Outputs.TryGetValue(buildingId, out OutputBin bin) ? bin : null;

    /// <summary>받지 않은 것이 남았나(헐기 막기).</summary>
    public bool HasOutput(int buildingId) => Outputs.TryGetValue(buildingId, out OutputBin bin) && !bin.IsEmpty;

    #endregion

    #region 출격 코어

    /// <summary>그 플레이어의 그 종류 건물(출격 코어). 없으면 null.</summary>
    public BuildingRecord FindOwned(int dataId, int ownerId)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId && Buildings[i].ownerId == ownerId) return Buildings[i];

        return null;
    }

    /// <summary>
    /// 출격 코어에 넣는다 — <b>주인의 창고로</b>. 창고가 차거나 주인이 없으면(접속 안 함) 남은 것은 코어의 출고함에 쌓인다(2026-12-06).
    /// 벨트가 코어에 닿으면 이 길로 들어온다. 출격 코어가 아니어도(주인 0) 출고함에는 쌓인다.
    /// </summary>
    public void Deposit(BuildingRecord core, ItemStack stack)
    {
        if (core == null || stack.IsEmpty) return;

        PlayerProfile owner = PlayerDirectory.Find(core.ownerId);
        Inventory storage = owner != null ? owner.Storage : null;

        if (storage != null)
        {
            if (stack.HasInstance)
            {
                if (storage.AddStack(stack))
                {
                    Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
                    return;
                }
            }
            else
            {
                int left = storage.Add(stack.itemId, stack.count);
                if (left < stack.count) Highlight.Mark(HighlightType.NewItem, HighlightKey.ForItem(stack));
                if (left <= 0) return;

                stack = new ItemStack(stack.itemId, left);
            }
        }

        GetOutput(core.id).Add(stack);
    }

    #endregion

    #region 수리

    /// <summary>수리 시설에 걸린 수리(건물 번호 →). 시설 하나에 한 대.</summary>
    public Dictionary<int, RepairJob> Repairs { get; } = new();

    public RepairJob FindRepair(int buildingId) => Repairs.TryGetValue(buildingId, out RepairJob job) ? job : null;

    /// <summary>그 기체(코어 개체)가 수리 중이면 그 수리.</summary>
    public RepairJob FindRepairOf(uint coreInstanceId)
    {
        if (coreInstanceId == 0) return null;

        foreach (RepairJob job in Repairs.Values)
            if (job.coreInstanceId == coreInstanceId) return job;

        return null;
    }

    /// <summary>
    /// 수리를 건다 — 지금부터 <see cref="RepairJob.durationMs"/>. 시설이 비어 있고 그 기체가 다른 곳에서 수리 중이 아니어야 한다.
    /// 값 확인·지불은 부르는 쪽(<see cref="RepairBay"/>).
    /// </summary>
    public bool StartRepair(RepairJob job)
    {
        if (job == null || Repairs.ContainsKey(job.buildingId) || FindRepairOf(job.coreInstanceId) != null) return false;

        job.startMs = WorldClock.NowMs;
        job.endMs = job.startMs + Math.Max(0L, job.durationMs);
        Repairs[job.buildingId] = job;

        ArmRepair(job);
        OnRepairStartedEvent?.Invoke(job);
        return true;
    }

    /// <summary>
    /// 수리를 중단한다 — <b>흐른 만큼 채우고, 남은 비율의 재료를 돌려준다</b>(2026-12-06). 전부 정수:
    /// 파츠마다 <c>걸 때 내구도 + 잃은 만큼 × 흐른 ÷ 전체</c>(내림), 재료마다 <c>낸 수 × 남은 ÷ 전체</c>(내림).
    /// 돌려줄 것은 <paramref name="refund"/>에 담는다 — 누구 창고로 갈지는 부르는 쪽(<see cref="RepairJob.ownerId"/>).
    /// </summary>
    public RepairJob CancelRepair(int buildingId, List<ItemStack> refund)
    {
        if (!Repairs.TryGetValue(buildingId, out RepairJob job)) return null;

        long total = Math.Max(1L, job.durationMs);
        long elapsed = job.ElapsedMs(WorldClock.NowMs);
        long left = total - elapsed;

        CancelRepairTimer(buildingId);
        Repairs.Remove(buildingId);

        for (int i = 0; i < job.instanceIds.Count; i++)
        {
            if (!ItemInstanceRegistry.TryGet(job.instanceIds[i], out ItemInstance instance)) continue;

            int start = i < job.startDurability.Count ? job.startDurability[i] : instance.Durability;
            int lost = ItemInstance.DurabilityMax - start;
            int restored = (int)((long)lost * elapsed / total);
            instance.SetDurability(Math.Max(instance.Durability, start + restored));
        }

        if (refund != null)
        {
            for (int i = 0; i < job.paid.Count; i++)
            {
                int back = (int)((long)job.paid[i].count * left / total);
                if (back > 0) refund.Add(new ItemStack(job.paid[i].itemId, back));
            }
        }

        OnRepairEndedEvent?.Invoke(job, false);
        return job;
    }

    /// <summary>[치트] 걸린 수리를 전부 지금 끝낸다.</summary>
    public void FinishRepairsNow()
    {
        List<RepairJob> all = new(Repairs.Values);
        for (int i = 0; i < all.Count; i++)
        {
            all[i].endMs = Math.Min(all[i].endMs, WorldClock.NowMs);
            CompleteRepair(all[i]);
        }
    }

    private void ArmRepair(RepairJob job)
    {
        CancelRepairTimer(job.buildingId);

        int id = job.buildingId;
        _repairTimers[id] = WorldClock.Schedule(job.endMs, () =>
        {
            _repairTimers.Remove(id);
            if (Repairs.TryGetValue(id, out RepairJob current) && current == job) CompleteRepair(job);
        });
    }

    // 개체가 레지스트리에 없으면(그 사이에 사라진 파츠) 건너뛴다.
    private void CompleteRepair(RepairJob job)
    {
        CancelRepairTimer(job.buildingId);
        if (!Repairs.Remove(job.buildingId)) return;

        for (int i = 0; i < job.instanceIds.Count; i++)
            if (ItemInstanceRegistry.TryGet(job.instanceIds[i], out ItemInstance instance)) instance.RepairFull();

        OnRepairEndedEvent?.Invoke(job, true);
    }

    private void CancelRepairTimer(int buildingId)
    {
        if (_repairTimers.Remove(buildingId, out TimerHandle handle)) WorldClock.Cancel(handle);
    }

    #endregion

    /// <summary>기지가 붙잡고 있는 아이템 인스턴스(출고함). 새 판에 레지스트리를 비울 때 남긴다.</summary>
    public void CollectInstanceIds(ICollection<uint> into)
    {
        foreach (OutputBin bin in Outputs.Values)
            bin.CollectInstanceIds(into);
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

    /// <summary>처음부터 서 있는 건물(조립기·출격 코어 등)을 다 지은 채로 적는다. 공사 없음. 내구도는 가득. <paramref name="ownerId"/> = 주인(0 = 기지 것).</summary>
    public BuildingRecord AddBuilt(int dataId, Vector2Int cell, int level, int maxHealth, int ownerId = 0)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, ownerId = ownerId, cell = cell, level = Mathf.Max(1, level), maxHealth = maxHealth, health = maxHealth };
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
    public BuildingRecord PlanBuild(int dataId, Vector2Int cell, long durationMs, int maxHealth)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, cell = cell };
        Buildings.Add(record);

        Plan(record, BuildJobType.Build, durationMs, maxHealth);
        return record;
    }

    /// <summary>있는 건물에 공사를 건다(업그레이드·헐기). 이미 공사가 걸려 있으면 false. <paramref name="targetMaxHealth"/> = 끝나면 될 최대 내구도(0이면 그대로).</summary>
    public bool Plan(BuildingRecord record, BuildJobType job, long durationMs, int targetMaxHealth = 0)
    {
        if (record == null || job == BuildJobType.None || record.HasJob) return false;

        record.job = job;
        record.jobMaxHealth = Math.Max(0, targetMaxHealth);
        record.jobMs = Math.Max(0L, durationMs);
        record.jobStartMs = 0;
        record.jobEndMs = 0;
        record.jobOrder = _nextOrder++;
        record.jobPlannedMs = WorldClock.NowMs;

        OnBuildingChangedEvent?.Invoke(record);
        Dispatch(WorldClock.NowMs);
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
        Dispatch(WorldClock.NowMs);
        return true;
    }

    #endregion

    #region 드론

    /// <summary>빈 드론에 기다리는 공사를 맡긴다. <paramref name="startMs"/>는 드론이 빈 시각 — 끝난 공사의 끝 시각이 다음 공사의 시작이다.</summary>
    private void Dispatch(long startMs)
    {
        int free = DroneCount - WorkingCount;

        while (free > 0)
        {
            BuildingRecord next = NextWaiting();
            if (next == null) return;

            // 드론이 빈 시각과 계획한 시각 중 늦은 쪽 — 계획하기 전으로 거슬러 시작하지 않는다.
            next.jobStartMs = Math.Max(startMs, next.jobPlannedMs);
            next.jobEndMs = next.jobStartMs + next.jobMs;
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

        Dispatch(WorldClock.NowMs);

        foreach (FabricatorState fab in Fabricators.Values)
            fab.ResumeTimers();

        foreach (RepairJob job in Repairs.Values)
            ArmRepair(job);
    }

    /// <summary>[치트] 드론 수를 바꾼다.</summary>
    public void SetDroneCount(int count)
    {
        DroneCount = Mathf.Max(0, count);
        Dispatch(WorldClock.NowMs);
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
                Dispatch(WorldClock.NowMs);
                continue;
            }

            working.jobEndMs = Math.Min(working.jobEndMs, WorldClock.NowMs);
            Complete(working);
        }
    }

    private void Arm(BuildingRecord record)
    {
        CancelTimer(record.id);

        int id = record.id;
        _timers[id] = WorldClock.Schedule(record.jobEndMs, () =>
        {
            _timers.Remove(id);
            BuildingRecord target = Find(id);
            if (target != null && target.IsWorking) Complete(target);
        });
    }

    private void Complete(BuildingRecord record)
    {
        CancelTimer(record.id);

        long freedAt = record.jobEndMs;
        BuildJobType job = record.job;
        ClearJob(record);

        if (job == BuildJobType.Demolish)
        {
            RemoveRecord(record);
        }
        else
        {
            record.level++;

            // 최대 내구도가 는 만큼 지금 내구도도 는다(처음 짓기면 0 → 가득).
            if (record.jobMaxHealth > 0)
            {
                int gained = record.jobMaxHealth - record.maxHealth;
                record.maxHealth = record.jobMaxHealth;
                record.health = Math.Clamp(record.health + Math.Max(0, gained), 0, record.maxHealth);
            }

            record.jobMaxHealth = 0;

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
        record.jobMs = 0;
        record.jobStartMs = 0;
        record.jobEndMs = 0;
        record.jobOrder = 0;
        record.jobMaxHealth = 0;
        record.jobPlannedMs = 0;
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

        // 받지 않은 것이 있으면 헐기 계획이 안 걸린다(BaseBuilder).
        Outputs.Remove(record.id);

        // 수리 중이면 헐기 계획이 안 걸린다(BaseBuilder). 그래도 남았으면 기체를 묶어 두지 않게 지금 끝낸다.
        if (Repairs.TryGetValue(record.id, out RepairJob repair)) CompleteRepair(repair);

        OnBuildingRemovedEvent?.Invoke(record);
    }

    private void CancelTimer(int id)
    {
        if (_timers.Remove(id, out TimerHandle handle)) WorldClock.Cancel(handle);
    }
}
