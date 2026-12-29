using System;
using UnityEngine;

/// <summary>
/// 센터타워까지의 <b>길 지도</b> — 쓰는 땅 상자(<see cref="BuildGrid.Area"/>)에 까는 가중치 거리장(정수). 적마다 길을 찾지 않고 자기 칸의 "다음 칸"만 읽는다.
///
/// | 칸 | 들어가는 값 |
/// |---|---|
/// | 빈 칸·비워 둘 자리·벨트·짓는 중·부서진 건물 | <see cref="Step"/> |
/// | 자원 블록·전초기지·맵 벽·상자 밖 | 못 지남 |
/// | 선 건물 | <see cref="Step"/> × (<see cref="BuildingBase"/> + 내구도 ÷ <see cref="HealthPerCell"/>) |
///
/// 틈이 있으면 돌아오고, 다 막혔으면 가장 싸게 뚫리는 곳으로 온다. 대각선은 양옆이 다 트였을 때만(모서리에 걸리지 않게).
///
/// <b>나눠 깔기</b> — <see cref="Begin"/>(칸 값 찍기, 한 번에) → <see cref="Advance"/>(칸 수 예산만큼씩, 여러 프레임) → 끝나면 앞뒤 배열을 바꾼다.
/// 까는 동안 묻는 것(<see cref="TryNext"/> 등)은 이전 지도로 답한다. 결과는 <see cref="Begin"/> 때 상태로만 정해진다(예산·프레임과 무관 — 협동에서 같은 값).
/// </summary>
public sealed class RaidFlowField
{
    public const int Step = 10;
    private const int DiagonalStep = 14;
    private const int BuildingBase = 20;
    private const int HealthPerCell = 20;
    private const int Blocked = -1;

    private readonly BuildGrid _grid;
    private readonly int _width;
    private readonly int _height;

    // 앞 = 묻는 쪽이 읽는 지도, 뒤 = 까는 중인 지도.
    private int[] _cost, _distance, _next;
    private int[] _backCost, _backDistance, _backNext;
    private readonly int[] _owners; // 칸 주인 복사본(Begin 때)

    // (거리 << 24 | 칸) 최소 힙. 칸은 16M개까지(필드 확보 지역 = 맵 크기).
    private long[] _heap = new long[1024];
    private int _heapCount;

    public RaidFlowField(BuildGrid grid)
    {
        _grid = grid;
        _width = grid.Width;
        _height = grid.Height;
        int n = _width * _height;
        _cost = new int[n];
        _distance = new int[n];
        _next = new int[n];
        _backCost = new int[n];
        _backDistance = new int[n];
        _backNext = new int[n];
        _owners = new int[n];
        Array.Fill(_cost, Blocked);
        Array.Fill(_distance, int.MaxValue);
        Array.Fill(_next, -1);
    }

    /// <summary>뒤 지도를 까는 중이다(<see cref="Advance"/>를 더 불러야 한다).</summary>
    public bool IsBuilding { get; private set; }

    /// <summary>한 번이라도 다 깔았다. 그 전엔 모든 칸이 길 없음.</summary>
    public bool IsReady { get; private set; }

    /// <summary>마지막으로 다 깐 지도가 지난 칸 수(치트·측정).</summary>
    public int LastVisited { get; private set; }

    private int _visited;

    /// <summary>한 번에 다 깐다. <paramref name="blocked"/> = 전초기지 본체가 선 칸.</summary>
    public void Build(BaseState state, Func<int, BuildingDataSO> findData, BuildingRecord tower, RectInt blocked)
    {
        Begin(state, findData, tower, blocked);
        Advance(int.MaxValue);
    }

    /// <summary>뒤 지도 깔기를 시작한다 — 칸 값을 지금 상태로 찍는다. 까는 중이었으면 처음부터.</summary>
    public void Begin(BaseState state, Func<int, BuildingDataSO> findData, BuildingRecord tower, RectInt blocked)
    {
        Array.Fill(_backCost, Blocked);
        Array.Fill(_backDistance, int.MaxValue);
        Array.Fill(_backNext, -1);
        _heapCount = 0;
        _visited = 0;
        IsBuilding = true;

        // 상자 밖은 걸어 닿는 땅이 아니다(주둔지 = 스폰에서 닿는 땅, 필드 = 걸을 수 있는 칸 전부의 상자).
        RectInt area = _grid.Area;
        int x0 = Mathf.Max(0, area.xMin), x1 = Mathf.Min(_width, area.xMax);
        int y0 = Mathf.Max(0, area.yMin), y1 = Mathf.Min(_height, area.yMax);
        _grid.CopyCells(_owners); // 칸마다 격자 indexer를 부르면 512칸 맵에서 수십 ms
        for (int y = y0; y < y1; y++)
        {
            int row = y * _width;
            for (int x = x0; x < x1; x++)
            {
                int owner = _owners[row + x];
                _backCost[row + x] = owner == BuildGrid.Empty || owner == BuildGrid.Reserved ? Step : CostOf(owner, state, findData);
            }
        }

        for (int y = Mathf.Max(0, blocked.yMin); y < Mathf.Min(_height, blocked.yMax); y++)
        for (int x = Mathf.Max(0, blocked.xMin); x < Mathf.Min(_width, blocked.xMax); x++)
            _backCost[y * _width + x] = Blocked;

        if (tower == null) return;

        for (int y = 0; y < tower.size; y++)
        for (int x = 0; x < tower.size; x++)
        {
            Vector2Int cell = tower.cell + new Vector2Int(x, y);
            if (!_grid.IsInside(cell)) continue;

            int i = cell.y * _width + cell.x;
            _backCost[i] = Step;
            _backDistance[i] = 0;
            Push(0, i);
        }
    }

    /// <summary>칸을 <paramref name="budget"/>개까지 더 넓힌다. 다 깔았으면 앞뒤를 바꾸고 true.</summary>
    public bool Advance(int budget)
    {
        if (!IsBuilding) return true;

        int[] cost = _backCost, distance = _backDistance, next = _backNext;
        int w = _width, h = _height;

        for (int n = 0; n < budget && _heapCount > 0; n++)
        {
            long top = Pop();
            int at = (int)(top & 0xFFFFFF);
            int here = (int)(top >> 24);
            if (here != distance[at]) { n--; continue; } // 더 싼 길로 이미 지났다 — 예산에 안 센다
            _visited++;

            int cx = at % w, cy = at / w;
            int enterStraight = cost[at];

            for (int dy = -1; dy <= 1; dy++)
            {
                int fy = cy + dy;
                if (fy < 0 || fy >= h) continue;

                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int fx = cx + dx;
                    if (fx < 0 || fx >= w) continue;

                    int i = fy * w + fx;
                    int ci = cost[i];
                    if (ci == Blocked) continue;

                    int enter = enterStraight;
                    if (dx != 0 && dy != 0)
                    {
                        // 대각선은 네 칸이 다 트였을 때만.
                        if (enter != Step || ci != Step || cost[at + dx] != Step || cost[at + dy * w] != Step) continue;
                        enter = DiagonalStep;
                    }

                    int d = here + enter;
                    if (d >= distance[i]) continue;

                    distance[i] = d;
                    next[i] = at;
                    Push(d, i);
                }
            }
        }

        if (_heapCount > 0) return false;

        (_cost, _backCost) = (_backCost, _cost);
        (_distance, _backDistance) = (_backDistance, _distance);
        (_next, _backNext) = (_backNext, _next);
        IsBuilding = false;
        IsReady = true;
        LastVisited = _visited;
        return true;
    }

    private static int CostOf(int owner, BaseState state, Func<int, BuildingDataSO> findData)
    {
        if (owner == BuildGrid.Empty || owner == BuildGrid.Reserved) return Step;
        if (owner < 0) return Blocked;

        BuildingRecord record = state.Find(owner);
        if (record == null || !record.IsBuilt || record.IsBroken) return Step;

        BuildingDataSO data = findData(record.dataId);
        if (data != null && data.IsWalkable) return Step;

        return Step * (BuildingBase + record.health / HealthPerCell);
    }

    public bool IsFree(Vector2Int cell) => _grid.IsInside(cell) && _cost[Index(cell)] == Step;

    public bool IsReachable(Vector2Int cell) => _grid.IsInside(cell) && _distance[Index(cell)] != int.MaxValue;

    public int DistanceAt(Vector2Int cell) => _grid.IsInside(cell) ? _distance[Index(cell)] : int.MaxValue;

    /// <summary>다음 칸. 끝(센터타워)이거나 길이 없으면 false.</summary>
    public bool TryNext(Vector2Int cell, out Vector2Int next)
    {
        next = cell;
        if (!_grid.IsInside(cell)) return false;

        int i = _next[Index(cell)];
        if (i < 0) return false;

        next = CellOf(i);
        return true;
    }

    /// <summary>그 자리에서 갈 방향. 격자 밖이면 가장 가까운 안쪽 칸으로. 길이 없으면 0.</summary>
    public Vector2 DirectionFrom(Vector2 world)
    {
        Vector2Int cell = _grid.WorldToCell(world);
        Vector2Int inside = Clamp(cell);

        if (inside != cell) return _grid.FootprintCenter(inside, 1) - world;
        return TryNext(cell, out Vector2Int next) ? _grid.FootprintCenter(next, 1) - world : Vector2.zero;
    }

    /// <summary>길을 따라가다 처음 만나는 선 건물(센터타워 포함)의 번호. <paramref name="maxCells"/> 안에 없으면 0.</summary>
    public int FirstBuildingAlong(Vector2 world, int maxCells, int towerId)
    {
        Vector2Int cell = Clamp(_grid.WorldToCell(world));

        for (int i = 0; i < maxCells; i++)
        {
            int owner = _grid[cell];
            if (owner > 0 && (owner == towerId || _cost[Index(cell)] > Step)) return owner;
            if (!TryNext(cell, out cell)) return 0;
        }

        return 0;
    }

    private Vector2Int Clamp(Vector2Int c) => new(Mathf.Clamp(c.x, 0, _width - 1), Mathf.Clamp(c.y, 0, _height - 1));
    private int Index(Vector2Int c) => c.y * _width + c.x;
    private Vector2Int CellOf(int i) => new(i % _width, i / _width);

    private void Push(int distance, int index)
    {
        if (_heapCount == _heap.Length) Array.Resize(ref _heap, _heap.Length * 2);

        long item = ((long)distance << 24) | (uint)index;
        int i = _heapCount++;
        while (i > 0)
        {
            int parent = (i - 1) / 2;
            if (_heap[parent] <= item) break;
            _heap[i] = _heap[parent];
            i = parent;
        }

        _heap[i] = item;
    }

    private long Pop()
    {
        long top = _heap[0];
        int last = --_heapCount;
        if (last == 0) return top;

        long item = _heap[last];
        int i = 0;
        for (int g = 0; g < last; g++)
        {
            int child = i * 2 + 1;
            if (child >= last) break;
            if (child + 1 < last && _heap[child + 1] < _heap[child]) child++;
            if (item <= _heap[child]) break;
            _heap[i] = _heap[child];
            i = child;
        }

        _heap[i] = item;
        return top;
    }
}
