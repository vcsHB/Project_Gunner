using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 자원 블록을 흩어 놓는다. 씬에 하나(필드·주둔지 각각).
///
/// <b>시드</b>로 정한다 — 같은 시드면 같은 자리, 같은 양. 개수는 시드에 따라 조금씩 다르고(<see cref="_countVariance"/>),
/// <b>종류별 비율은 무게(<see cref="Entry.weight"/>)로 일정</b>하다.
///
/// | | 시드 | 캔 상태 |
/// |---|---|---|
/// | 주둔지(<see cref="_persistInBase"/>) | 기지 시드(<see cref="BaseState.Seed"/>) — 늘 같은 배치 | 기지 상태에 남는다 — 다시 와도 캔 블록은 잔해 |
/// | 필드 | 그 판의 월드 시드(<see cref="GameRandom.World"/>) — 판마다 다름 | 판과 함께 사라진다 |
///
/// 격자(<see cref="_grid"/>)가 있으면 칸에 맞춰 놓고 칸을 차지한다(<see cref="BuildGrid.NodeOccupant"/>) — 건물이 블록 위에 못 선다.
/// 잔해도 칸을 계속 차지한다. 격자는 블록이 건물보다 먼저 차지해야 같은 시드에서 같은 칸이 나온다(<see cref="BaseBuilder"/>가 뒤에 돈다).
///
/// <b>맵이 있는 필드</b>(<see cref="FieldMap"/>)에서는 흩지 않는다 — 맵에 찍은 자리(<see cref="MapDataSO.Ores"/>)에만, 양은 <see cref="_mapAmount"/>(분자/분모)배 — 주둔지는 1배. 새 판이면 다시 놓는다.
/// <b>확보한 지역</b>(<see cref="SceneFlow.IsInCapturedRegion"/>)이면 주둔지처럼 — 양은 터 시드(<see cref="BaseState.SiteSeed"/>), 캔 양은 터(<see cref="SiteState.Nodes"/>)에 남고,
/// 기지 격자에 1칸씩 차지하고(<see cref="BuildGrid.NodeOccupant"/>, 순번 = 맵 광석 순번), 자동 채굴기가 찾게 <see cref="Base"/>가 된다. 판 도중 확보는 <see cref="BindSite"/>.
/// <b>주둔지 고정 맵</b>(<see cref="GarrisonMap"/>, U-7)이 있으면 주둔지도 흩지 않고 맵 광석 자리 — 확보 지역과 같은 규칙(양 = 기지 시드, 남은 양 = 주둔지 터).
/// 흩어 놓기(<see cref="Generate"/>)는 맵이 없을 때만(옛 50×36 주둔지) — 코드는 남겨 둔다.
/// </summary>
public class ResourceFieldGenerator : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public MaterialDataSO ore;

        [Tooltip("비율. 무게의 합에 대한 몫만큼 블록이 생긴다.")]
        [Min(0f)] public float weight = 1f;

        [Tooltip("블록 하나에 든 개수 범위.")]
        public Vector2Int amount = new(4, 8);

        [Tooltip("하나를 캐는 데 드는 양. 도구의 초당 캐는 양으로 나눈 만큼 걸린다.")]
        [Min(0.01f)] public float hardness = 1f;

        public Color color = Color.white;
    }

    [SerializeField] private ResourceNode _prefab;
    [SerializeField] private List<Entry> _entries = new();

    [Header("개수")]
    [SerializeField, Min(0)] private int _baseCount = 20;

    [Tooltip("시드에 따라 ±이만큼 달라진다.")]
    [SerializeField, Min(0)] private int _countVariance = 4;

    [Header("자리")]
    [Tooltip("흩어 놓을 영역(이 오브젝트 기준, 가로·세로).")]
    [SerializeField] private Vector2 _area = new(40f, 30f);

    [SerializeField, Min(0.5f)] private float _minSpacing = 2f;

    [Tooltip("이 둘레는 비워 둔다(건물·출격구·도착 지점).")]
    [SerializeField] private List<Transform> _keepClear = new();

    [SerializeField, Min(0f)] private float _keepClearRadius = 4f;

    [Header("격자")]
    [Tooltip("있으면 칸에 맞춰 놓고 칸을 차지한다. 기지 씬.")]
    [SerializeField] private BaseGrid _grid;

    [Tooltip("블록 하나가 차지하는 칸(한 변).")]
    [SerializeField, Range(1, 4)] private int _nodeCells = 2;

    [Tooltip("격자가 있을 때 블록 그림이 차지한 칸을 채우는 비율 — 칸 경계가 보이게 조금 작게.")]
    [SerializeField, Range(0.5f, 1f)] private float _nodeFill = 0.92f;

    [Header("저장")]
    [Tooltip("주둔지 — 기지 시드를 쓰고, 캔 상태를 기지 상태에 남긴다.")]
    [FormerlySerializedAs("_persistInProfile")]
    [SerializeField] private bool _persistInBase;

    [Header("맵 (필드)")]
    [Tooltip("맵에 찍은 자리의 블록에 드는 양의 배율 = x/y(정수, 반올림·최소 1). 필드의 주인공은 특수 부품이라 적게. 필드·확보 지역만 — 주둔지(_persistInBase)는 1배.")]
    [SerializeField] private Vector2Int _mapAmount = new(1, 3);

    private readonly List<ResourceNode> _nodes = new();
    private readonly Dictionary<int, ResourceNode> _byIndex = new();

    public IReadOnlyList<ResourceNode> Nodes => _nodes;

    /// <summary>주둔지(<see cref="_persistInBase"/>)의 블록 배치. 자동 채굴기가 옆 블록을 찾을 때. 없으면 null.</summary>
    public static ResourceFieldGenerator Base { get; private set; }

    /// <summary>필드의 블록 배치(지도). 없으면 null.</summary>
    public static ResourceFieldGenerator Field { get; private set; }

    private FieldMap _map;       // 필드 — 새 판마다 다시 놓는다
    private MapDataSO _mapData;  // 광석 자리를 읽을 맵(필드·주둔지 고정 맵). 없으면 흩어 놓기
    private MapGrid _mapGrid;
    private bool _siteBound; // 확보 지역 — 기지 상태 이벤트를 받는 중

    /// <summary>생성 순번의 블록(<see cref="BuildGrid.NodeOccupant"/>의 순번).</summary>
    public bool TryGetNode(int index, out ResourceNode node) => _byIndex.TryGetValue(index, out node);

    /// <summary>순번 → 블록 전부(협동 맞춤).</summary>
    public IReadOnlyDictionary<int, ResourceNode> ByIndex => _byIndex;

    /// <summary>그 블록의 순번. 없으면 -1.</summary>
    public int IndexOf(ResourceNode node)
    {
        foreach (KeyValuePair<int, ResourceNode> kv in _byIndex)
            if (kv.Value == node) return kv.Key;
        return -1;
    }

    private void Awake()
    {
        if (_persistInBase) Base = this;
        else Field = this;
    }

    // 필드는 기체가 씬에 들어올 때(sceneLoaded) 월드 시드를 다시 정한다. Start는 그 뒤라 그 판의 시드를 쓴다.
    private void Start()
    {
        _map = _persistInBase ? null : FieldMap.Current;
        if (_map != null)
        {
            _map.OnLoadedEvent += PlaceFromMap;
            PlaceFromMap();
            return;
        }

        GarrisonMap garrison = _persistInBase ? GarrisonMap.Current : null;
        if (garrison != null && garrison.Grid != null)
        {
            _mapData = garrison.Data;
            _mapGrid = garrison.Grid;
            PlaceFromMap();
            return;
        }

        Generate();
        if (_persistInBase) BaseState.OnNodeChangedEvent += HandleNodeChanged;
    }

    private void OnDestroy()
    {
        BaseState.OnNodeChangedEvent -= HandleNodeChanged;
        if (_map != null) _map.OnLoadedEvent -= PlaceFromMap;
        if (Base == this) Base = null;
        if (Field == this) Field = null;
    }

    // 자동 채굴기가 캤다 — 씬의 블록을 따라 줄인다.
    private void HandleNodeChanged(int index, int remaining)
    {
        if (_byIndex.TryGetValue(index, out ResourceNode node) && node != null) node.SetRemaining(remaining);
    }

    private void PlaceFromMap()
    {
        for (int i = 0; i < _nodes.Count; i++)
            if (_nodes[i] != null) Destroy(_nodes[i].gameObject);
        _nodes.Clear();
        _byIndex.Clear();
        if (_map != null)
        {
            _mapData = _map.Data;
            _mapGrid = _map.Grid;
        }
        if (_prefab == null || _mapData == null || _mapGrid == null) return;

        // 확보 지역·주둔지 — 양은 터 시드로 늘 같게, 남은 양은 터에서.
        bool site = _persistInBase || SceneFlow.IsInCapturedRegion;
        BaseState state = site ? BaseState.Current : null;
        SeededRandomSource siteRandom = site ? new SeededRandomSource(state.SiteSeed(state.ActiveSiteId)) : null;

        for (int i = 0; i < _mapData.Ores.Count; i++)
        {
            MapDataSO.OreSpot spot = _mapData.Ores[i];
            Entry entry = _entries.Find(e => e.ore == spot.ore);
            if (spot.ore == null || entry == null)
            {
                Debug.LogWarning($"[ResourceFieldGenerator] 광석 자리 {spot.cell} — 종류 목록에 없는 광석입니다.", this);
                continue;
            }

            int min = Mathf.Min(entry.amount.x, entry.amount.y), max = Mathf.Max(entry.amount.x, entry.amount.y) + 1;
            int rolled = siteRandom != null ? siteRandom.Range(min, max) : GameRandom.World.Range(min, max);
            int amount = _persistInBase || _mapAmount.y <= 0 ? rolled : Mathf.Max(1, (rolled * _mapAmount.x + _mapAmount.y / 2) / _mapAmount.y); // 반올림 정수 나눗셈
            int remaining = amount;
            if (state != null && state.Nodes.TryGetValue(i, out int saved)) remaining = saved;

            ResourceNode node = Instantiate(_prefab, _mapGrid.CellCenter(spot.cell), Quaternion.identity, transform);
            node.name = $"Node_{entry.ore.EditorName}_{i}";
            node.Setup(entry.ore, Mathf.Max(amount, remaining), remaining, entry.hardness, entry.color);
            _nodes.Add(node);
            _byIndex[i] = node;
        }

        if (site) BindNodes();
    }

    /// <summary>
    /// 확보 지역 — 놓인 맵 광석을 기지 쪽으로: 격자 칸을 잡고, 남은 양을 터에 적고 따라 적고, 자동 채굴기가 찾게 <see cref="Base"/>가 된다.
    /// 판 도중 확보(<see cref="FieldSiteHost.Enable"/>)면 그때 양(월드 시드)을 그대로 터에 적는다.
    /// </summary>
    public void BindSite()
    {
        if (_persistInBase || !SceneFlow.IsInCapturedRegion) return;

        BindNodes();
    }

    // 맵 광석을 기지 쪽으로(확보 지역·주둔지 고정 맵) — BindSite 설명.
    private void BindNodes()
    {
        BaseState state = BaseState.Current;
        SiteState site = state.ActiveSite; // 터를 바꾼 뒤(떠날 때) 남은 양이 주둔지로 새지 않게 이 터에 묶는다
        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        Base = this;
        if (!_siteBound)
        {
            _siteBound = true;
            BaseState.OnNodeChangedEvent += HandleNodeChanged;
        }

        foreach (KeyValuePair<int, ResourceNode> kv in _byIndex)
        {
            if (kv.Value == null) continue;

            int key = kv.Key;
            if (grid != null && key < _mapData.Ores.Count) grid.Fill(_mapData.Ores[key].cell, 1, BuildGrid.NodeOccupant(key));
            site.Nodes[key] = kv.Value.Remaining;
            kv.Value.OnRemainingChangedEvent += left => site.Nodes[key] = left;
        }
    }

    private void Generate()
    {
        if (_prefab == null || _entries.Count == 0) return;

        BaseState state = _persistInBase ? BaseState.Current : null;
        bool persist = state != null;
        BuildGrid grid = _grid != null ? _grid.Grid : null;

        int seed = persist ? state.Seed : GameRandom.World.Range(int.MinValue, int.MaxValue);
        SeededRandomSource random = new(seed);

        int total = Mathf.Max(0, _baseCount + random.Range(-_countVariance, _countVariance + 1));
        int[] counts = Distribute(total);

        int index = 0;
        for (int e = 0; e < _entries.Count; e++)
        {
            Entry entry = _entries[e];
            if (entry.ore == null) continue;

            for (int k = 0; k < counts[e]; k++, index++)
            {
                Vector2 position;
                if (grid != null)
                {
                    if (!TryPickCell(grid, random, out Vector2Int cell)) continue;

                    grid.Fill(cell, _nodeCells, BuildGrid.NodeOccupant(index));
                    position = grid.FootprintCenter(cell, _nodeCells);
                }
                else if (!TryPickPosition(random, out position)) continue;

                int amount = random.Range(Mathf.Min(entry.amount.x, entry.amount.y), Mathf.Max(entry.amount.x, entry.amount.y) + 1);
                int remaining = amount;

                if (persist && state.Nodes.TryGetValue(index, out int saved))
                    remaining = saved;

                ResourceNode node = Instantiate(_prefab, position, Quaternion.identity, transform);

                // 격자 위에서는 차지한 칸(_nodeCells × _nodeCells)에 맞춘다 — 그림이 칸 밖으로 나가 보이지 않게.
                if (grid != null) node.transform.localScale = Vector3.one * (_nodeCells * grid.CellSize * _nodeFill);
                node.name = $"Node_{entry.ore.EditorName}_{index}";
                node.Setup(entry.ore, amount, remaining, entry.hardness, entry.color);
                _nodes.Add(node);
                _byIndex[index] = node;

                if (persist)
                {
                    int key = index;
                    node.OnRemainingChangedEvent += left => state.Nodes[key] = left;
                }
            }
        }
    }

    /// <summary>개수를 무게대로 나눈다. 큰 나머지부터 하나씩 더 준다 — 합이 정확히 맞고 비율이 일정하다.</summary>
    private int[] Distribute(int total)
    {
        int[] counts = new int[_entries.Count];
        float sum = 0f;

        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i].ore != null) sum += _entries[i].weight;

        if (sum <= 0f) return counts;

        float[] remainders = new float[_entries.Count];
        int given = 0;

        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].ore == null) continue;

            float exact = total * _entries[i].weight / sum;
            counts[i] = Mathf.FloorToInt(exact);
            remainders[i] = exact - counts[i];
            given += counts[i];
        }

        for (; given < total; given++)
        {
            int best = -1;
            for (int i = 0; i < remainders.Length; i++)
                if (_entries[i].ore != null && (best < 0 || remainders[i] > remainders[best])) best = i;

            if (best < 0) break;

            counts[best]++;
            remainders[best] = -1f;
        }

        return counts;
    }

    private bool TryPickPosition(IRandomSource random, out Vector2 position)
    {
        Vector2 center = transform.position;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            position = center + new Vector2(random.Range(-_area.x, _area.x) * 0.5f, random.Range(-_area.y, _area.y) * 0.5f);
            if (IsClear(position)) return true;
        }

        position = default;
        return false;
    }

    private bool TryPickCell(BuildGrid grid, IRandomSource random, out Vector2Int cell)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            cell = new Vector2Int(random.Range(0, grid.Width - _nodeCells + 1), random.Range(0, grid.Height - _nodeCells + 1));
            if (grid.CanPlace(cell, _nodeCells) && IsClear(grid.FootprintCenter(cell, _nodeCells))) return true;
        }

        cell = default;
        return false;
    }

    private bool IsClear(Vector2 position)
    {
        for (int i = 0; i < _nodes.Count; i++)
            if (((Vector2)_nodes[i].transform.position - position).sqrMagnitude < _minSpacing * _minSpacing) return false;

        for (int i = 0; i < _keepClear.Count; i++)
            if (_keepClear[i] != null && ((Vector2)_keepClear[i].position - position).sqrMagnitude < _keepClearRadius * _keepClearRadius) return false;

        return true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.75f, 0.3f, 0.5f);
        Gizmos.DrawWireCube(transform.position, _area);
    }
#endif
}
