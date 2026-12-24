using UnityEngine;

/// <summary>
/// 이 판에 기체 반경 안에 들어온 칸(기록과 상관없이, 빈 칸 제외) — 잡일 탐사 의뢰가 본다(<see cref="ContractTracker"/>, 10-3).
/// 누적 탐사도(<see cref="RegionState.ExplorePermille"/>)와 달리 판마다 0부터. UI와 무관(미니맵이 없어도 센다).
/// 분모 = 지역 기록의 totalCount. 지역 맵이 아니면 0.
/// TODO(협동): 조종사별로 따로 센다(키 = 플레이어). 지금은 로컬 기체 하나.
/// </summary>
public class FieldRunScan
{
    /// <summary>미니맵 안개 반경과 같다(<see cref="HudFieldMinimap"/>).</summary>
    public const int Radius = 20;

    private MapGrid _grid;
    private byte[] _terrain;
    private bool[] _scanned;
    private int _count;
    private int _total;
    private Vector2Int _lastCell;

    public int Permille => _total <= 0 ? 0 : (int)((long)_count * 1000 / _total);

    /// <summary>판 처음으로 — 맵이 바뀌거나 판이 시작될 때.</summary>
    public void Reset(FieldMap field)
    {
        _grid = field != null ? field.Grid : null;
        _terrain = null;
        _scanned = null;
        _count = 0;
        _total = 0;
        _lastCell = new Vector2Int(int.MinValue, 0);
        if (_grid == null || field.Region == null || field.Data == null) return;
        if (field.Data.Width != _grid.Width || field.Data.Height != _grid.Height) return;

        _terrain = field.Data.Terrain;
        _scanned = new bool[_grid.Width * _grid.Height];
        _total = BaseState.Current != null ? BaseState.Current.Regions.Prepare(field.Region.Id, field.Data).totalCount : 0;
    }

    public void Scan(Vector2 world)
    {
        if (_scanned == null) return;

        Vector2Int center = _grid.WorldToCell(world);
        if (center == _lastCell) return;
        _lastCell = center;

        int r = Radius;
        for (int y = Mathf.Max(0, center.y - r); y <= Mathf.Min(_grid.Height - 1, center.y + r); y++)
        for (int x = Mathf.Max(0, center.x - r); x <= Mathf.Min(_grid.Width - 1, center.x + r); x++)
        {
            int dx = x - center.x;
            int dy = y - center.y;
            if (dx * dx + dy * dy <= r * r) Mark(y * _grid.Width + x);
        }
    }

    /// <summary>전부(치트).</summary>
    public void ScanAll()
    {
        if (_scanned == null) return;
        for (int i = 0; i < _scanned.Length; i++) Mark(i);
    }

    private void Mark(int i)
    {
        if (_scanned[i]) return;
        _scanned[i] = true;
        if (_terrain[i] != (byte)TerrainType.Empty) _count++;
    }
}
