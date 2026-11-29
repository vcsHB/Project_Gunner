using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기지 씬의 건물 담당 — 놓기·업그레이드·헐기의 <b>확인과 지불</b>, 그리고 기록(<see cref="BaseState.Buildings"/>)을 씬 오브젝트로 세우기.
///
/// 시간은 상태가 잰다(<see cref="BaseState.BeginConstruction"/>) — 이 씬이 없어도(필드에 나가 있어도) 건설은 끝난다.
/// 여기는 <see cref="BaseState.OnBuildingChangedEvent"/>를 듣고 오브젝트를 고친다.
///
/// 순서 — 자원 블록 다음에 건물을 세운다(<see cref="DefaultExecutionOrder"/>). 블록은 시드로 늘 같은 칸이라 먼저 차지한다.
/// 비용은 놓는 사람의 창고(<see cref="PlayerProfile.Storage"/>)에서 낸다. 건물은 기지의 것이다.
/// </summary>
[DefaultExecutionOrder(100)]
public class BaseBuilder : MonoBehaviour
{
    public static BaseBuilder Current { get; private set; }

    [SerializeField] private BaseGrid _grid;

    [Tooltip("이 기지에 지을 수 있는 건물. 기록의 dataId로 여기서 찾는다.")]
    [SerializeField] private List<BuildingDataSO> _catalog = new();

    [SerializeField] private Transform _root;

    private readonly Dictionary<int, Building> _spawned = new();

    public IReadOnlyList<BuildingDataSO> Catalog => _catalog;
    public BuildGrid Grid => _grid != null ? _grid.Grid : null;

    private static BaseState State => BaseState.Current;

    private void Awake()
    {
        Current = this;
        if (_grid == null) _grid = GetComponentInParent<BaseGrid>();
        if (_grid == null) _grid = FindAnyObjectByType<BaseGrid>();
    }

    private void Start()
    {
        BaseState.OnBuildingChangedEvent += HandleChanged;
        BaseState.OnBuildingRemovedEvent += HandleRemoved;

        List<BuildingRecord> records = State.Buildings;
        for (int i = 0; i < records.Count; i++)
            Spawn(records[i]);
    }

    private void OnDestroy()
    {
        BaseState.OnBuildingChangedEvent -= HandleChanged;
        BaseState.OnBuildingRemovedEvent -= HandleRemoved;
        if (Current == this) Current = null;
    }

    public BuildingDataSO FindData(int dataId)
    {
        for (int i = 0; i < _catalog.Count; i++)
            if (_catalog[i] != null && _catalog[i].Id == dataId) return _catalog[i];

        return null;
    }

    public Building Find(BuildingRecord record) => record != null && _spawned.TryGetValue(record.id, out Building b) ? b : null;

    #region 확인

    public bool CanPlace(BuildingDataSO data, Vector2Int cell, out string reason)
    {
        reason = null;

        if (data == null || Grid == null) { reason = Localization.Get("ui.base.unavailable", "지을 수 없습니다"); return false; }
        if (!Grid.CanPlace(cell, data.Size)) { reason = Localization.Get("ui.base.blocked", "자리가 막혀 있습니다"); return false; }

        return true;
    }

    public static bool CanAfford(Inventory payer, BuildingDataSO.Level level)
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

    private static void Pay(Inventory payer, BuildingDataSO.Level level)
    {
        if (payer == null) return;

        for (int i = 0; i < level.cost.Count; i++)
        {
            ItemAmount c = level.cost[i];
            if (c.IsValid) payer.Remove(c.item.Id, c.count);
        }
    }

    #endregion

    #region 실행

    /// <summary>놓고 레벨 1을 짓기 시작한다. 실패하면 null과 까닭.</summary>
    public BuildingRecord Place(BuildingDataSO data, Vector2Int cell, Inventory payer, out string reason)
    {
        if (!CanPlace(data, cell, out reason)) return null;

        BuildingDataSO.Level first = data.GetLevel(1);
        if (!CanAfford(payer, first)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return null; }

        Pay(payer, first);

        BuildingRecord record = State.Add(data.Id, cell);
        Grid.Fill(cell, data.Size, record.id);
        Spawn(record);
        State.BeginConstruction(record, first.buildSeconds);

        return record;
    }

    /// <summary>다음 레벨을 짓기 시작한다.</summary>
    public bool Upgrade(BuildingRecord record, Inventory payer, out string reason)
    {
        reason = null;
        BuildingDataSO data = record != null ? FindData(record.dataId) : null;

        if (data == null || record.IsPending) { reason = Localization.Get("ui.base.busy", "짓는 중입니다"); return false; }

        BuildingDataSO.Level next = data.GetLevel(record.level + 1);
        if (next == null) { reason = Localization.Get("ui.base.maxlevel", "최고 레벨입니다"); return false; }
        if (!CanAfford(payer, next)) { reason = Localization.Get("ui.base.cost", "재료가 모자랍니다"); return false; }

        Pay(payer, next);
        State.BeginConstruction(record, next.buildSeconds);
        return true;
    }

    /// <summary>헌다. 되돌려 받는 것은 아직 없다.</summary>
    public void Demolish(BuildingRecord record) => State.Remove(record);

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

        // 불러온 기지 — 격자에 다시 적는다(놓을 때는 이미 적었다).
        if (Grid != null && Grid[record.cell] != record.id) Grid.Fill(record.cell, data.Size, record.id);

        Vector3 position = Grid != null ? (Vector3)Grid.FootprintCenter(record.cell, data.Size) : transform.position;
        Building building = Instantiate(data.Prefab, position, Quaternion.identity, _root != null ? _root : transform);
        building.name = $"Building_{data.name}_{record.id}";
        building.Bind(data, record);

        _spawned[record.id] = building;
    }

    private void HandleChanged(BuildingRecord record)
    {
        if (_spawned.TryGetValue(record.id, out Building building)) building.Refresh();
        else if (State.Find(record.id) != null) Spawn(record);
    }

    private void HandleRemoved(BuildingRecord record)
    {
        BuildingDataSO data = FindData(record.dataId);
        if (Grid != null && data != null) Grid.Clear(record.cell, data.Size, record.id);

        if (_spawned.Remove(record.id, out Building building) && building != null)
            Destroy(building.gameObject);
    }

    #endregion
}
