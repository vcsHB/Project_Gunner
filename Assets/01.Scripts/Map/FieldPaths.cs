using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 필드 적의 길 찾기 창구. 노리는 대상마다 길 지도(<see cref="FieldPathMap"/>)를 걷기·비행 한 장씩 두고 모든 적이 나눠 쓴다.
/// 물어볼 때만, 대상이 칸을 옮겼거나 땅이 바뀌었을 때만 다시 깐다. 맵이 없으면(주둔지) 직진.
/// </summary>
public static class FieldPaths
{
    private struct Entry
    {
        public FieldPathMap map;
        public float builtAt;
    }

    // 대상이 빨리 움직여도 이보다 자주 다시 깔지 않는다(초).
    private const float RebuildInterval = 0.2f;

    // 길을 이만큼(칸) 앞까지 보고 곧장 갈 수 있는 가장 먼 칸으로 간다 — 칸마다 꺾이지 않게.
    private const int LookAhead = 8;

    private static readonly Dictionary<(TargetBase target, bool flying), Entry> s_maps = new();

    // 지도를 깐 격자. 맵이 바뀌면(새 판) 전부 버린다.
    private static MapGrid s_grid;

    /// <summary>지금까지 지도를 깐 횟수(치트 정보).</summary>
    public static int BuildCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_maps.Clear();
        BuildCount = 0;
        s_grid = null;
    }

    /// <summary><paramref name="from"/>에서 대상까지 갈 방향(단위 벡터 아님). 길이 없으면 직진.</summary>
    public static Vector2 DirectionTo(TargetBase target, Vector2 from, float radius, bool flying)
    {
        Vector2 goal = target.AimPosition;
        Vector2 straight = goal - from;

        MapGrid grid = MapGrid.Current;
        if (grid == null || IsClear(grid, from, goal, radius, flying)) return straight;

        FieldPathMap map = MapFor(grid, target, goal, flying);
        Vector2Int cell = grid.WorldToCell(from);
        if (!map.TryNext(cell, out Vector2Int next)) return straight;

        Vector2 best = grid.CellCenter(next);
        for (int i = 1; i < LookAhead; i++)
        {
            if (!map.TryNext(next, out next)) break;

            Vector2 center = grid.CellCenter(next);
            if (!IsClear(grid, from, center, radius, flying)) break;
            best = center;
        }

        return best - from;
    }

    /// <summary>폭이 있는 몸이 곧장 갈 수 있나. 걷는 몸은 구렁도 막힌 것으로 본다.</summary>
    public static bool IsClear(MapGrid grid, Vector2 from, Vector2 to, float radius, bool flying)
    {
        Vector2 delta = to - from;
        if (delta.sqrMagnitude < 1e-4f) return true;

        // 벽에 붙은 몸도 벽을 따라 갈 수는 있어야 한다 — 폭을 조금 줄여 본다.
        Vector2 side = new Vector2(-delta.y, delta.x).normalized * (radius * 0.85f);
        if (grid.Raycast(from + side, to + side, out _) || grid.Raycast(from - side, to - side, out _)) return false;
        if (flying) return true;

        int steps = Mathf.CeilToInt(delta.magnitude * 2f);
        for (int i = 1; i <= steps; i++)
            if (grid.At(from + delta * (i / (float)steps)) == TerrainType.Chasm) return false;

        return true;
    }

    private static FieldPathMap MapFor(MapGrid grid, TargetBase target, Vector2 goal, bool flying)
    {
        if (s_grid != grid)
        {
            s_maps.Clear();
            s_grid = grid;
        }

        Vector2Int cell = grid.WorldToCell(goal);
        var key = (target, flying);

        if (!s_maps.TryGetValue(key, out Entry entry))
        {
            Prune();
            entry = new Entry { map = new FieldPathMap(grid, flying), builtAt = float.NegativeInfinity };
        }

        bool stale = entry.map.Target != cell || entry.map.BuiltVersion != grid.Version;
        if (stale && Time.time - entry.builtAt >= RebuildInterval)
        {
            entry.map.Build(cell);
            entry.builtAt = Time.time;
            BuildCount++;
        }

        s_maps[key] = entry;
        return entry.map;
    }

    // 사라진 대상의 지도를 치운다.
    private static void Prune()
    {
        List<(TargetBase, bool)> dead = null;
        foreach (var key in s_maps.Keys)
            if (key.target == null) (dead ??= new()).Add(key);

        if (dead == null) return;
        for (int i = 0; i < dead.Count; i++) s_maps.Remove(dead[i]);
    }
}
