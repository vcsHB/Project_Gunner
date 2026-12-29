using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 씬의 격자. 기지 씬에 하나 — 이 오브젝트 위치가 격자의 <b>가운데</b>다.
/// 칸 데이터는 <see cref="BuildGrid"/>(int 배열). 이 컴포넌트는 크기·비워 둘 자리를 들고, 처음 쓸 때 격자를 만든다.
///
/// 처음 쓸 때(<see cref="Grid"/>) 만드는 이유 — 자원 블록 생성기·건물 배치가 Awake 순서와 무관하게 같은 격자를 받게.
/// 순서: 비워 둘 자리 → 자원 블록(<see cref="ResourceFieldGenerator"/>, 시드로 늘 같은 칸) → 건물(<see cref="BaseBuilder"/>).
///
/// <b>필드 확보 지역</b>(<see cref="_fromFieldMap"/>) — 크기·원점은 <see cref="MapGrid.Current"/>(칸 1:1), 걷지 못하는 칸(벽·빈 칸·낭떠러지)은 <see cref="BuildGrid.Wall"/>.
/// 맵 칸이 바뀌면(블록 설치·드릴) 따라 바꾼다. 맵이 다시 깔리면(판 다시 시작) 벽만 다시 맞춘다 — 건물·블록 칸은 그대로.
/// 주둔지도 이 모드다(<see cref="GarrisonMap"/>이 먼저 맵을 깐다). 비워 둘 자리(<see cref="_reserved"/>)는 두 모드 다.
/// 맵 모드는 쓰는 땅 상자(<see cref="BuildGrid.Area"/>)도 정한다 — 주둔지 = 이 오브젝트 칸에서 걸어 닿는 땅, 필드 = 걸을 수 있는 칸 전부를 감싼 상자.
/// </summary>
public class BaseGrid : MonoBehaviour
{
    public static BaseGrid Current { get; private set; }

    [Tooltip("칸 수(가로·세로).")]
    [SerializeField] private Vector2Int _size = new(50, 36);

    [SerializeField, Min(0.25f)] private float _cellSize = 1f;

    [Tooltip("이 둘레의 칸은 비워 둔다(출격구·도착 지점·조립기).")]
    [SerializeField] private List<Transform> _reserved = new();

    [SerializeField, Min(0f)] private float _reservedRadius = 3f;

    [Tooltip("필드 — 지금 맵(MapGrid) 크기로 만들고 벽을 막는다. 크기·칸 크기는 무시.")]
    [SerializeField] private bool _fromFieldMap;

    private BuildGrid _grid;
    private MapGrid _map;
    private bool _builtFromMap;

    /// <summary>격자가 맵(<see cref="MapGrid"/>) 크기로 만들어졌다 — 필드 확보 지역·주둔지 고정 맵. 맵을 못 깔아 옛 크기로 돌면 false. 지금 맵에 붙어 있는지(<c>_map</c>)와 따로.</summary>
    public bool FromFieldMap => Grid != null && _builtFromMap;

    public BuildGrid Grid
    {
        get
        {
            if (_grid == null) Build();
            return _grid;
        }
    }

    private void Awake() => Current = this;

    private void OnEnable()
    {
        if (_fromFieldMap) MapGrid.OnCurrentChangedEvent += HandleMapChanged;
    }

    private void OnDisable()
    {
        MapGrid.OnCurrentChangedEvent -= HandleMapChanged;
        BindMap(null);
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    private void Build()
    {
        if (_fromFieldMap && MapGrid.Current != null)
        {
            MapGrid map = MapGrid.Current;
            _grid = new BuildGrid(map.Origin, map.Width, map.Height, 1f);
            _builtFromMap = true;
            BindMap(map);
        }
        else
        {
            Vector2 origin = (Vector2)transform.position - (Vector2)_size * (_cellSize * 0.5f);
            _grid = new BuildGrid(origin, _size.x, _size.y, _cellSize);
        }

        for (int i = 0; i < _reserved.Count; i++)
            if (_reserved[i] != null) _grid.ReserveCircle(_reserved[i].position, _reservedRadius);
    }

    #region 필드 맵

    // 맵이 다시 깔렸다(같은 크기) — 새 맵에 붙고 벽을 다시 맞춘다. 크기가 다르면(맵 교체 치트) 격자 칸이 안 맞아 그대로 둔다.
    private void HandleMapChanged()
    {
        MapGrid map = MapGrid.Current;
        if (_grid == null || map == null || map == _map) return;
        if (map.Width != _grid.Width || map.Height != _grid.Height || map.Origin != _grid.Origin)
        {
            Debug.LogWarning("[BaseGrid] 맵 크기가 바뀌어 기지 격자를 그대로 둡니다.", this);
            BindMap(null);
            return;
        }

        BindMap(map);
    }

    private void BindMap(MapGrid map)
    {
        if (_map != null) _map.OnCellChangedEvent -= HandleCellChanged;
        _map = map;
        _grid.AreaRefresh = null;
        if (_map == null) return;

        _map.OnCellChangedEvent += HandleCellChanged;
        _grid.AreaRefresh = () => { if (_map != null) SetPlayArea(_map); };
        for (int y = 0; y < _map.Height; y++)
        for (int x = 0; x < _map.Width; x++)
            _grid.SetWall(new Vector2Int(x, y), Blocks(_map.Get(x, y)));
        SetPlayArea(_map);
    }

    // 쓰는 땅 상자(BuildGrid.Area) — 주둔지는 이 오브젝트 칸(스폰 칸)에서 걸어 닿는 땅, 필드 확보 지역·그 칸이 막혔으면 걸을 수 있는 칸 전부.
    private void SetPlayArea(MapGrid map)
    {
        Vector2Int from = _grid.WorldToCell(transform.position);
        bool garrison = GarrisonMap.Current != null && GarrisonMap.Current.Grid == map;
        bool[] reach = garrison && map.Contains(from) && !Blocks(map.Get(from)) ? map.FloodWalkable(from) : null;

        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, open = 0;
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            if (reach != null ? !reach[y * map.Width + x] : Blocks(map.Get(x, y))) continue;

            open++;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }

        if (open == 0) return; // 땅이 없다 — 격자 전체 그대로
        _grid.SetArea(new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1), open, reach);
    }

    // 칸마다 다시 세지 않는다 — 막힘이 바뀌면 표시만, 다음에 Area를 읽을 때 한 번(BuildGrid.EnsureArea).
    private void HandleCellChanged(Vector2Int cell, TerrainType before, TerrainType after)
    {
        _grid.SetWall(cell, Blocks(after));
        if (Blocks(before) != Blocks(after)) _grid.MarkAreaDirty();
    }

    /// <summary>스폰 자리(격자 좌표, 실수) — 이 오브젝트 위치. 주둔지 센터타워 가운데(가정 29), 맵·저장과 무관하게 고정.</summary>
    public Vector2 SpawnPoint => _grid != null ? ((Vector2)transform.position - _grid.Origin) / _grid.CellSize : Vector2.zero;

    private static bool Blocks(TerrainType t) => t.IsWall() || t == TerrainType.Chasm;

    #endregion

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position;
        Vector3 extent = new(_size.x * _cellSize, _size.y * _cellSize, 0f);

        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Gizmos.DrawWireCube(center, extent);

        // 칸 선은 가로·세로 줄 수만큼만 — 칸마다 그리지 않는다.
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.12f);
        Vector3 min = center - extent * 0.5f;
        for (int x = 1; x < _size.x; x++)
            Gizmos.DrawLine(min + new Vector3(x * _cellSize, 0f), min + new Vector3(x * _cellSize, extent.y));
        for (int y = 1; y < _size.y; y++)
            Gizmos.DrawLine(min + new Vector3(0f, y * _cellSize), min + new Vector3(extent.x, y * _cellSize));

        if (_grid == null) return;

        // 플레이 중 — 주인 있는 칸을 칠한다.
        for (int y = 0; y < _grid.Height; y++)
        for (int x = 0; x < _grid.Width; x++)
        {
            int owner = _grid[new Vector2Int(x, y)];
            if (owner == BuildGrid.Empty) continue;

            if (owner == BuildGrid.Wall) continue;
            Gizmos.color = owner == BuildGrid.Reserved ? new Color(1f, 0.3f, 0.3f, 0.25f)
                : owner > 0 ? new Color(0.3f, 1f, 0.4f, 0.3f)
                : new Color(1f, 0.8f, 0.3f, 0.3f);
            Gizmos.DrawCube(_grid.FootprintCenter(new Vector2Int(x, y), 1), Vector3.one * (_cellSize * 0.9f));
        }
    }
#endif
}
