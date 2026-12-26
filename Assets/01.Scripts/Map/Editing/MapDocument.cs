using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 에디터가 고치는 맵 한 장. 층 넷 — 바닥(byte Id)·지형(<see cref="TerrainType"/>)·광석(칸 → 재료 Id)·표시(칸 → <see cref="MapMarker"/> 하나).
/// 바닥·지형은 칸 수 배열, 광석·표시는 드문 사전(2048²에서도 가볍게). 정수만.
///
/// 편집은 전부 명령 하나로 기록된다(<see cref="MapEditHistory"/>): 붓 = <see cref="BeginStroke"/>~<see cref="EndStroke"/> 한 획,
/// 선·사각형·채우기·크기 바꾸기 = 부를 때마다 하나. 파일과는 <see cref="FromFileData"/>/<see cref="ToFileData"/>로 오간다.
/// 바닥 Id는 데이터(<see cref="FloorDatabaseSO"/>) — 여기선 표를 모른다. 어떤 Id가 팔레트에 있는지는 화면이 고른다.
/// </summary>
public class MapDocument
{
    /// <summary>채우기 기본 상한(1024²). 더 크면 사각형으로 — 기록 한 칸이 수십 MB가 되지 않게.</summary>
    public const int DefaultFillLimit = 1 << 20;

    public string Name = string.Empty;
    public Vector2Int Origin;
    public PatrolShapeType SquadPatrolShape = PatrolShapeType.Ring;
    public int SquadPatrolRadius = 12;

    public int FillLimit = DefaultFillLimit;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int CellCount => Width * Height;

    public MapEditHistory History { get; } = new();

    /// <summary>칸이 바뀌었다(칸 좌표 사각형). 크기가 바뀌면 새 맵 전체 + <see cref="OnResizedEvent"/>.</summary>
    public event Action<RectInt> OnChangedEvent;

    public event Action OnResizedEvent;

    private byte[] _terrain;
    private byte[] _floor;
    private readonly Dictionary<int, uint> _ores = new();
    private readonly Dictionary<int, MapMarker> _markers = new();
    private readonly int[] _markerCounts = new int[Enum.GetValues(typeof(MapMarkerType)).Length];

    // 열린 명령 — 획 중이거나 한 번짜리 편집 중.
    private MapEditCommand _open;
    private MapPaint _strokePaint;
    private int _strokeSize;
    private bool _strokeHasLast;
    private Vector2Int _strokeLast;
    private bool _limitHit;

    public MapDocument(int width, int height, TerrainType fill = TerrainType.Floor)
    {
        CheckSize(width, height);
        Width = width;
        Height = height;
        _terrain = new byte[width * height];
        _floor = new byte[width * height];
        if (fill != TerrainType.Empty) Array.Fill(_terrain, (byte)fill);
    }

    private static void CheckSize(int width, int height)
    {
        if (width < 1 || height < 1 || width > MapFile.MaxSide || height > MapFile.MaxSide)
            throw new ArgumentOutOfRangeException(nameof(width), $"[MapDocument] 크기 {width}×{height}가 1~{MapFile.MaxSide} 밖");
    }

    #region 읽기

    public bool Contains(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;
    private int Index(Vector2Int c) => c.y * Width + c.x;

    public TerrainType TerrainAt(Vector2Int c) => (TerrainType)_terrain[Index(c)];
    public byte FloorAt(Vector2Int c) => _floor[Index(c)];
    public uint OreAt(Vector2Int c) => OreAt(Index(c));
    public MapMarker MarkerAt(Vector2Int c) => MarkerAt(Index(c));

    internal byte RawTerrain(int i) => _terrain[i];
    internal byte RawFloor(int i) => _floor[i];
    internal uint OreAt(int i) => _ores.TryGetValue(i, out uint ore) ? ore : 0;
    internal MapMarker MarkerAt(int i) => _markers.TryGetValue(i, out MapMarker m) ? m : MapMarker.Of(MapMarkerType.None);

    public int OreCount => _ores.Count;
    public int CountOf(MapMarkerType kind) => _markerCounts[(int)kind];

    /// <summary>스포이트 — 그 칸의 그 층 값. 칠하면 같은 칸이 된다.</summary>
    public MapPaint Pick(MapLayerType layer, Vector2Int c)
    {
        if (!Contains(c)) return MapPaint.Erase(layer);
        return layer switch
        {
            MapLayerType.Floor => MapPaint.Floor(FloorAt(c)),
            MapLayerType.Wall => MapPaint.Wall(TerrainAt(c)),
            MapLayerType.Ore => MapPaint.OreOf(OreAt(c)),
            _ => MapPaint.MarkerOf(MarkerAt(c)),
        };
    }

    #endregion

    #region 도구

    /// <summary>붓·지우개 획 시작. 지우개 = <see cref="MapPaint.Erase"/>. 표시를 놓는 값이면 크기 무시, 지나간 칸에만 하나씩.</summary>
    public MapEditResult BeginStroke(MapPaint paint, int size)
    {
        if (_open != null) EndStroke();
        if (!CanPaint(paint)) return MapEditResult.NotSupported;
        Open();
        _strokePaint = paint;
        _strokeSize = MapBrush.ClampSize(size);
        _strokeHasLast = false;
        return MapEditResult.Done;
    }

    /// <summary>획을 c까지 — 앞 칸에서 c까지 선을 따라 찍어 빠르게 끌어도 빈틈이 없다. 표시 찍기는 c 하나만.</summary>
    public void StrokeTo(Vector2Int c)
    {
        if (_open == null) return;
        if (_strokePaint.PlacesMarker) PaintCell(c, _strokePaint);
        else if (_strokeHasLast) MapBrush.Line(_strokeLast, c, p => Stamp(p, _strokePaint, _strokeSize));
        else Stamp(c, _strokePaint, _strokeSize);
        _strokeHasLast = true;
        _strokeLast = c;
    }

    public MapEditResult EndStroke() => _open == null ? MapEditResult.NoChange : Commit();

    public bool IsStroking => _open != null;

    /// <summary>선 — 붓 크기로 a에서 b까지. 표시 찍기는 안 됨.</summary>
    public MapEditResult Line(Vector2Int a, Vector2Int b, MapPaint paint, int size)
    {
        if (paint.PlacesMarker || !CanPaint(paint)) return MapEditResult.NotSupported;
        BeginEdit();
        int s = MapBrush.ClampSize(size);
        MapBrush.Line(a, b, p => Stamp(p, paint, s));
        return Commit();
    }

    /// <summary>사각형 — 두 모서리(포함), 채움 또는 한 칸 테두리. 맵 밖은 잘린다. 표시 찍기는 안 됨.</summary>
    public MapEditResult Rect(Vector2Int a, Vector2Int b, MapPaint paint, bool filled)
    {
        if (paint.PlacesMarker || !CanPaint(paint)) return MapEditResult.NotSupported;
        int x0 = Math.Min(a.x, b.x), x1 = Math.Max(a.x, b.x), y0 = Math.Min(a.y, b.y), y1 = Math.Max(a.y, b.y);
        BeginEdit();
        for (int y = Math.Max(0, y0); y <= Math.Min(Height - 1, y1); y++)
        for (int x = Math.Max(0, x0); x <= Math.Min(Width - 1, x1); x++)
            if (filled || x == x0 || x == x1 || y == y0 || y == y1) PaintCell(new Vector2Int(x, y), paint);
        return Commit();
    }

    /// <summary>
    /// 채우기 — c와 같은 값으로 상하좌우 이어진 칸 전부(그 층 기준). 바닥·지형만. 영역이 <see cref="FillLimit"/>보다 크면 아무것도 안 바꾸고 TooLarge.
    /// </summary>
    public MapEditResult Fill(Vector2Int c, MapPaint paint)
    {
        if (!CanPaint(paint) || (paint.Layer != MapLayerType.Floor && paint.Layer != MapLayerType.Wall)) return MapEditResult.NotSupported;
        if (!Contains(c)) return MapEditResult.NoChange;

        byte[] layer = paint.Layer == MapLayerType.Floor ? _floor : _terrain;
        int start = Index(c);
        byte target = layer[start];
        if (target == paint.Value) return MapEditResult.NoChange;

        // 먼저 모으고(상한 넘으면 포기) 그다음 칠한다 — 반만 칠한 영역이 남지 않게.
        var seen = new bool[CellCount];
        var region = new List<int>();
        var stack = new Stack<int>();
        stack.Push(start);
        seen[start] = true;
        for (int g = 0; g < CellCount && stack.Count > 0; g++)
        {
            int i = stack.Pop();
            region.Add(i);
            if (region.Count > FillLimit) return MapEditResult.TooLarge;
            int x = i % Width, y = i / Width;
            if (x > 0) Visit(i - 1);
            if (x < Width - 1) Visit(i + 1);
            if (y > 0) Visit(i - Width);
            if (y < Height - 1) Visit(i + Width);
        }

        BeginEdit();
        for (int k = 0; k < region.Count; k++) PaintIndex(region[k], paint);
        return Commit();

        void Visit(int n)
        {
            if (seen[n] || layer[n] != target) return;
            seen[n] = true;
            stack.Push(n);
        }
    }

    /// <summary>
    /// 크기 바꾸기 — anchor(0~2, 0~2: 왼/가운데/오른, 아래/가운데/위)에 기존 칸을 붙이고 새 칸은 fill 지형·바닥 0.
    /// 기존 칸의 월드 자리가 그대로 남게 원점을 옮긴다. 맵 밖으로 나간 광석·표시는 빠진다. 되돌리기 하나.
    /// </summary>
    public MapEditResult Resize(int width, int height, Vector2Int anchor, TerrainType fill = TerrainType.Floor)
    {
        CheckSize(width, height);
        if (fill == TerrainType.Block || !Enum.IsDefined(typeof(TerrainType), fill)) return MapEditResult.NotSupported;
        if (width == Width && height == Height) return MapEditResult.NoChange;
        if (_open != null) EndStroke();

        int ax = Mathf.Clamp(anchor.x, 0, 2), ay = Mathf.Clamp(anchor.y, 0, 2);
        int dw = width - Width, dh = height - Height;
        // 기존 (0,0)이 새 맵에서 놓이는 자리. 가운데는 0 쪽으로 버림(C# 나눗셈) — 정해진 규칙이면 된다.
        int ox = ax == 0 ? 0 : ax == 1 ? dw / 2 : dw;
        int oy = ay == 0 ? 0 : ay == 1 ? dh / 2 : dh;

        Snapshot before = Take();

        var terrain = new byte[width * height];
        var floor = new byte[width * height];
        if (fill != TerrainType.Empty) Array.Fill(terrain, (byte)fill);
        for (int y = 0; y < Height; y++)
        {
            int ny = y + oy;
            if (ny < 0 || ny >= height) continue;
            for (int x = 0; x < Width; x++)
            {
                int nx = x + ox;
                if (nx < 0 || nx >= width) continue;
                terrain[ny * width + nx] = _terrain[y * Width + x];
                floor[ny * width + nx] = _floor[y * Width + x];
            }
        }

        var after = new Snapshot
        {
            Width = width,
            Height = height,
            Origin = new Vector2Int(Mathf.Clamp(Origin.x - ox, -MapFile.MaxOrigin, MapFile.MaxOrigin), Mathf.Clamp(Origin.y - oy, -MapFile.MaxOrigin, MapFile.MaxOrigin)),
            Terrain = terrain,
            Floor = floor,
        };
        foreach (KeyValuePair<int, uint> kv in _ores)
            if (Moved(kv.Key, ox, oy, width, height, out int ni)) after.Ores[ni] = kv.Value;
        foreach (KeyValuePair<int, MapMarker> kv in _markers)
            if (Moved(kv.Key, ox, oy, width, height, out int ni)) after.Markers[ni] = kv.Value;

        var command = new MapEditCommand { ResizeBefore = before, ResizeAfter = after };
        Restore(after);
        command.Close(this);
        History.Push(command);
        Changed(command);
        return MapEditResult.Done;
    }

    private bool Moved(int index, int ox, int oy, int width, int height, out int newIndex)
    {
        int x = index % Width + ox, y = index / Width + oy;
        newIndex = y * width + x;
        return x >= 0 && y >= 0 && x < width && y < height;
    }

    #endregion

    #region 되돌리기

    public bool CanUndo => History.UndoCount > 0;
    public bool CanRedo => History.RedoCount > 0;

    public bool Undo()
    {
        if (_open != null) EndStroke();
        MapEditCommand c = History.PopUndo();
        if (c == null) return false;
        c.Undo(this);
        Changed(c);
        return true;
    }

    public bool Redo()
    {
        if (_open != null) EndStroke();
        MapEditCommand c = History.PopRedo();
        if (c == null) return false;
        c.Redo(this);
        Changed(c);
        return true;
    }

    #endregion

    #region 칠하기 — 기록은 여기서만

    private static readonly bool[] s_paintableTerrain = BuildPaintableTerrain();

    private static bool[] BuildPaintableTerrain()
    {
        var ok = new bool[256];
        foreach (TerrainType t in Enum.GetValues(typeof(TerrainType))) ok[(byte)t] = true;
        ok[(byte)TerrainType.Block] = false; // 놓은 블록 — 내구도는 실행 중에만(MapBlocks)
        return ok;
    }

    /// <summary>이 값을 칠할 수 있나 — 지형은 Block·모르는 값 안 됨, 적은 유닛 Id나 소대 키, 상자는 키가 있어야.</summary>
    public static bool CanPaint(MapPaint paint)
    {
        switch (paint.Layer)
        {
            case MapLayerType.Floor: return true;
            case MapLayerType.Wall: return s_paintableTerrain[paint.Value];
            case MapLayerType.Ore: return true;
            case MapLayerType.Marker:
                MapMarker m = paint.Marker;
                if (!Enum.IsDefined(typeof(MapMarkerType), m.Kind)) return false;
                if (m.Kind == MapMarkerType.Enemy) return m.Unit != 0 || !string.IsNullOrEmpty(m.Squad);
                if (m.Kind == MapMarkerType.Crate) return !string.IsNullOrEmpty(m.Crate);
                return true;
            default: return false;
        }
    }

    private void Open()
    {
        _open = new MapEditCommand();
        _limitHit = false;
    }

    private void BeginEdit()
    {
        if (_open != null) EndStroke();
        Open();
    }

    private MapEditResult Commit()
    {
        MapEditCommand c = _open;
        _open = null;
        c.Close(this);
        if (c.IsEmpty) return _limitHit ? MapEditResult.LimitReached : MapEditResult.NoChange;
        History.Push(c);
        OnChangedEvent?.Invoke(c.Bounds);
        return _limitHit ? MapEditResult.LimitReached : MapEditResult.Done;
    }

    private void Stamp(Vector2Int center, MapPaint paint, int size)
    {
        Vector2Int[] disc = MapBrush.Disc(size);
        for (int k = 0; k < disc.Length; k++) PaintCell(center + disc[k], paint);
    }

    private void PaintCell(Vector2Int c, MapPaint paint)
    {
        if (Contains(c)) PaintIndex(Index(c), paint);
    }

    private void PaintIndex(int i, MapPaint paint)
    {
        switch (paint.Layer)
        {
            case MapLayerType.Floor:
                if (_floor[i] == paint.Value) return;
                _open.Floor.Record(i, _floor[i]);
                _floor[i] = paint.Value;
                return;

            case MapLayerType.Wall:
                if (_terrain[i] == paint.Value) return;
                _open.Terrain.Record(i, _terrain[i]);
                _terrain[i] = paint.Value;
                return;

            case MapLayerType.Ore:
            {
                uint old = OreAt(i);
                if (old == paint.Ore) return;
                if (old == 0 && _ores.Count >= MapFile.MaxSpots) { _limitHit = true; return; }
                _open.Ores.Record(i, old);
                SetOreRaw(i, paint.Ore);
                return;
            }

            default:
            {
                MapMarker m = paint.Marker;
                if (m.Kind == MapMarkerType.Enemy) m.Count = MapFile.ClampEnemyCount(m.Count);
                MapMarker old = MarkerAt(i);
                if (old.Equals(m)) return;
                if (m.Kind != MapMarkerType.None && old.Kind != m.Kind && _markerCounts[(int)m.Kind] >= MapFile.MaxSpots) { _limitHit = true; return; }
                _open.Markers.Record(i, old);
                SetMarkerRaw(i, m);
                return;
            }
        }
    }

    // 되돌리기·불러오기가 쓰는 기록 없는 쓰기. 광석 0·표시 None = 지움, 표시 수 세기는 여기서만.
    internal void SetTerrainRaw(int i, byte v) => _terrain[i] = v;
    internal void SetFloorRaw(int i, byte v) => _floor[i] = v;

    internal void SetOreRaw(int i, uint ore)
    {
        if (ore == 0) _ores.Remove(i);
        else _ores[i] = ore;
    }

    internal void SetMarkerRaw(int i, MapMarker m)
    {
        if (_markers.TryGetValue(i, out MapMarker old)) _markerCounts[(int)old.Kind]--;
        if (m.Kind == MapMarkerType.None) { _markers.Remove(i); return; }
        _markers[i] = m;
        _markerCounts[(int)m.Kind]++;
    }

    private void Changed(MapEditCommand c)
    {
        if (c.IsResize) OnResizedEvent?.Invoke();
        OnChangedEvent?.Invoke(c.IsResize ? new RectInt(0, 0, Width, Height) : c.Bounds);
    }

    #endregion

    #region 통째 — 크기 바꾸기 기록

    /// <summary>문서 통째(크기·원점·층·광석·표시). 문서와 배열을 나눠 쓰지 않는다 — 되살릴 때 복사.</summary>
    internal class Snapshot
    {
        public int Width;
        public int Height;
        public Vector2Int Origin;
        public byte[] Terrain;
        public byte[] Floor;
        public readonly Dictionary<int, uint> Ores = new();
        public readonly Dictionary<int, MapMarker> Markers = new();

        public long CellCost => (long)Width * Height + Ores.Count + Markers.Count;
    }

    private Snapshot Take()
    {
        var s = new Snapshot { Width = Width, Height = Height, Origin = Origin, Terrain = (byte[])_terrain.Clone(), Floor = (byte[])_floor.Clone() };
        foreach (KeyValuePair<int, uint> kv in _ores) s.Ores[kv.Key] = kv.Value;
        foreach (KeyValuePair<int, MapMarker> kv in _markers) s.Markers[kv.Key] = kv.Value;
        return s;
    }

    internal void Restore(Snapshot s)
    {
        Width = s.Width;
        Height = s.Height;
        Origin = s.Origin;
        _terrain = (byte[])s.Terrain.Clone();
        _floor = (byte[])s.Floor.Clone();
        _ores.Clear();
        foreach (KeyValuePair<int, uint> kv in s.Ores) _ores[kv.Key] = kv.Value;
        _markers.Clear();
        Array.Clear(_markerCounts, 0, _markerCounts.Length);
        foreach (KeyValuePair<int, MapMarker> kv in s.Markers) SetMarkerRaw(kv.Key, kv.Value);
    }

    #endregion

    #region 파일

    /// <summary>
    /// 파일 데이터 → 문서(기록 비어 있음). 바닥 Id는 refs 표로 다시 찾는다(키 먼저 — 실행 변환과 같은 규칙, refs가 null이면 그대로).
    /// 한 칸에 표시가 둘이면 앞의 것만(출격·탈출·거점·상호작용·적·상자 순) + 경고. Block 지형 = Floor.
    /// </summary>
    public static MapDocument FromFileData(MapFileData data, IMapRefResolver refs = null, List<string> warnings = null)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (data.Terrain == null || data.Terrain.Length != data.CellCount)
            throw new ArgumentException($"[MapDocument] 지형 층 길이 {data.Terrain?.Length ?? 0} ≠ 칸 수 {data.CellCount}");

        var doc = new MapDocument(data.Width, data.Height, TerrainType.Empty)
        {
            Name = MapFile.SanitizeName(data.Name),
            Origin = data.Origin,
            SquadPatrolShape = data.SquadPatrolShape,
            SquadPatrolRadius = data.SquadPatrolRadius,
        };

        for (int i = 0; i < data.Terrain.Length; i++)
        {
            byte t = data.Terrain[i];
            doc._terrain[i] = s_paintableTerrain[t] ? t : t == (byte)TerrainType.Block ? (byte)TerrainType.Floor : (byte)TerrainType.Empty;
        }

        if (data.Floor != null && data.Floor.Length == data.CellCount)
        {
            var remap = new int[256];
            for (int i = 0; i < 256; i++) remap[i] = -1;
            for (int i = 0; i < data.Floor.Length; i++)
            {
                byte id = data.Floor[i];
                if (remap[id] < 0) remap[id] = refs != null ? MapFileConvert.ResolveFloor(id, data, refs, warnings) : id;
                doc._floor[i] = (byte)remap[id];
            }
        }

        int dropped = 0;
        Action<Vector2Int, MapMarker> put = (c, m) =>
        {
            if (!doc.Contains(c) || m.Kind == MapMarkerType.None) { dropped++; return; }
            int i = doc.Index(c);
            if (doc._markers.ContainsKey(i) || doc._markerCounts[(int)m.Kind] >= MapFile.MaxSpots) { dropped++; return; }
            doc.SetMarkerRaw(i, m);
        };
        foreach (Vector2Int c in data.Spawns) put(c, MapMarker.Of(MapMarkerType.Spawn));
        foreach (Vector2Int c in data.Extractions) put(c, MapMarker.Of(MapMarkerType.Extraction));
        foreach (Vector2Int c in data.Strongholds) put(c, MapMarker.Of(MapMarkerType.Stronghold));
        foreach (Vector2Int c in data.Interacts) put(c, MapMarker.Of(MapMarkerType.Interact));
        foreach (MapFileData.EnemySpot e in data.Enemies)
            put(e.Cell, new MapMarker { Kind = MapMarkerType.Enemy, Unit = e.Unit, Count = MapFile.ClampEnemyCount(e.Count), Squad = e.Squad ?? string.Empty, Boss = e.Boss });
        foreach (MapFileData.CrateSpot c in data.Crates) put(c.Cell, MapMarker.CrateOf(c.Crate ?? string.Empty));
        if (dropped > 0) warnings?.Add($"한 칸에 겹치거나 맵 밖·상한 넘은 표시 {dropped}개 뺌");

        int droppedOre = 0;
        foreach (MapFileData.OreSpot o in data.Ores)
        {
            if (!doc.Contains(o.Cell) || o.Ore == 0 || doc._ores.ContainsKey(doc.Index(o.Cell)) || doc._ores.Count >= MapFile.MaxSpots) { droppedOre++; continue; }
            doc._ores[doc.Index(o.Cell)] = o.Ore;
        }
        if (droppedOre > 0) warnings?.Add($"한 칸에 겹치거나 맵 밖·상한 넘은 광석 {droppedOre}개 뺌");

        return doc;
    }

    /// <summary>
    /// 문서 → 파일 데이터. 목록은 칸 색인 순(같은 문서 = 같은 파일). 바닥이 전부 0이면 바닥 층 없음.
    /// 바닥 키는 refs 표에서(null이면 키 표 없음 — 읽는 쪽이 Id로 찾는다).
    /// </summary>
    public MapFileData ToFileData(IMapRefResolver refs = null)
    {
        var d = new MapFileData
        {
            Name = MapFile.SanitizeName(Name),
            Width = Width,
            Height = Height,
            Origin = Origin,
            SquadPatrolShape = SquadPatrolShape,
            SquadPatrolRadius = SquadPatrolRadius,
            Terrain = (byte[])_terrain.Clone(),
        };

        bool anyFloor = false;
        for (int i = 0; i < _floor.Length && !anyFloor; i++) anyFloor = _floor[i] != 0;
        if (anyFloor)
        {
            d.Floor = (byte[])_floor.Clone();
            if (refs != null)
            {
                var used = new bool[256];
                for (int i = 0; i < _floor.Length; i++) used[_floor[i]] = true;
                for (int id = 0; id < 256; id++)
                {
                    if (!used[id]) continue;
                    string key = refs.FloorKey((byte)id);
                    if (!string.IsNullOrEmpty(key)) d.FloorKeys[(byte)id] = key;
                }
            }
        }

        var cells = new List<int>(_markers.Keys);
        cells.Sort();
        foreach (int i in cells)
        {
            MapMarker m = _markers[i];
            var c = new Vector2Int(i % Width, i / Width);
            switch (m.Kind)
            {
                case MapMarkerType.Spawn: d.Spawns.Add(c); break;
                case MapMarkerType.Extraction: d.Extractions.Add(c); break;
                case MapMarkerType.Stronghold: d.Strongholds.Add(c); break;
                case MapMarkerType.Interact: d.Interacts.Add(c); break;
                case MapMarkerType.Enemy:
                    d.Enemies.Add(new MapFileData.EnemySpot { Cell = c, Unit = m.Unit, Count = m.Count, Squad = m.Squad ?? string.Empty, Boss = m.Boss });
                    break;
                case MapMarkerType.Crate: d.Crates.Add(new MapFileData.CrateSpot { Cell = c, Crate = m.Crate ?? string.Empty }); break;
            }
        }

        cells = new List<int>(_ores.Keys);
        cells.Sort();
        foreach (int i in cells) d.Ores.Add(new MapFileData.OreSpot { Cell = new Vector2Int(i % Width, i / Width), Ore = _ores[i] });

        return d;
    }

    #endregion
}
