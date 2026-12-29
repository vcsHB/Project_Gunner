using System;
using UnityEngine;

/// <summary>
/// 기지의 격자 — <b>칸마다 int 하나</b>(주인 번호). 오브젝트·충돌체·타일을 칸마다 만들지 않는다(경량).
///
/// | 주인 값 | 뜻 |
/// |---|---|
/// | 0 | 비었다 |
/// | 양수 | 건물(<see cref="BuildingRecord.id"/>) |
/// | <see cref="Reserved"/> | 비워 둘 자리(출격구·도착 지점·조립기) |
/// | <see cref="Wall"/> | 맵 벽(필드 확보 지역 — <see cref="SetWall"/>). 못 짓고 길 지도도 막힌다 |
/// | 그 밖의 음수 | 자원 블록(<see cref="NodeOccupant"/>) |
///
/// 건물은 <b>정사각형</b>(2×2, 3×3 …). 자리는 왼쪽 아래 칸. 놓기·확인은 차지할 칸 수(size²)만큼 — 50×36 기지 전체가 int 1800개.
/// 블록 설치도 같은 배열에 1×1 주인으로 들어간다. 넓은 필드 맵에서 칸이 수십만이 되면 그때 덩어리(청크)로 나눈다.
/// 순수 데이터라 씬과 무관하다 — 씬에서 쓰는 쪽은 <see cref="BaseGrid"/>.
/// </summary>
public sealed class BuildGrid
{
    public const int Empty = 0;
    public const int Reserved = int.MinValue;

    /// <summary>맵 벽·빈 칸·낭떠러지(필드 격자). 자원 블록 순번과 겹치지 않게 <see cref="Reserved"/> 바로 위.</summary>
    public const int Wall = int.MinValue + 1;

    private readonly int[] _cells;

    // 비워 둘 자리였던 칸 — 그 위에 깐 것(벨트)이 사라지면 다시 비워 둘 자리로 돌아간다.
    private readonly bool[] _reservedMask;

    // 맵 벽인 칸(SetWall) — 비우면(Clear) 벽으로 돌아가고, 채우기(Fill)가 덮어쓰지 않는다.
    private readonly bool[] _wallMask;

    public BuildGrid(Vector2 origin, int width, int height, float cellSize = 1f)
    {
        Origin = origin;
        Width = Mathf.Max(1, width);
        Height = Mathf.Max(1, height);
        CellSize = Mathf.Max(0.01f, cellSize);
        _cells = new int[Width * Height];
        _reservedMask = new bool[Width * Height];
        _wallMask = new bool[Width * Height];
        _area = new RectInt(0, 0, Width, Height);
        _openCells = Width * Height;
        InitialOpenCells = _openCells;
    }

    /// <summary>왼쪽 아래 모서리(월드).</summary>
    public Vector2 Origin { get; }
    public int Width { get; }
    public int Height { get; }
    public float CellSize { get; }

    /// <summary>
    /// 쓰는 땅의 상자(칸) — 맵 격자면 걸을 수 있는 땅을 감싼 상자(<see cref="BaseGrid"/>가 정함), 아니면 격자 전체.
    /// 카메라·건설 시점 범위, 전초기지 구석, 광석 흩기가 격자 모서리 대신 이걸 본다.
    /// </summary>
    public RectInt Area { get { EnsureArea(); return _area; } }

    /// <summary><see cref="Area"/> 안 걸을 수 있는 칸 수. 격자 전체면 넓이.</summary>
    public int OpenCells { get { EnsureArea(); return _openCells; } }

    /// <summary>처음 정한 <see cref="OpenCells"/>(맵을 묶을 때) — 칸이 바뀌어도 그대로. 광석 개수처럼 다시 읽어도 같아야 하는 값.</summary>
    public int InitialOpenCells { get; private set; }

    /// <summary>쓰는 땅을 다시 셀 때 부르는 것(<see cref="BaseGrid"/>). <see cref="MarkAreaDirty"/> 뒤 처음 읽을 때 한 번.</summary>
    public Action AreaRefresh;

    /// <summary>칸이 벽 ↔ 빈 칸, 빈 칸 → 비워 둘 자리로 바뀌었다(칸 상자). 미니맵.</summary>
    public event Action<RectInt> OnCellsChangedEvent;

    private RectInt _area;
    private int _openCells;
    private bool[] _playable; // null = 상자 안 전부(필드·옛 격자)
    private bool _areaSet, _areaDirty;

    /// <summary><see cref="Area"/>의 가운데(월드).</summary>
    public Vector2 AreaCenter => Origin + Area.center * CellSize;

    /// <param name="playable">칸마다 쓰는 땅인가(길이 = 넓이) — 상자 안 떨어진 주머니를 뺀다. null = 상자 안 전부.</param>
    public void SetArea(RectInt area, int openCells, bool[] playable = null)
    {
        _area = area;
        _openCells = Mathf.Max(0, openCells);
        _playable = playable != null && playable.Length == Width * Height ? playable : null;
        _areaDirty = false;
        if (!_areaSet) InitialOpenCells = _openCells;
        _areaSet = true;
    }

    /// <summary>맵 칸이 풀리거나 막혔다 — 쓰는 땅을 다음에 읽을 때 다시 센다(칸마다 세지 않는다).</summary>
    public void MarkAreaDirty() => _areaDirty = AreaRefresh != null;

    private void EnsureArea()
    {
        if (!_areaDirty) return;
        _areaDirty = false;
        AreaRefresh?.Invoke();
    }

    /// <summary>쓰는 땅(<see cref="Area"/> 안, 주둔지면 스폰 칸에서 걸어 닿는 칸)인가.</summary>
    public bool IsPlayable(Vector2Int cell)
    {
        if (!IsInside(cell)) return false;
        EnsureArea();
        return _area.Contains(cell) && (_playable == null || _playable[cell.y * Width + cell.x]);
    }

    /// <summary>size×size 자리가 전부 쓰는 땅인가.</summary>
    public bool IsPlayable(Vector2Int cell, int size)
    {
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            if (!IsPlayable(cell + new Vector2Int(x, y))) return false;
        return true;
    }

    /// <summary>자원 블록의 주인 값. 순번 0 → -1.</summary>
    public static int NodeOccupant(int nodeIndex) => -(nodeIndex + 1);

    /// <summary>자원 블록 칸인가(벽·예약 빼고 음수).</summary>
    public static bool IsNode(int owner) => owner < 0 && owner != Reserved && owner != Wall;

    /// <summary>
    /// 맵 칸이 벽이 되거나 풀렸다 — 벽 표시를 바꾸고, 빈 칸 ↔ <see cref="Wall"/>만 바꾼다(건물·블록 칸은 그대로 — 비울 때 벽이 된다). 필드 블록 설치·드릴.
    /// </summary>
    public void SetWall(Vector2Int cell, bool wall)
    {
        if (!IsInside(cell)) return;

        int i = cell.y * Width + cell.x;
        int before = _cells[i];
        _wallMask[i] = wall;
        if (wall && _cells[i] == Empty) _cells[i] = Wall;
        else if (!wall && _cells[i] == Wall) _cells[i] = _reservedMask[i] ? Reserved : Empty;
        if (before != _cells[i]) OnCellsChangedEvent?.Invoke(new RectInt(cell.x, cell.y, 1, 1));
    }

    /// <summary>맵 벽 칸인가(주인과 무관 — <see cref="SetWall"/> 표시).</summary>
    public bool IsWallCell(Vector2Int cell) => IsInside(cell) && _wallMask[cell.y * Width + cell.x];

    private int EmptyValue(int i) => _wallMask[i] ? Wall : _reservedMask[i] ? Reserved : Empty;

    public bool IsInside(Vector2Int cell) => cell.x >= 0 && cell.y >= 0 && cell.x < Width && cell.y < Height;

    /// <summary>칸의 주인. 밖이면 <see cref="Reserved"/> — 밖에는 놓을 수 없다.</summary>
    public int this[Vector2Int cell] => IsInside(cell) ? _cells[cell.y * Width + cell.x] : Reserved;

    /// <summary>칸 주인 전부를 <paramref name="into"/>(길이 = 넓이, 색인 = y × 가로 + x)에 복사 — 큰 격자를 한 번에 읽을 때(습격 길 지도).</summary>
    public void CopyCells(int[] into) => System.Array.Copy(_cells, into, _cells.Length);

    public Vector2Int WorldToCell(Vector2 world)
    {
        Vector2 local = (world - Origin) / CellSize;
        return new Vector2Int(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y));
    }

    /// <summary>size×size 영역의 가운데(월드).</summary>
    public Vector2 FootprintCenter(Vector2Int cell, int size) => Origin + ((Vector2)cell + Vector2.one * (size * 0.5f)) * CellSize;

    /// <summary>월드 점을 가운데로 하는 size×size 영역의 왼쪽 아래 칸 — 마우스 위치로 놓을 자리를 고를 때.</summary>
    public Vector2Int FootprintAt(Vector2 world, int size)
    {
        Vector2 local = (world - Origin) / CellSize - Vector2.one * (size * 0.5f);
        return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.y));
    }

    /// <summary>
    /// 영역이 전부 안이고 비었나. <paramref name="ignore"/>는 비었다고 본다(옮기기).
    /// <paramref name="overReserved"/>면 비워 둘 자리도 빈 칸으로 본다 — 지나다닐 수 있는 것(벨트).
    /// </summary>
    public bool CanPlace(Vector2Int cell, int size, int ignore = Empty, bool overReserved = false)
    {
        if (size <= 0 || cell.x < 0 || cell.y < 0 || cell.x + size > Width || cell.y + size > Height) return false;

        for (int y = cell.y; y < cell.y + size; y++)
        {
            int row = y * Width;
            for (int x = cell.x; x < cell.x + size; x++)
            {
                int owner = _cells[row + x];
                if (owner == Empty || owner == ignore) continue;
                if (overReserved && owner == Reserved && _reservedMask[row + x]) continue;
                return false;
            }
        }

        return true;
    }

    /// <summary>영역을 채운다. 밖으로 나간 칸·맵 벽 칸은 버린다. 확인은 <see cref="CanPlace"/>로 먼저.</summary>
    public void Fill(Vector2Int cell, int size, int occupant)
    {
        int xMin = Mathf.Max(0, cell.x), yMin = Mathf.Max(0, cell.y);
        int xMax = Mathf.Min(Width, cell.x + size), yMax = Mathf.Min(Height, cell.y + size);

        for (int y = yMin; y < yMax; y++)
        {
            int row = y * Width;
            for (int x = xMin; x < xMax; x++)
                if (!_wallMask[row + x]) _cells[row + x] = occupant;
        }
    }

    /// <summary>영역에서 <paramref name="occupant"/>의 칸만 비운다 — 남의 칸은 건드리지 않는다. 맵 벽 칸은 벽으로 돌아간다.</summary>
    public void Clear(Vector2Int cell, int size, int occupant)
    {
        int xMin = Mathf.Max(0, cell.x), yMin = Mathf.Max(0, cell.y);
        int xMax = Mathf.Min(Width, cell.x + size), yMax = Mathf.Min(Height, cell.y + size);

        for (int y = yMin; y < yMax; y++)
        {
            int row = y * Width;
            for (int x = xMin; x < xMax; x++)
                if (_cells[row + x] == occupant) _cells[row + x] = EmptyValue(row + x);
        }
    }

    /// <summary>
    /// 사각 영역의 빈 칸을 막는다 — 원(<see cref="ReserveCircle"/>)과 달리 벨트도 못 깐다(전초기지 둘레). 이미 주인이 있는 칸은 그대로.
    /// </summary>
    public void ReserveRect(Vector2Int min, Vector2Int size)
    {
        for (int y = Mathf.Max(0, min.y); y < Mathf.Min(Height, min.y + size.y); y++)
        for (int x = Mathf.Max(0, min.x); x < Mathf.Min(Width, min.x + size.x); x++)
            if (_cells[y * Width + x] == Empty) _cells[y * Width + x] = Reserved;
        OnCellsChangedEvent?.Invoke(new RectInt(min, size));
    }

    /// <summary>월드 원 안에 걸치는 칸을 비워 둘 자리로 막는다. 이미 주인이 있는 칸은 그대로.</summary>
    public void ReserveCircle(Vector2 center, float radius)
    {
        Vector2Int min = WorldToCell(center - Vector2.one * radius);
        Vector2Int max = WorldToCell(center + Vector2.one * radius);
        float sqr = radius * radius;

        for (int y = Mathf.Max(0, min.y); y <= Mathf.Min(Height - 1, max.y); y++)
        for (int x = Mathf.Max(0, min.x); x <= Mathf.Min(Width - 1, max.x); x++)
        {
            Vector2 c = Origin + new Vector2(x + 0.5f, y + 0.5f) * CellSize;
            int i = y * Width + x;
            if ((c - center).sqrMagnitude <= sqr && _cells[i] == Empty)
            {
                _cells[i] = Reserved;
                _reservedMask[i] = true;
            }
        }
        OnCellsChangedEvent?.Invoke(new RectInt(min, max - min + Vector2Int.one));
    }
}
