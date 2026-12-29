using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 센터타워까지의 <b>길 지도</b> — 격자 전체에 한 번 까는 가중치 거리장(정수). 적마다 길을 찾지 않고 자기 칸의 "다음 칸"만 읽는다.
///
/// | 칸 | 들어가는 값 |
/// |---|---|
/// | 빈 칸·비워 둘 자리·벨트·짓는 중·부서진 건물 | <see cref="Step"/> |
/// | 자원 블록·전초기지 | 못 지남 |
/// | 선 건물 | <see cref="Step"/> × (<see cref="BuildingBase"/> + 내구도 ÷ <see cref="HealthPerCell"/>) |
///
/// 틈이 있으면 돌아오고, 다 막혔으면 가장 싸게 뚫리는 곳으로 온다. 대각선은 양옆이 다 트였을 때만(모서리에 걸리지 않게).
/// </summary>
public sealed class RaidFlowField
{
    public const int Step = 10;
    private const int DiagonalStep = 14;
    private const int BuildingBase = 20;
    private const int HealthPerCell = 20;
    private const int Blocked = -1;

    private readonly BuildGrid _grid;
    private readonly int[] _cost;
    private readonly int[] _distance;
    private readonly int[] _next;

    // (거리 << 24 | 칸) 최소 힙. 칸은 16M개까지(필드 확보 지역 = 맵 크기).
    private readonly List<long> _heap = new();

    public RaidFlowField(BuildGrid grid)
    {
        _grid = grid;
        int n = grid.Width * grid.Height;
        _cost = new int[n];
        _distance = new int[n];
        _next = new int[n];
    }

    /// <summary>다시 깐다. <paramref name="blocked"/> = 전초기지 본체가 선 칸.</summary>
    public void Build(BaseState state, Func<int, BuildingDataSO> findData, BuildingRecord tower, RectInt blocked)
    {
        for (int y = 0; y < _grid.Height; y++)
        for (int x = 0; x < _grid.Width; x++)
        {
            Vector2Int cell = new(x, y);
            _cost[Index(cell)] = blocked.Contains(cell) ? Blocked : CostOf(_grid[cell], state, findData);
        }

        Array.Fill(_distance, int.MaxValue);
        Array.Fill(_next, -1);
        _heap.Clear();
        if (tower == null) return;

        for (int y = 0; y < tower.size; y++)
        for (int x = 0; x < tower.size; x++)
        {
            Vector2Int cell = tower.cell + new Vector2Int(x, y);
            if (!_grid.IsInside(cell)) continue;

            _cost[Index(cell)] = Step;
            _distance[Index(cell)] = 0;
            Push(0, Index(cell));
        }

        while (_heap.Count > 0)
        {
            long top = Pop();
            int at = (int)(top & 0xFFFFFF);
            if ((int)(top >> 24) != _distance[at]) continue; // 더 싼 길로 이미 지났다

            Vector2Int cell = CellOf(at);
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;

                Vector2Int from = cell + new Vector2Int(dx, dy);
                if (!_grid.IsInside(from)) continue;

                int i = Index(from);
                if (_cost[i] == Blocked) continue;

                int enter = _cost[at];
                if (dx != 0 && dy != 0)
                {
                    // 대각선은 네 칸이 다 트였을 때만.
                    if (enter != Step || _cost[i] != Step || _cost[Index(cell + new Vector2Int(dx, 0))] != Step || _cost[Index(cell + new Vector2Int(0, dy))] != Step) continue;
                    enter = DiagonalStep;
                }

                int d = _distance[at] + enter;
                if (d >= _distance[i]) continue;

                _distance[i] = d;
                _next[i] = at;
                Push(d, i);
            }
        }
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

    private Vector2Int Clamp(Vector2Int c) => new(Mathf.Clamp(c.x, 0, _grid.Width - 1), Mathf.Clamp(c.y, 0, _grid.Height - 1));
    private int Index(Vector2Int c) => c.y * _grid.Width + c.x;
    private Vector2Int CellOf(int i) => new(i % _grid.Width, i / _grid.Width);

    private void Push(int distance, int index)
    {
        _heap.Add(((long)distance << 24) | (uint)index);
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
}
