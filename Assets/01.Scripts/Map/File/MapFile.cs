using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

/// <summary>
/// 맵 파일 형식(<c>.gmap</c>) — 맵의 주인. JSON 글(JsonUtility) + 층은 Deflate → base64.
/// 머리: <c>format</c>·<c>version</c>·이름·크기·원점·소대 순찰. 층: 지형·바닥·벽 모양(판 2). 목록: 바닥·벽 키 표·출격·탈출·거점·상호작용·적·광석·상자.
///
/// 확장 — 모르는 필드는 JsonUtility가 건너뛴다. 새 절은 필드를 더하고 <see cref="CurrentVersion"/>을 올린다.
/// 더 새 판 파일 = 경고하고 아는 것만 읽음. 옛 판 = <see cref="Upgrade"/>에서 옮긴다.
/// 읽기는 너그럽게(모르는 값·맵 밖 자리는 빼고 경고), 지형 층 길이가 틀리면 실패.
/// 남이 만든 맵(유즈맵)을 그대로 돌리므로 입력은 믿지 않는다 — 크기·개수·적 수·원점·이름·파일 크기 상한.
/// </summary>
public static class MapFile
{
    public const string Extension = ".gmap";
    public const string FormatTag = "gunner-map";
    public const int CurrentVersion = 2;

    /// <summary>한 변 최대 칸. 손상·악성 파일이 메모리를 터뜨리지 않게.</summary>
    public const int MaxSide = 2048;

    /// <summary>적 자리 하나의 수 상한. 남의 맵이 한 칸에 적 수만 마리를 세우지 못하게.</summary>
    public const int MaxEnemyCount = 50;

    /// <summary>자리 목록(출격·탈출·거점·상호작용·적·광석·상자) 하나의 개수 상한. 넘친 것은 잘라내고 경고.</summary>
    public const int MaxSpots = 1024;

    /// <summary>원점 좌표 절댓값 상한. 월드 좌표 계산이 int·float 정밀도를 넘지 않게.</summary>
    public const int MaxOrigin = 100000;

    /// <summary>맵 이름 길이 상한(UTF-16 단위, 서로게이트 쌍 안 쪼갬).</summary>
    public const int MaxNameLength = 48;

    /// <summary>파일 크기 상한. 2048² 두 층을 압축 없이 base64로 넣어도 ~11MB라 넉넉하다.</summary>
    public const long MaxFileBytes = 32L * 1024 * 1024;

    private const string EncodingDeflate = "deflate-base64";

    #region JSON 모양 — 필드 이름이 곧 형식이다. 바꾸지 말고 더하기만.

#pragma warning disable CS0649
    [Serializable] private class JCell { public int x; public int y; }

    [Serializable] private class JEnemy { public int x; public int y; public uint unit; public int count; public string squad; public bool boss; }

    [Serializable] private class JOre { public int x; public int y; public uint item; }

    [Serializable] private class JCrate { public int x; public int y; public string crate; }

    [Serializable] private class JFloorKey { public int id; public string key; }

    [Serializable] private class JLayers { public string encoding; public string terrain; public string floor; public string wall; }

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
        public List<JFloorKey> walls = new();
        public List<JCell> spawns = new();
        public List<JCell> extractions = new();
        public List<JCell> strongholds = new();
        public List<JCell> interacts = new();
        public List<JCell> coreSites = new();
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
        bool hasWall = data.Wall != null && data.Wall.Length == data.CellCount && data.CellCount > 0;
        var j = new JMap
        {
            format = FormatTag,
            version = CurrentVersion,
            name = SanitizeName(data.Name),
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
                wall = hasWall ? Pack(data.Wall) : string.Empty,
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

        if (hasWall)
        {
            var used = new bool[256];
            for (int i = 0; i < data.Wall.Length; i++)
                if (IsStyledByte(data.Terrain[i])) used[data.Wall[i]] = true;
            for (int id = 0; id < 256; id++)
                if (used[id] && data.WallKeys.TryGetValue((byte)id, out string key) && !string.IsNullOrEmpty(key))
                    j.walls.Add(new JFloorKey { id = id, key = key });
        }

        AddCells(j.spawns, data.Spawns);
        AddCells(j.extractions, data.Extractions);
        AddCells(j.strongholds, data.Strongholds);
        AddCells(j.interacts, data.Interacts);
        AddCells(j.coreSites, data.CoreSites);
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
            Name = SanitizeName(j.name),
            Width = j.width,
            Height = j.height,
            SquadPatrolRadius = Mathf.Max(0, j.squadPatrolRadius),
        };
        if (data.Name != (j.name ?? string.Empty)) Warn(warnings, "이름의 태그 문자·제어 문자를 빼거나 길이를 잘랐다");

        if (j.origin != null)
        {
            var origin = new Vector2Int(Mathf.Clamp(j.origin.x, -MaxOrigin, MaxOrigin), Mathf.Clamp(j.origin.y, -MaxOrigin, MaxOrigin));
            if (origin.x != j.origin.x || origin.y != j.origin.y) Warn(warnings, $"원점 ({j.origin.x}, {j.origin.y})가 ±{MaxOrigin} 밖 — 잘랐다");
            data.Origin = origin;
        }

        if (Enum.IsDefined(typeof(PatrolShapeType), j.squadPatrolShape)) data.SquadPatrolShape = (PatrolShapeType)j.squadPatrolShape;
        else Warn(warnings, $"모르는 순찰 모양 {j.squadPatrolShape} — Ring으로");

        JLayers layers = j.layers ?? new JLayers();
        if (layers.encoding != EncodingDeflate) { error = $"모르는 층 인코딩 '{layers.encoding}'"; return null; }

        int cells = data.CellCount;
        if (!TryUnpack(layers.terrain, cells, out byte[] terrain) || terrain.Length != cells)
        { error = $"지형 층 길이가 칸 수({cells})와 다르다"; return null; }

        var knownTerrain = new bool[256];
        foreach (TerrainType t in Enum.GetValues(typeof(TerrainType))) knownTerrain[(byte)t] = true;
        // Block = 플레이어가 놓는 것(내구도는 MapBlocks가 든다) — 맵 파일에 있으면 내구도 없는 블록이 생긴다. 바닥으로.
        knownTerrain[(byte)TerrainType.Block] = false;
        int unknownTerrain = 0, blocks = 0;
        for (int i = 0; i < terrain.Length; i++)
        {
            if (knownTerrain[terrain[i]]) continue;
            if (terrain[i] == (byte)TerrainType.Block) { terrain[i] = (byte)TerrainType.Floor; blocks++; }
            else { terrain[i] = (byte)TerrainType.Empty; unknownTerrain++; }
        }
        if (unknownTerrain > 0) Warn(warnings, $"모르는 지형 값 {unknownTerrain}칸 — Empty로");
        if (blocks > 0) Warn(warnings, $"놓은 블록(Block) {blocks}칸 — 맵 파일에선 못 쓴다, Floor로");
        data.Terrain = terrain;

        if (!string.IsNullOrEmpty(layers.floor))
        {
            if (TryUnpack(layers.floor, cells, out byte[] floor) && floor.Length == cells) data.Floor = floor;
            else Warn(warnings, "바닥 층 길이가 칸 수와 다르다 — 바닥 층 없이(전부 0)");
        }

        if (j.floors != null)
            foreach (JFloorKey f in j.floors)
                if (f != null && f.id >= 0 && f.id <= byte.MaxValue && !string.IsNullOrEmpty(f.key)) data.FloorKeys[(byte)f.id] = f.key;

        // 벽 모양(판 2). 판 1·층 없음 = 판정별 기본. 모양 ↔ 판정 맞추기는 표를 아는 MapFileConvert.ResolveWall
        if (!string.IsNullOrEmpty(layers.wall))
        {
            if (TryUnpack(layers.wall, cells, out byte[] wall) && wall.Length == cells) data.Wall = wall;
            else Warn(warnings, "벽 모양 층 길이가 칸 수와 다르다 — 벽 모양 층 없이(판정별 기본)");
        }

        if (j.walls != null)
            foreach (JFloorKey w in j.walls)
                if (w != null && w.id >= 0 && w.id <= byte.MaxValue && !string.IsNullOrEmpty(w.key)) data.WallKeys[(byte)w.id] = w.key;

        ReadCells(j.spawns, data.Spawns, data, "출격", warnings);
        ReadCells(j.extractions, data.Extractions, data, "탈출", warnings);
        ReadCells(j.strongholds, data.Strongholds, data, "거점", warnings);
        ReadCells(j.interacts, data.Interacts, data, "상호작용", warnings);
        ReadCells(j.coreSites, data.CoreSites, data, "핵심 자리", warnings);

        int dropped = 0, clamped = 0;
        if (j.enemies != null)
            foreach (JEnemy e in j.enemies)
            {
                if (e == null || !data.Contains(new Vector2Int(e.x, e.y))) { dropped++; continue; }
                int count = ClampEnemyCount(e.count);
                if (count != e.count) clamped++;
                data.Enemies.Add(new MapFileData.EnemySpot { Cell = new Vector2Int(e.x, e.y), Unit = e.unit, Count = count, Squad = e.squad ?? string.Empty, Boss = e.boss });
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
        if (clamped > 0) Warn(warnings, $"적 수가 1~{MaxEnemyCount} 밖인 자리 {clamped}개 — 잘랐다");
        Cap(data.Enemies, "적", warnings);
        Cap(data.Ores, "광석", warnings);
        Cap(data.Crates, "상자", warnings);

        return data;
    }

    // 옛 판 → 지금 판. 판을 올릴 때 여기에 case를 더한다(필드 이름 바꾸기·기본값 채우기).
    private static void Upgrade(JMap j)
    {
        // 판 1 → 2: 벽 모양 층(layers.wall)·키 표(walls)가 생김. 없으면 빈 값 = 판정별 기본 — 옮길 것 없음.
    }

    private static bool IsStyledByte(byte terrain) => terrain == (byte)TerrainType.OuterWall || terrain == (byte)TerrainType.WeakWall;

    #endregion

    #region 파일

    /// <summary>
    /// 데이터 → 파일. 반쯤 쓴 파일이 남지 않게 임시 파일에 쓰고 원자적으로 바꿔치기(<c>File.Replace</c>, 대상이 없으면 Move).
    /// 실패면 false와 error(디스크·권한·잘못된 데이터). 원래 파일은 그대로 남는다.
    /// </summary>
    public static bool Save(string path, MapFileData data, out string error)
    {
        error = null;
        string temp = path + ".tmp";
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            File.WriteAllText(temp, Write(data));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception) { /* 임시 파일 정리 실패는 다음 저장이 덮는다 */ }
            Debug.LogError($"[MapFile] {path} 저장 실패 — {e.Message}");
            return false;
        }
    }

    /// <summary>파일 → 데이터. 실패·경고는 콘솔에도 남긴다.</summary>
    public static MapFileData Load(string path, List<string> warnings = null)
    {
        warnings ??= new List<string>();
        string text;
        try
        {
            long length = new FileInfo(path).Length;
            if (length > MaxFileBytes) { Debug.LogError($"[MapFile] {path} — 파일이 {length}바이트, 상한 {MaxFileBytes} 넘음"); return null; }
            text = File.ReadAllText(path);
        }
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

    /// <summary>머리 읽기 크기(글자 수 — UTF-8 바이트 아님). Write는 format·version·name을 맨 앞에 쓴다(JMap 필드 순서) — 이름 48자를 \u 이스케이프해도 넉넉하다.</summary>
    private const int PeekChars = 4096;

    private static readonly System.Text.RegularExpressions.Regex s_peekFormat =
        new("\"format\"\\s*:\\s*\"" + FormatTag + "\"");

    private static readonly System.Text.RegularExpressions.Regex s_peekName =
        new("\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");

#pragma warning disable CS0649
    [Serializable] private class JName { public string name; }
#pragma warning restore CS0649

    /// <summary>
    /// 파일에 적힌 맵 이름만 — 앞 <see cref="PeekChars"/>글자만 읽는다(층·목록 안 풂). 형식이 아니거나 머리에 이름이 없으면 null.
    /// 저장할 파일 이름이 겹칠 때 같은 맵인지 보려고(후보 여러 개를 싸게).
    /// </summary>
    public static string PeekName(string path)
    {
        try
        {
            string head;
            using (var reader = new StreamReader(path, System.Text.Encoding.UTF8))
            {
                var buffer = new char[PeekChars];
                int n = reader.ReadBlock(buffer, 0, buffer.Length);
                head = new string(buffer, 0, n);
            }

            if (!s_peekFormat.IsMatch(head)) return null;
            System.Text.RegularExpressions.Match m = s_peekName.Match(head);
            if (!m.Success) return null;
            JName j = JsonUtility.FromJson<JName>("{\"name\":\"" + m.Groups[1].Value + "\"}");
            return j != null ? SanitizeName(j.name) : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// 맵 이름 → 표시해도 안전한 이름. 제어 문자·TMP 태그 문자(<c>&lt;</c>·<c>&gt;</c>) 빼고 앞뒤 공백 제거,
    /// <see cref="MaxNameLength"/>에서 자른다(서로게이트 쌍 안 쪼갬). 남의 맵 이름이 UI에 태그를 심지 못하게.
    /// </summary>
    public static string SanitizeName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        var sb = new System.Text.StringBuilder(Math.Min(name.Length, MaxNameLength));
        foreach (char c in name)
            if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);
        return TruncateUtf16(sb.ToString().Trim(), MaxNameLength).TrimEnd();
    }

    /// <summary>최대 max UTF-16 단위로 자른다. 끝이 서로게이트 쌍 앞쪽이면 그것도 뺀다.</summary>
    public static string TruncateUtf16(string s, int max)
    {
        if (s == null || s.Length <= max) return s;
        int len = max;
        if (len > 0 && char.IsHighSurrogate(s[len - 1])) len--;
        return s.Substring(0, len);
    }

    public static int ClampEnemyCount(int count) => Mathf.Clamp(count, 1, MaxEnemyCount);

    private static void Cap<T>(List<T> list, string label, List<string> warnings)
    {
        if (list.Count <= MaxSpots) return;
        Warn(warnings, $"{label} 자리 {list.Count}개 — 상한 {MaxSpots}개만 남김");
        list.RemoveRange(MaxSpots, list.Count - MaxSpots);
    }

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
        Cap(into, label, warnings);
    }

    private static void Warn(List<string> warnings, string message) => warnings?.Add(message);
}
