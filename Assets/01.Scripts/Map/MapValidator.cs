using System.Collections.Generic;
using UnityEngine;

/// <summary>검사 결과 한 줄. 칸이 있으면 에디터가 그 칸을 표시하고 누르면 카메라가 간다.</summary>
public struct MapIssue
{
    public bool Error;
    public string Message;
    public bool HasCell;
    public Vector2Int Cell;

    public static MapIssue At(bool error, string message, Vector2Int cell) => new() { Error = error, Message = message, HasCell = true, Cell = cell };
    public static MapIssue Plain(bool error, string message) => new() { Error = error, Message = message };
}

/// <summary>
/// 맵 검사 — 맵 에디터(검사·시험 출격)와 출격(맵 파일 고르기·지역 맵 읽기)이 같은 것을 돌린다. 오류가 있으면 출격하지 않는다.
/// 2048² 맵에서도 한 번에 끝나게 칸마다 상수 일만 한다(좁은 곳 = 누적 합).
/// </summary>
public static class MapValidator
{
    /// <summary>길의 최소 폭(칸).</summary>
    public const int MinPathWidth = 4;

    public static void Validate(MapDataSO map, List<string> errors, List<string> warnings)
    {
        var issues = new List<MapIssue>();
        Validate(map, issues);
        for (int i = 0; i < issues.Count; i++) (issues[i].Error ? errors : warnings).Add(issues[i].Message);
    }

    public static bool HasError(List<MapIssue> issues)
    {
        for (int i = 0; i < issues.Count; i++)
            if (issues[i].Error) return true;
        return false;
    }

    public static void Validate(MapDataSO map, List<MapIssue> issues)
    {
        if (map == null || !map.IsValid) { issues.Add(MapIssue.Plain(true, Localization.Get("ui.mapValid.noTerrain", "지형이 비어 있다"))); return; }

        int w = map.Width, h = map.Height;
        byte[] cells = map.Terrain;

        CheckLeak(map, issues);

        if (map.Spawns.Count == 0) issues.Add(MapIssue.Plain(true, Localization.Get("ui.mapValid.noSpawn", "출격 자리가 없다")));
        if (map.Extractions.Count == 0) issues.Add(MapIssue.Plain(true, Localization.Get("ui.mapValid.noExtraction", "탈출 지점이 없다")));

        CheckSpots(map, issues);

        if (map.Spawns.Count > 0)
        {
            bool[] walk = Flood(map, false);
            bool[] glide = Flood(map, true);

            for (int i = 0; i < map.Extractions.Count; i++)
            {
                Vector2Int cell = map.Extractions[i];
                if (!Inside(cell, w, h)) continue;
                int index = cell.y * w + cell.x;

                if (!glide[index]) issues.Add(MapIssue.At(true, Localization.Format("ui.mapValid.noPath", "출격 자리에서 탈출 지점 {0}까지 길이 없다", cell), cell));
                else if (!walk[index]) issues.Add(MapIssue.At(false, Localization.Format("ui.mapValid.chasmOnly", "탈출 지점 {0}은 구렁을 건너야만 갈 수 있다", cell), cell));
            }

            for (int i = 0; i < map.Enemies.Count; i++)
            {
                Vector2Int cell = map.Enemies[i].cell;
                if (Inside(cell, w, h) && !glide[cell.y * w + cell.x]) issues.Add(MapIssue.At(false, Localization.Format("ui.mapValid.enemyUnreachable", "적 자리 {0}에 닿는 길이 없다", cell), cell));
            }
        }

        CheckNarrow(cells, w, h, issues);
    }

    private static bool Inside(Vector2Int c, int w, int h) => c.x >= 0 && c.y >= 0 && c.x < w && c.y < h;

    private static bool IsWall(byte cell) => ((TerrainType)cell).IsWall();

    // 다닐 수 있는 칸이 맵 끝이나 안 그린 칸에 닿으면 외벽이 뚫린 것이다.
    private static void CheckLeak(MapDataSO map, List<MapIssue> issues)
    {
        int count = 0;
        Vector2Int first = Vector2Int.zero;
        int w = map.Width, h = map.Height;
        byte[] t = map.Terrain;

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (IsWall(t[y * w + x])) continue;

            bool leak = false;
            for (int dy = -1; dy <= 1 && !leak; dy++)
            for (int dx = -1; dx <= 1 && !leak; dx++)
            {
                int nx = x + dx, ny = y + dy;
                leak = nx < 0 || ny < 0 || nx >= w || ny >= h || t[ny * w + nx] == (byte)TerrainType.Empty;
            }

            if (!leak) continue;
            if (count++ == 0) first = new Vector2Int(x, y);
        }

        if (count > 0) issues.Add(MapIssue.At(true, Localization.Format("ui.mapValid.wallBreach", "외벽이 뚫렸다 — {0}칸, 첫 자리 {1}", count, first), first));
    }

    private static void CheckSpots(MapDataSO map, List<MapIssue> issues)
    {
        System.Action<Vector2Int, string> floor = (cell, what) =>
        {
            if (!Inside(cell, map.Width, map.Height) || map.Terrain[cell.y * map.Width + cell.x] != (byte)TerrainType.Floor)
                issues.Add(MapIssue.At(true, Localization.Format("ui.mapValid.notOnFloor", "{0} {1}이 바닥 위가 아니다", what, cell), cell));
        };

        foreach (Vector2Int c in map.Spawns) floor(c, Localization.Get("ui.mapValid.spawn", "출격 자리"));
        foreach (Vector2Int c in map.Extractions) floor(c, Localization.Get("ui.mapValid.extraction", "탈출 지점"));
        foreach (MapDataSO.OreSpot o in map.Ores)
        {
            floor(o.cell, Localization.Get("ui.mapValid.ore", "광석"));
            if (o.ore == null) issues.Add(MapIssue.At(true, Localization.Format("ui.mapValid.oreEmpty", "광석 {0}의 종류가 비었다", o.cell), o.cell));
        }

        foreach (MapDataSO.EnemySpot e in map.Enemies)
        {
            floor(e.cell, Localization.Get("ui.mapValid.enemy", "적 자리"));
            if (e.unit == null && e.squad == null) issues.Add(MapIssue.At(true, Localization.Format("ui.mapValid.enemyEmpty", "적 자리 {0}의 종류가 비었다", e.cell), e.cell));
        }
    }

    /// <summary>출격 자리들에서 네 방향으로 닿는 칸. <paramref name="glide"/>면 구렁도 지난다.</summary>
    private static bool[] Flood(MapDataSO map, bool glide)
    {
        int w = map.Width, h = map.Height;
        byte[] t = map.Terrain;
        bool[] seen = new bool[w * h];
        var queue = new Queue<int>();

        System.Action<int, int> visit = (x, y) =>
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int i = y * w + x;
            if (seen[i]) return;

            var type = (TerrainType)t[i];
            if (type.IsWall() || (!glide && type == TerrainType.Chasm)) return;

            seen[i] = true;
            queue.Enqueue(i);
        };

        for (int i = 0; i < map.Spawns.Count; i++) visit(map.Spawns[i].x, map.Spawns[i].y);

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % w, y = i / w;
            visit(x + 1, y);
            visit(x - 1, y);
            visit(x, y + 1);
            visit(x, y - 1);
        }

        return seen;
    }

    // 4×4 빈 상자가 한 번도 덮지 못한 바닥 = 좁은 곳. 벽 수 누적 합으로 상자마다 O(1),
    // 덮였나는 "왼쪽 아래가 [x-3..x]×[y-3..y]에 있는 빈 상자" 수의 누적 합으로 칸마다 O(1).
    private static void CheckNarrow(byte[] cells, int w, int h, List<MapIssue> issues)
    {
        const int n = MinPathWidth;
        int sw = w + 1;
        var sum = new int[sw * (h + 1)];

        for (int y = 0; y < h; y++)
        {
            int row = 0;
            for (int x = 0; x < w; x++)
            {
                if (IsWall(cells[y * w + x])) row++;
                sum[(y + 1) * sw + x + 1] = sum[y * sw + x + 1] + row;
            }
        }

        // sum을 다시 써서 "열린 상자 시작점" 누적 합으로 바꾼다 — 먼저 시작점 표를 만든다.
        var open = new bool[w * h];
        for (int y = 0; y + n <= h; y++)
        for (int x = 0; x + n <= w; x++)
        {
            int walls = sum[(y + n) * sw + x + n] - sum[y * sw + x + n] - sum[(y + n) * sw + x] + sum[y * sw + x];
            open[y * w + x] = walls == 0;
        }

        for (int y = 0; y < h; y++)
        {
            int row = 0;
            for (int x = 0; x < w; x++)
            {
                if (open[y * w + x]) row++;
                sum[(y + 1) * sw + x + 1] = sum[y * sw + x + 1] + row;
            }
        }

        int count = 0;
        Vector2Int first = Vector2Int.zero;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (IsWall(cells[y * w + x])) continue;

            int x0 = Mathf.Max(0, x - n + 1), y0 = Mathf.Max(0, y - n + 1);
            int x1 = x + 1, y1 = y + 1;
            int boxes = sum[y1 * sw + x1] - sum[y0 * sw + x1] - sum[y1 * sw + x0] + sum[y0 * sw + x0];
            if (boxes > 0) continue;

            if (count++ == 0) first = new Vector2Int(x, y);
        }

        if (count > 0) issues.Add(MapIssue.At(false, Localization.Format("ui.mapValid.narrow", "{0}칸보다 좁은 곳 — {1}칸, 첫 자리 {2}", n, count, first), first));
    }
}
