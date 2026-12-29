using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기지 씬의 건물 담당 — <b>건설 계획</b>(짓기·업그레이드·헐기)의 확인과 지불, 기록을 씬 오브젝트로 세우기, 건설 드론 배치.
///
/// 공사는 전부 계획으로 줄을 서고 <b>건설 드론</b>이 맡는다. 시간은 상태가 잰다(<see cref="BaseState"/>)
/// 이 씬이 없어도(필드에 나가 있어도) 공사는 끝난다. 여기는 <see cref="BaseState.OnBuildingChangedEvent"/>를 듣고 오브젝트·드론을 맞춘다.
///
/// | 계획 | 비용 | 취소하면 |
/// |---|---|---|
/// | 짓기(<see cref="PlanBuild"/>) | 계획할 때 레벨 1 비용 | 비용을 돌려받고 자리가 빈다 |
/// | 업그레이드(<see cref="PlanUpgrade"/>) | 계획할 때 다음 레벨 비용 | 비용을 돌려받는다 |
/// | 헐기(<see cref="PlanDemolish"/>) | 없음 | 그대로 남는다 |
///
/// 순서 — 자원 블록 다음에 건물을 세운다(<see cref="DefaultExecutionOrder"/>). 블록은 시드로 늘 같은 칸이라 먼저 차지한다.
/// 비용은 부르는 쪽이 건넨 지갑(<see cref="CostWallet"/> — 기지 창고 + 건 사람의 개인 창고)에서 낸다. 건물은 기지의 것이다.
/// </summary>
[DefaultExecutionOrder(100)]
public class BaseBuilder : MonoBehaviour
{
    public static BaseBuilder Current { get; private set; }

    [SerializeField] private BaseGrid _grid;

    [Tooltip("이 기지에 지을 수 있는 건물. 기록의 dataId로 여기서 찾는다.")]
    [SerializeField] private List<BuildingDataSO> _catalog = new();

    [SerializeField] private Transform _root;

    [System.Serializable]
    public class Preplaced
    {
        public BuildingDataSO data;

        [Tooltip("이 자리를 가운데로 하는 칸에 선다.")]
        public Transform at;
    }

    [Tooltip("기지가 처음 생길 때부터 서 있는 건물(조립기·센터타워). 다 지은 레벨 1로 적는다. 기록에 이미 있으면 다시 만들지 않는다. 플레이어마다 하나인 것은 이 플레이어 것으로.")]
    [SerializeField] private List<Preplaced> _preplaced = new();

    [Header("건설 드론")]
    [SerializeField] private ConstructionDrone _dronePrefab;

    [Tooltip("드론이 쉬는 곳. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _droneDock;

    private readonly Dictionary<int, Building> _spawned = new();
    private readonly List<ConstructionDrone> _drones = new();

    public IReadOnlyList<BuildingDataSO> Catalog => _catalog;
    public BuildGrid Grid => _grid != null ? _grid.Grid : null;
    public IReadOnlyList<ConstructionDrone> Drones => _drones;

    private static BaseState State => BaseState.Current;

    private void Awake()
    {
        Current = this;
        if (_grid == null) _grid = GetComponentInParent<BaseGrid>();
        if (_grid == null) _grid = FindAnyObjectByType<BaseGrid>();

        // 연구소가 다 부서지면 연구가 멈춘다 — 어느 건물이 연구소인지 상태에 알려 준다.
        for (int i = 0; i < _catalog.Count; i++)
            if (_catalog[i] != null && _catalog[i].Prefab != null && _catalog[i].Prefab.GetComponent<ResearchLab>() != null) BaseState.LabDataId = _catalog[i].Id;

        // Awake에서 — 주둔지 규칙(GarrisonZone.Start)이 기체가 없을 때 조립기를 찾는다. 그보다 먼저 서 있어야 한다.
        // 자원 블록(Start)보다도 먼저 칸을 잡는다 — 늘 같은 자리라 블록 배치는 시드대로 같게 나온다.
        PlacePreplaced();
    }

    private void PlacePreplaced()
    {
        for (int i = 0; i < _preplaced.Count; i++)
        {
            Preplaced entry = _preplaced[i];
            if (entry == null || entry.data == null || entry.at == null || Grid == null) continue;

            // 플레이어마다 하나인 것은 이 플레이어 것을 찾는다. 자리 정하기(여럿일 때)는 멀티 — 지금은 놓인 자리 하나.
            int owner = entry.data.PerPlayer ? LocalOwnerId : 0;

            BuildingRecord record = null;
            for (int r = 0; r < State.Buildings.Count && record == null; r++)
                if (State.Buildings[r].dataId == entry.data.Id && State.Buildings[r].ownerId == owner) record = State.Buildings[r];

            if (record == null && BaseAuthority.IsMirror) continue; // 비춤 — 호스트 기록에 있는 것만
            record ??= State.AddBuilt(entry.data.Id, Grid.FootprintAt(entry.at.position, entry.data.Size), 1, MaxHealthOf(entry.data, 1), owner, DronesOf(entry.data, 1), entry.data.Size);
            record.drones = DronesOf(entry.data, record.level); // 밸런스 조정이 이미 선 건물에도 닿게
            Spawn(record);
        }
    }

    private void Start()
    {
        BaseState.OnBuildingChangedEvent += HandleChanged;
        BaseState.OnBuildingRemovedEvent += HandleRemoved;

        List<BuildingRecord> records = State.Buildings;
        for (int i = 0; i < records.Count; i++)
            Spawn(records[i]);

        SyncDrones(snap: true);
    }

    private void OnDestroy()
    {
        BaseState.OnBuildingChangedEvent -= HandleChanged;
        BaseState.OnBuildingRemovedEvent -= HandleRemoved;
        if (Current == this) Current = null;
    }

    // 드론 수는 치트·업그레이드로 바뀐다 — 이벤트가 따로 없어 수만 본다.
    private void Update()
    {
        if (_dronePrefab != null && _drones.Count != State.Drones.Count) SyncDrones(snap: false);

        if (Time.time < _nextRepair) return;
        _nextRepair = Time.time + RepairInterval;
        if (!RaidDirector.IsUnderAttack && BaseAuthority.CanSimulate) PlanRepairs();
    }

    #region 고치기

    private const float RepairInterval = 1f;

    // 공사 시간이 없는 건물(처음부터 서 있는 센터타워·조립기 Lv1)을 통째로 고치는 시간.
    private const float DefaultRepairSeconds = 60f;

    private float _nextRepair;
    private readonly HashSet<int> _repairStalled = new();
    private readonly List<ItemStack> _repairCost = new();

    /// <summary>재료가 모자라 고치기를 건너뛰고 있는가(표시용).</summary>
    public bool IsRepairStalled(int buildingId) => _repairStalled.Contains(buildingId);

    // 깎인 건물마다 고치기 공사를 건다 — 드론이 차례로. 재료는 걸 때 기지 창고에서 낸다. 모자라면 건너뛰고 다음에 다시 본다.
    private void PlanRepairs()
    {
        _repairStalled.Clear();

        for (int i = 0; i < State.Buildings.Count; i++)
        {
            BuildingRecord record = State.Buildings[i];
            if (!record.IsDamaged || record.HasJob) continue;

            BuildingDataSO data = FindData(record.dataId);
            if (data == null) continue;

            RepairCostOf(data, record, _repairCost);

            bool enough = true;
            for (int c = 0; c < _repairCost.Count; c++)
                if (!State.Storage.Has(_repairCost[c].itemId, _repairCost[c].count)) enough = false;

            if (!enough) { _repairStalled.Add(record.id); continue; }

            for (int c = 0; c < _repairCost.Count; c++) State.Storage.Remove(_repairCost[c].itemId, _repairCost[c].count);
            record.repairPaid.Clear();
            record.repairPaid.AddRange(_repairCost);

            BuildingDataSO.Level level = data.GetLevel(record.level);
            long full = WorldClock.SecondsToMs(level != null && level.buildSeconds > 0f ? level.buildSeconds : DefaultRepairSeconds);
            State.Plan(record, BuildJobType.Repair, full * (record.maxHealth - record.health) / record.maxHealth);
        }
    }

    /// <summary>폐허에서 되살린 건물의 고치는 값 = 보통 값의 이 천분율(올림).</summary>
    public const int RuinRepairPermille = 250;

    /// <summary>고치는 값 = 그 레벨까지 든 건설비 × 잃은 비율(올림), 폐허면 × <see cref="RuinRepairPermille"/>‰. 기지 물자만 — 특수 부품은 다시 내지 않는다.</summary>
    public static void RepairCostOf(BuildingDataSO data, BuildingRecord record, List<ItemStack> into)
    {
        into.Clear();
        int lost = record.maxHealth - record.health;
        if (lost <= 0) return;

        for (int l = 1; l <= record.level; l++)
        {
            BuildingDataSO.Level level = data.GetLevel(l);
            if (level == null) continue;

            for (int c = 0; c < level.cost.Count; c++)
            {
                ItemAmount cost = level.cost[c];
                if (!cost.IsValid || !cost.item.IsBaseStock) continue;

                int at = into.FindIndex(s => s.itemId == cost.item.Id);
                if (at < 0) into.Add(new ItemStack(cost.item.Id, cost.count));
                else into[at] = new ItemStack(cost.item.Id, into[at].count + cost.count);
            }
        }

        long denom = (long)record.maxHealth * (record.ruin ? 1000 : 1);
        long mul = record.ruin ? RuinRepairPermille : 1;
        for (int i = 0; i < into.Count; i++)
            into[i] = new ItemStack(into[i].itemId, (int)(((long)into[i].count * lost * mul + denom - 1) / denom));
    }

    /// <summary>
    /// 폐허 하나를 부서진 건물로 되살린다(재확보) — 그 칸 그대로, 막혀 있으면 버린다. 드론이 고치기를 건다(<see cref="RuinRepairPermille"/>).
    /// </summary>
    public bool RestoreRuin(RuinPiece piece)
    {
        BuildingDataSO data = piece != null ? FindData(piece.dataId) : null;
        if (data == null || Grid == null || IsTower(data)) return false;
        if (!Grid.CanPlace(piece.cell, data.Size, BuildGrid.Empty, data.OverReserved)) return false;

        int level = Mathf.Clamp(piece.level, 1, Mathf.Max(1, data.MaxLevel));
        BuildingRecord record = State.AddBuilt(data.Id, piece.cell, level, MaxHealthOf(data, level), data.PerPlayer ? LocalOwnerId : 0, DronesOf(data, level), data.Size);
        record.dir = piece.dir;
        record.ruin = true;
        PrepareState(data, record);
        Spawn(record);
        State.SetBuildingHealth(record, 0);
        return true;
    }

    #endregion

    /// <summary>이 기기 플레이어의 번호. 조종권이 아직 없으면(씬의 Awake 순서) 1인 플레이 번호.</summary>
    public static int LocalOwnerId => PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Id : PlayerProfile.LocalId;

    /// <summary>그 레벨의 최대 내구도. 레벨 값이 없으면 1.</summary>
    public static int DronesOf(BuildingDataSO data, int level)
    {
        BuildingDataSO.Level l = data != null ? data.GetLevel(level) : null;
        return l != null ? l.drones : 0;
    }

    /// <summary>터의 타워(드론 거점 — 센터타워·거점 핵심). 건설 창에서 짓지 않는다 — 주둔지는 처음부터, 확보 지역은 확보 퀘스트가 세운다.</summary>
    public static bool IsTower(BuildingDataSO data) => DronesOf(data, 1) > 0;

    public static int MaxHealthOf(BuildingDataSO data, int level)
    {
        BuildingDataSO.Level value = data != null ? data.GetLevel(level) : null;
        return value != null ? Mathf.Max(1, value.maxHealth) : 1;
    }

    public BuildingDataSO FindData(int dataId)
    {
        for (int i = 0; i < _catalog.Count; i++)
            if (_catalog[i] != null && _catalog[i].Id == dataId) return _catalog[i];

        return null;
    }

    public Building Find(BuildingRecord record) => record != null && _spawned.TryGetValue(record.id, out Building b) ? b : null;

    /// <summary>그 칸의 건물(없으면 null).</summary>
    public BuildingRecord RecordAt(Vector2Int cell)
    {
        int owner = Grid != null ? Grid[cell] : 0;
        return owner > 0 ? State.Find(owner) : null;
    }

    #region 확인

    public bool CanPlace(BuildingDataSO data, Vector2Int cell, out string reason)
    {
        reason = null;

        if (data == null || Grid == null) { reason = Localization.Get("ui.base.unavailable", "지을 수 없습니다"); return false; }
        if (!MeetsRequirement(data, out reason)) return false;
        if (!Grid.CanPlace(cell, data.Size, BuildGrid.Empty, data.OverReserved)) { reason = Localization.Get("ui.base.blocked", "자리가 막혀 있습니다"); return false; }

        // 자동 채굴기 — 남은 블록이 하나라도 변에 닿아야.
        if (MinerOf(data) != null && AutoMiner.FindTargets(Grid, cell, data.Size, null, onlyWithOre: true) == 0)
        {
            reason = Localization.Get("ui.base.needOre", "자원 블록 옆에 지어야 합니다");
            return false;
        }

        return true;
    }

    /// <summary>그 건물이 자동 채굴기면 프리팹의 채굴기 컴포넌트(설정을 읽는다). 아니면 null.</summary>
    private static AutoMiner MinerOf(BuildingDataSO data) =>
        data != null && data.Prefab != null && data.Prefab.TryGetComponent(out AutoMiner miner) ? miner : null;

    // 기능별로 기지 상태에 먼저 적어 둘 것 — 계획할 때 씬에서만 알 수 있는 값(채굴기의 블록).
    private void PrepareState(BuildingDataSO data, BuildingRecord record)
    {
        AutoMiner miner = MinerOf(data);
        if (miner != null) miner.Prepare(State, record, Grid, data.Size);
    }

    /// <summary>
    /// [시작 구성] 다 지은 건물을 바로 세운다 — 비용·드론·조건 없이. 하나만인 건물(조립기·센터타워)이 이미 있으면 레벨만 올린다.
    /// 자리가 막혀 있으면 둘레로 비켜 찾는다. <see cref="GarrisonBootstrap"/>이 쓴다.
    /// </summary>
    public bool AddBuilt(BuildingDataSO data, Vector2 position, int level, out string reason)
    {
        reason = null;
        if (data == null || Grid == null) { reason = "격자 없음"; return false; }

        level = Mathf.Clamp(level, 1, Mathf.Max(1, data.MaxLevel));

        int owner = data.PerPlayer ? LocalOwnerId : 0;

        if (data.Unique || data.PerPlayer)
        {
            for (int i = 0; i < State.Buildings.Count; i++)
            {
                BuildingRecord existing = State.Buildings[i];
                if (existing.dataId != data.Id || existing.ownerId != owner) continue;

                existing.level = Mathf.Max(existing.level, level);
                existing.maxHealth = MaxHealthOf(data, existing.level);
                existing.drones = DronesOf(data, existing.level);
                existing.health = existing.maxHealth;
                if (_spawned.TryGetValue(existing.id, out Building b)) b.Refresh();
                return true;
            }
        }

        Vector2Int origin = Grid.FootprintAt(position, data.Size);
        for (int ring = 0; ring < 16; ring++)
        for (int dx = -ring; dx <= ring; dx++)
        for (int dy = -ring; dy <= ring; dy++)
        {
            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;

            Vector2Int cell = origin + new Vector2Int(dx, dy);
            if (!Grid.CanPlace(cell, data.Size, BuildGrid.Empty, data.OverReserved)) continue;

            BuildingRecord record = State.AddBuilt(data.Id, cell, level, MaxHealthOf(data, level), owner, DronesOf(data, level), data.Size);
            PrepareState(data, record);
            Spawn(record);
            return true;
        }

        reason = Localization.Get("ui.base.blocked", "자리가 막혀 있습니다");
        return false;
    }

    /// <summary>자리와 무관한 조건 — 하나만 지을 수 있는 건물, 먼저 있어야 하는 건물. 건설 창이 줄을 잠글 때도 쓴다.</summary>
    public bool MeetsRequirement(BuildingDataSO data, out string reason)
    {
        reason = null;
        if (data == null) return false;

        if (data.Unique && State.Has(data.Id)) { reason = Localization.Get("ui.base.unique", "이미 있습니다"); return false; }
        if (IsTower(data)) { reason = Localization.Get("ui.base.tower", "터마다 하나 — 직접 짓지 않습니다"); return false; }

        // 플레이어마다 하나 — 처음부터 서 있다. 다시 짓기·옮기기는 멀티에서 자리 정하기와 같이.
        if (data.PerPlayer) { reason = Localization.Get("ui.base.perPlayer", "플레이어마다 하나 — 이미 있습니다"); return false; }

        if (TechEffects.IsLocked(data, 1, out TechNodeSO tech)) { reason = TechEffects.NeedText(tech); return false; }

        if (data.Requires != null && State.HighestLevel(data.Requires.Id) < data.RequiresLevel)
        {
            reason = string.Format(Localization.Get("ui.base.requires", "{0} Lv{1} 필요"), data.Requires.DisplayName, data.RequiresLevel);
            return false;
        }

        return true;
    }

    public static bool CanAfford(CostWallet payer, BuildingDataSO.Level level)
    {
        if (level == null) return false;
        if (payer == null) return level.cost.Count == 0;

        for (int i = 0; i < level.cost.Count; i++)
        {
            ItemAmount c = level.cost[i];
            if (c.IsValid && !payer.Has(c.item.Id, c.count)) return false;
        }

        return true;
    }

    private static void Pay(CostWallet payer, BuildingDataSO.Level level)
    {
        if (payer == null || level == null) return;

        for (int i = 0; i < level.cost.Count; i++)
        {
            ItemAmount c = level.cost[i];
            if (c.IsValid) payer.Remove(c.item.Id, c.count);
        }
    }

    // 창고가 차면 센터타워 출고함으로(CostWallet.Refund). 타워도 없으면 그 자리에 떨어뜨린다 — 그냥 사라지면 안 된다.
    private void Refund(CostWallet payer, BuildingDataSO.Level level, Vector3 at)
    {
        if (level == null) return;

        for (int i = 0; i < level.cost.Count; i++)
        {
            ItemAmount c = level.cost[i];
            if (!c.IsValid) continue;

            ItemStack left = payer != null ? payer.Refund(c.item.Id, c.count) : new ItemStack(c.item.Id, c.count);
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, at);
        }
    }

    #endregion

    #region 계획

    /// <summary>짓기 계획. 자리를 잡고 레벨 1 비용을 낸다. 실패하면 null과 까닭.</summary>
    public BuildingRecord PlanBuild(BuildingDataSO data, Vector2Int cell, CostWallet payer, out string reason, int dir = 0)
    {
        if (!CanPlace(data, cell, out reason)) return null;

        BuildingDataSO.Level first = data.GetLevel(1);
        if (!CanAfford(payer, first)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return null; }

        Pay(payer, first);

        // 칸은 계획 이벤트에서 Spawn이 채운다. 프리팹이 없어 Spawn이 건너뛰어도 자리는 잡히게 한 번 더.
        BuildingRecord record = State.PlanBuild(data.Id, cell, WorldClock.SecondsToMs(first.buildSeconds), first.maxHealth, data.Rotatable ? dir : 0, first.drones, data.Size);
        Grid.Fill(cell, data.Size, record.id);
        PrepareState(data, record);

        return record;
    }

    public bool PlanUpgrade(BuildingRecord record, CostWallet payer, out string reason)
    {
        reason = null;
        BuildingDataSO data = record != null ? FindData(record.dataId) : null;

        if (record != null && record.IsBroken) { reason = Localization.Get("ui.base.broken", "부서졌습니다 — 고쳐야 합니다"); return false; }
        if (record != null) State.CancelBuildingRepair(record); // 낸 재료는 돌아온다. 끝난 뒤 다시 고친다
        if (data == null || record.HasJob || !record.IsOperational) { reason = Localization.Get("ui.base.busy", "공사 중입니다"); return false; }

        BuildingDataSO.Level next = data.GetLevel(record.level + 1);
        if (next == null) { reason = Localization.Get("ui.base.maxlevel", "최고 레벨입니다"); return false; }
        if (TechEffects.IsLocked(data, record.level + 1, out TechNodeSO tech)) { reason = TechEffects.NeedText(tech); return false; }
        if (!CanAfford(payer, next)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return false; }

        Pay(payer, next);
        return State.Plan(record, BuildJobType.Upgrade, WorldClock.SecondsToMs(next.buildSeconds), next.maxHealth, next.drones);
    }

    public bool PlanDemolish(BuildingRecord record, out string reason)
    {
        reason = null;
        BuildingDataSO data = record != null ? FindData(record.dataId) : null;

        if (record != null) State.CancelBuildingRepair(record);
        if (data == null || record.HasJob) { reason = Localization.Get("ui.base.busy", "공사 중입니다"); return false; }
        if (!data.Removable) { reason = Localization.Get("ui.base.notRemovable", "철거할 수 없는 건물입니다"); return false; }

        // 채굴기 — 지금까지 캔 것을 먼저 출고함에 넣고 본다(헐기가 걸리면 멈춘다).
        State.SettleMiner(record.id);

        FabricatorState fab = State.FindFabricator(record.id);
        WorkshopState shop = State.FindWorkshop(record.id);
        if ((fab != null && !fab.IsEmpty) || (shop != null && !shop.IsEmpty) || State.HasOutput(record.id)) { reason = Localization.Get("ui.base.fabNotEmpty", "제작 중이거나 받지 않은 물건이 있습니다"); return false; }
        if (State.FindRepair(record.id) != null) { reason = Localization.Get("ui.base.repairing", "수리 중입니다"); return false; }

        // 연구소 — 연 단계는 남지만, 진행 중인 연구가 자리를 잃는다.
        if (data.Prefab != null && data.Prefab.GetComponent<ResearchLab>() != null && State.Research.Jobs.Count > 0)
        { reason = Localization.Get("ui.base.researching", "연구 중입니다"); return false; }

        return State.Plan(record, BuildJobType.Demolish, WorldClock.SecondsToMs(data.DemolishSeconds));
    }

    /// <summary>돌린다(돌릴 수 있는 건물만 — 벨트). 공짜, 공사 없이 바로. 헐리는 중이면 안 된다.</summary>
    public bool SetDirection(BuildingRecord record, int dir)
    {
        BuildingDataSO data = record != null ? FindData(record.dataId) : null;
        if (data == null || !data.Rotatable || record.job == BuildJobType.Demolish) return false;

        dir &= 3;
        if (record.dir == dir) return true;

        record.dir = dir;
        if (_spawned.TryGetValue(record.id, out Building building)) building.transform.rotation = RotationOf(record);
        OnDirectionChangedEvent?.Invoke(record);
        return true;
    }

    /// <summary>건물이 돌았다(벨트 줄을 다시 찾는다).</summary>
    public event System.Action<BuildingRecord> OnDirectionChangedEvent;

    private static Quaternion RotationOf(BuildingRecord record) => Quaternion.Euler(0f, 0f, -90f * (record.dir & 3));

    /// <summary>계획을 거둔다. 낸 비용은 돌려준다(헐기는 낸 게 없다).</summary>
    public bool CancelPlan(BuildingRecord record, CostWallet payer)
    {
        if (record == null || !record.HasJob || record.job == BuildJobType.Repair) return false; // 고치기는 저절로 걸린다 — 거둬도 다시 걸린다

        BuildingDataSO data = FindData(record.dataId);
        BuildingDataSO.Level paid = record.job switch
        {
            BuildJobType.Build => data != null ? data.GetLevel(1) : null,
            BuildJobType.Upgrade => data != null ? data.GetLevel(record.level + 1) : null,
            _ => null,
        };

        Vector3 at = Grid != null && data != null ? (Vector3)Grid.FootprintCenter(record.cell, data.Size) : transform.position;
        if (!State.CancelPlan(record)) return false;

        Refund(payer, paid, at);
        return true;
    }

    #endregion

    #region 표현

    private void Spawn(BuildingRecord record)
    {
        if (_spawned.ContainsKey(record.id)) return;

        BuildingDataSO data = FindData(record.dataId);
        if (data == null || data.Prefab == null)
        {
            Debug.LogWarning($"[BaseBuilder] 건물 데이터를 찾지 못했다: {record.dataId}", this);
            return;
        }

        record.size = data.Size;

        // 불러온 기지 — 격자에 다시 적는다(계획할 때는 이미 적었다).
        if (Grid != null && Grid[record.cell] != record.id) Grid.Fill(record.cell, data.Size, record.id);

        Vector3 position = Grid != null ? (Vector3)Grid.FootprintCenter(record.cell, data.Size) : transform.position;
        Building building = Instantiate(data.Prefab, position, data.Rotatable ? RotationOf(record) : Quaternion.identity, _root != null ? _root : transform);
        building.name = $"Building_{data.name}_{record.id}";
        building.Bind(data, record);

        _spawned[record.id] = building;
    }

    private void HandleChanged(BuildingRecord record)
    {
        if (_spawned.TryGetValue(record.id, out Building building)) building.Refresh();
        else if (State.Find(record.id) != null) Spawn(record);

        SyncDrones(snap: false);
    }

    private void HandleRemoved(BuildingRecord record)
    {
        BuildingDataSO data = FindData(record.dataId);
        if (Grid != null && data != null) Grid.Clear(record.cell, data.Size, record.id);

        if (_spawned.Remove(record.id, out Building building) && building != null)
        {
            Destroy(building.gameObject);
        }

        SyncDrones(snap: false);
    }

    /// <summary>상태의 드론(<see cref="BaseState.Drones"/>)마다 그림 하나. 그림은 상태를 따라 그린다.</summary>
    private void SyncDrones(bool snap)
    {
        if (_dronePrefab == null) return;

        int want = State.Drones.Count;
        Transform dock = _droneDock != null ? _droneDock : transform;

        while (_drones.Count < want)
        {
            ConstructionDrone drone = Instantiate(_dronePrefab, dock.position, Quaternion.identity, _root != null ? _root : transform);
            drone.name = $"ConstructionDrone_{_drones.Count}";
            drone.Setup(this, _drones.Count, _drones.Count * 2.399f); // 황금각 — 서로 겹치지 않게
            _drones.Add(drone);
        }

        while (_drones.Count > want)
        {
            ConstructionDrone last = _drones[^1];
            _drones.RemoveAt(_drones.Count - 1);
            if (last != null) Destroy(last.gameObject);
        }

        if (snap)
            for (int i = 0; i < _drones.Count; i++) _drones[i].Snap();
    }

    /// <summary>반 칸 단위 정수 → 월드.</summary>
    public Vector3 HalfCellToWorld(int x, int y) => Grid != null ? (Vector3)(Grid.Origin + new Vector2(x, y) * (Grid.CellSize * 0.5f)) : transform.position;

    public Building FindSpawned(int id) => _spawned.TryGetValue(id, out Building b) ? b : null;

    #endregion
}
