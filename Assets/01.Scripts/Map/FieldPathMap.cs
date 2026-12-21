using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 한 칸까지 오는 <b>길 지도</b>(정수 거리장). 적마다 길을 찾지 않고 자기 칸의 "다음 칸"만 읽는다. 습격의 <see cref="RaidFlowField"/>와 같은 방식, 땅만 다르다.
///
/// 몸 폭이 약 2칸이라 <b>빈 2×2 칸</b>을 기준으로 잇는다 — 이웃한 두 칸이 같은 빈 2×2 안에 있어야 지나간다. 한 칸짜리 틈으로 보내 끼이지 않게.
/// 벽 옆 칸은 조금 비싸다. 걷는 것과 나는 것은 구렁 때문에 지도가 따로다.
/// </summary>
public sealed class FieldPathMap
{
    private const int Step = 10;
    private const int DiagonalStep = 14;
    private const int NearWallCost = 6;

    /// <summary>이보다 먼 칸은 깔지 않는다(칸 × <see cref="Step"/>).</summary>
    private const int MaxDistance = 45 * Step;

    // 대상이 벽에 붙었거나 구렁 위일 때 가장 가까운 땅을 찾는 반경(칸).
    private const int SeedRadius = 8;

    private static readonly Vector2Int[] s_dirs =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
    };

    private readonly MapGrid _grid;
    private readonly bool _flying;
    private readonly int _w;
    private readonly int _h;
    private readonly bool[] _block;   // (x,y)를 왼쪽 아래로 하는 2×2가 다 비었나
    private readonly int[] _distance;
    private readonly int[] _next;
    private readonly List<long> _heap = new();

    private int _version = -1;

    public Vector2Int Target { get; private set; }
    public int BuiltVersion => _version;

    public FieldPathMap(MapGrid grid, bool flying)
    {
        _grid = grid;
        _flying = flying;
        _w = grid.Width;
        _h = grid.Height;
        _block = new bool[_w * _h];
        _distance = new int[_w * _h];
        _next = new int[_w * _h];
    }

    public void Build(Vector2Int target)
    {
        if (_version != _grid.Version) ReadGrid();

        Target = target;
        Array.Fill(_distance, int.MaxValue);
        Array.Fill(_next, -1);
        _heap.Clear();

        Seed(target);

        while (_heap.Count > 0)
        {
            long top = Pop();
            int at = (int)(top & 0xFFFFFFFF);
            int distance = (int)(top >> 32);
            if (distance != _distance[at] || distance >= MaxDistance) continue;

            int x = at % _w;
            int y = at / _w;

            for (int i = 0; i < s_dirs.Length; i++)
            {
                Vector2Int d = s_dirs[i];
                if (!CanStep(x, y, d.x, d.y)) continue;

                int n = (y + d.y) * _w + x + d.x;
                int cost = distance + (i < 4 ? Step : DiagonalStep) + (IsRoomy(x + d.x, y + d.y) ? 0 : NearWallCost);
                if (cost >= _distance[n]) continue;

                _distance[n] = cost;
                _next[n] = at;
                Push(cost, n);
            }
        }
    }

    /// <summary>거리(칸 × 10, 벽 옆 가산). 길이 없으면 <see cref="int.MaxValue"/>.</summary>
    public int DistanceAt(Vector2Int cell) => _grid.Contains(cell) ? _distance[cell.y * _w + cell.x] : int.MaxValue;

    public bool TryNext(Vector2Int cell, out Vector2Int next)
    {
        next = cell;
        if (!_grid.Contains(cell)) return false;

        int i = _next[cell.y * _w + cell.x];
        if (i < 0) return false;

        next = new Vector2Int(i % _w, i / _w);
        return true;
    }

    private void ReadGrid()
    {
        _version = _grid.Version;
        for (int y = 0; y < _h; y++)
        for (int x = 0; x < _w; x++)
            _block[y * _w + x] = IsOpen(x, y) && IsOpen(x + 1, y) && IsOpen(x, y + 1) && IsOpen(x + 1, y + 1);
    }

    private bool IsOpen(int x, int y)
    {
        TerrainType t = _grid.Get(x, y);
        return !t.IsWall() && (_flying || t != TerrainType.Chasm);
    }

    private bool Block(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h && _block[y * _w + x];

    private bool CanStep(int x, int y, int dx, int dy)
    {
        if (dx != 0 && dy != 0) return Block(dx > 0 ? x : x - 1, dy > 0 ? y : y - 1);
        if (dx != 0) { int bx = dx > 0 ? x : x - 1; return Block(bx, y) || Block(bx, y - 1); }

        int by = dy > 0 ? y : y - 1;
        return Block(x, by) || Block(x - 1, by);
    }

    // 둘레 3×3이 다 비었나.
    private bool IsRoomy(int x, int y) => Block(x, y) && Block(x - 1, y) && Block(x, y - 1) && Block(x - 1, y - 1);

    private bool Fits(int x, int y) => Block(x, y) || Block(x - 1, y) || Block(x, y - 1) || Block(x - 1, y - 1);

    private void Seed(Vector2Int target)
    {
        for (int r = 0; r <= SeedRadius; r++)
        {
            bool found = false;
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != r) continue;

                Vector2Int c = target + new Vector2Int(x, y);
                if (!_grid.Contains(c) || !Fits(c.x, c.y)) continue;

                int i = c.y * _w + c.x;
                _distance[i] = 0;
                Push(0, i);
                found = true;
            }

            if (found) return;
        }
    }

    #region 최소 힙 — (거리 << 32 | 칸)

    private void Push(int distance, int index)
    {
        _heap.Add(((long)distance << 32) | (uint)index);
        int i = _heap.Count - 1;
        while (i > 0)
        {
            int parent = (i - 1) / 2;
            if (_heap[parent] <= _heap[i]) break;
            (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);
            i = parent;
        }
    }

    private long Pop()
    {
        long top = _heap[0];
        int last = _heap.Count - 1;
        _heap[0] = _heap[last];
        _heap.RemoveAt(last);

        for (int i = 0; ;)
        {
            int child = i * 2 + 1;
            if (child >= last) break;
            if (child + 1 < last && _heap[child + 1] < _heap[child]) child++;
            if (_heap[i] <= _heap[child]) break;
            (_heap[i], _heap[child]) = (_heap[child], _heap[i]);
            i = child;
        }

        return top;
    }

    #endregion
}
