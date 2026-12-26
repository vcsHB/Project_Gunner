using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 소대 순찰 고리 — 소대 자리 둘레에 맵의 모양(<see cref="PatrolShapeType"/>)·반경으로 만든 지점들. 대장이 순서대로 돈다.
///
/// - 회전·도는 방향 = 소대 자리 칸의 해시(난수 안 씀) — 같은 맵이면 늘 같은 고리. 둘째 소대(위협 5)는 같은 모양을 옆으로 옮긴 것
/// - 지점이 벽·구렁(걷는 몸)이면 집 쪽으로 당기고, 그래도 막히면 둘레 칸을 찾는다. 집에서 길이 없는 지점은 뺀다
/// - 두 지점 사이가 곧장 안 되면 길 지도(<see cref="FieldPathMap"/>, 고리마다 하나)로 간다
/// - 지점이 2개 미만이면 <see cref="IsValid"/> false — 옛 방식(집 반경 안 아무 데나)
/// </summary>
public sealed class SquadPatrolRoute
{
    // 고리 지점 사이를 이만큼(칸) 넘게 벗어나면 당겨 보는 단계 수.
    private const int PullSteps = 6;

    // 당겨도 막히면 이 반경(칸) 안의 빈 칸을 찾는다.
    private const int SnapRadius = 3;

    private readonly List<Vector2> _points = new();
    private readonly bool _flying;
    private readonly float _bodyRadius;

    private FieldPathMap _path;

    public IReadOnlyList<Vector2> Points => _points;
    public bool IsValid => _points.Count >= 2;

    /// <summary>지점 수가 이만큼마다 한 번 잠깐 선다.</summary>
    public int PauseEvery { get; }

    private SquadPatrolRoute(bool flying, float bodyRadius, int pauseEvery)
    {
        _flying = flying;
        _bodyRadius = bodyRadius;
        PauseEvery = pauseEvery;
    }

    /// <param name="seedCell">회전을 정하는 칸 — 맵의 소대 자리. 둘째 소대도 같은 칸을 넘겨 모양을 맞춘다.</param>
    public static SquadPatrolRoute Build(Vector2 home, Vector2Int seedCell, PatrolShapeType shape, float radius, float bodyRadius, bool flying)
    {
        var route = new SquadPatrolRoute(flying, bodyRadius, shape == PatrolShapeType.FigureEight ? 5 : 4);
        if (radius <= 0f) return route;

        uint hash = Hash(seedCell);
        float rotation = (hash % 360u) * Mathf.Deg2Rad;
        bool reverse = (hash >> 9 & 1u) == 1u;

        var raw = new List<Vector2>();
        Shape(shape, radius, raw);
        if (reverse) raw.Reverse();

        float cos = Mathf.Cos(rotation);
        float sin = Mathf.Sin(rotation);

        MapGrid grid = MapGrid.Current;
        FieldPathMap fromHome = null;
        if (grid != null)
        {
            fromHome = Scratch(grid, flying);
            fromHome.Build(grid.WorldToCell(home));
        }

        for (int i = 0; i < raw.Count; i++)
        {
            Vector2 local = raw[i];
            Vector2 at = home + new Vector2(local.x * cos - local.y * sin, local.x * sin + local.y * cos);

            if (grid == null)
            {
                route._points.Add(at);
                continue;
            }

            if (!route.TrySnap(grid, home, at, out Vector2 snapped)) continue;
            if (fromHome.DistanceAt(grid.WorldToCell(snapped)) == int.MaxValue) continue;

            // 당기다 바로 앞 지점과 겹치면 하나로.
            if (route._points.Count > 0 && (route._points[route._points.Count - 1] - snapped).sqrMagnitude < 4f) continue;
            route._points.Add(snapped);
        }

        return route;
    }

    // 고리 만들 때 쓰는 길 지도 — 소대마다 새로 만들지 않고 맵·걷기/비행별로 한 장을 다시 깐다(창 크기라 싸다).
    private static readonly FieldPathMap[] s_scratch = new FieldPathMap[2];
    private static MapGrid s_scratchGrid;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ReleaseScratch();

    /// <summary>공용 길 지도를 놓는다 — 필드가 내려갈 때(<see cref="FieldMap"/> OnDestroy). 지난 격자를 붙잡고 있지 않게.</summary>
    public static void ReleaseScratch()
    {
        s_scratch[0] = s_scratch[1] = null;
        s_scratchGrid = null;
    }

    private static FieldPathMap Scratch(MapGrid grid, bool flying)
    {
        if (s_scratchGrid != grid)
        {
            s_scratchGrid = grid;
            s_scratch[0] = s_scratch[1] = null;
        }

        int i = flying ? 1 : 0;
        return s_scratch[i] ??= new FieldPathMap(grid, flying);
    }

    /// <summary>가장 가까운 지점 — 곧장 갈 수 있는 것을 먼저. 없으면 그냥 가장 가까운 것.</summary>
    public int NearestIndex(Vector2 from)
    {
        MapGrid grid = MapGrid.Current;
        int best = -1, any = 0;
        float bestDistance = float.PositiveInfinity, anyDistance = float.PositiveInfinity;

        for (int i = 0; i < _points.Count; i++)
        {
            float d = (_points[i] - from).sqrMagnitude;
            if (d < anyDistance)
            {
                anyDistance = d;
                any = i;
            }

            if (d < bestDistance && (grid == null || FieldPaths.IsClear(grid, from, _points[i], _bodyRadius, _flying)))
            {
                bestDistance = d;
                best = i;
            }
        }

        return best >= 0 ? best : any;
    }

    /// <summary>지점 <paramref name="index"/>로 갈 방향(단위 아님). 곧장 막히면 길 지도.</summary>
    public Vector2 DirectionTo(int index, Vector2 from)
    {
        Vector2 goal = _points[index];
        Vector2 straight = goal - from;

        MapGrid grid = MapGrid.Current;
        if (grid == null || FieldPaths.IsClear(grid, from, goal, _bodyRadius, _flying)) return straight;

        Vector2Int goalCell = grid.WorldToCell(goal);
        _path ??= new FieldPathMap(grid, _flying);
        if (_path.Target != goalCell || _path.BuiltVersion != grid.Version) _path.Build(goalCell);

        Vector2Int cell = grid.WorldToCell(from);
        if (!_path.TryNext(cell, out Vector2Int next)) return straight;

        // 곧장 갈 수 있는 가장 먼 칸까지 — 칸마다 꺾이지 않게.
        Vector2 best = grid.CellCenter(next);
        for (int i = 1; i < 8; i++)
        {
            if (!_path.TryNext(next, out next)) break;

            Vector2 center = grid.CellCenter(next);
            if (!FieldPaths.IsClear(grid, from, center, _bodyRadius, _flying)) break;
            best = center;
        }

        return best - from;
    }

    // 막힌 지점 → 집 쪽으로 당긴다 → 그래도 막히면 둘레 빈 칸.
    private bool TrySnap(MapGrid grid, Vector2 home, Vector2 at, out Vector2 snapped)
    {
        for (int step = 0; step <= PullSteps; step++)
        {
            snapped = Vector2.Lerp(at, home, step / (float)(PullSteps * 2));
            if (IsStandable(grid, snapped)) return true;
        }

        Vector2Int center = grid.WorldToCell(at);
        for (int r = 1; r <= SnapRadius; r++)
        for (int dy = -r; dy <= r; dy++)
        for (int dx = -r; dx <= r; dx++)
        {
            if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;

            Vector2Int cell = new(center.x + dx, center.y + dy);
            if (!grid.Contains(cell)) continue;

            snapped = grid.CellCenter(cell);
            if (IsStandable(grid, snapped)) return true;
        }

        snapped = at;
        return false;
    }

    private bool IsStandable(MapGrid grid, Vector2 at)
    {
        if (!grid.Contains(grid.WorldToCell(at))) return false;
        if (grid.OverlapsWall(at, _bodyRadius)) return false;
        return _flying || grid.At(at) != TerrainType.Chasm;
    }

    // 집 기준 좌표, 도는 순서대로.
    private static void Shape(PatrolShapeType shape, float r, List<Vector2> into)
    {
        switch (shape)
        {
            case PatrolShapeType.Square:
                into.Add(new Vector2(r, 0f));
                into.Add(new Vector2(r, r));
                into.Add(new Vector2(0f, r));
                into.Add(new Vector2(-r, r));
                into.Add(new Vector2(-r, 0f));
                into.Add(new Vector2(-r, -r));
                into.Add(new Vector2(0f, -r));
                into.Add(new Vector2(r, -r));
                break;

            case PatrolShapeType.FigureEight:
                // 제르노 렘니스케이트 — x = r·cos t, y = r·sin t·cos t. 가운데(집)를 두 번 지난다.
                const int Count = 10;
                for (int i = 0; i < Count; i++)
                {
                    float t = i * Mathf.PI * 2f / Count + Mathf.PI * 0.5f;
                    into.Add(new Vector2(r * Mathf.Cos(t), r * Mathf.Sin(t) * Mathf.Cos(t)));
                }
                break;

            default:
                for (int i = 0; i < 8; i++)
                {
                    float t = i * Mathf.PI * 2f / 8;
                    into.Add(new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r);
                }
                break;
        }
    }

    // 칸 → 정수 해시(시드 대신). 플랫폼·실행마다 같다.
    private static uint Hash(Vector2Int cell)
    {
        unchecked
        {
            uint h = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u;
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return h;
        }
    }
}
