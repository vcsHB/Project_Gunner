using System.Collections.Generic;
using UnityEngine;

/// <summary>맵 치트. 공개 API만 부른다 — <see cref="FieldMap"/>, <see cref="MapGrid"/>, <see cref="MapBlocks"/>, <see cref="HudFieldMinimap"/>, <see cref="FieldEnemySpawner"/>.</summary>
internal static class MapCheats
{
    private const string Category = "맵";

    [CheatInfo(Category)]
    private static string Info()
    {
        FieldMap map = FieldMap.Current;
        if (map == null || map.Grid == null) return "필드 맵 없음(필드에서만)";

        MapGrid grid = map.Grid;
        Player me = PlayerPilot.LocalMecha;
        string cell = me != null ? grid.WorldToCell(me.transform.position).ToString() : "-";
        int blocks = map.Blocks != null ? map.Blocks.Count : 0;
        return $"{(map.Data != null ? map.Data.DisplayName : "?")} {grid.Width}×{grid.Height} · 내 칸 {cell} · 설치 블록 {blocks}";
    }

    [Cheat(Category, "맵 전부 밝히기", Order = 1, Tooltip = "필드 미니맵·전체 지도의 안개를 걷는다")]
    private static void RevealAll()
    {
        if (HudFieldMinimap.Current == null) { Debug.LogWarning("[Cheat] 필드 미니맵이 없다."); return; }
        HudFieldMinimap.Current.RevealAll();
        ContractTracker tracker = Object.FindFirstObjectByType<ContractTracker>();
        if (tracker != null) tracker.RunScan.ScanAll();
    }

    [Cheat(Category, "탈출 지점으로 이동", Order = 2, Tooltip = "index번째 탈출 지점으로 순간이동")]
    private static void GoToExtraction(int index = 0)
    {
        FieldMap map = FieldMap.Current;
        if (map == null || map.Data == null || map.Grid == null || map.Data.Extractions.Count == 0)
        {
            Debug.LogWarning("[Cheat] 탈출 지점이 없다.");
            return;
        }

        index = Mathf.Clamp(index, 0, map.Data.Extractions.Count - 1);
        map.Teleport(map.Grid.CellCenter(map.Data.Extractions[index]));
    }

    [Cheat(Category, "적 자리 전부 깨우기", Order = 3, Tooltip = "맵의 적 자리를 거리와 상관없이 모두 채운다")]
    private static void WakeAllEnemies()
    {
        FieldEnemySpawner spawner = Object.FindFirstObjectByType<FieldEnemySpawner>();
        if (spawner == null) { Debug.LogWarning("[Cheat] 적 스포너가 없다."); return; }

        spawner.SpawnAll();
        Debug.Log($"[Cheat] 적 자리 {spawner.SpawnedCount}/{spawner.SiteCount}");
    }

    [Cheat(Category, "조준점 칸의 지형 바꾸기", Order = 4, Tooltip = "0 비어 있음 · 1 바닥 · 2 외벽 · 3 약한 벽 · 4 구렁 · 5 설치 블록")]
    private static void SetAimedCell(int terrain = 1)
    {
        FieldMap map = FieldMap.Current;
        Player me = PlayerPilot.LocalMecha;
        PlayerAimController aim = me != null ? me.GetCompo<PlayerAimController>() : null;
        if (map == null || map.Grid == null || aim == null) return;

        Vector2Int cell = map.Grid.WorldToCell(aim.PointerPosition);
        TerrainType type = (TerrainType)Mathf.Clamp(terrain, 0, 5);

        if (map.Blocks != null && map.Grid.Get(cell) == TerrainType.Block) map.Blocks.Dig(cell);
        if (type == TerrainType.Block && map.Blocks != null)
        {
            map.Grid.Set(cell, TerrainType.Floor);
            map.Blocks.Place(cell, ItemStack.Empty);
        }
        else map.Grid.Set(cell, type);

        Debug.Log($"[Cheat] {cell} → {map.Grid.Get(cell)}");
    }

    [Cheat(Category, "랜덤 시험 맵", Order = 5, Tooltip = "같은 seed면 같은 맵. 외벽 테두리, 약한 벽·외벽·구렁 덩어리, 가운데 출격, 모서리 탈출 둘")]
    private static void RandomTestMap(int seed = 1)
    {
        FieldMap map = FieldMap.Current;
        if (map == null) { Debug.LogWarning("[Cheat] 필드 맵이 없다."); return; }

        const int w = 80, h = 60;
        SeededRandomSource rng = new(seed);
        byte[] terrain = new byte[w * h];

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                terrain[y * w + x] = (byte)(x == 0 || y == 0 || x == w - 1 || y == h - 1 ? TerrainType.OuterWall : TerrainType.Floor);

        for (int i = 0; i < 40; i++)
        {
            int bw = rng.Range(2, 8), bh = rng.Range(2, 8);
            int bx = rng.Range(1, w - 1 - bw), by = rng.Range(1, h - 1 - bh);
            int roll = rng.Range(0, 10);
            TerrainType type = roll < 5 ? TerrainType.WeakWall : roll < 8 ? TerrainType.OuterWall : TerrainType.Chasm;
            for (int y = by; y < by + bh; y++)
                for (int x = bx; x < bx + bw; x++)
                    terrain[y * w + x] = (byte)type;
        }

        Vector2Int spawn = new(w / 2, h / 2);
        List<Vector2Int> extractions = new() { new Vector2Int(4, 4), new Vector2Int(w - 5, h - 5) };
        ClearAround(terrain, w, spawn, 4);
        for (int i = 0; i < extractions.Count; i++) ClearAround(terrain, w, extractions[i], 3);

        MapDataSO data = ScriptableObject.CreateInstance<MapDataSO>();
        data.name = $"RandomTestMap_{seed}";
        data.Write($"시험 맵 {seed}", w, h, new Vector2Int(-w / 2, -h / 2), terrain,
            new List<Vector2Int> { spawn }, extractions, new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());
        map.Load(data);
    }

    [Cheat(Category, "맵 파일 목록", Order = 6, Tooltip = "내장(StreamingAssets/Maps)과 내 맵 폴더의 .gmap — 번호는 '다음 출격 맵'에 쓴다")]
    private static void ListMapFiles()
    {
        var files = new List<MapLibrary.Entry>();
        MapLibrary.List(files);
        var sb = new System.Text.StringBuilder($"[Cheat] 맵 파일 {files.Count}개");
        for (int i = 0; i < files.Count; i++)
            sb.Append($"\n{i}: {files[i].FileName} ({(files[i].BuiltIn ? "내장" : "내 맵")})");
        if (SortieMap.PendingName != null) sb.Append($"\n다음 출격: {SortieMap.PendingName}");
        Debug.Log(sb.ToString());
    }

    [Cheat(Category, "다음 출격 맵", Order = 7, Tooltip = "'맵 파일 목록'의 번호. 다음 출격 한 번만 그 파일로(지역 기록 없이). -1 = 무르기")]
    private static void ChooseSortieMap(int index = 0)
    {
        if (SortieMap.IsTest) { Debug.LogWarning("[Cheat] 시험 출격 중에는 출격 맵을 고를 수 없다."); return; }

        if (index < 0)
        {
            SortieMap.ClearPending();
            Debug.Log("[Cheat] 다음 출격 맵 무름 — 지역 맵으로");
            return;
        }

        var files = new List<MapLibrary.Entry>();
        MapLibrary.List(files);
        if (index >= files.Count) { Debug.LogWarning($"[Cheat] 맵 파일 {index}번이 없다({files.Count}개)."); return; }

        if (SortieMap.ChooseFile(files[index].Path)) Debug.Log($"[Cheat] 다음 출격 맵 = {files[index].FileName}");
    }

    private static void ClearAround(byte[] terrain, int w, Vector2Int c, int r)
    {
        int h = terrain.Length / w;
        for (int y = Mathf.Max(1, c.y - r); y <= Mathf.Min(h - 2, c.y + r); y++)
            for (int x = Mathf.Max(1, c.x - r); x <= Mathf.Min(w - 2, c.x + r); x++)
                terrain[y * w + x] = (byte)TerrainType.Floor;
    }
}
