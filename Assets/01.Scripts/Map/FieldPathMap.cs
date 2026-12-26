using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 한 칸까지 오는 <b>길 지도</b>(정수 거리장). 적마다 길을 찾지 않고 자기 칸의 "다음 칸"만 읽는다. 습격의 <see cref="RaidFlowField"/>와 같은 방식, 땅만 다르다.
///
/// 몸 폭이 약 2칸이라 <b>빈 2×2 칸</b>을 기준으로 잇는다 — 이웃한 두 칸이 같은 빈 2×2 안에 있어야 지나간다. 한 칸짜리 틈으로 보내 끼이지 않게.
/// 벽 옆 칸은 조금 비싸다. 걷는 것과 나는 것은 구렁 때문에 지도가 따로다.
///
/// 거리가 <see cref="MaxDistance"/>에서 끊기니 대상 둘레 <see cref="WindowRadius"/>칸 창만 쓴다 — 배열·다시 깔기가 맵 크기(2048²)와 무관.
/// 창 밖 칸은 길이 없다(<see cref="DistanceAt"/> = MaxValue).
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

    /// <summary>창 반경 — 씨앗 반경 + 거리 상한 너머 한 칸(마지막 칸도 값을 받는다) + 2×2 읽기 여유.</summary>
    public const int WindowRadius = SeedRadius + MaxDistance / Step + 3;

    private const int WindowSide = WindowRadius * 2 + 1;

    private static readonly Vector2Int[] s_dirs =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
    };

    private readonly MapGrid _grid;
    private readonly bool _flying;
    private readonly bool[] _block = new bool[WindowSide * WindowSide];   // (x,y)를 왼쪽 아래로 하는 2×2가 다 비었나
    private readonly int[] _distance = new int[WindowSide * WindowSide];
    private readonly int[] _next = new int[WindowSide * WindowSide];      // 창 안 색인
    private readonly List<long> _heap = new();

    // 창 — 맵 칸 (_ox, _oy)부터 _ww × _wh.
    private int _ox, _oy, _ww, _wh;
    private int _version = -1;
    private bool _built;

    public Vector2Int Target { get; private set; }
    public int BuiltVersion => _version;

    public FieldPathMap(MapGrid grid, bool flying)
    {
        _grid = grid;
        _flying = flying;
    }

    public void Build(Vector2Int target)
    {
        int ox = Mathf.Clamp(target.x - WindowRadius, 0, Mathf.Max(0, _grid.Width - 1));
        int oy = Mathf.Clamp(target.y - WindowRadius, 0, Mathf.Max(0, _grid.Height - 1));
        int ex = Mathf.Min(_grid.Width, target.x + WindowRadius + 1);
        int ey = Mathf.Min(_grid.Height, target.y + WindowRadius + 1);
        int ww = Mathf.Max(0, ex - ox), wh = Mathf.Max(0, ey - oy);

        if (!_built || _version != _grid.Version || ox != _ox || oy != _oy || ww != _ww || wh != _wh)
        {
            _ox = ox;
            _oy = oy;
            _ww = ww;
            _wh = wh;
            ReadGrid();
        }

        _built = true;
        Target = target;
        int count = _ww * _wh;
        Array.Fill(_distance, int.MaxValue, 0, count);
        Array.Fill(_next, -1, 0, count);
        _heap.Clear();
        if (count == 0) return;

        Seed(target);

        while (_heap.Count > 0)
        {
            long top = Pop();
            int at = (int)(top & 0xFFFFFFFF);
            int distance = (int)(top >> 32);
            if (distance != _distance[at] || distance >= MaxDistance) continue;

            int x = _ox + at % _ww;
            int y = _oy + at / _ww;

            for (int i = 0; i < s_dirs.Length; i++)
            {
                Vector2Int d = s_dirs[i];
                if (!CanStep(x, y, d.x, d.y)) continue;

                int n = Local(x + d.x, y + d.y);
                if (n < 0) continue;
                int cost = distance + (i < 4 ? Step : DiagonalStep) + (IsRoomy(x + d.x, y + d.y) ? 0 : NearWallCost);
                if (cost >= _distance[n]) continue;

                _distance[n] = cost;
                _next[n] = at;
                Push(cost, n);
            }
        }
    }

    /// <summary>거리(칸 × 10, 벽 옆 가산). 길이 없거나 창 밖이면 <see cref="int.MaxValue"/>.</summary>
    public int DistanceAt(Vector2Int cell)
    {
        int i = _built ? Local(cell.x, cell.y) : -1;
        return i >= 0 ? _distance[i] : int.MaxValue;
    }

    public bool TryNext(Vector2Int cell, out Vector2Int next)
    {
        next = cell;
        int li = _built ? Local(cell.x, cell.y) : -1;
        if (li < 0) return false;

        int i = _next[li];
        if (i < 0) return false;

        next = new Vector2Int(_ox + i % _ww, _oy + i / _ww);
        return true;
    }

    // 창 안 색인, 밖이면 -1.
    private int Local(int x, int y)
    {
        x -= _ox;
        y -= _oy;
        return x < 0 || y < 0 || x >= _ww || y >= _wh ? -1 : y * _ww + x;
    }

    private void ReadGrid()
    {
        _version = _grid.Version;
        for (int y = 0; y < _wh; y++)
        for (int x = 0; x < _ww; x++)
        {
            int gx = _ox + x, gy = _oy + y;
            _block[y * _ww + x] = IsOpen(gx, gy) && IsOpen(gx + 1, gy) && IsOpen(gx, gy + 1) && IsOpen(gx + 1, gy + 1);
        }
    }

    private bool IsOpen(int x, int y)
    {
        TerrainType t = _grid.Get(x, y);
        return !t.IsWall() && (_flying || t != TerrainType.Chasm);
    }

    private bool Block(int x, int y)
    {
        int i = Local(x, y);
        return i >= 0 && _block[i];
    }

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
                int i = Local(c.x, c.y);
                if (i < 0 || !Fits(c.x, c.y)) continue;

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
