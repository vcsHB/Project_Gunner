using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 맵 파일 형식 — <see cref="MapFile"/> 왕복·옛/새 판·길이 틀림·믿지 못할 입력 상한, <see cref="MapFileConvert"/> 모르는 Id,
/// <see cref="MapLibrary"/> 파일 이름·저장 경로 겹침. 전역 표 대신 가짜 표, 파일은 임시 폴더.
/// </summary>
public class MapFileTests
{
    private readonly List<Object> _made = new();

    private class FakeRefs : IMapRefResolver
    {
        public readonly Dictionary<uint, UnitDataSO> Units = new();
        public readonly Dictionary<uint, MaterialDataSO> Ores = new();
        public readonly Dictionary<string, SquadDataSO> Squads = new();
        public readonly Dictionary<string, byte> FloorIds = new() { { "Concrete", 0 }, { "Dirt", 1 }, { "Moss", 4 } };

        public UnitDataSO Unit(uint id) => Units.TryGetValue(id, out UnitDataSO u) ? u : null;
        public MaterialDataSO Ore(uint id) => Ores.TryGetValue(id, out MaterialDataSO o) ? o : null;
        public SquadDataSO Squad(string key) => key != null && Squads.TryGetValue(key, out SquadDataSO s) ? s : null;
        public FieldCrate Crate(string key) => null;

        public string KeyOf(SquadDataSO squad)
        {
            foreach (KeyValuePair<string, SquadDataSO> kv in Squads)
                if (kv.Value == squad) return kv.Key;
            return null;
        }

        public string KeyOf(FieldCrate crate) => null;
        public bool HasFloor(byte id) => FloorKey(id) != null;
        public bool TryFloorByKey(string key, out byte id) => FloorIds.TryGetValue(key, out id);

        public string FloorKey(byte id)
        {
            foreach (KeyValuePair<string, byte> kv in FloorIds)
                if (kv.Value == id) return kv.Key;
            return null;
        }

        // 벽 모양 — 기본 0·1 + "Rust"(2, 외벽)·"Crumble"(5, 약한 벽)
        public readonly Dictionary<string, (byte Id, TerrainType Terrain)> Walls = new()
        {
            { "Outer", (0, TerrainType.OuterWall) }, { "Weak", (1, TerrainType.WeakWall) },
            { "Rust", (2, TerrainType.OuterWall) }, { "Crumble", (5, TerrainType.WeakWall) },
        };

        public bool TryWall(byte id, out TerrainType terrain)
        {
            foreach (KeyValuePair<string, (byte Id, TerrainType Terrain)> kv in Walls)
                if (kv.Value.Id == id) { terrain = kv.Value.Terrain; return true; }
            terrain = TerrainType.OuterWall;
            return false;
        }

        public bool TryWallByKey(string key, out byte id, out TerrainType terrain)
        {
            bool ok = Walls.TryGetValue(key, out (byte Id, TerrainType Terrain) w);
            id = w.Id;
            terrain = ok ? w.Terrain : TerrainType.OuterWall;
            return ok;
        }

        public string WallKey(byte id)
        {
            foreach (KeyValuePair<string, (byte Id, TerrainType Terrain)> kv in Walls)
                if (kv.Value.Id == id) return kv.Key;
            return null;
        }
    }

    private string _dir;

    [TearDown]
    public void TearDown()
    {
        for (int i = 0; i < _made.Count; i++) Object.DestroyImmediate(_made[i]);
        _made.Clear();
        if (_dir != null && Directory.Exists(_dir)) Directory.Delete(_dir, true);
        _dir = null;
    }

    private string TempDir()
    {
        _dir ??= Path.Combine(Path.GetTempPath(), "GunnerMapFileTests_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        return _dir;
    }

    private T Made<T>(T o) where T : Object { _made.Add(o); return o; }

    private FakeRefs Refs()
    {
        var refs = new FakeRefs();
        var unit = Made(ScriptableObject.CreateInstance<UnitDataSO>());
        SetId(unit, 9001);
        refs.Units[9001] = unit;
        var ore = Made(ScriptableObject.CreateInstance<MaterialDataSO>());
        SetId(ore, 7003);
        refs.Ores[7003] = ore;
        refs.Squads["Scout"] = Made(ScriptableObject.CreateInstance<SquadDataSO>());
        return refs;
    }

    private static void SetId(ItemDataSO item, uint id)
    {
        var so = new SerializedObject(item);
        so.FindProperty("_id").longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // 6×5, 가장자리 외벽, 바닥 Id 섞음, 표시 전부 하나 이상.
    private static MapFileData Sample(bool floor = true)
    {
        var d = new MapFileData { Name = "시험 맵", Width = 6, Height = 5, Origin = new Vector2Int(-3, 7), SquadPatrolShape = PatrolShapeType.FigureEight, SquadPatrolRadius = 9 };
        d.Terrain = new byte[30];
        for (int y = 0; y < 5; y++)
        for (int x = 0; x < 6; x++)
            d.Terrain[y * 6 + x] = (byte)(x == 0 || y == 0 || x == 5 || y == 4 ? TerrainType.OuterWall : (x == 3 ? TerrainType.Chasm : TerrainType.Floor));
        if (floor)
        {
            d.Floor = new byte[30];
            for (int i = 0; i < 30; i++) d.Floor[i] = (byte)(i % 3 == 0 ? 1 : i % 3 == 1 ? 4 : 0);
            d.FloorKeys[0] = "Concrete";
            d.FloorKeys[1] = "Dirt";
            d.FloorKeys[4] = "Moss";
        }

        d.Spawns.Add(new Vector2Int(1, 1));
        d.Extractions.Add(new Vector2Int(4, 3));
        d.Strongholds.Add(new Vector2Int(2, 2));
        d.Interacts.Add(new Vector2Int(4, 1));
        d.CoreSites.Add(new Vector2Int(3, 2));
        d.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(2, 3), Unit = 9001, Count = 3, Squad = string.Empty });
        d.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(4, 2), Unit = 9001, Count = 1, Squad = string.Empty, Boss = true });
        d.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(1, 3), Count = 1, Squad = "Scout" });
        d.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(1, 2), Ore = 7003 });
        d.Crates.Add(new MapFileData.CrateSpot { Cell = new Vector2Int(2, 1), Crate = "FieldCrate" });
        return d;
    }

    private static void AssertSame(MapFileData a, MapFileData b, bool crates = true)
    {
        Assert.AreEqual(a.Name, b.Name);
        Assert.AreEqual(a.Width, b.Width);
        Assert.AreEqual(a.Height, b.Height);
        Assert.AreEqual(a.Origin, b.Origin);
        Assert.AreEqual(a.SquadPatrolShape, b.SquadPatrolShape);
        Assert.AreEqual(a.SquadPatrolRadius, b.SquadPatrolRadius);
        CollectionAssert.AreEqual(a.Terrain, b.Terrain);
        CollectionAssert.AreEqual(a.Floor, b.Floor);
        CollectionAssert.AreEqual(a.Wall, b.Wall);
        CollectionAssert.AreEqual(a.Spawns, b.Spawns);
        CollectionAssert.AreEqual(a.Extractions, b.Extractions);
        CollectionAssert.AreEqual(a.Strongholds, b.Strongholds);
        CollectionAssert.AreEqual(a.Interacts, b.Interacts);
        CollectionAssert.AreEqual(a.CoreSites, b.CoreSites);
        CollectionAssert.AreEqual(a.Enemies, b.Enemies);
        CollectionAssert.AreEqual(a.Ores, b.Ores);
        if (crates) CollectionAssert.AreEqual(a.Crates, b.Crates);
    }

    private static MapFileData ReadOk(string text, List<string> warnings = null)
    {
        MapFileData d = MapFile.Read(text, warnings, out string error);
        Assert.IsNotNull(d, error);
        return d;
    }

    [Test]
    public void WriteRead_RoundTrip_KeepsEverything()
    {
        MapFileData a = Sample();
        var warnings = new List<string>();
        MapFileData b = ReadOk(MapFile.Write(a), warnings);
        AssertSame(a, b);
        CollectionAssert.AreEquivalent(a.FloorKeys, b.FloorKeys);
        CollectionAssert.IsEmpty(warnings);
    }

    [Test]
    public void Convert_RoundTrip_ThroughMapData()
    {
        FakeRefs refs = Refs();
        MapFileData a = Sample();
        var warnings = new List<string>();
        MapDataSO map = Made(MapFileConvert.ToMap(a, refs, warnings));
        Assert.IsTrue(map.IsValid);
        Assert.IsTrue(map.HasFloor);
        Assert.AreEqual(PatrolShapeType.FigureEight, map.SquadPatrolShape);
        Assert.AreEqual(9, map.SquadPatrolRadius);
        Assert.AreEqual(3, map.Enemies.Count);
        Assert.AreSame(refs.Squads["Scout"], map.Enemies[2].squad);
        Assert.IsTrue(map.Enemies[1].boss);

        // 상자는 가짜 표에 없다 — 빼고 경고 하나.
        Assert.AreEqual(0, map.Crates.Count);
        Assert.AreEqual(1, warnings.Count);

        MapFileData b = MapFileConvert.FromMap(map, refs);
        AssertSame(a, b, crates: false);
    }

    [Test]
    public void Read_NoFloorLayer_IsAllDefault()
    {
        MapFileData d = ReadOk(MapFile.Write(Sample(floor: false)));
        Assert.AreEqual(0, d.Floor.Length);
        MapDataSO map = Made(MapFileConvert.ToMap(d, Refs()));
        Assert.IsFalse(map.HasFloor);
        Assert.AreEqual(0, map.FloorAt(2, 2));
    }

    [Test]
    public void Read_RejectsNotMapAndVersionZero()
    {
        string text = MapFile.Write(Sample());
        Assert.IsNull(MapFile.Read(Regex.Replace(text, "\"version\":\\s*\\d+", "\"version\": 0"), null, out string e1));
        Assert.IsNotNull(e1);
        Assert.IsNull(MapFile.Read(text.Replace(MapFile.FormatTag, "other"), null, out string e2));
        Assert.IsNotNull(e2);
        Assert.IsNull(MapFile.Read("{ not json", null, out string e3));
        Assert.IsNotNull(e3);
        Assert.IsNull(MapFile.Read("", null, out _));
    }

    [Test]
    public void Read_NewerVersion_SkipsUnknownSections()
    {
        string text = MapFile.Write(Sample());
        text = Regex.Replace(text, "\"version\":\\s*\\d+", "\"version\": 99, \"triggers\": [{\"kind\": \"wave\", \"at\": 30}], \"weather\": {\"rain\": true}");
        var warnings = new List<string>();
        MapFileData d = ReadOk(text, warnings);
        AssertSame(Sample(), d);
        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Read_TerrainLengthWrong_Fails()
    {
        string text = Regex.Replace(MapFile.Write(Sample()), "\"width\":\\s*6", "\"width\": 7");
        Assert.IsNull(MapFile.Read(text, null, out string error));
        Assert.IsNotNull(error);
    }

    [Test]
    public void Read_FloorLengthWrong_DropsFloorOnly()
    {
        // 6×5 바닥 층(30칸)을 7×5(35칸) 파일에 끼운다.
        MapFileData small = Sample();
        string floorLayer = Regex.Match(MapFile.Write(small), "\"floor\":\\s*\"[^\"]+\"").Value;

        MapFileData big = Sample(floor: false);
        big.Width = 7;
        big.Terrain = new byte[35];
        for (int i = 0; i < 35; i++) big.Terrain[i] = (byte)TerrainType.Floor;
        string text = Regex.Replace(MapFile.Write(big), "\"floor\":\\s*\"\"", floorLayer);

        var warnings = new List<string>();
        MapFileData d = ReadOk(text, warnings);
        Assert.AreEqual(35, d.Terrain.Length);
        Assert.AreEqual(0, d.Floor.Length);
        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Read_UnknownTerrainAndOutOfBounds_FixedWithWarnings()
    {
        MapFileData a = Sample();
        a.Terrain[7] = 200;
        a.Spawns.Add(new Vector2Int(6, 0));
        a.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(-1, 2), Unit = 9001, Count = 1, Squad = string.Empty });

        var warnings = new List<string>();
        MapFileData d = ReadOk(MapFile.Write(a), warnings);
        Assert.AreEqual((byte)TerrainType.Empty, d.Terrain[7]);
        Assert.AreEqual(1, d.Spawns.Count);
        Assert.AreEqual(3, d.Enemies.Count);
        Assert.AreEqual(3, warnings.Count);
    }

    [Test]
    public void Convert_UnknownIds_SkippedOrDefaulted()
    {
        FakeRefs refs = Refs();
        MapFileData a = Sample();
        a.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(2, 2), Unit = 9999, Count = 1, Squad = string.Empty });
        a.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(2, 2), Count = 1, Squad = "Gone" });
        a.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(2, 2), Ore = 7999 });
        a.Crates.Clear();

        // 파일 Id 4는 키 "Moss" → 이 판에서도 4. 파일 Id 9 = 키 "Moss"인데 이 판에선 4로 다시 찾는다. Id 7 = 키 없음·표에 없음 → 0.
        a.Floor[8] = 9;
        a.FloorKeys[9] = "Moss";
        a.Floor[9] = 7;
        a.Floor[10] = 2;
        a.FloorKeys[2] = "Lava";

        var warnings = new List<string>();
        MapDataSO map = Made(MapFileConvert.ToMap(ReadOk(MapFile.Write(a)), refs, warnings));
        Assert.AreEqual(3, map.Enemies.Count);
        Assert.AreEqual(1, map.Ores.Count);
        Assert.AreEqual(4, map.Floor[8]);
        Assert.AreEqual(0, map.Floor[9]);
        Assert.AreEqual(0, map.Floor[10]);
        Assert.AreEqual(4, map.Floor[1]);
        Assert.AreEqual(1, map.Floor[0]);
        Assert.AreEqual(5, warnings.Count);
    }

    [Test]
    public void SafeFileName_StripsPathAndReserved()
    {
        Assert.AreEqual("외곽 폐허", MapLibrary.SafeFileName("  외곽 폐허 "));
        Assert.AreEqual("_.._etc_passwd", MapLibrary.SafeFileName("../../etc/passwd"));
        Assert.IsFalse(MapLibrary.SafeFileName("..\\..\\x").Contains("\\"));
        Assert.AreEqual("a_b_c", MapLibrary.SafeFileName("a:b*c"));
        Assert.AreEqual("_CON", MapLibrary.SafeFileName("CON"));
        Assert.AreEqual("_nul.txt", MapLibrary.SafeFileName("nul.txt"));
        Assert.AreEqual("Map", MapLibrary.SafeFileName("..."));
        Assert.AreEqual("Map", MapLibrary.SafeFileName(null));
        Assert.AreEqual(MapLibrary.MaxFileNameLength, MapLibrary.SafeFileName(new string('x', 200)).Length);
    }

    [Test]
    public void Read_EnemyCountAndSpotLists_Capped()
    {
        MapFileData a = Sample();
        a.Enemies[0] = new MapFileData.EnemySpot { Cell = new Vector2Int(2, 3), Unit = 9001, Count = 100000, Squad = string.Empty };
        a.Enemies[1] = new MapFileData.EnemySpot { Cell = new Vector2Int(4, 2), Unit = 9001, Count = -5, Squad = string.Empty };
        for (int i = 0; i < MapFile.MaxSpots + 10; i++) a.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(1, 1), Ore = 7003 });
        for (int i = 0; i < MapFile.MaxSpots + 1; i++) a.Spawns.Add(new Vector2Int(1, 1));

        var warnings = new List<string>();
        MapFileData d = ReadOk(MapFile.Write(a), warnings);
        Assert.AreEqual(MapFile.MaxEnemyCount, d.Enemies[0].Count);
        Assert.AreEqual(1, d.Enemies[1].Count);
        Assert.AreEqual(MapFile.MaxSpots, d.Ores.Count);
        Assert.AreEqual(MapFile.MaxSpots, d.Spawns.Count);
        Assert.AreEqual(3, warnings.Count);

        // 변환도 같은 상한 — 데이터를 손으로 만든 경우.
        a.Ores.Clear();
        a.Crates.Clear();
        MapDataSO map = Made(MapFileConvert.ToMap(a, Refs()));
        Assert.AreEqual(MapFile.MaxEnemyCount, map.Enemies[0].count);
        Assert.AreEqual(1, map.Enemies[1].count);
    }

    [Test]
    public void Read_BlockTerrain_BecomesFloor()
    {
        MapFileData a = Sample();
        a.Terrain[7] = (byte)TerrainType.Block;
        a.Terrain[8] = (byte)TerrainType.Block;
        var warnings = new List<string>();
        MapFileData d = ReadOk(MapFile.Write(a), warnings);
        Assert.AreEqual((byte)TerrainType.Floor, d.Terrain[7]);
        Assert.AreEqual((byte)TerrainType.Floor, d.Terrain[8]);
        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Read_OriginOutOfRange_Clamped()
    {
        MapFileData a = Sample();
        a.Origin = new Vector2Int(int.MaxValue, -500000);
        var warnings = new List<string>();
        MapFileData d = ReadOk(MapFile.Write(a), warnings);
        Assert.AreEqual(new Vector2Int(MapFile.MaxOrigin, -MapFile.MaxOrigin), d.Origin);
        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Name_TagsStrippedAndLengthCapped()
    {
        Assert.AreEqual("color=redX/color", MapFile.SanitizeName("<color=red>X</color>"));
        Assert.AreEqual("ab", MapFile.SanitizeName(" a\nb\t "));
        Assert.AreEqual(string.Empty, MapFile.SanitizeName(null));
        Assert.AreEqual(MapFile.MaxNameLength, MapFile.SanitizeName(new string('x', 200)).Length);

        // 47자 + 이모지(서로게이트 쌍) — 쌍을 쪼개지 않고 뺀다.
        string emoji = new string('x', MapFile.MaxNameLength - 1) + "\U0001F600";
        string cut = MapFile.SanitizeName(emoji);
        Assert.AreEqual(MapFile.MaxNameLength - 1, cut.Length);
        Assert.IsFalse(char.IsSurrogate(cut[cut.Length - 1]));

        MapFileData a = Sample();
        a.Name = "<b>굵게</b>";
        var warnings = new List<string>();
        Assert.AreEqual("b굵게/b", ReadOk(MapFile.Write(a), warnings).Name);
        CollectionAssert.IsEmpty(warnings); // 쓸 때 이미 걸렀다

        string text = MapFile.Write(Sample()).Replace("시험 맵", "<size=999>큰</size>");
        Assert.AreEqual("size=999큰/size", ReadOk(text, warnings).Name);
        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Load_TooLargeFile_Fails()
    {
        string path = Path.Combine(TempDir(), "big" + MapFile.Extension);
        using (var f = new FileStream(path, FileMode.Create)) f.SetLength(MapFile.MaxFileBytes + 1);
        LogAssert.Expect(LogType.Error, new Regex("상한"));
        Assert.IsNull(MapFile.Load(path));
    }

    [Test]
    public void Save_ReplacesAtomically_AndReportsFailure()
    {
        string path = Path.Combine(TempDir(), "a" + MapFile.Extension);
        Assert.IsTrue(MapFile.Save(path, Sample(), out string e1), e1);
        MapFileData b = Sample();
        b.Name = "두 번째";
        Assert.IsTrue(MapFile.Save(path, b, out string e2), e2);
        Assert.AreEqual("두 번째", MapFile.Load(path).Name);
        Assert.IsFalse(File.Exists(path + ".tmp"));
        CollectionAssert.AreEquivalent(new[] { path }, Directory.GetFiles(TempDir()));

        // 대상 자리가 폴더 — 실패를 돌려주고 던지지 않는다.
        string dirPath = Path.Combine(TempDir(), "folder" + MapFile.Extension);
        Directory.CreateDirectory(dirPath);
        LogAssert.Expect(LogType.Error, new Regex("저장 실패"));
        Assert.IsFalse(MapFile.Save(dirPath, Sample(), out string e3));
        Assert.IsNotNull(e3);
        Assert.IsFalse(File.Exists(dirPath + ".tmp"));
    }

    [Test]
    public void SafeFileName_KeepsSurrogatePairs()
    {
        string s = MapLibrary.SafeFileName(new string('x', MapLibrary.MaxFileNameLength - 1) + "\U0001F600");
        Assert.AreEqual(MapLibrary.MaxFileNameLength - 1, s.Length);
        Assert.AreEqual("a\U0001F600b", MapLibrary.SafeFileName("a\U0001F600b"));
        Assert.AreEqual("a_b", MapLibrary.SafeFileName("a\uD800b")); // 짝 없는 서로게이트
    }

    [Test]
    public void SavePath_DifferentNameSameFile_GetsSuffix()
    {
        string dir = TempDir();
        MapFileData a = Sample();
        a.Name = "a:b";
        string p1 = MapLibrary.SavePathIn(dir, a.Name);
        Assert.AreEqual("a_b" + MapFile.Extension, Path.GetFileName(p1));
        Assert.IsTrue(MapFile.Save(p1, a, out _));

        // 같은 맵 다시 저장 = 같은 자리.
        Assert.AreEqual(p1, MapLibrary.SavePathIn(dir, "a:b"));

        // 다른 이름이 같은 파일 이름 — 덮지 않고 _2, _3.
        string p2 = MapLibrary.SavePathIn(dir, "a*b");
        Assert.AreEqual("a_b_2" + MapFile.Extension, Path.GetFileName(p2));
        MapFileData b = Sample();
        b.Name = "a*b";
        Assert.IsTrue(MapFile.Save(p2, b, out _));
        Assert.AreEqual("a_b_3" + MapFile.Extension, Path.GetFileName(MapLibrary.SavePathIn(dir, "a?b")));
        Assert.AreEqual(p2, MapLibrary.SavePathIn(dir, "a*b"));

        // 긴 이름에 꼬리 — 길이 상한 안.
        string longName = new string('y', 100);
        MapFileData c = Sample();
        c.Name = "other";
        Assert.IsTrue(MapFile.Save(MapLibrary.SavePathIn(dir, longName), c, out _));
        string p4 = Path.GetFileNameWithoutExtension(MapLibrary.SavePathIn(dir, longName));
        Assert.AreEqual(MapLibrary.MaxFileNameLength, p4.Length);
        StringAssert.EndsWith("_2", p4);
    }

    [Test]
    public void SavePath_AllSuffixesTaken_Null_PeekNameEscaped()
    {
        string dir = TempDir();
        MapFileData a = Sample();
        a.Name = "따옴표\"와 \\ 역슬래시";
        string path = Path.Combine(dir, "peek" + MapFile.Extension);
        Assert.IsTrue(MapFile.Save(path, a, out _));
        Assert.AreEqual(MapFile.SanitizeName(a.Name), MapFile.PeekName(path));
        File.WriteAllText(path, "{\"format\":\"other\",\"name\":\"x\"}");
        Assert.IsNull(MapFile.PeekName(path));

        // 꼬리 자리가 다 남의 맵 → null(덮지 않는다).
        MapFileData other = Sample();
        other.Name = "other";
        for (int n = 1; n <= MapLibrary.MaxSuffix; n++)
            Assert.IsTrue(MapFile.Save(Path.Combine(dir, (n == 1 ? "full" : "full_" + n) + MapFile.Extension), other, out _));
        Assert.IsNull(MapLibrary.SavePathIn(dir, "full"));
        Assert.IsNotNull(MapLibrary.SavePathIn(dir, "other"));
    }

    // Sample + 벽 모양: (2,0) 외벽 "Rust"(2), (2,2) 약한 벽 "Crumble"(5), (4,2) 약한 벽 기본(1). 나머지 외벽 기본 0.
    private static MapFileData WallSample()
    {
        MapFileData d = Sample();
        d.Crates.Clear();
        d.Terrain[2 * 6 + 2] = (byte)TerrainType.WeakWall;
        d.Terrain[2 * 6 + 4] = (byte)TerrainType.WeakWall;
        d.Wall = new byte[30];
        for (int i = 0; i < 30; i++) d.Wall[i] = d.Terrain[i] == (byte)TerrainType.WeakWall ? (byte)1 : (byte)0;
        d.Wall[2] = 2;
        d.Wall[2 * 6 + 2] = 5;
        d.WallKeys[0] = "Outer";
        d.WallKeys[1] = "Weak";
        d.WallKeys[2] = "Rust";
        d.WallKeys[5] = "Crumble";
        return d;
    }

    [Test]
    public void Wall_RoundTrip_FileAndMapData()
    {
        MapFileData a = WallSample();
        var warnings = new List<string>();
        MapFileData b = ReadOk(MapFile.Write(a), warnings);
        AssertSame(a, b);
        CollectionAssert.AreEquivalent(a.WallKeys, b.WallKeys);
        CollectionAssert.IsEmpty(warnings);

        FakeRefs refs = Refs();
        MapDataSO map = Made(MapFileConvert.ToMap(b, refs, warnings));
        CollectionAssert.IsEmpty(warnings);
        Assert.IsTrue(map.HasWall);
        Assert.AreEqual(2, map.WallAt(2, 0));
        Assert.AreEqual(5, map.WallAt(2, 2));
        Assert.AreEqual(1, map.WallAt(4, 2));
        Assert.AreEqual(0, map.WallAt(0, 0));
        Assert.AreEqual(0, map.WallAt(1, 1)); // 바닥 칸

        MapFileData c = MapFileConvert.FromMap(map, refs, warnings);
        CollectionAssert.IsEmpty(warnings);
        CollectionAssert.AreEqual(a.Wall, c.Wall);
        Assert.AreEqual("Rust", c.WallKeys[2]);
        Assert.AreEqual("Crumble", c.WallKeys[5]);
    }

    [Test]
    public void Wall_Version1File_JudgmentDefaults()
    {
        MapFileData a = Sample();
        a.Terrain[2 * 6 + 2] = (byte)TerrainType.WeakWall;
        string text = Regex.Replace(MapFile.Write(a), "\"version\":\\s*\\d+", "\"version\": 1");
        var warnings = new List<string>();
        MapFileData d = ReadOk(text, warnings);
        CollectionAssert.IsEmpty(warnings);
        Assert.AreEqual(0, d.Wall.Length);

        MapDataSO map = Made(MapFileConvert.ToMap(d, Refs()));
        Assert.IsFalse(map.HasWall);
        Assert.AreEqual(WallDatabaseSO.DefaultOuterId, map.WallAt(0, 0));
        Assert.AreEqual(WallDatabaseSO.DefaultWeakId, map.WallAt(2, 2));
        Assert.AreEqual(0, map.WallAt(1, 1));

        MapDocument doc = MapDocument.FromFileData(d, Refs());
        Assert.AreEqual(WallDatabaseSO.DefaultOuterId, doc.WallAt(new Vector2Int(0, 0)));
        Assert.AreEqual(WallDatabaseSO.DefaultWeakId, doc.WallAt(new Vector2Int(2, 2)));
        Assert.AreEqual(0, doc.ToFileData(Refs()).Wall.Length); // 다시 써도 층 없음
    }

    [Test]
    public void Wall_UnknownAndMismatch_DefaultWithWarnings()
    {
        MapFileData a = WallSample();
        a.Wall[3] = 5;                 // 외벽 칸에 약한 벽 모양("Crumble") → 외벽 기본 + 경고
        a.Wall[2 * 6 + 4] = 6;         // 약한 벽 칸, 키 "Gone" → 약한 벽 기본 + 경고
        a.WallKeys[6] = "Gone";
        a.Wall[6] = 9;                 // 외벽 칸, 키 없고 표에 없는 Id → 외벽 기본 + 경고
        a.Wall[7] = 2;                 // 바닥 칸 — 뜻 없음, 경고 없이 0

        var warnings = new List<string>();
        MapDataSO map = Made(MapFileConvert.ToMap(ReadOk(MapFile.Write(a)), Refs(), warnings));
        Assert.AreEqual(3, warnings.Count, string.Join(" / ", warnings));
        Assert.AreEqual(0, map.WallAt(3, 0));
        Assert.AreEqual(1, map.WallAt(4, 2));
        Assert.AreEqual(0, map.WallAt(0, 1));
        Assert.AreEqual(0, map.WallAt(1, 1));
        Assert.AreEqual(2, map.WallAt(2, 0)); // 맞는 건 그대로
        Assert.AreEqual(5, map.WallAt(2, 2));

        // 키가 이 판에서 다른 Id면 키로(파일 Id 7 = "Rust" → 2)
        MapFileData k = WallSample();
        k.Wall[4] = 7;
        k.WallKeys[7] = "Rust";
        var w2 = new List<string>();
        MapDataSO map2 = Made(MapFileConvert.ToMap(k, Refs(), w2));
        CollectionAssert.IsEmpty(w2);
        Assert.AreEqual(2, map2.WallAt(4, 0));

        // 맵 문서도 같은 규칙
        var w3 = new List<string>();
        MapDocument doc = MapDocument.FromFileData(ReadOk(MapFile.Write(a)), Refs(), w3);
        Assert.AreEqual(3, w3.Count, string.Join(" / ", w3));
        Assert.AreEqual(0, doc.WallAt(new Vector2Int(3, 0)));
        Assert.AreEqual(5, doc.WallAt(new Vector2Int(2, 2)));
        Assert.AreEqual(0, doc.WallAt(new Vector2Int(1, 1)));
    }

    [Test]
    public void Read_WallLengthWrong_DropsWallOnly()
    {
        // 6×5 벽 모양 층(30칸)을 7×5(35칸) 파일에 끼운다.
        string wallLayer = Regex.Match(MapFile.Write(WallSample()), "\"wall\":\\s*\"[^\"]+\"").Value;
        Assert.IsNotEmpty(wallLayer);

        MapFileData big = Sample(floor: false);
        big.Width = 7;
        big.Terrain = new byte[35];
        for (int i = 0; i < 35; i++) big.Terrain[i] = (byte)TerrainType.OuterWall;
        string text = Regex.Replace(MapFile.Write(big), "\"wall\":\\s*\"\"", wallLayer);

        var warnings = new List<string>();
        MapFileData d = ReadOk(text, warnings);
        Assert.AreEqual(35, d.Terrain.Length);
        Assert.AreEqual(0, d.Wall.Length);
        Assert.AreEqual(1, warnings.Count);
    }
}
