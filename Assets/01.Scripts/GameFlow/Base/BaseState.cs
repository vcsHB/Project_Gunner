using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>주둔지 상태</b> — 플레이어 한 명의 것이 아니라 <b>기지 하나의 것</b>(공유 기지).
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
/// | <see cref="Outputs"/> | 출고함(건물 번호 →) — 제작소·센터타워·채굴기가 같이 쓴다 |
/// | <see cref="Workshops"/> | 작업장의 개량(건물 번호 →) |
/// | <see cref="Research"/> | 연구 — 노드 단계·진행 중 작업(기지 공용) |
/// | <see cref="Repairs"/> | 수리 시설에 걸린 수리(시설마다 한 대) |
/// | <see cref="Miners"/> | 자동 채굴기 — 캘 블록과 마지막으로 거둔 시각 |
/// | <see cref="BeltLines"/> | 벨트 줄 — 출고함 → 센터타워. 실은 것과 닿을 시각 |
///
/// <b>공사 = 계획 → 드론.</b> 짓기·업그레이드·헐기 모두 계획(<see cref="Plan"/>)으로 줄을 서고, 빈 드론이 계획 순서대로 맡는다.
/// 드론이 끝낸 <b>그 시각</b>에 다음 것을 시작한다(지금이 아니라) — 꺼져 있던 동안 여러 공사가 줄줄이 끝났어도 시각만으로 정확히 따라잡는다.
/// 드론의 비행·빔은 표현(<see cref="ConstructionDrone"/>)이다. 시간은 여기가 잰다 — 기지 씬이 없어도(필드에 있어도) 공사는 끝난다.
///
/// <b>터</b> — 기지는 주둔지 + 확보한 지역마다 하나(<see cref="SiteState"/>, BaseState.Sites.cs). 위 표의 터별 멤버는 켜진 터(<see cref="ActiveSite"/>)의 것을 넘긴다.
/// 프로세스에 하나(<see cref="Current"/>). 멀티에서는 호스트가 들고 손님은 받아 본다 — 플레이어별 상태가 아니라 정적이어도 된다(RULES).
/// </summary>
public sealed partial class BaseState
{
    /// <summary>드론을 주는 건물이 하나도 없을 때의 드론 수. 보통은 센터타워 레벨이 정한다(<see cref="BuildingRecord.drones"/>).</summary>
    public const int StartDroneCount = 2;

    /// <summary>건물이 바뀌었다 — 계획됨·공사 시작·레벨 오름·계획 취소.</summary>
    public static event Action<BuildingRecord> OnBuildingChangedEvent;

    /// <summary>건물이 기록에서 사라졌다(헐기 완료·짓기 계획 취소).</summary>
    public static event Action<BuildingRecord> OnBuildingRemovedEvent;

    /// <summary>제작소의 대기열이 바뀌었다(건물 번호). 출고함은 <see cref="OnOutputChangedEvent"/>.</summary>
    public static event Action<int> OnFabricationChangedEvent;

    /// <summary>출고함이 바뀌었다 — 들어옴·받음(건물 번호).</summary>
    public static event Action<int> OnOutputChangedEvent;

    /// <summary>작업장의 개량이 바뀌었다(건물 번호).</summary>
    public static event Action<int> OnWorkshopChangedEvent;

    /// <summary>수리가 걸렸다.</summary>
    public static event Action<RepairJob> OnRepairStartedEvent;

    /// <summary>수리가 끝났다(다 됐거나 중단). 개체 내구도는 이미 바뀌었다 — 씬에 그 기체가 있으면 다시 읽고 풀어 준다. (수리, 다 됐나)</summary>
    public static event Action<RepairJob, bool> OnRepairEndedEvent;

    /// <summary>채굴기가 블록을 캤다(순번, 남은 개수). 씬의 블록이 따라 줄고 다 캐면 잔해가 된다.</summary>
    public static event Action<int, int> OnNodeChangedEvent;

    private static BaseState s_current;

    public static BaseState Current => s_current ??= new BaseState(Environment.TickCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_current = null;
        s_pendingPersonal = null;
        OnBuildingChangedEvent = null;
        OnBuildingRemovedEvent = null;
        OnFabricationChangedEvent = null;
        OnOutputChangedEvent = null;
        OnWorkshopChangedEvent = null;
        OnRepairStartedEvent = null;
        OnRepairEndedEvent = null;
        OnNodeChangedEvent = null;
        OnBuildingHealthChangedEvent = null;
        OnBuildingBrokenEvent = null;
    }

    // 켜진 터의 것 — 꺼진 터는 타이머가 없다(SiteState).
    private Dictionary<int, TimerHandle> _timers => ActiveSite.timers;
    private Dictionary<int, TimerHandle> _repairTimers => ActiveSite.repairTimers;
    private int _nextBuildingId = 1;
    private long _nextOrder = 1;

    public BaseState(int seed)
    {
        Seed = seed;
        ActiveSite = _sites[SiteState.GarrisonId];
        LastSeenMs = WorldClock.NowMs;
        WorldClock.OnSuspendingEvent += HandleSuspending;
    }

    private void HandleSuspending() => LastSeenMs = WorldClock.NowMs;

    public int Seed { get; }

    /// <summary>기지 창고 칸 수(임시).</summary>
    public const int StorageCapacity = 120;

    /// <summary>
    /// <b>기지 창고</b> — 공용. 재료·탄약 같은 기지 물자(<see cref="ItemDataSO.IsBaseStock"/>)만. 장비는 개인 창고(<see cref="PlayerProfile.Storage"/>).
    /// 어디로 갈지는 <see cref="StorageRoute"/>가 정한다.
    /// </summary>
    public Inventory Storage => ActiveSite.Storage;

    /// <summary>기지 창고 한 칸 배율 — 재료 50 → 1000. 채굴 10배·꺼진 동안 쌓기 때문.</summary>
    public const int StorageStackScale = 20;

    /// <summary>캔 자원 블록(생성 순번 → 남은 개수). 캔 것만 적힌다. 다 캔 것은 0 — 잔해로 다시 선다.</summary>
    public Dictionary<int, int> Nodes => ActiveSite.Nodes;

    public List<BuildingRecord> Buildings => ActiveSite.Buildings;

    /// <summary>건설 드론 수 = 다 지은 건물의 <see cref="BuildingRecord.drones"/> 합(센터타워 레벨). 없으면 <see cref="StartDroneCount"/>. 치트가 덮어쓸 수 있다.</summary>
    public int DroneCount
    {
        get
        {
            if (_droneOverride >= 0) return _droneOverride;

            int sum = 0;
            for (int i = 0; i < Buildings.Count; i++) sum += Buildings[i].drones;
            return sum > 0 ? sum : StartDroneCount;
        }
    }

    private int _droneOverride { get => ActiveSite.DroneOverride; set => ActiveSite.DroneOverride = value; }

    public long LastSeenMs { get; set; }

    /// <summary>제작소 상태(건물 번호 → 대기열). 제작소가 처음 쓰일 때 생긴다. 출고함은 <see cref="Outputs"/>에.</summary>
    public Dictionary<int, FabricatorState> Fabricators => ActiveSite.Fabricators;

    /// <summary>그 건물의 제작소 상태. 없으면 만든다 — 동시 제작 수는 건물 레벨.</summary>
    public FabricatorState GetFabricator(int buildingId)
    {
        if (Fabricators.TryGetValue(buildingId, out FabricatorState fab)) return fab;

        BuildingRecord record = Find(buildingId);
        fab = new FabricatorState(buildingId, GetOutput(buildingId), () => OnFabricationChangedEvent?.Invoke(buildingId))
        {
            Slots = SlotsOf(record),
        };

        Fabricators[buildingId] = fab;
        return fab;
    }

    public FabricatorState FindFabricator(int buildingId) => Fabricators.TryGetValue(buildingId, out FabricatorState fab) ? fab : null;

    /// <summary>연구(기지 공용) — 노드 단계·진행 중 작업. 연구소를 헐어도 남는다.</summary>
    public ResearchState Research { get; private set; } = new();

    #region 작업장

    /// <summary>작업장 상태(건물 번호 → 개량들). 처음 쓰일 때 생긴다.</summary>
    public Dictionary<int, WorkshopState> Workshops => ActiveSite.Workshops;

    public WorkshopState GetWorkshop(int buildingId)
    {
        if (Workshops.TryGetValue(buildingId, out WorkshopState shop)) return shop;

        BuildingRecord record = Find(buildingId);
        shop = new WorkshopState(buildingId, GetOutput(buildingId), () => OnWorkshopChangedEvent?.Invoke(buildingId))
        {
            Slots = SlotsOf(record),
        };

        Workshops[buildingId] = shop;
        return shop;
    }

    public WorkshopState FindWorkshop(int buildingId) => Workshops.TryGetValue(buildingId, out WorkshopState shop) ? shop : null;

    /// <summary>이 무기 개체가 어느 작업장에서든 개량 중인가.</summary>
    public bool IsUpgrading(uint instanceId)
    {
        foreach (WorkshopState shop in Workshops.Values)
            if (shop.IsUpgrading(instanceId)) return true;
        return false;
    }

    #endregion

    #region 출고함

    /// <summary>출고함(건물 번호 →). 처음 쓰일 때 생기고, 건물이 기록에서 사라질 때 같이 사라진다.</summary>
    public Dictionary<int, OutputBin> Outputs => ActiveSite.Outputs;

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

    #region 센터타워

    /// <summary>그 플레이어의 그 종류 건물(플레이어마다 하나인 것). 없으면 null.</summary>
    public BuildingRecord FindOwned(int dataId, int ownerId)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId && Buildings[i].ownerId == ownerId) return Buildings[i];

        return null;
    }

    /// <summary>
    /// 센터타워에 넣는다 — 기지 물자는 <b>기지 창고</b>, 장비는 <b>주인의 개인 창고</b>(<see cref="StorageRoute"/>).
    /// 창고가 차거나 개인 것인데 주인이 없으면 남은 것은 타워의 출고함에 쌓인다 — 센터타워는 주인이 없어 장비는 늘 출고함으로.
    /// 벨트가 센터타워에 닿으면 이 길로 들어온다.
    /// </summary>
    public void Deposit(BuildingRecord core, ItemStack stack)
    {
        if (core == null || stack.IsEmpty) return;

        ItemStack left = StorageRoute.Store(stack, PlayerDirectory.Find(core.ownerId));
        if (!left.IsEmpty) GetOutput(core.id).Add(left);
    }

    #endregion

    #region 수리

    /// <summary>수리 시설에 걸린 수리(건물 번호 →). 시설 하나에 한 대.</summary>
    public Dictionary<int, RepairJob> Repairs => ActiveSite.Repairs;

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
    /// 수리를 중단한다 — <b>흐른 만큼 채우고, 남은 비율의 재료를 돌려준다</b>. 전부 정수:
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

    #region 센터타워 기본 채굴

    /// <summary>
    /// 센터타워의 바닥 보장. 광석마다 한 개 시간·상한. 창고에 상한 이상 있으면 쌓지 않는다.
    /// 타이머 없음 — 채굴기와 같이 마지막 시각만. 수치는 씬의 타워(<see cref="CenterTower"/>)가 들어올 때 맞춘다.
    /// </summary>
    public List<TowerExtractState> TowerExtracts => ActiveSite.TowerExtracts;

    public void ConfigureTowerExtract(uint itemId, long periodMs, int cap)
    {
        for (int i = 0; i < TowerExtracts.Count; i++)
        {
            if (TowerExtracts[i].itemId != itemId) continue;
            TowerExtracts[i].periodMs = Math.Max(1L, periodMs);
            TowerExtracts[i].cap = Math.Max(0, cap);
            return;
        }

        TowerExtracts.Add(new TowerExtractState { itemId = itemId, periodMs = Math.Max(1L, periodMs), cap = Math.Max(0, cap), lastMs = WorldClock.NowMs });
    }

    /// <summary>지금 시각까지 거둔다. 몇 번 불러도 같다. 상한·창고에 막힌 몫은 버린다(마지막 시각을 지금으로).</summary>
    public void SettleTowerExtract()
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 정한다
        long now = WorldClock.NowMs;
        BuildingRecord tower = FindTower();
        bool stopped = tower != null && tower.IsBroken;

        for (int i = 0; i < TowerExtracts.Count; i++)
        {
            TowerExtractState e = TowerExtracts[i];
            if (now <= e.lastMs) continue;

            // 부서진 동안의 몫은 없다.
            if (stopped) { e.lastMs = now; continue; }

            long made = (now - e.lastMs) / e.periodMs;
            if (made <= 0) continue;

            int room = Math.Max(0, e.cap - Storage.CountOf(e.itemId));
            int add = (int)Math.Min(made, room);
            int left = add > 0 ? Storage.Add(e.itemId, add) : 0;

            // 다 넣었으면 남은 시간 보존, 막혔으면(상한·창고) 쌓지 않는다.
            if (made <= room && left == 0) e.lastMs += made * e.periodMs;
            else e.lastMs = now;
        }
    }

    #endregion

    #region 채굴기

    /// <summary>자동 채굴기(건물 번호 →). 계획할 때 씬이 캘 블록을 적어 만든다(<see cref="AutoMiner.Prepare"/>).</summary>
    public Dictionary<int, MinerState> Miners => ActiveSite.Miners;

    public MinerState FindMiner(int buildingId) => Miners.TryGetValue(buildingId, out MinerState miner) ? miner : null;

    /// <summary>채굴기를 적는다. 이미 다 지은 건물이면(시작 구성) 지금부터 센다.</summary>
    public MinerState AddMiner(BuildingRecord record, List<MinerTarget> targets, long[] periodMs)
    {
        MinerState miner = new()
        {
            buildingId = record.id,
            targets = targets ?? new List<MinerTarget>(),
            periodMs = periodMs ?? Array.Empty<long>(),
            lastMs = WorldClock.NowMs,
        };

        miner.exhausted = !HasOreLeft(miner);
        Miners[record.id] = miner;
        return miner;
    }

    /// <summary>
    /// <b>거둔다</b> — 마지막으로 거둔 시각부터 지금까지 캔 만큼을 출고함에 넣고 블록을 줄인다. 캔 개수를 돌려준다.
    /// 타이머 없이 보는 쪽(씬의 채굴기·건물 창·벨트·치트)이 부른다. 몇 번 불러도 결과는 같다(시각만 본다).
    /// </summary>
    public int SettleMiner(int buildingId)
    {
        if (BaseAuthority.IsMirror) return 0; // 호스트가 정한다
        if (!Miners.TryGetValue(buildingId, out MinerState miner)) return 0;

        BuildingRecord record = Find(buildingId);
        if (record == null || !record.IsOperational) return 0;

        long now = WorldClock.NowMs;

        // 헐기가 걸리면 멈춘다 — 헐면 출고함이 같이 사라지니 그 사이에 쌓지 않는다.
        if (record.job == BuildJobType.Demolish)
        {
            miner.lastMs = Math.Max(miner.lastMs, now);
            return 0;
        }

        // 업그레이드가 끝났는데 아직 처리 전(타이머는 다음 프레임) — 끝난 시각까지만 이전 레벨로. 그 뒤는 Complete가 새 레벨로 이어 준다.
        long until = record.job == BuildJobType.Upgrade && record.IsWorking ? Math.Min(now, record.jobEndMs) : now;
        return Mine(miner, record.level, until);
    }

    private int Mine(MinerState miner, int level, long untilMs)
    {
        if (miner.exhausted) return 0;

        long period = miner.PeriodFor(level);
        if (period <= 0 || untilMs <= miner.lastMs) return 0;

        long due = (untilMs - miner.lastMs) / period;
        if (due <= 0) return 0;

        // 나머지 시간은 남긴다 — 캔 개수만큼만 민다.
        miner.lastMs += due * period;

        int want = (int)Math.Min(due, int.MaxValue);
        int produced = 0;
        OutputBin bin = null;

        for (int i = 0; i < miner.targets.Count && produced < want; i++)
        {
            MinerTarget target = miner.targets[i];
            int left = Nodes.TryGetValue(target.nodeIndex, out int n) ? n : 0;
            if (left <= 0) continue;

            int take = Math.Min(left, want - produced);
            Nodes[target.nodeIndex] = left - take;
            produced += take;

            (bin ??= GetOutput(miner.buildingId)).Add(new ItemStack(target.itemId, take));
            OnNodeChangedEvent?.Invoke(target.nodeIndex, left - take);
        }

        if (!HasOreLeft(miner)) miner.exhausted = true;
        return produced;
    }

    private bool HasOreLeft(MinerState miner)
    {
        for (int i = 0; i < miner.targets.Count; i++)
            if (Nodes.TryGetValue(miner.targets[i].nodeIndex, out int n) && n > 0) return true;

        return false;
    }

    /// <summary>[치트] 모든 채굴기를 거둔다.</summary>
    public void SettleAllMiners()
    {
        foreach (int id in new List<int>(Miners.Keys))
            SettleMiner(id);
    }

    #endregion

    #region 벨트

    /// <summary>벨트 줄. 모양은 씬이 격자로 찾아 넘긴다(<see cref="ConveyorNetwork"/>, <see cref="SetBeltLines"/>).</summary>
    public List<BeltLine> BeltLines => ActiveSite.BeltLines;

    /// <summary>그 건물(벨트 칸·출발·도착)이 들어 있는 첫 줄. 없으면 null.</summary>
    public BeltLine FindBeltLineOf(int buildingId)
    {
        for (int i = 0; i < BeltLines.Count; i++)
            if (BeltLines[i].Contains(buildingId)) return BeltLines[i];

        return null;
    }

    /// <summary>
    /// 줄을 바꾼다 — 출발 건물·첫 칸이 같은 줄은 처리량 시각과 실린 것을 이어받는다(실린 것의 닿을 시각은 새 길이로).
    /// 없어진 줄에 실려 있던 것은 출발 건물의 출고함으로 돌려보낸다(없으면 센터타워로). 부르기 전에 <see cref="SettleBelts"/>로 거둬 둘 것.
    /// </summary>
    public void SetBeltLines(List<BeltLine> lines)
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 정한다
        List<BeltLine> old = new(BeltLines);
        BeltLines.Clear();

        for (int i = 0; i < lines.Count; i++)
        {
            BeltLine line = lines[i];

            for (int k = 0; k < old.Count; k++)
            {
                BeltLine prev = old[k];
                if (prev.sourceId != line.sourceId || prev.tileIds.Count == 0 || line.tileIds.Count == 0 || prev.tileIds[0] != line.tileIds[0]) continue;

                line.nextPullMs = prev.nextPullMs;
                long now = WorldClock.NowMs;
                for (int c = 0; c < prev.cargo.Count; c++)
                {
                    BeltCargo cargo = prev.cargo[c];

                    // 막혀 서 있던 것 — 선 자리(칸)에서 다시 출발한 것으로 시각을 고친다(한꺼번에 쏟아지지 않게).
                    if (prev.IsDeadEnd && prev.msPerTile > 0 && line.msPerTile > 0)
                    {
                        double moved = Math.Min((double)(now - cargo.departMs) / prev.msPerTile, prev.tileIds.Count - c - 0.5);
                        cargo.departMs = now - (long)Math.Round(Math.Max(0.0, moved) * line.msPerTile);
                    }

                    cargo.arriveMs = cargo.departMs + line.TransitMs;
                    if (line.IsDeadEnd && c >= line.tileIds.Count) { ReturnOne(line.sourceId, cargo.stack); continue; }
                    line.cargo.Add(cargo);
                }

                // 도착지가 바뀌었어도 실린 것은 새 줄을 따라간다.
                old.RemoveAt(k);
                break;
            }

            BeltLines.Add(line);
        }

        for (int k = 0; k < old.Count; k++)
            ReturnCargo(old[k]);
    }

    /// <summary>이 실행에서 채굴기 줄이 닿을 곳에 내려놓은 개수(저장 안 함 — 안내 "캔 것이 창고에", <see cref="TutorialCondMinedToStorage"/>). 줄이 서 있으면 다시 켜도 곧 다시 찬다.</summary>
    public int MinedDelivered { get; private set; }

    /// <summary>모든 줄을 거둔다 — 출발 채굴기를 먼저 거두고, 처리량만큼 싣고, 닿은 것은 센터타워로(<see cref="Deposit"/>).</summary>
    public void SettleBelts()
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 정한다
        long now = WorldClock.NowMs;
        for (int i = 0; i < BeltLines.Count; i++)
            SettleBelt(BeltLines[i], now);
    }

    private void SettleBelt(BeltLine line, long now)
    {
        BuildingRecord sink = Find(line.sinkId);

        // 끊긴 줄(칸이 아직 안 지어졌거나 헐리는 중)은 쉰다 — 실린 것도 멈춘다. 처리량은 쌓지 않는다.
        if (!IsBeltActive(line, sink))
        {
            line.nextPullMs = Math.Max(line.nextPullMs, now);
            return;
        }

        SettleMiner(line.sourceId);

        if (line.nextPullMs <= 0) line.nextPullMs = now;

        OutputBin bin = FindOutput(line.sourceId);
        long period = Math.Max(1L, line.periodMs);

        while (line.nextPullMs <= now && (!line.IsDeadEnd || line.cargo.Count < line.tileIds.Count) && bin != null && bin.TakeOne(out ItemStack stack))
        {
            line.cargo.Add(new BeltCargo { stack = stack, departMs = line.nextPullMs, arriveMs = line.nextPullMs + line.TransitMs });
            line.nextPullMs += period;
        }

        if (bin == null || bin.IsEmpty || (line.IsDeadEnd && line.cargo.Count >= line.tileIds.Count)) line.nextPullMs = Math.Max(line.nextPullMs, now);

        if (line.IsDeadEnd) return; // 닿을 곳이 없다 — 쌓여 있는다

        for (int c = 0; c < line.cargo.Count; c++)
        {
            if (line.cargo[c].arriveMs > now) continue;

            if (ActiveSite.IsGarrison && Miners.ContainsKey(line.sourceId)) MinedDelivered += line.cargo[c].stack.count; // 안내용 — 주둔지 것만
            Deposit(sink, line.cargo[c].stack);
            line.cargo.RemoveAt(c--);
        }
    }

    private bool IsBeltActive(BeltLine line, BuildingRecord sink)
    {
        if (!line.IsDeadEnd && (sink == null || !sink.IsOperational)) return false;

        BuildingRecord source = Find(line.sourceId);
        if (source == null || !source.IsOperational) return false;

        for (int i = 0; i < line.tileIds.Count; i++)
        {
            BuildingRecord tile = Find(line.tileIds[i]);
            if (tile == null || !tile.IsOperational || tile.job == BuildJobType.Demolish) return false;
        }

        return true;
    }

    private void ReturnOne(int sourceId, ItemStack stack)
    {
        if (Find(sourceId) != null) GetOutput(sourceId).Add(stack);
        else Debug.LogWarning($"[BaseState] 벨트에 실린 것이 갈 곳이 없어 사라졌다: {stack.itemId} ×{stack.count}");
    }

    private void ReturnCargo(BeltLine line)
    {
        BuildingRecord source = Find(line.sourceId);
        BuildingRecord sink = Find(line.sinkId);

        for (int c = 0; c < line.cargo.Count; c++)
        {
            ItemStack stack = line.cargo[c].stack;
            if (source != null) GetOutput(source.id).Add(stack);
            else if (sink != null) Deposit(sink, stack);
            else Debug.LogWarning($"[BaseState] 벨트에 실린 것이 갈 곳이 없어 사라졌다: {stack.itemId} ×{stack.count}");
        }

        line.cargo.Clear();
    }

    #endregion

    /// <summary>기지가 붙잡고 있는 아이템 인스턴스(출고함). 새 판에 레지스트리를 비울 때 남긴다.</summary>
    public void CollectInstanceIds(ICollection<uint> into)
    {
        foreach (OutputBin bin in Outputs.Values)
            bin.CollectInstanceIds(into);

        foreach (WorkshopState shop in Workshops.Values)
            shop.CollectInstanceIds(into);

        // 벨트에 실린 파츠도.
        for (int i = 0; i < BeltLines.Count; i++)
            for (int c = 0; c < BeltLines[i].cargo.Count; c++)
                if (BeltLines[i].cargo[c].stack.instanceId != 0) into.Add(BeltLines[i].cargo[c].stack.instanceId);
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

    /// <summary>처음부터 서 있는 건물(조립기·센터타워 등)을 다 지은 채로 적는다. 공사 없음. 내구도는 가득. <paramref name="ownerId"/> = 주인(0 = 기지 것).</summary>
    public BuildingRecord AddBuilt(int dataId, Vector2Int cell, int level, int maxHealth, int ownerId = 0, int drones = 0, int size = 1)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, ownerId = ownerId, cell = cell, size = Math.Max(1, size), level = Mathf.Max(1, level), maxHealth = maxHealth, health = maxHealth, drones = drones };
        Buildings.Add(record);
        Dispatch(WorldClock.NowMs);
        return record;
    }

    /// <summary>그 종류 건물 레벨의 합(짓는 중·부서짐 = 0). 연구소 자리 수.</summary>
    public int SumLevels(int dataId)
    {
        int sum = 0;
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId && Buildings[i].IsOperational) sum += Buildings[i].level;
        return sum;
    }

    /// <summary>그 종류의 건물 중 도는(다 지었고 안 부서진) 가장 높은 레벨. 없으면 0.</summary>
    public int HighestLevel(int dataId)
    {
        int best = 0;
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId && Buildings[i].IsOperational && Buildings[i].level > best) best = Buildings[i].level;
        return best;
    }

    public bool Has(int dataId)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].dataId == dataId) return true;
        return false;
    }

    /// <summary>새 건물의 짓기 계획. 값 확인·지불·격자는 부르는 쪽(<see cref="BaseBuilder"/>).</summary>
    public BuildingRecord PlanBuild(int dataId, Vector2Int cell, long durationMs, int maxHealth, int dir = 0, int drones = 0, int size = 1)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, cell = cell, dir = dir & 3, size = Math.Max(1, size) };
        Buildings.Add(record);

        Plan(record, BuildJobType.Build, durationMs, maxHealth, drones);
        return record;
    }

    /// <summary>있는 건물에 공사를 건다(업그레이드·헐기). 이미 공사가 걸려 있으면 false. <paramref name="targetMaxHealth"/> = 끝나면 될 최대 내구도(0이면 그대로).</summary>
    public bool Plan(BuildingRecord record, BuildJobType job, long durationMs, int targetMaxHealth = 0, int targetDrones = 0)
    {
        if (record == null || job == BuildJobType.None || record.HasJob) return false;

        record.job = job;
        record.jobMaxHealth = Math.Max(0, targetMaxHealth);
        record.jobDrones = Math.Max(0, targetDrones);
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
        FreeDrone(record, cancelled: true, WorldClock.NowMs);
        ClearJob(record);

        // 헐기 계획 동안 멈춰 있던 채굴기 — 지금부터 다시 센다(멈춘 동안 몫은 없다).
        if (job == BuildJobType.Demolish && Miners.TryGetValue(record.id, out MinerState miner))
            miner.lastMs = Math.Max(miner.lastMs, WorldClock.NowMs);

        if (job == BuildJobType.Build && record.level == 0) RemoveRecord(record);
        else OnBuildingChangedEvent?.Invoke(record);

        // 드론 하나가 비었다.
        Dispatch(WorldClock.NowMs);
        return true;
    }

    #endregion

    #region 드론

    /// <summary>드론 비행 속도 — 초당 반 칸 수(= 8칸/초, 임시).</summary>
    public const int DroneHalfCellsPerSecond = 16;

    /// <summary>건설 드론 — 드론마다 위치·비는 시각. 공사 시간은 <b>도착부터</b> 흐른다.</summary>
    public List<DroneState> Drones => ActiveSite.Drones;

    /// <summary>새 드론이 나오는 자리 = 드론을 주는 건물(센터타워)의 가운데. 없으면 첫 건물, 그것도 없으면 false.</summary>
    private bool TryDroneHome(out Vector2Int home)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].drones > 0) { home = Buildings[i].CenterHalf; return true; }

        home = Buildings.Count > 0 ? Buildings[0].CenterHalf : Vector2Int.zero;
        return false;
    }

    /// <summary>드론 수를 맞춘다. 는 드론은 <paramref name="atMs"/>에 집에서 나온다. 줄 때는 쉬는 드론만 끝에서 뺀다.</summary>
    private void EnsureDrones(long atMs)
    {
        int want = DroneCount;

        // 집(센터타워)이 아직 적히지 않았다(시작 구성이 건물을 하나씩 적는 중) — 그 전에는 만들지 않는다.
        if (!TryDroneHome(out Vector2Int home) && Drones.Count == 0 && _droneOverride < 0) return;

        while (Drones.Count < want)
            Drones.Add(new DroneState { x = home.x, y = home.y, fromX = home.x, fromY = home.y, freeMs = atMs });

        while (Drones.Count > want && !Drones[^1].IsBusy) Drones.RemoveAt(Drones.Count - 1);
    }

    public static long DroneTravelMs(int fromX, int fromY, int toX, int toY)
    {
        long dx = toX - fromX, dy = toY - fromY;
        return (long)Math.Round(Math.Sqrt(dx * dx + dy * dy) * 1000.0 / DroneHalfCellsPerSecond);
    }

    /// <summary>그 건물을 맡은 드론. 없으면 null.</summary>
    public DroneState DroneOf(int buildingId)
    {
        for (int i = 0; i < Drones.Count; i++)
            if (Drones[i].jobId == buildingId) return Drones[i];
        return null;
    }

    /// <summary>
    /// 쉬는 드론에 기다리는 공사를 계획 순서대로 맡긴다 — 가장 먼저 빈 드론부터.
    /// 떠남 = max(드론이 빈 시각, 계획한 시각), 도착 = 떠남 + 거리 ÷ 속도, 끝 = 도착 + 공사 시간. 꺼진 동안도 같은 식.
    /// </summary>
    private void Dispatch(long atMs)
    {
        EnsureDrones(atMs);
        int limit = Math.Min(DroneCount, Drones.Count);

        for (int guard = 0; guard < 10000; guard++)
        {
            BuildingRecord next = NextWaiting();
            if (next == null) return;

            DroneState drone = null;
            for (int i = 0; i < limit; i++)
                if (!Drones[i].IsBusy && (drone == null || Drones[i].freeMs < drone.freeMs)) drone = Drones[i];
            if (drone == null) return;

            Vector2Int to = next.CenterHalf;
            long depart = Math.Max(drone.freeMs, next.jobPlannedMs);
            long arrive = depart + DroneTravelMs(drone.x, drone.y, to.x, to.y);

            drone.fromX = drone.x;
            drone.fromY = drone.y;
            drone.x = to.x;
            drone.y = to.y;
            drone.departMs = depart;
            drone.arriveMs = arrive;
            drone.jobId = next.id;

            next.jobDepartMs = depart;
            next.jobStartMs = arrive;
            next.jobEndMs = arrive + next.jobMs;

            OnBuildingChangedEvent?.Invoke(next);
            Arm(next);
        }
    }

    /// <summary>그 공사를 맡은 드론을 놓아준다. 날아가던 중에 취소되면 떠난 자리에 남은 것으로 친다.</summary>
    private void FreeDrone(BuildingRecord record, bool cancelled, long atMs)
    {
        DroneState drone = DroneOf(record.id);
        if (drone == null) return;

        if (cancelled && atMs < drone.arriveMs)
        {
            drone.x = drone.fromX;
            drone.y = drone.fromY;
        }

        drone.jobId = 0;
        drone.freeMs = atMs;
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

    /// <summary>불러온 뒤 공사 타이머를 다시 건다. 끝 시각이 지난 것은 다음 프레임에 끝나고, 그 시각부터 다음 공사가 이어진다.</summary>
    public void ResumeTimers()
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 정한다
        ResumeSiteTimers();
        if (!Research.IsPaused) Research.ResumeTimers();
    }

    // 켜진 터의 공사·제작·개량·수리 타이머(연구 빼고). 터를 바꿀 때도(SetActiveSite).
    private void ResumeSiteTimers()
    {
        if (BaseAuthority.IsMirror) return;
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].IsWorking) Arm(Buildings[i]);

        Dispatch(WorldClock.NowMs);

        // 부서진 건물의 작업은 고칠 때 이어진다(ResumeWork).
        foreach (FabricatorState fab in Fabricators.Values)
            if (!IsBroken(fab.BuildingId)) fab.ResumeTimers();

        foreach (WorkshopState shop in Workshops.Values)
            if (!IsBroken(shop.BuildingId)) shop.ResumeTimers();

        foreach (RepairJob job in Repairs.Values)
            if (!IsBroken(job.buildingId)) ArmRepair(job);
    }

    /// <summary>[치트·시작 구성] 드론 수를 덮어쓴다. 음수면 덮어쓰기를 풀고 건물(센터타워 레벨)대로.</summary>
    public void SetDroneCount(int count)
    {
        _droneOverride = count < 0 ? -1 : count;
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
        int jobMaxHealth = record.jobMaxHealth; // ClearJob이 지우기 전에 받아 둔다.
        int jobDrones = record.jobDrones;
        FreeDrone(record, cancelled: false, freedAt);

        // 채굴기 — 레벨이 바뀌기 전에 끝난 시각까지 이전 레벨로 거둔다.
        Miners.TryGetValue(record.id, out MinerState miner);
        if (miner != null && job == BuildJobType.Upgrade) Mine(miner, record.level, freedAt);

        ClearJob(record);

        if (job == BuildJobType.Demolish)
        {
            RemoveRecord(record);
        }
        else if (job == BuildJobType.Repair)
        {
            CompleteBuildingRepair(record, Math.Min(freedAt, WorldClock.NowMs));
        }
        else
        {
            bool broken = record.IsBroken; // 부서진 채 올랐으면 레벨만 — 내구도는 고쳐야 찬다
            record.level++;
            record.drones = jobDrones; // 센터타워가 올랐으면 드론이 는다 — 아래 Dispatch(freedAt)가 그 시각부터 맡긴다.

            // 최대 내구도가 는 만큼 지금 내구도도 는다(처음 짓기면 0 → 가득).
            if (jobMaxHealth > 0)
            {
                int gained = jobMaxHealth - record.maxHealth;
                record.maxHealth = jobMaxHealth;
                record.health = broken ? 0 : Math.Clamp(record.health + Math.Max(0, gained), 0, record.maxHealth);
            }

            // 다 지은 그 시각부터 캔다.
            // 치트로 앞당겨 끝내면 끝 시각이 미래라 지금으로 자른다.
            if (miner != null && job == BuildJobType.Build) miner.lastMs = Math.Min(freedAt, WorldClock.NowMs);

            // 제작소가 올랐다 — 자리가 늘었으니 기다리던 제작을 그 시각부터 넣는다.
            if (Fabricators.TryGetValue(record.id, out FabricatorState fab))
            {
                fab.Slots = SlotsOf(record);
                fab.Dispatch(freedAt);
                OnFabricationChangedEvent?.Invoke(record.id);
            }

            if (Workshops.TryGetValue(record.id, out WorkshopState shop))
            {
                shop.Slots = SlotsOf(record);
                OnWorkshopChangedEvent?.Invoke(record.id);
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
        record.jobDrones = 0;
        record.jobDepartMs = 0;
        record.jobPlannedMs = 0;
    }

    private void RemoveRecord(BuildingRecord record)
    {
        if (!Buildings.Remove(record)) return;

        CancelTimer(record.id);
        FreeDrone(record, cancelled: true, WorldClock.NowMs);

        // 헐기 계획은 제작소가 비어 있어야 걸린다(BaseBuilder). 짓기 계획 취소는 레벨 0이라 제작이 없다 — 여기서는 타이머만 거둔다.
        if (Fabricators.TryGetValue(record.id, out FabricatorState fab))
        {
            fab.CancelAllTimers();
            Fabricators.Remove(record.id);
        }

        // 헐기는 작업장이 비어 있어야 걸린다(BaseBuilder). 짓기 취소는 레벨 0이라 개량이 없다 — 타이머만 거둔다.
        if (Workshops.TryGetValue(record.id, out WorkshopState shop))
        {
            shop.CancelAllTimers();
            Workshops.Remove(record.id);
        }

        // 받지 않은 것이 있으면 헐기 계획이 안 걸린다(BaseBuilder).
        Outputs.Remove(record.id);
        Miners.Remove(record.id);

        // 수리 중이면 헐기 계획이 안 걸린다(BaseBuilder). 그래도 남았으면 기체를 묶어 두지 않게 지금 끝낸다.
        if (Repairs.TryGetValue(record.id, out RepairJob repair)) CompleteRepair(repair);

        OnBuildingRemovedEvent?.Invoke(record);
    }

    private void CancelTimer(int id)
    {
        if (_timers.Remove(id, out TimerHandle handle)) WorldClock.Cancel(handle);
    }
}
