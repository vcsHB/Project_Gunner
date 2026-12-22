using System.Collections.Generic;
using UnityEngine;

/// <summary>맵 검사. 굽기가 부르고, 결과를 에디터가 콘솔에 띄운다. 오류가 있으면 굽지 않는다.</summary>
public static class MapValidator
{
    /// <summary>길의 최소 폭(칸).</summary>
    public const int MinPathWidth = 4;

    public static void Validate(MapDataSO map, List<string> errors, List<string> warnings)
    {
        if (!map.IsValid) { errors.Add("지형이 비어 있다"); return; }

        int w = map.Width, h = map.Height;
        byte[] cells = map.Terrain;

        CheckLeak(map, errors);

        if (map.Spawns.Count == 0) errors.Add("출격 자리가 없다");
        if (map.Extractions.Count == 0) errors.Add("탈출 지점이 없다");

        CheckSpots(map, errors);

        if (map.Spawns.Count > 0)
        {
            bool[] walk = Flood(map, false);
            bool[] glide = Flood(map, true);

            for (int i = 0; i < map.Extractions.Count; i++)
            {
                Vector2Int cell = map.Extractions[i];
                if (!Inside(cell, w, h)) continue;
                int index = cell.y * w + cell.x;

                if (!glide[index]) errors.Add($"출격 자리에서 탈출 지점 {cell}까지 길이 없다");
                else if (!walk[index]) warnings.Add($"탈출 지점 {cell}은 구렁을 건너야만 갈 수 있다");
            }

            for (int i = 0; i < map.Enemies.Count; i++)
            {
                Vector2Int cell = map.Enemies[i].cell;
                if (Inside(cell, w, h) && !glide[cell.y * w + cell.x]) warnings.Add($"적 자리 {cell}에 닿는 길이 없다");
            }
        }

        CheckNarrow(cells, w, h, warnings);
    }

    private static bool Inside(Vector2Int c, int w, int h) => c.x >= 0 && c.y >= 0 && c.x < w && c.y < h;

    private static bool IsWall(byte cell) => ((TerrainType)cell).IsWall();

    // 다닐 수 있는 칸이 맵 끝이나 안 그린 칸에 닿으면 외벽이 뚫린 것이다.
    private static void CheckLeak(MapDataSO map, List<string> errors)
    {
        int count = 0;
        Vector2Int first = default;

        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            if (((TerrainType)map.Terrain[y * map.Width + x]).IsWall()) continue;

            bool leak = false;
            for (int dy = -1; dy <= 1 && !leak; dy++)
            for (int dx = -1; dx <= 1 && !leak; dx++)
            {
                int nx = x + dx, ny = y + dy;
                leak = nx < 0 || ny < 0 || nx >= map.Width || ny >= map.Height || map.Terrain[ny * map.Width + nx] == (byte)TerrainType.Empty;
            }

            if (!leak) continue;
            if (count++ == 0) first = new Vector2Int(x, y);
        }

        if (count > 0) errors.Add($"외벽이 뚫렸다 — {count}칸, 첫 자리 {first}");
    }

    private static void CheckSpots(MapDataSO map, List<string> errors)
    {
        void Floor(Vector2Int cell, string what)
        {
            if (!Inside(cell, map.Width, map.Height) || map.Terrain[cell.y * map.Width + cell.x] != (byte)TerrainType.Floor)
                errors.Add($"{what} {cell}이 바닥 위가 아니다");
        }

        foreach (Vector2Int c in map.Spawns) Floor(c, "출격 자리");
        foreach (Vector2Int c in map.Extractions) Floor(c, "탈출 지점");
        foreach (MapDataSO.OreSpot o in map.Ores)
        {
            Floor(o.cell, "광석");
            if (o.ore == null) errors.Add($"광석 {o.cell}의 종류가 비었다");
        }

        foreach (MapDataSO.EnemySpot e in map.Enemies)
        {
            Floor(e.cell, "적 자리");
            if (e.unit == null && e.squad == null) errors.Add($"적 자리 {e.cell}의 종류가 비었다");
        }
    }

    /// <summary>첫 출격 자리에서 네 방향으로 닿는 칸. <paramref name="glide"/>면 구렁도 지난다.</summary>
    private static bool[] Flood(MapDataSO map, bool glide)
    {
        int w = map.Width, h = map.Height;
        bool[] seen = new bool[w * h];
        Queue<int> queue = new();

        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int i = y * w + x;
            if (seen[i]) return;

            TerrainType t = (TerrainType)map.Terrain[i];
            if (t.IsWall() || (!glide && t == TerrainType.Chasm)) return;

            seen[i] = true;
            queue.Enqueue(i);
        }

        for (int i = 0; i < map.Spawns.Count; i++) Visit(map.Spawns[i].x, map.Spawns[i].y);

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % w, y = i / w;
            Visit(x + 1, y);
            Visit(x - 1, y);
            Visit(x, y + 1);
            Visit(x, y - 1);
        }

        return seen;
    }

    // 4×4 빈 상자가 한 번도 덮지 못한 바닥 = 좁은 곳.
    private static void CheckNarrow(byte[] cells, int w, int h, List<string> warnings)
    {
        bool[] wide = new bool[w * h];

        for (int y = 0; y + MinPathWidth <= h; y++)
        for (int x = 0; x + MinPathWidth <= w; x++)
        {
            bool open = true;
            for (int dy = 0; dy < MinPathWidth && open; dy++)
            for (int dx = 0; dx < MinPathWidth && open; dx++)
                open = !IsWall(cells[(y + dy) * w + x + dx]);

            if (!open) continue;

            for (int dy = 0; dy < MinPathWidth; dy++)
            for (int dx = 0; dx < MinPathWidth; dx++)
                wide[(y + dy) * w + x + dx] = true;
        }

        int count = 0;
        Vector2Int first = default;
        for (int i = 0; i < cells.Length; i++)
        {
            if (IsWall(cells[i]) || wide[i]) continue;
            if (count++ == 0) first = new Vector2Int(i % w, i / w);
        }

        if (count > 0) warnings.Add($"{MinPathWidth}칸보다 좁은 곳 — {count}칸, 첫 자리 {first}");
    }
}
