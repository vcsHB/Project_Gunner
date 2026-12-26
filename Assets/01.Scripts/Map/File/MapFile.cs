using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

/// <summary>
/// 맵 파일 형식(<c>.gmap</c>) — 맵의 주인. JSON 글(JsonUtility) + 층은 Deflate → base64.
/// 머리: <c>format</c>·<c>version</c>·이름·크기·원점·소대 순찰. 층: 지형·바닥. 목록: 바닥 키 표·출격·탈출·거점·상호작용·적·광석·상자.
///
/// 확장 — 모르는 필드는 JsonUtility가 건너뛴다. 새 절은 필드를 더하고 <see cref="CurrentVersion"/>을 올린다.
/// 더 새 판 파일 = 경고하고 아는 것만 읽음. 옛 판 = <see cref="Upgrade"/>에서 옮긴다.
/// 읽기는 너그럽게(모르는 값·맵 밖 자리는 빼고 경고), 지형 층 길이가 틀리면 실패.
/// </summary>
public static class MapFile
{
    public const string Extension = ".gmap";
    public const string FormatTag = "gunner-map";
    public const int CurrentVersion = 1;

    /// <summary>한 변 최대 칸. 손상·악성 파일이 메모리를 터뜨리지 않게.</summary>
    public const int MaxSide = 2048;

    private const string EncodingDeflate = "deflate-base64";

    #region JSON 모양 — 필드 이름이 곧 형식이다. 바꾸지 말고 더하기만.

#pragma warning disable CS0649
    [Serializable] private class JCell { public int x; public int y; }

    [Serializable] private class JEnemy { public int x; public int y; public uint unit; public int count; public string squad; public bool boss; }

    [Serializable] private class JOre { public int x; public int y; public uint item; }

    [Serializable] private class JCrate { public int x; public int y; public string crate; }

    [Serializable] private class JFloorKey { public int id; public string key; }

    [Serializable] private class JLayers { public string encoding; public string terrain; public string floor; }

    [Serializable]
    private class JMap
    {
        public string format;
        public int version;
        public string name;
        public int width;
        public int height;
        public JCell origin = new();
        public int squadPatrolShape;
        public int squadPatrolRadius = 12;
        public JLayers layers = new();
        public List<JFloorKey> floors = new();
        public List<JCell> spawns = new();
        public List<JCell> extractions = new();
        public List<JCell> strongholds = new();
        public List<JCell> interacts = new();
        public List<JEnemy> enemies = new();
        public List<JOre> ores = new();
        public List<JCrate> crates = new();
    }
#pragma warning restore CS0649

    #endregion

    #region 쓰기

    public static string Write(MapFileData data)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (data.Terrain == null || data.Terrain.Length != data.CellCount)
            throw new ArgumentException($"[MapFile] 지형 층 길이 {data.Terrain?.Length ?? 0} ≠ 칸 수 {data.CellCount}");

        bool hasFloor = data.Floor != null && data.Floor.Length == data.CellCount && data.CellCount > 0;
        var j = new JMap
        {
            format = FormatTag,
            version = CurrentVersion,
            name = data.Name ?? string.Empty,
            width = data.Width,
            height = data.Height,
            origin = Cell(data.Origin),
            squadPatrolShape = (int)data.SquadPatrolShape,
            squadPatrolRadius = data.SquadPatrolRadius,
            layers = new JLayers
            {
                encoding = EncodingDeflate,
                terrain = Pack(data.Terrain),
                floor = hasFloor ? Pack(data.Floor) : string.Empty,
            },
        };

        if (hasFloor)
        {
            // 쓰인 Id만 키 표에 — 읽는 쪽이 키로 다시 찾는다.
            var used = new bool[256];
            for (int i = 0; i < data.Floor.Length; i++) used[data.Floor[i]] = true;
            for (int id = 0; id < 256; id++)
                if (used[id] && data.FloorKeys.TryGetValue((byte)id, out string key) && !string.IsNullOrEmpty(key))
                    j.floors.Add(new JFloorKey { id = id, key = key });
        }

        AddCells(j.spawns, data.Spawns);
        AddCells(j.extractions, data.Extractions);
        AddCells(j.strongholds, data.Strongholds);
        AddCells(j.interacts, data.Interacts);
        foreach (MapFileData.EnemySpot e in data.Enemies)
            j.enemies.Add(new JEnemy { x = e.Cell.x, y = e.Cell.y, unit = e.Unit, count = e.Count, squad = e.Squad ?? string.Empty, boss = e.Boss });
        foreach (MapFileData.OreSpot o in data.Ores)
            j.ores.Add(new JOre { x = o.Cell.x, y = o.Cell.y, item = o.Ore });
        foreach (MapFileData.CrateSpot c in data.Crates)
            j.crates.Add(new JCrate { x = c.Cell.x, y = c.Cell.y, crate = c.Crate ?? string.Empty });

        return JsonUtility.ToJson(j, true);
    }

    #endregion

    #region 읽기

    /// <summary>글 → 데이터. 실패면 null과 error. 고쳐 읽은 것(모르는 값·맵 밖 자리 등)은 warnings에(null 가능).</summary>
    public static MapFileData Read(string text, List<string> warnings, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text)) { error = "빈 파일"; return null; }

        JMap j;
        try { j = JsonUtility.FromJson<JMap>(text); }
        catch (Exception e) { error = $"JSON을 읽을 수 없다 — {e.Message}"; return null; }

        if (j == null || j.format != FormatTag) { error = "맵 파일이 아니다(format)"; return null; }
        if (j.version < 1) { error = $"형식 버전 {j.version}은 모른다"; return null; }
        if (j.version > CurrentVersion) Warn(warnings, $"더 새 형식(버전 {j.version} > {CurrentVersion}) — 아는 것만 읽는다");
        Upgrade(j);

        if (j.width <= 0 || j.height <= 0 || j.width > MaxSide || j.height > MaxSide)
        { error = $"크기 {j.width}×{j.height}가 범위(1~{MaxSide}) 밖"; return null; }

        var data = new MapFileData
        {
            Name = j.name ?? string.Empty,
            Width = j.width,
            Height = j.height,
            Origin = j.origin != null ? new Vector2Int(j.origin.x, j.origin.y) : Vector2Int.zero,
            SquadPatrolRadius = Mathf.Max(0, j.squadPatrolRadius),
        };

        if (Enum.IsDefined(typeof(PatrolShapeType), j.squadPatrolShape)) data.SquadPatrolShape = (PatrolShapeType)j.squadPatrolShape;
        else Warn(warnings, $"모르는 순찰 모양 {j.squadPatrolShape} — Ring으로");

        JLayers layers = j.layers ?? new JLayers();
        if (layers.encoding != EncodingDeflate) { error = $"모르는 층 인코딩 '{layers.encoding}'"; return null; }

        int cells = data.CellCount;
        if (!TryUnpack(layers.terrain, cells, out byte[] terrain) || terrain.Length != cells)
        { error = $"지형 층 길이가 칸 수({cells})와 다르다"; return null; }

        var knownTerrain = new bool[256];
        foreach (TerrainType t in Enum.GetValues(typeof(TerrainType))) knownTerrain[(byte)t] = true;
        int unknownTerrain = 0;
        for (int i = 0; i < terrain.Length; i++)
            if (!knownTerrain[terrain[i]]) { terrain[i] = (byte)TerrainType.Empty; unknownTerrain++; }
        if (unknownTerrain > 0) Warn(warnings, $"모르는 지형 값 {unknownTerrain}칸 — Empty로");
        data.Terrain = terrain;

        if (!string.IsNullOrEmpty(layers.floor))
        {
            if (TryUnpack(layers.floor, cells, out byte[] floor) && floor.Length == cells) data.Floor = floor;
            else Warn(warnings, "바닥 층 길이가 칸 수와 다르다 — 바닥 층 없이(전부 0)");
        }

        if (j.floors != null)
            foreach (JFloorKey f in j.floors)
                if (f != null && f.id >= 0 && f.id <= byte.MaxValue && !string.IsNullOrEmpty(f.key)) data.FloorKeys[(byte)f.id] = f.key;

        ReadCells(j.spawns, data.Spawns, data, "출격", warnings);
        ReadCells(j.extractions, data.Extractions, data, "탈출", warnings);
        ReadCells(j.strongholds, data.Strongholds, data, "거점", warnings);
        ReadCells(j.interacts, data.Interacts, data, "상호작용", warnings);

        int dropped = 0;
        if (j.enemies != null)
            foreach (JEnemy e in j.enemies)
            {
                if (e == null || !data.Contains(new Vector2Int(e.x, e.y))) { dropped++; continue; }
                data.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(e.x, e.y), Unit = e.unit, Count = Mathf.Max(1, e.count), Squad = e.squad ?? string.Empty, Boss = e.boss });
            }
        if (j.ores != null)
            foreach (JOre o in j.ores)
            {
                if (o == null || !data.Contains(new Vector2Int(o.x, o.y))) { dropped++; continue; }
                data.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(o.x, o.y), Ore = o.item });
            }
        if (j.crates != null)
            foreach (JCrate c in j.crates)
            {
                if (c == null || !data.Contains(new Vector2Int(c.x, c.y))) { dropped++; continue; }
                data.Crates.Add(new MapFileData.CrateSpot { Cell = new Vector2Int(c.x, c.y), Crate = c.crate ?? string.Empty });
            }
        if (dropped > 0) Warn(warnings, $"맵 밖 적·광석·상자 자리 {dropped}개 뺌");

        return data;
    }

    // 옛 판 → 지금 판. 판을 올릴 때 여기에 case를 더한다(필드 이름 바꾸기·기본값 채우기).
    private static void Upgrade(JMap j)
    {
        // 판 1이 첫 판 — 옮길 것 없음.
    }

    #endregion

    #region 파일

    public static void Save(string path, MapFileData data)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // 반쯤 쓴 파일이 남지 않게 임시 파일 → 바꿔치기.
        string temp = path + ".tmp";
        File.WriteAllText(temp, Write(data));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    /// <summary>파일 → 데이터. 실패·경고는 콘솔에도 남긴다.</summary>
    public static MapFileData Load(string path, List<string> warnings = null)
    {
        warnings ??= new List<string>();
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception e) { Debug.LogError($"[MapFile] {path} 열기 실패 — {e.Message}"); return null; }

        MapFileData data = Read(text, warnings, out string error);
        if (data == null) Debug.LogError($"[MapFile] {path} — {error}");
        foreach (string w in warnings) Debug.LogWarning($"[MapFile] {path} — {w}");
        return data;
    }

    #endregion

    #region 층 압축

    private static string Pack(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, System.IO.Compression.CompressionLevel.Optimal, true))
            deflate.Write(raw, 0, raw.Length);
        return Convert.ToBase64String(output.ToArray());
    }

    // expected + 1바이트에서 멈춘다 — 길이가 틀린 것만 알면 되고, 큰 덩어리를 다 풀 이유가 없다.
    private static bool TryUnpack(string text, int expected, out byte[] raw)
    {
        raw = null;
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            byte[] packed = Convert.FromBase64String(text);
            using var input = new MemoryStream(packed);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var buffer = new byte[expected + 1];
            int total = 0;
            for (int g = 0; g < buffer.Length && total < buffer.Length; g++)
            {
                int n = deflate.Read(buffer, total, buffer.Length - total);
                if (n <= 0) break;
                total += n;
            }

            raw = new byte[total];
            Buffer.BlockCopy(buffer, 0, raw, 0, total);
            return true;
        }
        catch (Exception) { return false; }
    }

    #endregion

    private static JCell Cell(Vector2Int c) => new() { x = c.x, y = c.y };

    private static void AddCells(List<JCell> into, List<Vector2Int> from)
    {
        for (int i = 0; i < from.Count; i++) into.Add(Cell(from[i]));
    }

    private static void ReadCells(List<JCell> from, List<Vector2Int> into, MapFileData data, string label, List<string> warnings)
    {
        if (from == null) return;
        int dropped = 0;
        foreach (JCell c in from)
        {
            if (c == null || !data.Contains(new Vector2Int(c.x, c.y))) { dropped++; continue; }
            into.Add(new Vector2Int(c.x, c.y));
        }
        if (dropped > 0) Warn(warnings, $"맵 밖 {label} 자리 {dropped}개 뺌");
    }

    private static void Warn(List<string> warnings, string message) => warnings?.Add(message);
}
