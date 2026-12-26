using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>맵 편집 핵심 — <see cref="MapDocument"/> 도구·되돌리기·크기 바꾸기·파일 왕복, <see cref="MapBrush"/> 모양. 씬·에셋 없이.</summary>
public class MapEditTests
{
    // 바닥 표만 있는 가짜 — 키 "Dirt"=1, "Moss"=4.
    private class FloorRefs : IMapRefResolver
    {
        private readonly Dictionary<string, byte> _ids = new() { { "Concrete", 0 }, { "Dirt", 1 }, { "Moss", 4 } };
        public UnitDataSO Unit(uint id) => null;
        public MaterialDataSO Ore(uint id) => null;
        public SquadDataSO Squad(string key) => null;
        public FieldCrate Crate(string key) => null;
        public string KeyOf(SquadDataSO squad) => null;
        public string KeyOf(FieldCrate crate) => null;
        public bool HasFloor(byte id) => FloorKey(id) != null;
        public bool TryFloorByKey(string key, out byte id) => _ids.TryGetValue(key, out id);

        public string FloorKey(byte id)
        {
            foreach (KeyValuePair<string, byte> kv in _ids)
                if (kv.Value == id) return kv.Key;
            return null;
        }

        // 벽 모양 — 기본 0·1 + "Rust"(2, 외벽)
        public bool TryWall(byte id, out TerrainType terrain)
        {
            terrain = id == 1 ? TerrainType.WeakWall : TerrainType.OuterWall;
            return id <= 2;
        }

        public bool TryWallByKey(string key, out byte id, out TerrainType terrain)
        {
            id = key == "Outer" ? (byte)0 : key == "Weak" ? (byte)1 : key == "Rust" ? (byte)2 : (byte)0;
            terrain = id == 1 ? TerrainType.WeakWall : TerrainType.OuterWall;
            return key == "Outer" || key == "Weak" || key == "Rust";
        }

        public string WallKey(byte id) => id == 0 ? "Outer" : id == 1 ? "Weak" : id == 2 ? "Rust" : null;
    }

    private static int CountTerrain(MapDocument d, TerrainType t)
    {
        int n = 0;
        for (int y = 0; y < d.Height; y++)
        for (int x = 0; x < d.Width; x++)
            if (d.TerrainAt(new Vector2Int(x, y)) == t) n++;
        return n;
    }

    private static int CountFloor(MapDocument d, byte id)
    {
        int n = 0;
        for (int y = 0; y < d.Height; y++)
        for (int x = 0; x < d.Width; x++)
            if (d.FloorAt(new Vector2Int(x, y)) == id) n++;
        return n;
    }

    [Test]
    public void BrushDisc_Sizes()
    {
        int[] expected = { 0, 1, 4, 9, 12, 21, 32, 37 };
        for (int s = 1; s <= 7; s++) Assert.AreEqual(expected[s], MapBrush.Disc(s).Length, $"size {s}");
        Assert.AreEqual(37, MapBrush.Disc(99).Length);
        Assert.AreEqual(1, MapBrush.Disc(0).Length);
    }

    [Test]
    public void Stroke_IsOneCommand_UndoRedo()
    {
        var d = new MapDocument(20, 20);
        RectInt changed = default;
        d.OnChangedEvent += r => changed = r;

        Assert.AreEqual(MapEditResult.Done, d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall), 1));
        d.StrokeTo(new Vector2Int(2, 5));
        d.StrokeTo(new Vector2Int(12, 5)); // 빠르게 끌어도 사이가 이어진다
        Assert.AreEqual(MapEditResult.Done, d.EndStroke());

        Assert.AreEqual(11, CountTerrain(d, TerrainType.OuterWall));
        Assert.AreEqual(1, d.History.UndoCount);
        Assert.AreEqual(new RectInt(2, 5, 11, 1), changed);

        Assert.IsTrue(d.Undo());
        Assert.AreEqual(0, CountTerrain(d, TerrainType.OuterWall));
        Assert.IsTrue(d.Redo());
        Assert.AreEqual(11, CountTerrain(d, TerrainType.OuterWall));

        // 같은 값 획 = 기록 없음.
        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall), 1);
        d.StrokeTo(new Vector2Int(5, 5));
        Assert.AreEqual(MapEditResult.NoChange, d.EndStroke());
        Assert.AreEqual(1, d.History.UndoCount);
    }

    [Test]
    public void Stroke_OverlapKeepsFirstBefore()
    {
        var d = new MapDocument(10, 10);
        d.BeginStroke(MapPaint.Floor(3), 3);
        d.StrokeTo(new Vector2Int(4, 4));
        d.StrokeTo(new Vector2Int(5, 4));
        d.StrokeTo(new Vector2Int(4, 4));
        d.EndStroke();
        Assert.AreEqual(12, CountFloor(d, 3));
        d.Undo();
        Assert.AreEqual(100, CountFloor(d, 0));
    }

    [Test]
    public void NewEdit_ClearsRedo()
    {
        var d = new MapDocument(5, 5);
        d.Rect(Vector2Int.zero, new Vector2Int(1, 1), MapPaint.Floor(1), true);
        d.Undo();
        Assert.IsTrue(d.CanRedo);
        d.Rect(Vector2Int.zero, new Vector2Int(2, 2), MapPaint.Floor(2), true);
        Assert.IsFalse(d.CanRedo);
        Assert.IsFalse(d.Redo());
    }

    [Test]
    public void LineAndRect()
    {
        var d = new MapDocument(10, 10);
        Assert.AreEqual(MapEditResult.Done, d.Line(new Vector2Int(0, 0), new Vector2Int(9, 9), MapPaint.Terrain(TerrainType.WeakWall), 1));
        Assert.AreEqual(10, CountTerrain(d, TerrainType.WeakWall));
        d.Undo();

        Assert.AreEqual(MapEditResult.Done, d.Rect(new Vector2Int(7, 6), new Vector2Int(2, 2), MapPaint.Terrain(TerrainType.OuterWall), false));
        Assert.AreEqual(2 * 6 + 2 * 3, CountTerrain(d, TerrainType.OuterWall)); // 6×5 테두리
        Assert.AreEqual(MapEditResult.Done, d.Rect(new Vector2Int(-5, -5), new Vector2Int(1, 1), MapPaint.Floor(2), true));
        Assert.AreEqual(4, CountFloor(d, 2)); // 맵 밖은 잘림
        Assert.AreEqual(2, d.History.UndoCount);
    }

    [Test]
    public void Fill_StopsAtBoundary_AndLimit()
    {
        var d = new MapDocument(10, 10);
        d.Rect(new Vector2Int(2, 2), new Vector2Int(6, 6), MapPaint.Terrain(TerrainType.OuterWall), false);

        // 안쪽 3×3만.
        Assert.AreEqual(MapEditResult.Done, d.Fill(new Vector2Int(4, 4), MapPaint.Terrain(TerrainType.Chasm)));
        Assert.AreEqual(9, CountTerrain(d, TerrainType.Chasm));
        Assert.AreEqual(MapEditResult.NoChange, d.Fill(new Vector2Int(4, 4), MapPaint.Terrain(TerrainType.Chasm)));

        // 바닥 층은 지형과 따로 — 벽에 막히지 않는다.
        Assert.AreEqual(MapEditResult.Done, d.Fill(new Vector2Int(0, 0), MapPaint.Floor(5)));
        Assert.AreEqual(100, CountFloor(d, 5));

        d.AreaLimit = 50;
        Assert.AreEqual(MapEditResult.TooLarge, d.Fill(new Vector2Int(0, 0), MapPaint.Floor(1)));
        Assert.AreEqual(100, CountFloor(d, 5));
        Assert.AreEqual(3, d.History.UndoCount);

        Assert.AreEqual(MapEditResult.NotSupported, d.Fill(new Vector2Int(0, 0), MapPaint.OreOf(7003)));
        Assert.AreEqual(MapEditResult.NotSupported, d.Fill(new Vector2Int(0, 0), MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Spawn))));
    }

    [Test]
    public void Eyedropper_And_Eraser()
    {
        var d = new MapDocument(8, 8);
        var c = new Vector2Int(3, 3);
        d.Rect(c, c, MapPaint.Floor(4), true);
        d.Rect(c, c, MapPaint.Terrain(TerrainType.WeakWall), true);
        d.Rect(c, c, MapPaint.OreOf(7003), true);
        d.BeginStroke(MapPaint.MarkerOf(MapMarker.Enemy(9001, 3, true)), 7);
        d.StrokeTo(c);
        d.EndStroke();

        Assert.AreEqual(4, d.Pick(MapLayerType.Floor, c).Value);
        Assert.AreEqual((byte)TerrainType.WeakWall, d.Pick(MapLayerType.Terrain, c).Value);
        Assert.AreEqual(7003u, d.Pick(MapLayerType.Ore, c).Ore);
        MapMarker m = d.Pick(MapLayerType.Marker, c).Marker;
        Assert.AreEqual(MapMarkerType.Enemy, m.Kind);
        Assert.AreEqual(3, m.Count);
        Assert.IsTrue(m.Boss);
        Assert.AreEqual(1, d.CountOf(MapMarkerType.Enemy)); // 표시 찍기는 크기 무시

        foreach (MapLayerType layer in new[] { MapLayerType.Floor, MapLayerType.Terrain, MapLayerType.Ore, MapLayerType.Marker })
        {
            d.BeginStroke(MapPaint.Erase(layer), 3);
            d.StrokeTo(c);
            Assert.AreEqual(MapEditResult.Done, d.EndStroke());
        }

        Assert.AreEqual(0, d.FloorAt(c));
        Assert.AreEqual(TerrainType.Floor, d.TerrainAt(c));
        Assert.AreEqual(0, d.OreCount);
        Assert.AreEqual(0, d.CountOf(MapMarkerType.Enemy));
    }

    [Test]
    public void Paint_RejectsBlockAndBadMarkers_ClampsCount()
    {
        var d = new MapDocument(4, 4);
        Assert.AreEqual(MapEditResult.NotSupported, d.BeginStroke(MapPaint.Terrain(TerrainType.Block), 1));
        Assert.AreEqual(MapEditResult.NotSupported, d.BeginStroke(MapPaint.Terrain((TerrainType)77), 1));
        Assert.AreEqual(MapEditResult.NotSupported, d.BeginStroke(MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Enemy)), 1));
        Assert.AreEqual(MapEditResult.NotSupported, d.BeginStroke(MapPaint.MarkerOf(MapMarker.CrateOf("")), 1));
        Assert.AreEqual(MapEditResult.NotSupported, d.Rect(Vector2Int.zero, Vector2Int.one, MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Spawn)), true));

        d.BeginStroke(MapPaint.MarkerOf(MapMarker.Enemy(9001, 999)), 1);
        d.StrokeTo(Vector2Int.one);
        d.EndStroke();
        Assert.AreEqual(MapFile.MaxEnemyCount, d.MarkerAt(Vector2Int.one).Count);
    }

    [Test]
    public void Markers_CappedPerKind()
    {
        var d = new MapDocument(64, 64);
        d.BeginStroke(MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Spawn)), 1);
        for (int i = 0; i < MapFile.MaxSpots + 5; i++) d.StrokeTo(new Vector2Int(i % 64, i / 64));
        Assert.AreEqual(MapEditResult.LimitReached, d.EndStroke());
        Assert.AreEqual(MapFile.MaxSpots, d.CountOf(MapMarkerType.Spawn));

        // 다른 종류는 따로 센다, 같은 칸 바꿔 놓기도 된다.
        d.BeginStroke(MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Extraction)), 1);
        d.StrokeTo(Vector2Int.zero);
        Assert.AreEqual(MapEditResult.Done, d.EndStroke());
        Assert.AreEqual(MapFile.MaxSpots - 1, d.CountOf(MapMarkerType.Spawn));
        Assert.AreEqual(1, d.CountOf(MapMarkerType.Extraction));

        d.Undo();
        Assert.AreEqual(MapFile.MaxSpots, d.CountOf(MapMarkerType.Spawn));
        Assert.AreEqual(0, d.CountOf(MapMarkerType.Extraction));
    }

    [Test]
    public void History_CapsCommands()
    {
        var d = new MapDocument(30, 30);
        for (int i = 0; i < MapEditHistory.MaxCommands + 20; i++)
            d.Rect(new Vector2Int(i % 30, i / 30), new Vector2Int(i % 30, i / 30), MapPaint.Floor((byte)(1 + i % 2)), true);
        Assert.AreEqual(MapEditHistory.MaxCommands, d.History.UndoCount);
        int undone = 0;
        for (int g = 0; g < 1000 && d.Undo(); g++) undone++;
        Assert.AreEqual(MapEditHistory.MaxCommands, undone);
        Assert.AreEqual(20, 900 - CountFloor(d, 0)); // 버려진 앞 20개는 남는다
    }

    [Test]
    public void Resize_AnchorsShiftContent_UndoRestores()
    {
        var d = new MapDocument(4, 4);
        Assert.AreEqual(MapEditResult.Done, d.SetProperties(d.Properties.WithOrigin(new Vector2Int(10, 20))));
        d.Rect(Vector2Int.zero, Vector2Int.zero, MapPaint.Terrain(TerrainType.OuterWall), true);
        d.Rect(new Vector2Int(3, 3), new Vector2Int(3, 3), MapPaint.OreOf(7003), true);
        d.BeginStroke(MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Spawn)), 1);
        d.StrokeTo(new Vector2Int(3, 0));
        d.EndStroke();

        bool resized = false;
        d.OnResizedEvent += () => resized = true;

        // 가운데 기준으로 8×6 — 기존 (0,0)은 (2,1)로, 원점은 그만큼 반대로.
        Assert.AreEqual(MapEditResult.Done, d.Resize(8, 6, new Vector2Int(1, 1), TerrainType.Chasm));
        Assert.IsTrue(resized);
        Assert.AreEqual(8, d.Width);
        Assert.AreEqual(TerrainType.OuterWall, d.TerrainAt(new Vector2Int(2, 1)));
        Assert.AreEqual(7003u, d.OreAt(new Vector2Int(5, 4)));
        Assert.AreEqual(MapMarkerType.Spawn, d.MarkerAt(new Vector2Int(5, 1)).Kind);
        Assert.AreEqual(new Vector2Int(8, 19), d.Origin);
        Assert.AreEqual(48 - 16, CountTerrain(d, TerrainType.Chasm));

        // 오른쪽 위 기준으로 2×2 — 왼쪽 아래가 잘려 벽·출격이 빠진다.
        Assert.AreEqual(MapEditResult.Done, d.Resize(2, 2, new Vector2Int(2, 2)));
        Assert.AreEqual(0, d.CountOf(MapMarkerType.Spawn));
        Assert.AreEqual(0, d.OreCount); // 남는 칸 = 옛 (6..7, 4..5) — 광석 (5,4)는 밖
        Assert.AreEqual(MapEditResult.NoChange, d.Resize(2, 2, Vector2Int.zero));

        d.Undo();
        d.Undo();
        Assert.AreEqual(4, d.Width);
        Assert.AreEqual(new Vector2Int(10, 20), d.Origin);
        Assert.AreEqual(TerrainType.OuterWall, d.TerrainAt(Vector2Int.zero));
        Assert.AreEqual(7003u, d.OreAt(new Vector2Int(3, 3)));
        Assert.AreEqual(1, d.CountOf(MapMarkerType.Spawn));

        // 크기 바꾼 뒤 칸 편집도 순서대로 되돌아간다.
        d.Redo();
        d.Rect(new Vector2Int(7, 5), new Vector2Int(7, 5), MapPaint.Floor(4), true);
        d.Undo();
        d.Undo();
        Assert.AreEqual(4, d.Height);
        Assert.AreEqual(MapEditResult.NotSupported, d.Resize(0, 5, Vector2Int.zero));
        Assert.AreEqual(MapEditResult.NotSupported, d.Resize(MapFile.MaxSide + 1, 5, Vector2Int.zero));
        Assert.AreEqual(MapEditResult.NotSupported, d.Resize(8, 8, Vector2Int.zero, TerrainType.Block));
    }

    [Test]
    public void Resize_OriginOutOfRange_NotSupported_FloorFill()
    {
        var d = new MapDocument(4, 4, TerrainType.Chasm, 3);
        Assert.AreEqual(16, CountTerrain(d, TerrainType.Chasm));
        Assert.AreEqual(16, CountFloor(d, 3));

        d.SetProperties(d.Properties.WithOrigin(new Vector2Int(-MapFile.MaxOrigin, 0)));
        // 가운데 기준으로 넓히면 원점이 -상한 밖 → 거절(조용히 자르지 않는다).
        Assert.AreEqual(MapEditResult.NotSupported, d.Resize(8, 4, new Vector2Int(1, 1)));
        Assert.AreEqual(4, d.Width);

        // 왼쪽 아래 기준(원점 그대로)은 된다 — 새 칸 바닥 = floorFill.
        Assert.AreEqual(MapEditResult.Done, d.Resize(6, 4, new Vector2Int(0, 0), TerrainType.Floor, 5));
        Assert.AreEqual(8, CountFloor(d, 5));
        Assert.AreEqual(16, CountFloor(d, 3));
        Assert.Throws<System.ArgumentException>(() => new MapDocument(4, 4, TerrainType.Block));
    }

    [Test]
    public void SetProperties_UndoRedo_OrderWithResize()
    {
        var d = new MapDocument(4, 4);
        bool changed = false;
        d.OnPropertiesChangedEvent += () => changed = true;
        var p = d.Properties;
        p.Name = "  새 맵\n";
        p.SquadPatrolRadius = 20;
        Assert.AreEqual(MapEditResult.Done, d.SetProperties(p));
        Assert.IsTrue(changed);
        Assert.AreEqual(MapFile.SanitizeName(p.Name), d.Name);
        Assert.AreEqual(MapEditResult.NoChange, d.SetProperties(d.Properties));
        Assert.AreEqual(MapEditResult.NotSupported, d.SetProperties(d.Properties.WithOrigin(new Vector2Int(0, MapFile.MaxOrigin + 1))));
        var bad = d.Properties;
        bad.SquadPatrolRadius = -1;
        Assert.AreEqual(MapEditResult.NotSupported, d.SetProperties(bad));

        // 크기 바꾸기 → 원점 고침 → 되돌리기 두 번: 원점 고침이 먼저 풀리고, 크기 되돌리기가 원래 원점으로.
        Assert.AreEqual(MapEditResult.Done, d.Resize(6, 6, new Vector2Int(1, 1)));
        Vector2Int afterResize = d.Origin;
        d.SetProperties(d.Properties.WithOrigin(new Vector2Int(50, 60)));
        d.Undo();
        Assert.AreEqual(afterResize, d.Origin);
        Assert.AreEqual(6, d.Width);
        d.Undo();
        Assert.AreEqual(Vector2Int.zero, d.Origin);
        Assert.AreEqual(4, d.Width);
        d.Redo();
        d.Redo();
        Assert.AreEqual(new Vector2Int(50, 60), d.Origin);
        d.Undo(); d.Undo(); d.Undo();
        Assert.AreEqual(MapDocProperties.Default, d.Properties);
    }

    [Test]
    public void Rect_OverAreaLimit_TooLarge_FarCoordsSafe()
    {
        var d = new MapDocument(40, 40) { AreaLimit = 100 };
        Assert.AreEqual(MapEditResult.TooLarge, d.Rect(Vector2Int.zero, new Vector2Int(10, 10), MapPaint.Floor(2), true));
        Assert.AreEqual(0, 1600 - CountFloor(d, 0));
        Assert.AreEqual(MapEditResult.Done, d.Rect(Vector2Int.zero, new Vector2Int(9, 9), MapPaint.Floor(2), true));
        Assert.AreEqual(MapEditResult.Done, d.Rect(Vector2Int.zero, new Vector2Int(39, 39), MapPaint.Floor(3), false)); // 테두리는 상한 밖

        // 맵 밖 먼 좌표 — 넘침 없이 잘린다.
        var far = new Vector2Int(int.MaxValue, int.MinValue);
        Assert.AreEqual(MapEditResult.Done, d.Line(new Vector2Int(5, 5), far, MapPaint.Floor(4), 1));
        Assert.AreEqual(MapEditResult.NoChange, d.Line(far, new Vector2Int(int.MaxValue, int.MaxValue), MapPaint.Floor(4), 1));
        d.BeginStroke(MapPaint.Floor(5), 1);
        d.StrokeTo(new Vector2Int(20, 20));
        d.StrokeTo(new Vector2Int(int.MinValue, int.MinValue));
        Assert.AreEqual(MapEditResult.Done, d.EndStroke());
        Assert.AreEqual(5, d.FloorAt(new Vector2Int(0, 0)));
    }

    [Test]
    public void Line_FarEnd_KeepsSlope()
    {
        // 끝점을 x·y 따로 자르면 (0,0)→(10000,100)이 가파르게 칠해진다 — 선분째 잘라 기울기 1/100 그대로.
        var d = new MapDocument(200, 200);
        Assert.AreEqual(MapEditResult.Done, d.Line(Vector2Int.zero, new Vector2Int(10000, 100), MapPaint.Floor(4), 1));
        Assert.AreEqual(4, d.FloorAt(new Vector2Int(120, 1)));
        Assert.AreEqual(4, d.FloorAt(new Vector2Int(199, 2)));
        Assert.AreEqual(0, d.FloorAt(new Vector2Int(103, 50)));

        // 획도 같다 — 맵 밖을 돌아 들어와도 실제 지나간 선을 자른다.
        d.BeginStroke(MapPaint.Floor(5), 1);
        d.StrokeTo(new Vector2Int(0, 100));
        d.StrokeTo(new Vector2Int(10000, 200));
        d.EndStroke();
        Assert.AreEqual(5, d.FloorAt(new Vector2Int(120, 101)));
        Assert.AreEqual(0, d.FloorAt(new Vector2Int(103, 150)));
    }

    [Test]
    public void ClipStroke_PointHorizontalVertical()
    {
        var d = new MapDocument(20, 10);
        int m = MapBrush.MaxSize;

        // 점 — 안이면 그대로, 여유 밖이면 false
        Vector2Int a = new(5, 5), b = new(5, 5);
        Assert.IsTrue(d.ClipStroke(ref a, ref b));
        Assert.AreEqual(new Vector2Int(5, 5), a);
        Assert.AreEqual(new Vector2Int(5, 5), b);
        a = b = new Vector2Int(-m - 1, 5);
        Assert.IsFalse(d.ClipStroke(ref a, ref b));

        // 수평 — y는 그대로, x만 맵 + 여유로
        a = new Vector2Int(-1000, 3); b = new Vector2Int(1000, 3);
        Assert.IsTrue(d.ClipStroke(ref a, ref b));
        Assert.AreEqual(new Vector2Int(-m, 3), a);
        Assert.AreEqual(new Vector2Int(19 + m, 3), b);
        a = new Vector2Int(-1000, 10 + m); b = new Vector2Int(1000, 10 + m); // 위 여유 밖
        Assert.IsFalse(d.ClipStroke(ref a, ref b));

        // 수직 — 거꾸로(위→아래)도
        a = new Vector2Int(7, int.MaxValue); b = new Vector2Int(7, int.MinValue);
        Assert.IsTrue(d.ClipStroke(ref a, ref b));
        Assert.AreEqual(new Vector2Int(7, 9 + m), a);
        Assert.AreEqual(new Vector2Int(7, -m), b);
    }

    [Test]
    public void Stroke_FlushPending_RaisesOnlyNewCells()
    {
        var d = new MapDocument(20, 20);
        var raised = new List<RectInt>();
        d.OnChangedEvent += r => raised.Add(r);

        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall), 1);
        d.StrokeTo(new Vector2Int(2, 5));
        d.FlushPending();
        d.FlushPending(); // 새로 바뀐 칸이 없으면 안 보낸다
        d.StrokeTo(new Vector2Int(6, 5));
        d.FlushPending();
        Assert.AreEqual(0, d.History.UndoCount); // 기록은 획 끝에
        d.EndStroke();

        Assert.AreEqual(3, raised.Count);
        Assert.AreEqual(new RectInt(2, 5, 1, 1), raised[0]);
        Assert.AreEqual(new RectInt(3, 5, 4, 1), raised[1]);
        Assert.AreEqual(0, raised[2].width); // 끝 — 남은 칸 없음, 기록만
        Assert.AreEqual(1, d.History.UndoCount);
        Assert.IsTrue(d.Undo());
        Assert.AreEqual(new RectInt(2, 5, 5, 1), raised[3]);
    }

    [Test]
    public void Resize_UndoRedo_RaisesPropertiesChanged()
    {
        var d = new MapDocument(4, 4);
        Assert.AreEqual(MapEditResult.Done, d.Resize(8, 8, new Vector2Int(1, 1)));
        int raised = 0;
        d.OnPropertiesChangedEvent += () => raised++;
        d.Undo();
        Assert.AreEqual(1, raised);
        Assert.AreEqual(Vector2Int.zero, d.Origin);
        d.Redo();
        Assert.AreEqual(2, raised);
    }

    [Test]
    public void FileData_BadMarkersAndUnknownTerrain_Warn()
    {
        MapFileData a = Sample();
        a.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(5, 4), Unit = 0, Count = 1, Squad = string.Empty }); // 유닛·소대 없음
        a.Crates.Add(new MapFileData.CrateSpot { Cell = new Vector2Int(5, 0), Crate = string.Empty });
        a.Terrain[3] = 250;

        var warnings = new List<string>();
        MapDocument d = MapDocument.FromFileData(a, new FloorRefs(), warnings);
        Assert.AreEqual(MapMarkerType.None, d.MarkerAt(new Vector2Int(5, 4)).Kind);
        Assert.AreEqual(MapMarkerType.None, d.MarkerAt(new Vector2Int(5, 0)).Kind);
        Assert.AreEqual(TerrainType.Empty, d.TerrainAt(new Vector2Int(3, 0)));
        Assert.AreEqual(2, warnings.Count, string.Join(" / ", warnings));
    }

    private static MapFileData Sample()
    {
        var f = new MapFileData { Name = "편집 시험", Width = 6, Height = 5, Origin = new Vector2Int(-3, 7), SquadPatrolShape = PatrolShapeType.FigureEight, SquadPatrolRadius = 9 };
        f.Terrain = new byte[30];
        f.Floor = new byte[30];
        for (int i = 0; i < 30; i++)
        {
            f.Terrain[i] = (byte)(i % 7 == 0 ? TerrainType.OuterWall : TerrainType.Floor);
            f.Floor[i] = (byte)(i % 3 == 0 ? 1 : i % 3 == 1 ? 4 : 0);
        }
        f.FloorKeys[0] = "Concrete";
        f.FloorKeys[1] = "Dirt";
        f.FloorKeys[4] = "Moss";
        f.Spawns.Add(new Vector2Int(1, 1));
        f.Extractions.Add(new Vector2Int(4, 3));
        f.Strongholds.Add(new Vector2Int(2, 2));
        f.Interacts.Add(new Vector2Int(4, 1));
        f.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(2, 3), Unit = 9001, Count = 3, Squad = string.Empty });
        f.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(1, 3), Count = 1, Squad = "Scout", Boss = true });
        f.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(1, 2), Ore = 7003 });
        f.Crates.Add(new MapFileData.CrateSpot { Cell = new Vector2Int(2, 1), Crate = "FieldCrate" });
        return f;
    }

    [Test]
    public void FileData_RoundTrip()
    {
        var refs = new FloorRefs();
        MapFileData a = Sample();
        MapDocument d = MapDocument.FromFileData(a, refs);
        Assert.IsFalse(d.CanUndo);
        MapFileData b = d.ToFileData(refs);

        Assert.AreEqual(a.Name, b.Name);
        Assert.AreEqual(a.Origin, b.Origin);
        Assert.AreEqual(a.SquadPatrolShape, b.SquadPatrolShape);
        Assert.AreEqual(a.SquadPatrolRadius, b.SquadPatrolRadius);
        CollectionAssert.AreEqual(a.Terrain, b.Terrain);
        CollectionAssert.AreEqual(a.Floor, b.Floor);
        CollectionAssert.AreEquivalent(a.FloorKeys, b.FloorKeys);
        CollectionAssert.AreEquivalent(a.Spawns, b.Spawns);
        CollectionAssert.AreEquivalent(a.Extractions, b.Extractions);
        CollectionAssert.AreEquivalent(a.Strongholds, b.Strongholds);
        CollectionAssert.AreEquivalent(a.Interacts, b.Interacts);
        CollectionAssert.AreEquivalent(a.Enemies, b.Enemies);
        CollectionAssert.AreEquivalent(a.Ores, b.Ores);
        CollectionAssert.AreEquivalent(a.Crates, b.Crates);

        // 파일 글로도 — 쓰고 읽어 같은 문서.
        MapFileData c = MapFile.Read(MapFile.Write(b), null, out string error);
        Assert.IsNotNull(c, error);
        CollectionAssert.AreEqual(b.Terrain, MapDocument.FromFileData(c, refs).ToFileData(refs).Terrain);
    }

    [Test]
    public void FileData_FloorRemapAndOverlaps()
    {
        MapFileData a = Sample();
        a.Floor[0] = 9;
        a.FloorKeys[9] = "Moss"; // 다른 판에서 Moss가 9였던 파일 → 이 판 4
        a.Terrain[5] = (byte)TerrainType.Block;
        a.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(1, 1), Unit = 9001, Count = 1, Squad = string.Empty }); // 출격 칸과 겹침
        a.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(1, 2), Ore = 7004 });

        var warnings = new List<string>();
        MapDocument d = MapDocument.FromFileData(a, new FloorRefs(), warnings);
        Assert.AreEqual(4, d.FloorAt(Vector2Int.zero));
        Assert.AreEqual(TerrainType.Floor, d.TerrainAt(new Vector2Int(5, 0)));
        Assert.AreEqual(MapMarkerType.Spawn, d.MarkerAt(new Vector2Int(1, 1)).Kind);
        Assert.AreEqual(7003u, d.OreAt(new Vector2Int(1, 2)));
        Assert.AreEqual(3, warnings.Count, string.Join(" / ", warnings)); // 블록·표시 겹침·광석 겹침

        // 바닥이 전부 0이면 바닥 층 없이.
        var empty = new MapDocument(3, 3);
        Assert.AreEqual(0, empty.ToFileData().Floor.Length);
    }

    [Test]
    public void Wall_PaintSetsStyle_UndoRestoresBoth()
    {
        var d = new MapDocument(6, 6);
        Assert.AreEqual(0, d.WallAt(new Vector2Int(1, 1)));

        // 모양 붓 = 판정도 그 모양을 따른다
        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall, 2), 1);
        d.StrokeTo(new Vector2Int(1, 1));
        d.StrokeTo(new Vector2Int(3, 1));
        Assert.AreEqual(MapEditResult.Done, d.EndStroke());
        Assert.AreEqual(TerrainType.OuterWall, d.TerrainAt(new Vector2Int(2, 1)));
        Assert.AreEqual(2, d.WallAt(new Vector2Int(2, 1)));

        // 같은 판정·다른 모양도 한 번의 편집
        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall), 1);
        d.StrokeTo(new Vector2Int(2, 1));
        Assert.AreEqual(MapEditResult.Done, d.EndStroke());
        Assert.AreEqual(0, d.WallAt(new Vector2Int(2, 1)));
        Assert.IsTrue(d.Undo());
        Assert.AreEqual(2, d.WallAt(new Vector2Int(2, 1)));

        // 바닥으로 지우면 모양 0, 되돌리면 판정·모양 둘 다
        d.BeginStroke(MapPaint.Erase(MapLayerType.Terrain), 1);
        d.StrokeTo(new Vector2Int(1, 1));
        d.EndStroke();
        Assert.AreEqual(TerrainType.Floor, d.TerrainAt(new Vector2Int(1, 1)));
        Assert.AreEqual(0, d.WallAt(new Vector2Int(1, 1)));
        Assert.IsTrue(d.Undo());
        Assert.AreEqual(TerrainType.OuterWall, d.TerrainAt(new Vector2Int(1, 1)));
        Assert.AreEqual(2, d.WallAt(new Vector2Int(1, 1)));

        // 스포이트 = 판정 + 모양
        MapPaint picked = d.Pick(MapLayerType.Terrain, new Vector2Int(1, 1));
        Assert.AreEqual(2, picked.Wall);

        // 약한 벽 기본 = 1, 벽 아닌 판정에 모양을 줘도 0
        Assert.AreEqual(1, MapPaint.Terrain(TerrainType.WeakWall).Wall);
        Assert.AreEqual(0, MapPaint.Terrain(TerrainType.Chasm, 2).Wall);
    }

    [Test]
    public void Wall_FillSeparatesStyles_ResizeKeeps()
    {
        var d = new MapDocument(5, 1, TerrainType.OuterWall);
        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall, 2), 1);
        d.StrokeTo(new Vector2Int(2, 0));
        d.EndStroke();

        // 왼쪽 기본 외벽 영역만 — 가운데 Rust에서 멈춘다
        Assert.AreEqual(MapEditResult.Done, d.Fill(new Vector2Int(0, 0), MapPaint.Terrain(TerrainType.WeakWall)));
        Assert.AreEqual(TerrainType.WeakWall, d.TerrainAt(new Vector2Int(1, 0)));
        Assert.AreEqual(1, d.WallAt(new Vector2Int(1, 0)));
        Assert.AreEqual(2, d.WallAt(new Vector2Int(2, 0)));
        Assert.AreEqual(TerrainType.OuterWall, d.TerrainAt(new Vector2Int(3, 0)));
        Assert.AreEqual(MapEditResult.NoChange, d.Fill(new Vector2Int(2, 0), MapPaint.Terrain(TerrainType.OuterWall, 2)));

        Assert.AreEqual(MapEditResult.Done, d.Resize(6, 1, Vector2Int.zero, TerrainType.WeakWall));
        Assert.AreEqual(2, d.WallAt(new Vector2Int(2, 0)));
        Assert.AreEqual(1, d.WallAt(new Vector2Int(5, 0)), "새 칸 = 채울 판정의 기본");
        Assert.IsTrue(d.Undo());
        Assert.AreEqual(5, d.Width);
        Assert.AreEqual(2, d.WallAt(new Vector2Int(2, 0)));
    }

    [Test]
    public void Wall_MismatchedStyle_FallsBackToJudgmentDefault()
    {
        // 표 없이도 기본 둘은 판정을 맞춘다
        var d = new MapDocument(4, 1);
        d.BeginStroke(MapPaint.Terrain(TerrainType.WeakWall, WallDatabaseSO.DefaultOuterId), 1);
        d.StrokeTo(new Vector2Int(0, 0));
        d.EndStroke();
        Assert.AreEqual(WallDatabaseSO.DefaultWeakId, d.WallAt(new Vector2Int(0, 0)));

        // 표가 있으면 외벽 모양(Rust 2)을 약한 벽에 칠해도 기본
        d.WallRefs = new FloorRefs();
        d.BeginStroke(MapPaint.Terrain(TerrainType.WeakWall, 2), 1);
        d.StrokeTo(new Vector2Int(1, 0));
        d.EndStroke();
        Assert.AreEqual(WallDatabaseSO.DefaultWeakId, d.WallAt(new Vector2Int(1, 0)));
        Assert.AreEqual(MapEditResult.NoChange, d.Fill(new Vector2Int(1, 0), MapPaint.Terrain(TerrainType.WeakWall, 2)));

        // 파일에서 refs 없이 — 판정 다른 기본 Id 바로잡음
        MapFileData f = d.ToFileData(new FloorRefs());
        f.Terrain[2] = (byte)TerrainType.OuterWall;
        f.Wall = new byte[] { 1, 1, 1, 0 };
        MapDocument back = MapDocument.FromFileData(f);
        Assert.AreEqual(WallDatabaseSO.DefaultOuterId, back.WallAt(new Vector2Int(2, 0)));
        Assert.AreEqual(0, back.WallAt(new Vector2Int(3, 0)));
    }

    [Test]
    public void Wall_FileData_RoundTrip_OmitsLayerWhenDefault()
    {
        var refs = new FloorRefs();
        var d = new MapDocument(4, 3, TerrainType.OuterWall);
        Assert.AreEqual(0, d.ToFileData(refs).Wall.Length, "전부 기본이면 층 없음");

        d.BeginStroke(MapPaint.Terrain(TerrainType.OuterWall, 2), 1);
        d.StrokeTo(new Vector2Int(1, 1));
        d.EndStroke();
        MapFileData f = d.ToFileData(refs);
        Assert.AreEqual(12, f.Wall.Length);
        Assert.AreEqual("Rust", f.WallKeys[2]);

        var warnings = new List<string>();
        MapDocument back = MapDocument.FromFileData(MapFile.Read(MapFile.Write(f), warnings, out _), refs, warnings);
        CollectionAssert.IsEmpty(warnings);
        Assert.AreEqual(2, back.WallAt(new Vector2Int(1, 1)));
        Assert.AreEqual(0, back.WallAt(new Vector2Int(0, 0)));
    }
}
