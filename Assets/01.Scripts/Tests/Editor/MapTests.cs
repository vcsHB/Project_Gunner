using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>맵 판정 회귀 — <see cref="MapGrid"/>·<see cref="MapBlocks"/>·<see cref="FieldPathMap"/>·<see cref="MapValidator"/>. 씬·플레이 모드 없이.</summary>
public class MapTests
{
    private readonly List<Object> _made = new();

    [TearDown]
    public void TearDown()
    {
        for (int i = 0; i < _made.Count; i++) Object.DestroyImmediate(_made[i]);
        _made.Clear();
    }

    // 외벽으로 두른 w×h 바닥. 가운데 세로줄(x = wallX)을 type으로 채운다(-1이면 없음).
    private MapDataSO Make(int w, int h, int wallX = -1, TerrainType wall = TerrainType.OuterWall, int gapY = -1)
    {
        var terrain = new byte[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
            TerrainType t = edge ? TerrainType.OuterWall : TerrainType.Floor;
            if (!edge && x == wallX && y != gapY) t = wall;
            terrain[y * w + x] = (byte)t;
        }

        var map = ScriptableObject.CreateInstance<MapDataSO>();
        _made.Add(map);
        map.Write("test", w, h, Vector2Int.zero, terrain,
            new List<Vector2Int> { new(3, h / 2) }, new List<Vector2Int> { new(w - 4, h / 2) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());
        return map;
    }

    [Test]
    public void Raycast_StopsAtWall_AndReportsCell()
    {
        var grid = new MapGrid(Make(20, 10, 10));
        Assert.IsTrue(grid.Raycast(new Vector2(3.5f, 5.5f), new Vector2(16.5f, 5.5f), out MapGrid.Hit hit));
        Assert.AreEqual(new Vector2Int(10, 5), hit.Cell);
        Assert.Less(hit.Point.x, 10f + 0.001f);
        Assert.AreEqual(-1f, hit.Normal.x, 0.001f);
    }

    [Test]
    public void Raycast_FastDiagonal_NeverSkipsWall()
    {
        var grid = new MapGrid(Make(40, 40, 20));
        for (int i = 0; i < 200; i++)
        {
            float y0 = 2f + i * 0.17f % 36f;
            float y1 = 2f + (i * 0.71f + 5f) % 36f;
            Assert.IsTrue(grid.Raycast(new Vector2(3.3f, y0), new Vector2(37.7f, y1), out _), $"ray {i} passed the wall");
        }
    }

    [Test]
    public void Chasm_DoesNotBlockShots()
    {
        var grid = new MapGrid(Make(20, 10, 10, TerrainType.Chasm));
        Assert.IsFalse(grid.Raycast(new Vector2(3.5f, 5.5f), new Vector2(16.5f, 5.5f), out _));
    }

    [Test]
    public void Block_StopsShots_ButNotSight()
    {
        var grid = new MapGrid(Make(20, 10, 10, TerrainType.Block));
        Vector2 a = new(3.5f, 5.5f), b = new(16.5f, 5.5f);
        Assert.IsTrue(grid.Raycast(a, b, false, out _));
        Assert.IsFalse(grid.Raycast(a, b, true, out _));
    }

    [Test]
    public void ClampVelocity_NeverEntersWall()
    {
        var grid = new MapGrid(Make(20, 10, 10));
        MapGrid.SetCurrent(grid);
        try
        {
            Vector2 pos = new(5f, 5.5f);
            for (int i = 0; i < 300; i++)
            {
                Vector2 v = MapGrid.ClampVelocity(pos, new Vector2(30f, 3f * Mathf.Sin(i)), 0.02f, 0.9f);
                pos += v * 0.02f;
                Assert.IsFalse(grid.OverlapsWall(pos, 0.9f - 0.01f), $"step {i} at {pos}");
            }
            Assert.Less(pos.x, 10f);
        }
        finally { MapGrid.SetCurrent(null); }
    }

    [Test]
    public void Set_BumpsVersion_AndRaisesEvent()
    {
        var grid = new MapGrid(Make(20, 10));
        int v = grid.Version, calls = 0;
        grid.OnCellChangedEvent += (_, from, to) => { calls++; Assert.AreEqual(TerrainType.Floor, from); Assert.AreEqual(TerrainType.Block, to); };
        grid.Set(new Vector2Int(5, 5), TerrainType.Block);
        Assert.Greater(grid.Version, v);
        Assert.AreEqual(1, calls);
    }

    [Test]
    public void Blocks_PlaceDamageDig()
    {
        var grid = new MapGrid(Make(20, 10));
        var blocks = new MapBlocks(grid, 150);
        var cell = new Vector2Int(5, 5);

        Assert.IsTrue(blocks.Place(cell, new ItemStack(1, 1)));
        Assert.AreEqual(TerrainType.Block, grid.Get(cell));
        Assert.AreEqual(150, blocks.HealthOf(cell));
        Assert.IsFalse(blocks.Place(cell, ItemStack.Empty), "두 번 놓였다");

        blocks.Damage(cell, 49.6f, null);
        Assert.AreEqual(100, blocks.HealthOf(cell));
        blocks.Damage(cell, 0.2f, null);
        Assert.AreEqual(99, blocks.HealthOf(cell), "최소 1");

        ItemStack refund = blocks.Dig(cell);
        Assert.AreEqual(1u, refund.itemId);
        Assert.AreEqual(TerrainType.Floor, grid.Get(cell));
        Assert.AreEqual(0, blocks.Count);
    }

    [Test]
    public void BlockDiff_FullCopiesChanges_AndRevertsExtras()
    {
        MapDataSO data = Make(20, 10, 10, TerrainType.WeakWall);
        var host = new MapBlocks(new MapGrid(data), 150);
        var guest = new MapBlocks(new MapGrid(data), 150);
        var placed = new Vector2Int(5, 5);
        var dug = new Vector2Int(10, 4);
        var extra = new Vector2Int(14, 3);

        host.Place(placed, new ItemStack(7, 2));
        host.Damage(placed, 30f, null);
        host.Dig(dug);
        guest.Place(extra, ItemStack.Empty); // 게스트에만 있는 것 — 전체에서 지워져야

        var list = new List<int>();
        MapBlockDiff.CaptureFull(host, data.Terrain, list);
        Assert.AreEqual(2 * MapBlockDiff.Stride, list.Count);

        var wire = JsonUtility.FromJson<NetWorldTransport.BlocksWire>(JsonUtility.ToJson(new NetWorldTransport.BlocksWire { c = list, f = true }));
        MapBlockDiff.Apply(guest, data.Terrain, wire.c, wire.f);

        Assert.AreEqual(TerrainType.Block, guest.Grid.Get(placed));
        Assert.AreEqual(120, guest.HealthOf(placed));
        Assert.AreEqual(TerrainType.Floor, guest.Grid.Get(dug));
        Assert.AreEqual(TerrainType.Floor, guest.Grid.Get(extra));
        Assert.AreEqual(1, guest.Count);
        Assert.AreEqual(7u, guest.Dig(placed).itemId, "재료도 왔다");
    }

    [Test]
    public void BlockDiff_DeltaRemovesBlock()
    {
        MapDataSO data = Make(20, 10);
        var host = new MapBlocks(new MapGrid(data), 150);
        var guest = new MapBlocks(new MapGrid(data), 150);
        var cell = new Vector2Int(5, 5);
        host.Place(cell, ItemStack.Empty);
        guest.Place(cell, ItemStack.Empty);

        host.Damage(cell, 999f, null);
        var list = new List<int>();
        MapBlockDiff.Pack(list, host, cell);
        int raised = 0;
        guest.OnBlockHealthChangedEvent += (_, hp, _) => { if (hp == 0) raised++; };
        MapBlockDiff.Apply(guest, null, list, false);

        Assert.AreEqual(TerrainType.Floor, guest.Grid.Get(cell));
        Assert.AreEqual(0, guest.Count);
        Assert.AreEqual(1, raised, "부서짐 연출 이벤트");
    }

    [Test]
    public void BlockDiff_RejectsBadEntries()
    {
        var grid = new MapGrid(Make(20, 10));
        System.Predicate<uint> known = id => id == 7;
        var ok = new List<int> { 5, 5, (int)TerrainType.Block, 150, 7, 3 };
        Assert.IsTrue(MapBlockDiff.IsValidEntry(grid, ok, 0, known));

        Assert.IsFalse(MapBlockDiff.IsValidEntry(grid, new List<int> { 99, 5, (int)TerrainType.Floor, 0, 0, 0 }, 0, known), "칸 밖");
        Assert.IsFalse(MapBlockDiff.IsValidEntry(grid, new List<int> { 5, 5, 256 + (int)TerrainType.Block, 0, 0, 0 }, 0, known), "byte 잘림");
        Assert.IsFalse(MapBlockDiff.IsValidEntry(grid, new List<int> { 5, 5, (int)TerrainType.Block, 150, 8, 3 }, 0, known), "없는 Id");
        Assert.IsFalse(MapBlockDiff.IsValidEntry(grid, new List<int> { 5, 5, (int)TerrainType.Block, 150, 7, MapBlockDiff.MaxRefundCount + 1 }, 0, known), "개수 상한");
        Assert.IsFalse(MapBlockDiff.IsValidEntry(grid, new List<int> { 5, 5, (int)TerrainType.Block, 150, 0, 2 }, 0, known), "Id 없이 개수");
    }

    [Test]
    public void Blocks_BreakAtZero()
    {
        var grid = new MapGrid(Make(20, 10));
        var blocks = new MapBlocks(grid, 150);
        var cell = new Vector2Int(5, 5);
        blocks.Place(cell, ItemStack.Empty);
        blocks.Damage(cell, 999f, null);
        Assert.AreEqual(TerrainType.Floor, grid.Get(cell));
        Assert.AreEqual(0, blocks.Count);
    }

    [Test]
    public void Blocks_CannotPlaceOnWall_OrOutside()
    {
        var grid = new MapGrid(Make(20, 10, 10));
        var blocks = new MapBlocks(grid, 150);
        Assert.IsFalse(blocks.Place(new Vector2Int(10, 5), ItemStack.Empty));
        Assert.IsFalse(blocks.Place(new Vector2Int(-1, 5), ItemStack.Empty));
        Assert.IsFalse(blocks.Place(new Vector2Int(0, 5), ItemStack.Empty));
    }

    [Test]
    public void Blocks_CircleSkipsBlockBehindWall()
    {
        var grid = new MapGrid(Make(20, 10, 10));
        var blocks = new MapBlocks(grid, 150);
        var near = new Vector2Int(9, 5);
        var behind = new Vector2Int(11, 5);
        blocks.Place(near, ItemStack.Empty);
        blocks.Place(behind, ItemStack.Empty);

        blocks.DamageCircle(grid.CellCenter(new Vector2Int(8, 5)), 4f, 40f, null);
        Assert.AreEqual(110, blocks.HealthOf(near));
        Assert.AreEqual(150, blocks.HealthOf(behind));
    }

    [Test]
    public void WeakWall_DiggableOuterWallNot()
    {
        var grid = new MapGrid(Make(20, 10, 10, TerrainType.WeakWall));
        var blocks = new MapBlocks(grid, 150);
        Assert.IsTrue(blocks.IsDiggable(new Vector2Int(10, 5)));
        Assert.IsFalse(blocks.IsDiggable(new Vector2Int(0, 5)));
        blocks.Dig(new Vector2Int(10, 5));
        Assert.AreEqual(TerrainType.Floor, grid.Get(new Vector2Int(10, 5)));
    }

    [Test]
    public void PathMap_GoesAroundWallThroughGap()
    {
        var grid = new MapGrid(Make(30, 20, 15, TerrainType.OuterWall, -1));
        // 틈(4칸 폭)을 아래쪽에 연다
        for (int y = 2; y < 6; y++) grid.Set(new Vector2Int(15, y), TerrainType.Floor);

        var path = new FieldPathMap(grid, false);
        var target = new Vector2Int(25, 15);
        path.Build(target);

        Vector2Int cell = new(4, 15);
        bool crossed = false;
        for (int i = 0; i < 200 && cell != target; i++)
        {
            Assert.IsTrue(path.TryNext(cell, out Vector2Int next), $"길이 끊김 {cell}");
            Assert.IsFalse(grid.IsWall(next), $"벽으로 감 {next}");
            if (next.x == 15) { crossed = true; Assert.Less(next.y, 6); }
            cell = next;
        }
        Assert.IsTrue(crossed);
    }

    [Test]
    public void PathMap_Walk_AvoidsChasm_FlyCrosses()
    {
        var grid = new MapGrid(Make(30, 12, 15, TerrainType.Chasm));
        var target = new Vector2Int(25, 6);
        var walk = new FieldPathMap(grid, false);
        var fly = new FieldPathMap(grid, true);
        walk.Build(target);
        fly.Build(target);
        Assert.IsTrue(fly.TryNext(new Vector2Int(10, 6), out _));
        Assert.IsFalse(walk.TryNext(new Vector2Int(10, 6), out _), "걷는 적이 구렁 건너편 길을 받았다");
    }

    [Test]
    public void Validator_FlagsLeak_AndMissingExit()
    {
        var map = Make(20, 10);
        var terrain = (byte[])map.Terrain.Clone();
        terrain[5 * 20 + 0] = (byte)TerrainType.Floor; // 가장자리 구멍
        map.Write("leak", 20, 10, Vector2Int.zero, terrain,
            new List<Vector2Int> { new(3, 5) }, new List<Vector2Int>(),
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());

        var errors = new List<string>();
        MapValidator.Validate(map, errors, new List<string>());
        Assert.GreaterOrEqual(errors.Count, 2, string.Join(" / ", errors));
    }

    [Test]
    public void Validator_IssuesCarryCells()
    {
        var map = Make(20, 10);
        var terrain = (byte[])map.Terrain.Clone();
        terrain[5 * 20 + 0] = (byte)TerrainType.Floor; // 가장자리 구멍
        map.Write("leak", 20, 10, Vector2Int.zero, terrain,
            new List<Vector2Int> { new(3, 5) }, new List<Vector2Int> { new(1, 1) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());

        var issues = new List<MapIssue>();
        MapValidator.Validate(map, issues);
        Assert.IsTrue(MapValidator.HasError(issues));
        MapIssue leak = issues.Find(i => i.Error && i.Message.Contains("외벽"));
        Assert.IsTrue(leak.HasCell);
        Assert.AreEqual(new Vector2Int(0, 5), leak.Cell);
    }

    // 좁은 곳 검사(누적 합)가 상자를 하나씩 보는 옛 방식과 같은 답을 내나.
    [Test]
    public void Validator_Narrow_MatchesBruteForce()
    {
        var rng = new System.Random(3);
        for (int round = 0; round < 20; round++)
        {
            int w = rng.Next(6, 40), h = rng.Next(6, 30);
            var map = Make(w, h);
            var terrain = (byte[])map.Terrain.Clone();
            for (int i = 0; i < w * h / 8; i++) terrain[rng.Next(h) * w + rng.Next(w)] = (byte)TerrainType.WeakWall;
            var spawn = new Vector2Int(3, h / 2);
            terrain[spawn.y * w + spawn.x] = (byte)TerrainType.Floor;
            map.Write("n", w, h, Vector2Int.zero, terrain, new List<Vector2Int> { spawn }, new List<Vector2Int> { spawn },
                new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());

            var issues = new List<MapIssue>();
            MapValidator.Validate(map, issues);
            MapIssue narrow = issues.Find(i => i.Message.Contains("좁은"));

            string expected = BruteNarrow(terrain, w, h);
            Assert.AreEqual(expected, narrow.Message, $"round {round} {w}x{h}");
        }
    }

    private static string BruteNarrow(byte[] cells, int w, int h)
    {
        const int n = MapValidator.MinPathWidth;
        bool[] wide = new bool[w * h];
        for (int y = 0; y + n <= h; y++)
        for (int x = 0; x + n <= w; x++)
        {
            bool open = true;
            for (int dy = 0; dy < n && open; dy++)
            for (int dx = 0; dx < n && open; dx++)
                open = !((TerrainType)cells[(y + dy) * w + x + dx]).IsWall();
            if (!open) continue;
            for (int dy = 0; dy < n; dy++)
            for (int dx = 0; dx < n; dx++)
                wide[(y + dy) * w + x + dx] = true;
        }

        int count = 0;
        Vector2Int first = Vector2Int.zero;
        for (int i = 0; i < cells.Length; i++)
        {
            if (((TerrainType)cells[i]).IsWall() || wide[i]) continue;
            if (count++ == 0) first = new Vector2Int(i % w, i / w);
        }

        return count > 0 ? $"{n}칸보다 좁은 곳 — {count}칸, 첫 자리 {first}" : null;
    }

    // 큰 맵에서도 길 지도는 대상 둘레 창만 — 창 안은 길, 창 밖은 없음, 맵 모서리 대상도 깔린다.
    [Test]
    public void PathMap_LargeMap_WindowAroundTarget()
    {
        var grid = new MapGrid(Make(1024, 1024));
        var path = new FieldPathMap(grid, false);

        var target = new Vector2Int(500, 500);
        path.Build(target);
        Assert.IsTrue(path.TryNext(new Vector2Int(530, 500), out Vector2Int next));
        Assert.Less(next.x, 530);
        Assert.AreEqual(int.MaxValue, path.DistanceAt(new Vector2Int(500 + FieldPathMap.WindowRadius + 5, 500)), "창 밖");

        var corner = new Vector2Int(3, 3);
        path.Build(corner);
        Assert.AreEqual(corner, path.Target);
        Assert.IsTrue(path.TryNext(new Vector2Int(20, 20), out _), "모서리 대상");
        Assert.AreEqual(int.MaxValue, path.DistanceAt(new Vector2Int(530, 500)), "옛 창의 값이 남았다");
    }

    [Test]
    public void Floor_MissingOrWrongLength_ReadsDefault()
    {
        var map = Make(20, 10);
        Assert.IsFalse(map.HasFloor);
        Assert.AreEqual((byte)0, new MapGrid(map).GetFloor(5, 5));

        map.Write("short", 20, 10, Vector2Int.zero, (byte[])map.Terrain.Clone(),
            new List<Vector2Int> { new(3, 5) }, new List<Vector2Int> { new(16, 5) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>(), floor: new byte[7]);
        Assert.IsFalse(map.HasFloor, "길이 안 맞는 바닥 층을 받아들였다");
        Assert.AreEqual((byte)0, map.FloorAt(5, 5));
        Assert.AreEqual((byte)0, new MapGrid(map).GetFloor(5, 5));
    }

    [Test]
    public void Floor_ReadsBack_AndDoesNotChangeTerrain()
    {
        var map = Make(20, 10);
        var floor = new byte[20 * 10];
        floor[5 * 20 + 6] = 4;
        map.Write("floor", 20, 10, Vector2Int.zero, (byte[])map.Terrain.Clone(),
            new List<Vector2Int> { new(3, 5) }, new List<Vector2Int> { new(16, 5) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>(), floor: floor);

        var grid = new MapGrid(map);
        Assert.AreEqual((byte)4, grid.GetFloor(6, 5));
        Assert.AreEqual((byte)0, grid.GetFloor(7, 5));
        Assert.AreEqual((byte)0, grid.GetFloor(-1, 5), "맵 밖");
        Assert.AreEqual(TerrainType.Floor, grid.Get(6, 5));
    }

    [Test]
    public void Floor_WriteWithoutFloor_KeepsSameSize_ClearsOnResize()
    {
        var map = Make(20, 10);
        var floor = new byte[20 * 10];
        floor[0] = 3;
        var spawns = new List<Vector2Int> { new(3, 5) };
        var exits = new List<Vector2Int> { new(16, 5) };
        map.Write("a", 20, 10, Vector2Int.zero, (byte[])map.Terrain.Clone(), spawns, exits,
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>(), floor: floor);
        map.Write("b", 20, 10, Vector2Int.zero, (byte[])map.Terrain.Clone(), spawns, exits,
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());
        Assert.AreEqual((byte)3, map.FloorAt(0, 0), "같은 크기 다시 쓰기가 바닥을 지웠다");

        map.Write("c", 10, 20, Vector2Int.zero, new byte[200], spawns, exits,
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());
        Assert.IsFalse(map.HasFloor, "크기가 바뀌었는데 옛 바닥이 남았다");
    }

    [Test]
    public void FloorDatabase_DuplicateId_LaterGetsNewId_CursorNotBelowMax()
    {
        var concrete = ScriptableObject.CreateInstance<FloorDefSO>();
        var a = ScriptableObject.CreateInstance<FloorDefSO>();
        var copy = ScriptableObject.CreateInstance<FloorDefSO>();
        var db = ScriptableObject.CreateInstance<FloorDatabaseSO>();
        _made.Add(concrete); _made.Add(a); _made.Add(copy); _made.Add(db);
        var sa = new SerializedObject(a); sa.FindProperty("_id").intValue = 7; sa.ApplyModifiedPropertiesWithoutUndo();
        var sc = new SerializedObject(copy); sc.FindProperty("_id").intValue = 7; sc.ApplyModifiedPropertiesWithoutUndo();

        var so = new SerializedObject(db);
        so.FindProperty("_default").objectReferenceValue = concrete;
        var list = so.FindProperty("_floors");
        list.arraySize = 2;
        list.GetArrayElementAtIndex(0).objectReferenceValue = a;
        list.GetArrayElementAtIndex(1).objectReferenceValue = copy;
        so.FindProperty("_nextId").intValue = 2; // 되감긴 커서
        so.ApplyModifiedPropertiesWithoutUndo();
        typeof(FloorDatabaseSO).GetMethod("OnValidate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(db, null);

        Assert.AreEqual(7, a.Id);
        Assert.AreEqual(8, copy.Id, "복제본이 새 Id를 받아야 한다(커서는 최대 + 1부터)");
        Assert.AreEqual(9, new SerializedObject(db).FindProperty("_nextId").intValue);
    }

    [Test]
    public void FloorBorder_KnownMasks_PickPieces()
    {
        // (TL, TR, BL, BR) 사분면
        void Check(int mask, int tl, int tr, int bl, int br, string what)
        {
            Assert.AreEqual(tl, FloorBorder.PieceAt(mask, false, true), what + " TL");
            Assert.AreEqual(tr, FloorBorder.PieceAt(mask, true, true), what + " TR");
            Assert.AreEqual(bl, FloorBorder.PieceAt(mask, false, false), what + " BL");
            Assert.AreEqual(br, FloorBorder.PieceAt(mask, true, false), what + " BR");
        }
        const int TL = FloorBorder.PlateTL, TR = FloorBorder.PlateTR, BL = FloorBorder.PlateBL, BR = FloorBorder.PlateBR, IN = FloorBorder.Inner;
        Check(0, TL, TR, BL, BR, "홀로 한 칸 = 판 네 귀");
        Check(255, BR, BL, TR, TL, "가운데 = 판 반대 칸(안쪽)");
        Check(FloorBorder.N | FloorBorder.E | FloorBorder.S | FloorBorder.W, IN, IN, IN, IN, "대각만 다름 = 안쪽 모서리");
        Check(FloorBorder.E | FloorBorder.W, TR, TL, BR, BL, "가로 1칸 줄 = 위·아래 변");
        Check(255 & ~(FloorBorder.N | FloorBorder.NE | FloorBorder.NW), TR, TL, TR, TL, "윗변 — 아래 쪽은 안쪽");
        Check(FloorBorder.W | FloorBorder.NW, TR, TR, BR, BR, "N 다르면 대각 무시");
        Assert.AreEqual(IN, FloorBorder.PieceAtTexel(255 & ~FloorBorder.NW, 0, 15, 16), "왼쪽 위 텍셀 = 안쪽 모서리");
        Assert.AreEqual(BL, FloorBorder.PieceAtTexel(255 & ~FloorBorder.NW, 8, 15, 16), "오른쪽 위 텍셀은 안쪽");
    }

    [Test]
    public void FloorBorder_AllMasks_BorderShowsExactlyOnDifferentSides()
    {
        // 판 칸 (cx, cy)의 사분면은 판 바깥쪽에 닿을 때만 테두리. 그 여부가 '그쪽 이웃이 다름'과 같아야 한다.
        for (int mask = 0; mask < 256; mask++)
        for (int q = 0; q < 4; q++)
        {
            bool right = (q & 1) != 0, top = (q & 2) != 0;
            bool sameX = (mask & (right ? FloorBorder.E : FloorBorder.W)) != 0;
            bool sameY = (mask & (top ? FloorBorder.N : FloorBorder.S)) != 0;
            int diag = right ? (top ? FloorBorder.NE : FloorBorder.SE) : (top ? FloorBorder.NW : FloorBorder.SW);
            int piece = FloorBorder.PieceAt(mask, right, top);
            if (piece == FloorBorder.Inner)
            {
                Assert.IsTrue(sameX && sameY && (mask & diag) == 0, $"mask {mask} q {q}: 안쪽 모서리 조건 아님");
                continue;
            }
            Assert.IsFalse(sameX && sameY && (mask & diag) == 0, $"mask {mask} q {q}: 안쪽 모서리를 빠뜨림");
            int cx = piece == FloorBorder.PlateTR || piece == FloorBorder.PlateBR ? 1 : 0;
            int cy = piece == FloorBorder.PlateTL || piece == FloorBorder.PlateTR ? 1 : 0;
            Assert.AreEqual(!sameX, (cx == 1) == right, $"mask {mask} q {q}: 가로 테두리");
            Assert.AreEqual(!sameY, (cy == 1) == top, $"mask {mask} q {q}: 세로 테두리");
        }
    }

    [Test]
    public void FloorBorder_MaskFromGrid_SameIdFloorOnly()
    {
        var map = Make(8, 8, wallX: 5);
        var floor = new byte[8 * 8];
        floor[3 * 8 + 3] = 7; floor[4 * 8 + 3] = 7; floor[3 * 8 + 4] = 7; floor[2 * 8 + 2] = 7; floor[3 * 8 + 2] = 1;
        map.Write("border", 8, 8, Vector2Int.zero, (byte[])map.Terrain.Clone(),
            new List<Vector2Int> { new(1, 1) }, new List<Vector2Int> { new(6, 6) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>(), floor: floor);
        var grid = new MapGrid(map);
        Assert.AreEqual(FloorBorder.N | FloorBorder.E | FloorBorder.SW, FloorBorder.MaskAt(grid, 3, 3), "W는 다른 Id");
        // (4,3) 오른쪽 = 벽 줄(x 5)이지만 그 앞 칸이라 E = (5,3) 벽 → 다름
        Assert.AreEqual(FloorBorder.W | FloorBorder.NW, FloorBorder.MaskAt(grid, 4, 3));
        Assert.AreEqual(0, FloorBorder.MaskAt(grid, 0, 0) & (FloorBorder.SW | FloorBorder.S | FloorBorder.W), "맵 밖 = 다름");
        grid.Set(new Vector2Int(3, 4), TerrainType.Block);
        Assert.AreEqual(FloorBorder.N | FloorBorder.E | FloorBorder.SW, FloorBorder.MaskAt(grid, 3, 3), "블록 칸 = 그 칸 바닥 Id로");
        Assert.AreEqual(5, FloorBorder.PieceCount);
        var offsets = new HashSet<Vector2Int>();
        for (int i = 0; i < FloorBorder.PieceCount; i++) Assert.IsTrue(offsets.Add(FloorBorder.SheetOffset(i, 16)));
        Assert.IsFalse(offsets.Contains(new Vector2Int(32, 0)), "아랫줄 오른쪽은 빈칸");
    }

    // 복제본(Ctrl+D)은 GUID 기록까지 복사된다 → 기록 ≠ 실제 GUID인 쪽만 새 Id. 목록에서 원본보다 앞에 있어도.
    [Test]
    public void FloorDatabase_CopyByGuid_GetsNewId_OriginalKeepsId()
    {
        var concrete = ScriptableObject.CreateInstance<FloorDefSO>();
        var original = ScriptableObject.CreateInstance<FloorDefSO>();
        var copy = ScriptableObject.CreateInstance<FloorDefSO>();
        var legacy = ScriptableObject.CreateInstance<FloorDefSO>();
        var db = ScriptableObject.CreateInstance<FloorDatabaseSO>();
        _made.Add(concrete); _made.Add(original); _made.Add(copy); _made.Add(legacy); _made.Add(db);
        System.Action<FloorDefSO, int, string> set = (f, id, guid) =>
        {
            var s = new SerializedObject(f);
            s.FindProperty("_id").intValue = id;
            s.FindProperty("_idGuid").stringValue = guid;
            s.ApplyModifiedPropertiesWithoutUndo();
        };
        set(original, 3, "guidA");
        set(copy, 3, "guidA");   // 복사된 기록
        set(legacy, 4, "");      // 기록 전 에셋

        // SerializedObject.Apply는 OnValidate(에셋 GUID 없음 → 목록 순서 규칙)를 부르므로 리플렉션으로 채운다
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(FloorDatabaseSO).GetField("_default", flags).SetValue(db, concrete);
        typeof(FloorDatabaseSO).GetField("_floors", flags).SetValue(db, new List<FloorDefSO> { copy, original, legacy });
        typeof(FloorDatabaseSO).GetField("_nextId", flags).SetValue(db, 6);

        var guids = new Dictionary<FloorDefSO, string> { { concrete, "guid0" }, { original, "guidA" }, { copy, "guidB" }, { legacy, "guidL" } };
        db.ReconcileIds(f => guids[f]);

        Assert.AreEqual(3, original.Id, "원본 Id가 바뀌면 안 된다");
        Assert.AreEqual(6, copy.Id, "복제본이 커서에서 새 Id");
        Assert.AreEqual("guidB", new SerializedObject(copy).FindProperty("_idGuid").stringValue);
        Assert.AreEqual(4, legacy.Id);
        Assert.AreEqual("guidL", new SerializedObject(legacy).FindProperty("_idGuid").stringValue, "기록 없던 에셋은 Id 그대로 GUID만 적는다");
        Assert.AreSame(copy, db.Find(6));
        Assert.AreSame(original, db.Find(3));

        db.ReconcileIds(f => guids[f]); // 두 번 돌려도 그대로
        Assert.AreEqual(3, original.Id);
        Assert.AreEqual(6, copy.Id);
        Assert.AreEqual(7, new SerializedObject(db).FindProperty("_nextId").intValue);
    }

    // 원본 .meta 재생성 → GUID만 다르고 같은 Id가 목록에 없음 → Id 그대로, GUID만 다시 기록.
    [Test]
    public void FloorDatabase_GuidChangedWithoutDuplicate_KeepsId()
    {
        var concrete = ScriptableObject.CreateInstance<FloorDefSO>();
        var moved = ScriptableObject.CreateInstance<FloorDefSO>();
        var other = ScriptableObject.CreateInstance<FloorDefSO>();
        var db = ScriptableObject.CreateInstance<FloorDatabaseSO>();
        _made.Add(concrete); _made.Add(moved); _made.Add(other); _made.Add(db);
        System.Action<FloorDefSO, int, string> set = (f, id, guid) =>
        {
            var s = new SerializedObject(f);
            s.FindProperty("_id").intValue = id;
            s.FindProperty("_idGuid").stringValue = guid;
            s.ApplyModifiedPropertiesWithoutUndo();
        };
        set(moved, 3, "guidOld");
        set(other, 4, "guidO");

        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(FloorDatabaseSO).GetField("_default", flags).SetValue(db, concrete);
        typeof(FloorDatabaseSO).GetField("_floors", flags).SetValue(db, new List<FloorDefSO> { moved, other });
        typeof(FloorDatabaseSO).GetField("_nextId", flags).SetValue(db, 6);

        var guids = new Dictionary<FloorDefSO, string> { { concrete, "guid0" }, { moved, "guidNew" }, { other, "guidO" } };
        db.ReconcileIds(f => guids[f]);

        Assert.AreEqual(3, moved.Id, "겹치는 Id가 없으면 Id 유지");
        Assert.AreEqual("guidNew", new SerializedObject(moved).FindProperty("_idGuid").stringValue);
        Assert.AreEqual(4, other.Id);
        Assert.AreEqual(6, new SerializedObject(db).FindProperty("_nextId").intValue, "커서 안 움직임");
    }

    // 새 바닥 = 에셋 하나 넣기 → 커서에서 Id. 모르는 Id = 기본.
    [Test]
    public void FloorDatabase_AssignsFromCursor_AndUnknownIdIsDefault()
    {
        var concrete = ScriptableObject.CreateInstance<FloorDefSO>();
        var added = ScriptableObject.CreateInstance<FloorDefSO>();
        var db = ScriptableObject.CreateInstance<FloorDatabaseSO>();
        _made.Add(concrete); _made.Add(added); _made.Add(db);

        var so = new SerializedObject(db);
        so.FindProperty("_default").objectReferenceValue = concrete;
        so.FindProperty("_floors").arraySize = 1;
        so.FindProperty("_floors").GetArrayElementAtIndex(0).objectReferenceValue = added;
        so.FindProperty("_nextId").intValue = 9;
        so.ApplyModifiedPropertiesWithoutUndo();
        typeof(FloorDatabaseSO).GetMethod("OnValidate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(db, null);

        Assert.AreEqual(9, added.Id);
        Assert.AreSame(added, db.Find(9));
        Assert.AreSame(concrete, db.Find(200), "모르는 Id");
        Assert.AreEqual(10, new SerializedObject(db).FindProperty("_nextId").intValue);
    }

    // 벽 모양 표 — 바닥과 같은 Id 규칙, 고정 Id 0(외벽)·1(약한 벽), 커서 2부터.
    [Test]
    public void WallDatabase_DuplicateAndCopy_GetNewIds_DefaultsFixed()
    {
        var outer = ScriptableObject.CreateInstance<WallDefSO>();
        var weak = ScriptableObject.CreateInstance<WallDefSO>();
        var rust = ScriptableObject.CreateInstance<WallDefSO>();
        var copy = ScriptableObject.CreateInstance<WallDefSO>();
        var clash = ScriptableObject.CreateInstance<WallDefSO>();
        var db = ScriptableObject.CreateInstance<WallDatabaseSO>();
        _made.Add(outer); _made.Add(weak); _made.Add(rust); _made.Add(copy); _made.Add(clash); _made.Add(db);
        System.Action<WallDefSO, int, string, TerrainType> set = (w, id, guid, t) =>
        {
            var s = new SerializedObject(w);
            s.FindProperty("_id").intValue = id;
            s.FindProperty("_idGuid").stringValue = guid;
            s.FindProperty("_terrain").intValue = (int)t;
            s.ApplyModifiedPropertiesWithoutUndo();
        };
        set(outer, 0, "g0", TerrainType.OuterWall);
        set(weak, 1, "g1", TerrainType.WeakWall);
        set(rust, 2, "gR", TerrainType.OuterWall);
        set(copy, 2, "gR", TerrainType.OuterWall);   // 복사된 기록
        set(clash, 1, "gC", TerrainType.WeakWall);   // 기본 Id와 겹침

        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(WallDatabaseSO).GetField("_defaultOuter", flags).SetValue(db, outer);
        typeof(WallDatabaseSO).GetField("_defaultWeak", flags).SetValue(db, weak);
        typeof(WallDatabaseSO).GetField("_walls", flags).SetValue(db, new List<WallDefSO> { copy, rust, clash });
        typeof(WallDatabaseSO).GetField("_nextId", flags).SetValue(db, 2);

        var guids = new Dictionary<WallDefSO, string> { { outer, "g0" }, { weak, "g1" }, { rust, "gR" }, { copy, "gCopy" }, { clash, "gC" } };
        db.ReconcileIds(w => guids[w]);

        Assert.AreEqual(0, outer.Id);
        Assert.AreEqual(1, weak.Id);
        Assert.AreEqual(2, rust.Id, "원본 Id 유지");
        Assert.AreNotEqual(2, copy.Id, "복제본은 새 Id");
        Assert.Greater(clash.Id, 1, "기본 Id와 겹친 것은 새 Id");
        Assert.AreNotEqual(copy.Id, clash.Id);
        Assert.AreSame(rust, db.Find(2));
        Assert.AreSame(copy, db.Find(copy.Id));
        Assert.AreSame(weak, db.Find(1));

        // 모르는 Id·판정 다른 Id → 판정 기본, 벽 아닌 칸 0
        Assert.IsNull(db.Find(200));
        Assert.AreSame(outer, db.Resolve(200, TerrainType.OuterWall));
        Assert.AreSame(weak, db.Resolve(2, TerrainType.WeakWall), "외벽 모양을 약한 벽 칸에");
        Assert.AreEqual(1, WallDatabaseSO.ResolveId(db, 2, TerrainType.WeakWall));
        Assert.AreEqual(2, WallDatabaseSO.ResolveId(db, 2, TerrainType.OuterWall));
        Assert.AreEqual(0, WallDatabaseSO.ResolveId(db, 2, TerrainType.Floor));
        Assert.AreEqual(1, WallDatabaseSO.ResolveId(null, 9, TerrainType.WeakWall));

        int max = Mathf.Max(copy.Id, clash.Id);
        Assert.AreEqual(max + 1, new SerializedObject(db).FindProperty("_nextId").intValue);
        db.ReconcileIds(w => guids[w]); // 두 번 돌려도 그대로
        Assert.AreEqual(2, rust.Id);
        Assert.AreEqual(max + 1, new SerializedObject(db).FindProperty("_nextId").intValue);
    }

    // 지형을 바꾸면 모양은 판정 기본(부서진 약한 벽 → 바닥 0, Set으로 다시 벽 = 기본)
    [Test]
    public void MapGrid_WallStyle_FromData_ResetBySet()
    {
        var map = ScriptableObject.CreateInstance<MapDataSO>();
        _made.Add(map);
        var terrain = new byte[] { (byte)TerrainType.OuterWall, (byte)TerrainType.WeakWall, (byte)TerrainType.Floor, (byte)TerrainType.OuterWall };
        map.Write("w", 2, 2, Vector2Int.zero, terrain, new List<Vector2Int>(), new List<Vector2Int>(), new List<MapDataSO.EnemySpot>(),
            new List<MapDataSO.OreSpot>(), new List<Vector2Int>(), new List<Vector2Int>(), new List<MapDataSO.CrateSpot>(), null, new byte[] { 7, 9, 3, 0 });
        var grid = new MapGrid(map);
        Assert.AreEqual(7, grid.GetWall(0, 0));
        Assert.AreEqual(9, grid.GetWall(1, 0));
        Assert.AreEqual(0, grid.GetWall(0, 1), "벽 아닌 칸 0");
        grid.Set(new Vector2Int(1, 0), TerrainType.Floor);
        Assert.AreEqual(0, grid.GetWall(1, 0));
        grid.Set(new Vector2Int(0, 0), TerrainType.WeakWall);
        Assert.AreEqual(WallDatabaseSO.DefaultWeakId, grid.GetWall(0, 0));
    }

    [Test]
    public void Validator_CleanMapPasses()
    {
        var errors = new List<string>();
        MapValidator.Validate(Make(20, 10), errors, new List<string>());
        CollectionAssert.IsEmpty(errors);
    }

    [Test]
    public void BuiltInMapFiles_PassValidator()
    {
        string[] files = System.IO.Directory.GetFiles(MapLibrary.BuiltInDir, "*" + MapFile.Extension);
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            MapDataSO map = SortieMap.LoadChecked(file, out string error);
            Assert.IsNotNull(map, $"{file} — {error}");
            _made.Add(map);
        }
    }

    [Test]
    public void RegionMapFiles_ExistAndPassValidator()
    {
        int checkedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RegionDataSO"))
        {
            RegionDataSO region = AssetDatabase.LoadAssetAtPath<RegionDataSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (region == null || string.IsNullOrEmpty(region.MapFileName)) continue;

            string path = MapLibrary.BuiltInPath(region.MapFileName);
            Assert.IsTrue(System.IO.File.Exists(path), $"{region.name} — {path} 없음");
            MapDataSO map = SortieMap.LoadChecked(path, out string error);
            Assert.IsNotNull(map, $"{region.name} — {error}");
            _made.Add(map);
            checkedCount++;
        }
        Assert.Greater(checkedCount, 0);
    }

    [Test]
    public void RegionRecord_LayoutHashResetsOnDifferentTerrain()
    {
        MapDataSO a = Make(8, 6);
        MapDataSO b = Make(8, 6, wallX: 3);

        var state = new RegionState();
        RegionRecord record = state.Prepare(1, a);
        record.Mark(0, true);
        Assert.AreSame(record, state.Prepare(1, a));
        Assert.AreEqual(1, record.seenCount);

        record.mapHash = 0; // 옛 기록 — 크기만 맞으면 이어 쓰고 해시를 적는다
        state.Prepare(1, a);
        Assert.AreEqual(a.LayoutHash, record.mapHash);
        Assert.AreEqual(1, record.seenCount);

        state.Prepare(1, b);
        Assert.AreEqual(0, record.seenCount);
        Assert.AreEqual(b.LayoutHash, record.mapHash);
        Assert.AreNotEqual(a.LayoutHash, b.LayoutHash);
    }

    // 확보 지역 기지 격자 — 벽 칸은 못 짓고, 빈 칸 ↔ 벽만 바뀐다(건물·블록 칸은 그대로).
    [Test]
    public void BuildGrid_Wall_BlocksPlacement_AndOnlySwapsEmpty()
    {
        BuildGrid grid = new(Vector2.zero, 4, 4);
        grid.SetWall(new Vector2Int(1, 1), true);
        Assert.AreEqual(BuildGrid.Wall, grid[new Vector2Int(1, 1)]);
        Assert.IsFalse(grid.CanPlace(new Vector2Int(0, 0), 2, BuildGrid.Empty, false));
        Assert.IsFalse(BuildGrid.IsNode(BuildGrid.Wall));
        Assert.IsTrue(BuildGrid.IsNode(BuildGrid.NodeOccupant(0)));

        grid.Fill(new Vector2Int(3, 3), 1, 7);
        grid.SetWall(new Vector2Int(3, 3), true);
        Assert.AreEqual(7, grid[new Vector2Int(3, 3)]);

        grid.SetWall(new Vector2Int(1, 1), false);
        Assert.AreEqual(BuildGrid.Empty, grid[new Vector2Int(1, 1)]);
        Assert.IsTrue(grid.CanPlace(new Vector2Int(0, 0), 2, BuildGrid.Empty, false));
    }
}
