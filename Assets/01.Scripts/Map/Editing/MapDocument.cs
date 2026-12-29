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
    /// <summary>채우기·채운 사각형 한 번의 칸 상한(1024²) — 기록 하나가 수십 MB가 되지 않게. 맵 전체는 새 맵·크기 바꾸기의 기본 칸으로.</summary>
    public const int DefaultAreaLimit = 1 << 20;

    // 붓·선 좌표를 맵 + 이만큼 밖으로 자른다 — 붓 반경보다 넉넉하고, 큰 좌표의 Math.Abs 넘침·긴 반복을 막는다.
    private const int StrokeMargin = MapBrush.MaxSize;

    public int AreaLimit = DefaultAreaLimit;

    /// <summary>이름·원점·소대 순찰 — 바꾸기는 <see cref="SetProperties"/>(기록에 남음).</summary>
    public MapDocProperties Properties { get; private set; } = MapDocProperties.Default;

    public string Name => Properties.Name;
    public Vector2Int Origin => Properties.Origin;
    public PatrolShapeType SquadPatrolShape => Properties.SquadPatrolShape;
    public int SquadPatrolRadius => Properties.SquadPatrolRadius;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int CellCount => Width * Height;

    public MapEditHistory History { get; } = new();

    /// <summary>칸이 바뀌었다(칸 좌표 사각형, 비어 있을 수 있음 — 기록만 바뀜). 획 중에는 <see cref="FlushPending"/>마다. 크기가 바뀌면 이것 대신 <see cref="OnResizedEvent"/>.</summary>
    public event Action<RectInt> OnChangedEvent;

    public event Action OnResizedEvent;

    /// <summary>벽 모양의 판정을 묻는 표(<see cref="IMapRefResolver.TryWall"/>). <see cref="FromFileData"/>가 받은 refs로 채운다.
    /// null이면 기본 둘(0 외벽·1 약한 벽)만 판정을 맞추고 그 밖의 Id는 그대로 둔다.</summary>
    public IMapRefResolver WallRefs { get; set; }

    private byte[] _terrain;
    private byte[] _floor;
    private byte[] _wall; // 벽 모양 Id(WallDatabaseSO) — 외벽·약한 벽 칸만 뜻 있음, 나머지 0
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

    // 열린 명령에서 아직 알리지 않은 바뀐 칸(포함 범위). FlushPending·Commit이 OnChangedEvent로 내보낸다.
    private bool _hasPending;
    private int _pendX0, _pendY0, _pendX1, _pendY1;

    /// <summary>새 맵 — 모든 칸이 fill 지형·floor 바닥(맵 전체 칠하기는 여기서, 채우기 상한을 안 탄다).</summary>
    public MapDocument(int width, int height, TerrainType fill = TerrainType.Floor, byte floor = 0)
    {
        if (!ValidSize(width, height))
            throw new ArgumentOutOfRangeException(nameof(width), $"[MapDocument] 크기 {width}×{height}가 1~{MapFile.MaxSide} 밖");
        if (!s_paintableTerrain[(byte)fill]) throw new ArgumentException($"[MapDocument] 기본 지형 {fill}은 칠할 수 없다");
        Width = width;
        Height = height;
        _terrain = new byte[width * height];
        _floor = new byte[width * height];
        _wall = new byte[width * height];
        if (fill != TerrainType.Empty) Array.Fill(_terrain, (byte)fill);
        if (floor != 0) Array.Fill(_floor, floor);
        byte wall = WallDatabaseSO.DefaultIdFor(fill);
        if (WallDatabaseSO.IsStyled(fill) && wall != 0) Array.Fill(_wall, wall);
    }

    public static bool ValidSize(int width, int height) => width >= 1 && height >= 1 && width <= MapFile.MaxSide && height <= MapFile.MaxSide;

    #region 읽기

    public bool Contains(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;
    private int Index(Vector2Int c) => c.y * Width + c.x;

    public TerrainType TerrainAt(Vector2Int c) => (TerrainType)_terrain[Index(c)];
    public byte FloorAt(Vector2Int c) => _floor[Index(c)];
    /// <summary>벽 모양 Id — 벽 아닌 칸 0.</summary>
    public byte WallAt(Vector2Int c) => _wall[Index(c)];
    public uint OreAt(Vector2Int c) => OreAt(Index(c));
    public MapMarker MarkerAt(Vector2Int c) => MarkerAt(Index(c));

    internal byte RawTerrain(int i) => _terrain[i];
    internal byte RawFloor(int i) => _floor[i];
    internal byte RawWall(int i) => _wall[i];
    internal uint OreAt(int i) => _ores.TryGetValue(i, out uint ore) ? ore : 0;
    internal MapMarker MarkerAt(int i) => _markers.TryGetValue(i, out MapMarker m) ? m : MapMarker.Of(MapMarkerType.None);

    public int OreCount => _ores.Count;

    /// <summary>놓인 표시 전부(순서 없음). 화면(표시 그림·미니맵)용.</summary>
    public void ForEachMarker(Action<Vector2Int, MapMarker> visit)
    {
        foreach (KeyValuePair<int, MapMarker> kv in _markers) visit(new Vector2Int(kv.Key % Width, kv.Key / Width), kv.Value);
    }

    /// <summary>놓인 광석 전부(순서 없음). 값 = 재료 아이템 Id.</summary>
    public void ForEachOre(Action<Vector2Int, uint> visit)
    {
        foreach (KeyValuePair<int, uint> kv in _ores) visit(new Vector2Int(kv.Key % Width, kv.Key / Width), kv.Value);
    }
    public int CountOf(MapMarkerType kind) => _markerCounts[(int)kind];

    /// <summary>스포이트 — 그 칸의 그 층 값. 칠하면 같은 칸이 된다.</summary>
    public MapPaint Pick(MapLayerType layer, Vector2Int c)
    {
        if (!Contains(c)) return MapPaint.Erase(layer);
        return layer switch
        {
            MapLayerType.Floor => MapPaint.Floor(FloorAt(c)),
            MapLayerType.Terrain => MapPaint.Terrain(TerrainAt(c), WallAt(c)),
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
        else if (_strokeHasLast)
        {
            // 앞 칸은 자르지 않은 채로 둔다 — 맵 밖을 돌아 들어와도 실제 지나간 선을 자른다
            Vector2Int a = _strokeLast, b = c;
            if (ClipStroke(ref a, ref b)) MapBrush.Line(a, b, p => Stamp(p, _strokePaint, _strokeSize));
        }
        else if (InStrokeBounds(c)) Stamp(c, _strokePaint, _strokeSize);
        _strokeHasLast = true;
        _strokeLast = c;
    }

    public MapEditResult EndStroke() => _open == null ? MapEditResult.NoChange : Commit();

    public bool IsStroking => _open != null;

    /// <summary>획 중에 바뀐 칸을 지금 알린다(<see cref="OnChangedEvent"/>, 기록은 아직 안 남김). 에디터가 프레임마다 한 번.</summary>
    public void FlushPending()
    {
        if (_open == null || !_hasPending) return;
        RaisePending();
    }

    private void RaisePending()
    {
        var rect = new RectInt(_pendX0, _pendY0, _pendX1 - _pendX0 + 1, _pendY1 - _pendY0 + 1);
        _hasPending = false;
        OnChangedEvent?.Invoke(rect);
    }

    private void Touch(int i)
    {
        int x = i % Width, y = i / Width;
        if (!_hasPending)
        {
            _hasPending = true;
            _pendX0 = _pendX1 = x;
            _pendY0 = _pendY1 = y;
            return;
        }
        if (x < _pendX0) _pendX0 = x; else if (x > _pendX1) _pendX1 = x;
        if (y < _pendY0) _pendY0 = y; else if (y > _pendY1) _pendY1 = y;
    }

    /// <summary>선 — 붓 크기로 a에서 b까지. 표시 찍기는 안 됨.</summary>
    public MapEditResult Line(Vector2Int a, Vector2Int b, MapPaint paint, int size)
    {
        if (paint.PlacesMarker || !CanPaint(paint)) return MapEditResult.NotSupported;
        if (!ClipStroke(ref a, ref b)) return MapEditResult.NoChange;
        BeginEdit();
        int s = MapBrush.ClampSize(size);
        MapBrush.Line(a, b, p => Stamp(p, paint, s));
        return Commit();
    }

    // 붓·선이 닿을 수 있는 범위 = 맵 + 여유(붓 반경 < 여유). 그 밖 칸은 찍어도 맵에 안 닿는다.
    private bool InStrokeBounds(Vector2Int c) =>
        c.x >= -StrokeMargin && c.y >= -StrokeMargin && c.x <= Width - 1 + StrokeMargin && c.y <= Height - 1 + StrokeMargin;

    /// <summary>
    /// 선분 a–b를 맵 + 여유 사각형으로 자른다(Liang-Barsky, double — 큰 좌표 넘침 없음). 기울기는 그대로, 끝점만 사각형 안으로.
    /// 사각형에 안 닿으면 false. 테스트가 직접 부른다.
    /// </summary>
    public bool ClipStroke(ref Vector2Int a, ref Vector2Int b)
    {
        double minX = -StrokeMargin, minY = -StrokeMargin, maxX = Width - 1 + StrokeMargin, maxY = Height - 1 + StrokeMargin;
        double ax = a.x, ay = a.y, dx = (double)b.x - a.x, dy = (double)b.y - a.y;
        double t0 = 0, t1 = 1;
        double[] p = { -dx, dx, -dy, dy };
        double[] q = { ax - minX, maxX - ax, ay - minY, maxY - ay };
        for (int k = 0; k < 4; k++)
        {
            if (p[k] == 0) { if (q[k] < 0) return false; continue; }
            double t = q[k] / p[k];
            if (p[k] < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
            else { if (t < t0) return false; if (t < t1) t1 = t; }
        }
        Vector2Int At(double t) => new(
            (int)Math.Round(Math.Clamp(ax + t * dx, minX, maxX)),
            (int)Math.Round(Math.Clamp(ay + t * dy, minY, maxY)));
        Vector2Int na = At(t0), nb = At(t1);
        a = na;
        b = nb;
        return true;
    }

    /// <summary>
    /// 사각형 — 두 모서리(포함), 채움 또는 한 칸 테두리. 맵 밖은 잘린다. 표시 찍기는 안 됨.
    /// 채움은 맵 안 칸이 <see cref="AreaLimit"/>보다 많으면 TooLarge(테두리는 많아야 둘레라 상한 없음).
    /// </summary>
    public MapEditResult Rect(Vector2Int a, Vector2Int b, MapPaint paint, bool filled)
    {
        if (paint.PlacesMarker || !CanPaint(paint)) return MapEditResult.NotSupported;
        int x0 = Math.Min(a.x, b.x), x1 = Math.Max(a.x, b.x), y0 = Math.Min(a.y, b.y), y1 = Math.Max(a.y, b.y);
        int cx0 = Math.Max(0, x0), cx1 = Math.Min(Width - 1, x1), cy0 = Math.Max(0, y0), cy1 = Math.Min(Height - 1, y1);
        if (cx0 > cx1 || cy0 > cy1) return MapEditResult.NoChange;
        if (filled && (long)(cx1 - cx0 + 1) * (cy1 - cy0 + 1) > AreaLimit) return MapEditResult.TooLarge;

        BeginEdit();
        if (filled)
        {
            for (int y = cy0; y <= cy1; y++)
            for (int x = cx0; x <= cx1; x++)
                PaintIndex(y * Width + x, paint, true);
        }
        else
        {
            for (int y = cy0; y <= cy1; y++)
            for (int x = cx0; x <= cx1; x++)
                if (x == x0 || x == x1 || y == y0 || y == y1) PaintCell(new Vector2Int(x, y), paint);
        }
        return Commit();
    }

    /// <summary>
    /// 채우기 — c와 같은 값으로 상하좌우 이어진 칸 전부(그 층 기준). 바닥·지형만. 영역이 <see cref="AreaLimit"/>보다 크면 아무것도 안 바꾸고 TooLarge.
    /// </summary>
    public MapEditResult Fill(Vector2Int c, MapPaint paint)
    {
        if (!CanPaint(paint) || (paint.Layer != MapLayerType.Floor && paint.Layer != MapLayerType.Terrain)) return MapEditResult.NotSupported;
        if (!Contains(c)) return MapEditResult.NoChange;

        // 지형 층은 (판정, 벽 모양) 묶음으로 비교 — 같은 외벽이라도 모양이 다르면 다른 영역
        bool terrainLayer = paint.Layer == MapLayerType.Terrain;
        int start = Index(c);
        int target = CellKey(start);
        if (target == (terrainLayer ? paint.Value | (SanitizeWall(paint.Wall, (TerrainType)paint.Value) << 8) : paint.Value)) return MapEditResult.NoChange;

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
            if (region.Count > AreaLimit) return MapEditResult.TooLarge;
            int x = i % Width, y = i / Width;
            if (x > 0) Visit(i - 1);
            if (x < Width - 1) Visit(i + 1);
            if (y > 0) Visit(i - Width);
            if (y < Height - 1) Visit(i + Width);
        }

        BeginEdit();
        for (int k = 0; k < region.Count; k++) PaintIndex(region[k], paint, true);
        return Commit();

        void Visit(int n)
        {
            if (seen[n] || CellKey(n) != target) return;
            seen[n] = true;
            stack.Push(n);
        }

        int CellKey(int i) => terrainLayer ? _terrain[i] | (_wall[i] << 8) : _floor[i];
    }

    /// <summary>
    /// 크기 바꾸기 — anchor(0~2, 0~2: 왼/가운데/오른, 아래/가운데/위)에 기존 칸을 붙이고 새 칸은 fill 지형·floor 바닥.
    /// 기존 칸의 월드 자리가 그대로 남게 원점을 옮긴다. 맵 밖으로 나간 광석·표시는 빠진다. 되돌리기 하나.
    /// 크기 1~2048 밖·칠할 수 없는 지형·옮긴 원점이 ±<see cref="MapFile.MaxOrigin"/> 밖이면 NotSupported.
    /// </summary>
    public MapEditResult Resize(int width, int height, Vector2Int anchor, TerrainType fill = TerrainType.Floor, byte floorFill = 0)
    {
        if (!ValidSize(width, height) || !s_paintableTerrain[(byte)fill]) return MapEditResult.NotSupported;
        if (width == Width && height == Height) return MapEditResult.NoChange;
        if (_open != null) EndStroke();

        int ax = Mathf.Clamp(anchor.x, 0, 2), ay = Mathf.Clamp(anchor.y, 0, 2);
        int dw = width - Width, dh = height - Height;
        // 기존 (0,0)이 새 맵에서 놓이는 자리. 가운데는 0 쪽으로 버림(C# 나눗셈) — 정해진 규칙이면 된다.
        int ox = ax == 0 ? 0 : ax == 1 ? dw / 2 : dw;
        int oy = ay == 0 ? 0 : ay == 1 ? dh / 2 : dh;

        var origin = new Vector2Int(Origin.x - ox, Origin.y - oy);
        if (Math.Abs(origin.x) > MapFile.MaxOrigin || Math.Abs(origin.y) > MapFile.MaxOrigin) return MapEditResult.NotSupported;

        Snapshot before = Take();

        var terrain = new byte[width * height];
        var floor = new byte[width * height];
        var wall = new byte[width * height];
        if (fill != TerrainType.Empty) Array.Fill(terrain, (byte)fill);
        if (floorFill != 0) Array.Fill(floor, floorFill);
        byte wallFill = WallDatabaseSO.IsStyled(fill) ? WallDatabaseSO.DefaultIdFor(fill) : (byte)0;
        if (wallFill != 0) Array.Fill(wall, wallFill);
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
                wall[ny * width + nx] = _wall[y * Width + x];
            }
        }

        var after = new Snapshot
        {
            Width = width,
            Height = height,
            Properties = Properties.WithOrigin(origin),
            Terrain = terrain,
            Floor = floor,
            Wall = wall,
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

    /// <summary>이름·원점·소대 순찰 바꾸기 — 명령 하나(되돌리기 됨). 이름은 <see cref="MapFile.SanitizeName"/>, 원점 범위 밖·순찰 모양 모름 = NotSupported.</summary>
    public MapEditResult SetProperties(MapDocProperties value)
    {
        if (Math.Abs(value.Origin.x) > MapFile.MaxOrigin || Math.Abs(value.Origin.y) > MapFile.MaxOrigin
            || !Enum.IsDefined(typeof(PatrolShapeType), value.SquadPatrolShape) || value.SquadPatrolRadius < 0)
            return MapEditResult.NotSupported;
        value.Name = MapFile.SanitizeName(value.Name);
        if (value.Equals(Properties)) return MapEditResult.NoChange;
        if (_open != null) EndStroke();

        var command = new MapEditCommand { PropsBefore = Properties, PropsAfter = value, HasProps = true };
        Properties = value;
        command.Close(this);
        History.Push(command);
        OnPropertiesChangedEvent?.Invoke();
        return MapEditResult.Done;
    }

    public event Action OnPropertiesChangedEvent;

    internal void SetPropertiesRaw(MapDocProperties value)
    {
        Properties = value;
        OnPropertiesChangedEvent?.Invoke();
    }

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
            case MapLayerType.Terrain: return s_paintableTerrain[paint.Value];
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
        _hasPending = false;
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
        // 획 중에 이미 알린 칸은 다시 안 보낸다. 남은 게 없어도 한 번은 보낸다(기록·저장 표시가 갱신되게).
        if (_hasPending) RaisePending();
        else OnChangedEvent?.Invoke(new RectInt(c.Bounds.x, c.Bounds.y, 0, 0));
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

    // unique = 이 명령에서 이 칸을 처음이자 한 번만 칠한다(채우기·채운 사각형) — 겹침 검사 집합을 건너뛴다.
    /// <summary>칸에 넣을 벽 모양 Id — 벽 아닌 판정 0, 판정이 다른(또는 표에 없는) 모양은 판정 기본. 표 없으면 기본 둘만 검사.</summary>
    private byte SanitizeWall(byte id, TerrainType terrain)
    {
        if (!WallDatabaseSO.IsStyled(terrain)) return 0;
        byte fallback = WallDatabaseSO.DefaultIdFor(terrain);
        if (id == WallDatabaseSO.DefaultOuterId || id == WallDatabaseSO.DefaultWeakId) return id == fallback ? id : fallback;
        if (WallRefs == null) return id;
        return WallRefs.TryWall(id, out TerrainType judged) && judged == terrain ? id : fallback;
    }

    private void PaintIndex(int i, MapPaint paint, bool unique = false)
    {
        switch (paint.Layer)
        {
            case MapLayerType.Floor:
                if (_floor[i] == paint.Value) return;
                _open.Floor.Record(i, _floor[i], unique);
                _floor[i] = paint.Value;
                Touch(i);
                return;

            case MapLayerType.Terrain:
            {
                // 지형과 벽 모양은 같이 — 벽 아닌 판정이면 모양 0, 판정 다른 모양이면 판정 기본
                byte wall = SanitizeWall(paint.Wall, (TerrainType)paint.Value);
                if (_terrain[i] == paint.Value && _wall[i] == wall) return;
                if (_terrain[i] != paint.Value) { _open.Terrain.Record(i, _terrain[i], unique); _terrain[i] = paint.Value; }
                if (_wall[i] != wall) { _open.Wall.Record(i, _wall[i], unique); _wall[i] = wall; }
                Touch(i);
                return;
            }

            case MapLayerType.Ore:
            {
                uint old = OreAt(i);
                if (old == paint.Ore) return;
                if (old == 0 && _ores.Count >= MapFile.MaxSpots) { _limitHit = true; return; }
                _open.Ores.Record(i, old);
                SetOreRaw(i, paint.Ore);
                Touch(i);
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
                Touch(i);
                return;
            }
        }
    }

    // 되돌리기·불러오기가 쓰는 기록 없는 쓰기. 광석 0·표시 None = 지움, 표시 수 세기는 여기서만.
    internal void SetTerrainRaw(int i, byte v) => _terrain[i] = v;
    internal void SetFloorRaw(int i, byte v) => _floor[i] = v;
    internal void SetWallRaw(int i, byte v) => _wall[i] = v;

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
        if (c.HasProps) return; // SetPropertiesRaw가 알렸다
        if (c.IsResize) OnResizedEvent?.Invoke(); // 맵 전체가 새로 — OnChangedEvent는 안 보낸다(받는 쪽이 통째로 다시)
        else OnChangedEvent?.Invoke(c.Bounds);
    }

    #endregion

    #region 통째 — 크기 바꾸기 기록

    /// <summary>문서 통째(크기·원점·층·광석·표시). 문서와 배열을 나눠 쓰지 않는다 — 되살릴 때 복사.</summary>
    internal class Snapshot
    {
        public int Width;
        public int Height;
        public MapDocProperties Properties;
        public byte[] Terrain;
        public byte[] Floor;
        public byte[] Wall;
        public readonly Dictionary<int, uint> Ores = new();
        public readonly Dictionary<int, MapMarker> Markers = new();

        public long CellCost => (long)Width * Height + Ores.Count + Markers.Count;
    }

    private Snapshot Take()
    {
        var s = new Snapshot { Width = Width, Height = Height, Properties = Properties, Terrain = (byte[])_terrain.Clone(), Floor = (byte[])_floor.Clone(), Wall = (byte[])_wall.Clone() };
        foreach (KeyValuePair<int, uint> kv in _ores) s.Ores[kv.Key] = kv.Value;
        foreach (KeyValuePair<int, MapMarker> kv in _markers) s.Markers[kv.Key] = kv.Value;
        return s;
    }

    internal void Restore(Snapshot s)
    {
        Width = s.Width;
        Height = s.Height;
        Properties = s.Properties;
        _terrain = (byte[])s.Terrain.Clone();
        _floor = (byte[])s.Floor.Clone();
        _wall = (byte[])s.Wall.Clone();
        _ores.Clear();
        foreach (KeyValuePair<int, uint> kv in s.Ores) _ores[kv.Key] = kv.Value;
        _markers.Clear();
        Array.Clear(_markerCounts, 0, _markerCounts.Length);
        foreach (KeyValuePair<int, MapMarker> kv in s.Markers) SetMarkerRaw(kv.Key, kv.Value);
        OnPropertiesChangedEvent?.Invoke(); // 크기 바꾸기·그 되돌리기는 원점도 바꾼다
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

        var doc = new MapDocument(data.Width, data.Height, TerrainType.Empty) { WallRefs = refs };
        doc.Properties = new MapDocProperties
        {
            Name = MapFile.SanitizeName(data.Name),
            Origin = new Vector2Int(Mathf.Clamp(data.Origin.x, -MapFile.MaxOrigin, MapFile.MaxOrigin), Mathf.Clamp(data.Origin.y, -MapFile.MaxOrigin, MapFile.MaxOrigin)),
            SquadPatrolShape = Enum.IsDefined(typeof(PatrolShapeType), data.SquadPatrolShape) ? data.SquadPatrolShape : PatrolShapeType.Ring,
            SquadPatrolRadius = Math.Max(0, data.SquadPatrolRadius),
        };

        int blocks = 0, unknown = 0;
        for (int i = 0; i < data.Terrain.Length; i++)
        {
            byte t = data.Terrain[i];
            if (s_paintableTerrain[t]) doc._terrain[i] = t;
            else if (t == (byte)TerrainType.Block) { doc._terrain[i] = (byte)TerrainType.Floor; blocks++; }
            else { doc._terrain[i] = (byte)TerrainType.Empty; unknown++; }
        }
        if (blocks > 0) warnings?.Add($"놓은 블록(Block) {blocks}칸 — Floor로");
        if (unknown > 0) warnings?.Add($"모르는 지형 값 {unknown}칸 — Empty로");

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

        // 벽 모양 — 층 없음(판 1)·전부 기본이면 판정별 기본. refs 있으면 실행 변환과 같은 규칙(모르는 것·판정 안 맞는 것 → 기본 + 경고)
        byte[] wall = null;
        if (refs != null) wall = MapFileConvert.ResolveWalls(data, doc._terrain, refs, warnings);
        else if (data.Wall != null && data.Wall.Length == data.CellCount) wall = data.Wall;
        for (int i = 0; i < doc._wall.Length; i++)
        {
            var t = (TerrainType)doc._terrain[i];
            doc._wall[i] = wall != null ? doc.SanitizeWall(wall[i], t) : WallDatabaseSO.DefaultIdFor(t);
            if (!WallDatabaseSO.IsStyled(t)) doc._wall[i] = 0;
        }

        int dropped = 0;
        Action<Vector2Int, MapMarker> put = (c, m) =>
        {
            if (!doc.Contains(c) || !CanPaint(MapPaint.MarkerOf(m)) || m.Kind == MapMarkerType.None) { dropped++; return; }
            int i = doc.Index(c);
            if (doc._markers.ContainsKey(i) || doc._markerCounts[(int)m.Kind] >= MapFile.MaxSpots) { dropped++; return; }
            doc.SetMarkerRaw(i, m);
        };
        foreach (Vector2Int c in data.Spawns) put(c, MapMarker.Of(MapMarkerType.Spawn));
        foreach (Vector2Int c in data.Extractions) put(c, MapMarker.Of(MapMarkerType.Extraction));
        foreach (Vector2Int c in data.Strongholds) put(c, MapMarker.Of(MapMarkerType.Stronghold));
        foreach (Vector2Int c in data.Interacts) put(c, MapMarker.Of(MapMarkerType.Interact));
        foreach (Vector2Int c in data.CoreSites) put(c, MapMarker.Of(MapMarkerType.CoreSite));
        foreach (MapFileData.EnemySpot e in data.Enemies)
            put(e.Cell, new MapMarker { Kind = MapMarkerType.Enemy, Unit = e.Unit, Count = MapFile.ClampEnemyCount(e.Count), Squad = e.Squad ?? string.Empty, Boss = e.Boss });
        foreach (MapFileData.CrateSpot c in data.Crates) put(c.Cell, MapMarker.CrateOf(c.Crate ?? string.Empty));
        if (dropped > 0) warnings?.Add($"한 칸에 겹치거나 맵 밖·상한 넘은·잘못된(적에 유닛·소대 없음, 상자 키 없음) 표시 {dropped}개 뺌");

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
    /// 문서 → 파일 데이터. 목록은 칸 색인 순(같은 문서 = 같은 파일). 바닥이 전부 0이면 바닥 층 없음, 벽 모양이 전부 판정 기본이면 벽 모양 층 없음.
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

        // 벽 모양 — 전부 판정 기본이면 층 없음(판 1 파일과 같은 뜻)
        bool customWall = false;
        for (int i = 0; i < _wall.Length && !customWall; i++)
        {
            var t = (TerrainType)_terrain[i];
            customWall = WallDatabaseSO.IsStyled(t) && _wall[i] != WallDatabaseSO.DefaultIdFor(t);
        }
        if (customWall)
        {
            d.Wall = (byte[])_wall.Clone();
            if (refs != null)
            {
                var used = new bool[256];
                for (int i = 0; i < _wall.Length; i++)
                    if (WallDatabaseSO.IsStyled((TerrainType)_terrain[i])) used[_wall[i]] = true;
                MapFileConvert.AddWallKeys(d, used, refs, null);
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
                case MapMarkerType.CoreSite: d.CoreSites.Add(c); break;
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

/// <summary>맵 문서의 칸 밖 값 — 이름·원점·소대 순찰. 통째로 바꾸고 통째로 되돌린다.</summary>
public struct MapDocProperties : IEquatable<MapDocProperties>
{
    public string Name;
    public Vector2Int Origin;
    public PatrolShapeType SquadPatrolShape;
    public int SquadPatrolRadius;

    public static MapDocProperties Default => new() { Name = string.Empty, SquadPatrolShape = PatrolShapeType.Ring, SquadPatrolRadius = 12 };

    public MapDocProperties WithOrigin(Vector2Int origin)
    {
        MapDocProperties p = this;
        p.Origin = origin;
        return p;
    }

    public bool Equals(MapDocProperties o) =>
        (Name ?? string.Empty) == (o.Name ?? string.Empty) && Origin == o.Origin && SquadPatrolShape == o.SquadPatrolShape && SquadPatrolRadius == o.SquadPatrolRadius;

    public override bool Equals(object obj) => obj is MapDocProperties p && Equals(p);
    public override int GetHashCode() => Origin.GetHashCode() ^ SquadPatrolRadius;
}
