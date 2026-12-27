using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 판 중에 바뀐 칸을 정수 줄로 — 협동 필드 블럭 맞춤(<see cref="NetWorldTransport"/>). 씬 없이 돈다(테스트).
/// 한 칸 = <see cref="Stride"/>개: x, y, 지형(<see cref="TerrainType"/>), 블록 내구도, 돌려줄 재료 Id, 개수.
/// 전체(full) = 처음 맵(<see cref="MapDataSO.Terrain"/>)과 다른 칸 + 설치 블록 전부. 받는 쪽은 목록에 없는 바뀐 칸을 처음으로 되돌린다.
/// </summary>
public static class MapBlockDiff
{
    public const int Stride = 6;

    private static readonly List<Vector2Int> s_cells = new();
    private static readonly HashSet<Vector2Int> s_listed = new();

    /// <summary>칸 하나의 지금 상태를 붙인다.</summary>
    public static void Pack(List<int> into, MapBlocks blocks, Vector2Int cell)
    {
        blocks.TryGetBlock(cell, out int health, out ItemStack refund);
        into.Add(cell.x);
        into.Add(cell.y);
        into.Add((int)blocks.Grid.Get(cell));
        into.Add(health);
        into.Add((int)refund.itemId);
        into.Add(refund.count);
    }

    /// <summary>처음 맵과 다른 칸 전부(설치 블록 포함).</summary>
    public static void CaptureFull(MapBlocks blocks, byte[] original, List<int> into)
    {
        into.Clear();
        MapGrid grid = blocks.Grid;
        if (original == null || original.Length != grid.Width * grid.Height) return;

        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            var cell = new Vector2Int(x, y);
            if ((byte)grid.Get(cell) != original[y * grid.Width + x] || blocks.HealthOf(cell) > 0) Pack(into, blocks, cell);
        }
    }

    /// <summary>
    /// 받은 줄을 쓴다. full이면 목록에 없는데 처음과 다른 칸·블록은 처음으로. 잘못된 칸·지형은 건너뛴다. 쓴 칸 수.
    /// </summary>
    public static int Apply(MapBlocks blocks, byte[] original, List<int> list, bool full)
    {
        if (blocks == null || list == null) return 0;
        MapGrid grid = blocks.Grid;
        int applied = 0;

        if (full && original != null && original.Length == grid.Width * grid.Height)
        {
            s_listed.Clear();
            for (int i = 0; i + Stride <= list.Count; i += Stride) s_listed.Add(new Vector2Int(list[i], list[i + 1]));

            // 처음과 다른 칸 + 블록 기록 — 목록에 없으면 되돌린다.
            blocks.CollectBlocks(s_cells);
            for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
                if ((byte)grid.Get(x, y) != original[y * grid.Width + x]) s_cells.Add(new Vector2Int(x, y));

            for (int i = 0; i < s_cells.Count; i++)
            {
                Vector2Int cell = s_cells[i];
                if (s_listed.Contains(cell)) continue;
                TerrainType first = (TerrainType)original[cell.y * grid.Width + cell.x];
                if (grid.Get(cell) == first && blocks.HealthOf(cell) <= 0) continue;
                blocks.ApplyRemote(cell, first, 0, ItemStack.Empty);
                applied++;
            }
            s_cells.Clear();
            s_listed.Clear();
        }

        for (int i = 0; i + Stride <= list.Count; i += Stride)
        {
            var cell = new Vector2Int(list[i], list[i + 1]);
            int terrain = list[i + 2];
            if (!grid.Contains(cell) || !Enum.IsDefined(typeof(TerrainType), (byte)terrain)) continue;

            int count = list[i + 5];
            ItemStack refund = list[i + 4] > 0 && count > 0 ? new ItemStack((uint)list[i + 4], count) : ItemStack.Empty;
            blocks.ApplyRemote(cell, (TerrainType)terrain, list[i + 3], refund);
            applied++;
        }

        return applied;
    }
}
