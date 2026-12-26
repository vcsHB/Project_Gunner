using System;
using UnityEngine;

/// <summary>
/// 판 중의 지형 격자 — <see cref="MapDataSO"/>의 복사본. 부수고 쌓은 것은 여기만 바뀌고 판과 함께 사라진다.
///
/// 기체·적의 Rigidbody2D는 전부 Kinematic이라 충돌체로는 막히지 않는다 → <b>이동·탄·시야가 모두 이 격자에 묻는다</b>.
/// 맵이 없는 씬(주둔지)에서는 <see cref="Current"/>가 null이고, 정적 질의는 "안 막힘"을 준다.
/// </summary>
public sealed class MapGrid
{
    public readonly struct Hit
    {
        public readonly Vector2 Point;
        public readonly Vector2 Normal;
        public readonly Vector2Int Cell;

        public Hit(Vector2 point, Vector2 normal, Vector2Int cell)
        {
            Point = point;
            Normal = normal;
            Cell = cell;
        }
    }

    // 미끄러뜨리기 한 걸음의 최대 길이. 칸(1)보다 충분히 작아야 얇은 벽을 넘지 않는다.
    private const float SlideStep = 0.25f;
    private const int SlideIterations = 4;

    /// <summary>벽에 닿은 자리를 면에서 떼어 놓는 거리.</summary>
    public const float SurfaceGap = 0.02f;

    public static MapGrid Current { get; private set; }

    /// <summary>맵이 켜지고 꺼질 때.</summary>
    public static event Action OnCurrentChangedEvent;

    /// <summary>(칸, 전, 후)</summary>
    public event Action<Vector2Int, TerrainType, TerrainType> OnCellChangedEvent;

    private readonly byte[] _cells;
    private readonly byte[] _floor; // 바닥 Id(FloorDefSO), 그림만 — 판정에 안 쓴다. 필드에선 안 바뀜(맵 에디터만 WriteCell)
    private readonly byte[] _wall; // 벽 모양 Id(WallDefSO), 그림만. 벽 아닌 칸 0. Set이 지형을 바꾸면 그 판정 기본으로
    private readonly System.Collections.Generic.Queue<int> _floodQueue = new(); // FloodWalkable 재사용 — 메인 스레드 전용

    public int Width { get; }
    public int Height { get; }
    public Vector2 Origin { get; }

    /// <summary>칸이 바뀔 때마다 는다. 길 지도가 다시 깔지 정할 때.</summary>
    public int Version { get; private set; }

    public MapGrid(MapDataSO data)
    {
        Width = data.Width;
        Height = data.Height;
        Origin = data.Origin;
        _cells = (byte[])data.Terrain.Clone();
        _floor = data.HasFloor ? (byte[])data.Floor.Clone() : new byte[Width * Height];
        _wall = new byte[Width * Height];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
            _wall[y * Width + x] = data.WallAt(x, y);
    }

    /// <summary>맵 에디터 그림용 — SO 없이 크기만. 칸은 <see cref="WriteCell"/>로 채운다(처음엔 전부 Empty·바닥 0).</summary>
    public MapGrid(int width, int height, Vector2 origin)
    {
        Width = width;
        Height = height;
        Origin = origin;
        _cells = new byte[width * height];
        _floor = new byte[width * height];
        _wall = new byte[width * height];
    }

    /// <summary>
    /// 맵 에디터 — 문서 칸을 옮겨 적는다. 이벤트 없음(채우기 한 번에 칸 100만 개) — 부른 쪽이 <see cref="MapChunkView.RefreshCells"/>.
    /// 필드(판정·길 지도)에선 쓰지 않는다.
    /// </summary>
    public void WriteCell(int index, byte terrain, byte floor, byte wall = 0)
    {
        _cells[index] = terrain;
        _floor[index] = floor;
        _wall[index] = wall;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnCurrentChangedEvent = null;
    }

    public static void SetCurrent(MapGrid grid)
    {
        if (Current == grid) return;
        Current = grid;
        OnCurrentChangedEvent?.Invoke();
    }

    #region 칸

    public Vector2Int WorldToCell(Vector2 world)
        => new(Mathf.FloorToInt(world.x - Origin.x), Mathf.FloorToInt(world.y - Origin.y));

    public Vector2 CellCenter(Vector2Int cell) => new(Origin.x + cell.x + 0.5f, Origin.y + cell.y + 0.5f);

    public bool Contains(Vector2Int cell) => cell.x >= 0 && cell.y >= 0 && cell.x < Width && cell.y < Height;

    /// <summary>맵 밖은 외벽.</summary>
    public TerrainType Get(int x, int y)
        => x < 0 || y < 0 || x >= Width || y >= Height ? TerrainType.OuterWall : (TerrainType)_cells[y * Width + x];

    public TerrainType Get(Vector2Int cell) => Get(cell.x, cell.y);

    /// <summary>벽 모양 Id(<see cref="WallDatabaseSO"/>, 그림만). 벽 아닌 칸·맵 밖 = 0 — 읽는 쪽이 <see cref="WallDatabaseSO.ResolveId"/>.</summary>
    public byte GetWall(int x, int y)
        => x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : _wall[y * Width + x];

    /// <summary>바닥 Id(<see cref="FloorDatabaseSO"/>, 그림만, 판정 없음). 맵 밖 = 0.</summary>
    public byte GetFloor(int x, int y)
        => x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : _floor[y * Width + x];
    public TerrainType At(Vector2 world) => Get(WorldToCell(world));

    public bool IsWall(int x, int y) => Get(x, y).IsWall();
    public bool IsWall(Vector2Int cell) => Get(cell).IsWall();

    /// <summary>
    /// <paramref name="from"/>에서 네 방향으로 걸어 닿는 칸(벽·구렁은 막힘) — <paramref name="into"/>[y*Width+x]. 길이가 Width*Height가 아니면 새로 만든다.
    /// 시작 칸이 막혀 있으면 전부 false. 하이브 증원이 닿을 수 없는 곳에 나오지 않게(<see cref="HiveAlert"/>).
    /// </summary>
    public bool[] FloodWalkable(Vector2Int from, bool[] into = null)
    {
        int count = Width * Height;
        if (into == null || into.Length != count) into = new bool[count];
        else Array.Clear(into, 0, count);

        if (!IsWalkable(from.x, from.y)) return into;

        System.Collections.Generic.Queue<int> queue = _floodQueue;
        queue.Clear();
        into[from.y * Width + from.x] = true;
        queue.Enqueue(from.y * Width + from.x);

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % Width, y = i / Width;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                int ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (!IsWalkable(nx, ny)) continue;

                int n = ny * Width + nx;
                if (into[n]) continue;
                into[n] = true;
                queue.Enqueue(n);
            }
        }

        return into;
    }

    private bool IsWalkable(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
        TerrainType t = (TerrainType)_cells[y * Width + x];
        return !t.IsWall() && t != TerrainType.Chasm;
    }

    public void Set(Vector2Int cell, TerrainType type)
    {
        if (!Contains(cell)) return;

        int index = cell.y * Width + cell.x;
        TerrainType before = (TerrainType)_cells[index];
        if (before == type) return;

        _cells[index] = (byte)type;
        _wall[index] = WallDatabaseSO.DefaultIdFor(type);
        Version++;
        OnCellChangedEvent?.Invoke(cell, before, type);
    }

    /// <summary>원이 걸치는 벽 칸이 있나.</summary>
    public bool OverlapsWall(Vector2 world, float radius)
    {
        Vector2 p = world - Origin;
        for (int y = Mathf.FloorToInt(p.y - radius); y <= Mathf.FloorToInt(p.y + radius); y++)
        for (int x = Mathf.FloorToInt(p.x - radius); x <= Mathf.FloorToInt(p.x + radius); x++)
        {
            if (!IsWall(x, y)) continue;

            Vector2 closest = new(Mathf.Clamp(p.x, x, x + 1f), Mathf.Clamp(p.y, y, y + 1f));
            if ((p - closest).sqrMagnitude < radius * radius) return true;
        }

        return false;
    }

    #endregion

    #region 선 — 탄·시야

    /// <summary>선분이 처음 만나는 벽. 시작점이 벽 안이면 시작점을 준다. 모서리로 맞닿은 두 벽 사이로 새지 않는다.</summary>
    public bool Raycast(Vector2 from, Vector2 to, out Hit hit) => Raycast(from, to, false, out hit);

    /// <param name="throughBlocks">설치 블록은 지나친다 — 적의 시야(블록 너머를 보고 쏜다 → 탄이 블록을 깎는다).</param>
    public bool Raycast(Vector2 from, Vector2 to, bool throughBlocks, out Hit hit)
    {
        Vector2 a = from - Origin;
        Vector2 d = to - from;

        int x = Mathf.FloorToInt(a.x);
        int y = Mathf.FloorToInt(a.y);

        if (Blocks(x, y, throughBlocks))
        {
            Vector2 back = d.sqrMagnitude > 1e-8f ? -d.normalized : Vector2.up;
            hit = new Hit(from, back, new Vector2Int(x, y));
            return true;
        }

        int stepX = d.x > 0f ? 1 : -1;
        int stepY = d.y > 0f ? 1 : -1;
        float deltaX = Mathf.Abs(d.x) > 1e-7f ? 1f / Mathf.Abs(d.x) : float.PositiveInfinity;
        float deltaY = Mathf.Abs(d.y) > 1e-7f ? 1f / Mathf.Abs(d.y) : float.PositiveInfinity;
        float nextX = float.IsInfinity(deltaX) ? float.PositiveInfinity : (d.x > 0f ? x + 1f - a.x : a.x - x) * deltaX;
        float nextY = float.IsInfinity(deltaY) ? float.PositiveInfinity : (d.y > 0f ? y + 1f - a.y : a.y - y) * deltaY;

        while (true)
        {
            float t;
            Vector2 normal;

            if (nextX < nextY)
            {
                t = nextX;
                if (t > 1f) break;
                x += stepX;
                nextX += deltaX;
                normal = new Vector2(-stepX, 0f);
            }
            else
            {
                t = nextY;
                if (t > 1f) break;
                y += stepY;
                nextY += deltaY;
                normal = new Vector2(0f, -stepY);
            }

            if (!Blocks(x, y, throughBlocks)) continue;

            hit = new Hit(from + d * t, normal, new Vector2Int(x, y));
            return true;
        }

        hit = default;
        return false;
    }

    private bool Blocks(int x, int y, bool throughBlocks)
    {
        TerrainType t = Get(x, y);
        return t.IsWall() && !(throughBlocks && t == TerrainType.Block);
    }

    /// <summary>시야 — 설치 블록 너머는 보인다. 맵이 없으면 안 막힌다.</summary>
    public static bool IsSightBlocked(Vector2 from, Vector2 to) => Current != null && Current.Raycast(from, to, true, out _);

    /// <summary>지금 맵에서 선이 벽에 막히나. 맵이 없으면 안 막힌다.</summary>
    public static bool IsBlocked(Vector2 from, Vector2 to) => Current != null && Current.Raycast(from, to, out _);

    /// <summary>
    /// 몸이 벽에 완전히 가려졌나(폭발·근접). 중심과 양옆을 보고 하나라도 트이면 맞는다 — 모퉁이에 반쯤 걸친 몸이 안 맞는 일이 없게.
    /// </summary>
    public static bool IsBodyHidden(Vector2 from, Vector2 body, float halfWidth = 0.6f)
    {
        if (!IsBlocked(from, body)) return false;

        Vector2 to = (body - from).normalized;
        Vector2 side = new Vector2(-to.y, to.x) * halfWidth;
        return IsBlocked(from, body + side) && IsBlocked(from, body - side);
    }

    /// <summary>벽 앞에서 끊은 끝점. 안 막히면 <paramref name="to"/> 그대로. 벽 면에서 살짝 떨어뜨려 다음 질의가 벽 안에서 시작하지 않게 한다.</summary>
    public static Vector2 ClipLine(Vector2 from, Vector2 to)
        => Current != null && Current.Raycast(from, to, out Hit hit) ? hit.Point + hit.Normal * SurfaceGap : to;

    #endregion

    #region 이동

    /// <summary>
    /// 원 몸이 벽을 뚫지 않게 속도를 고친다. 벽으로 들어가는 성분만 사라져 벽을 따라 미끄러진다. 벽에 낀 몸은 천천히 밀어낸다.
    /// </summary>
    public static Vector2 ClampVelocity(Vector2 position, Vector2 velocity, float deltaTime, float radius)
    {
        MapGrid grid = Current;
        if (grid == null || deltaTime <= 0f) return velocity;

        // 둘레가 비었으면 그대로 — 대부분 여기서 끝난다.
        if (!grid.OverlapsWall(position, radius + velocity.magnitude * deltaTime)) return velocity;

        Vector2 moved = grid.Slide(position, velocity * deltaTime, radius) - position;

        // 벽 안에서 태어났거나 벽이 몸 위에 생겼을 때 한 번에 튕기지 않게.
        float limit = Mathf.Max(velocity.magnitude, 6f) * deltaTime;
        return Vector2.ClampMagnitude(moved, limit) / deltaTime;
    }

    private Vector2 Slide(Vector2 position, Vector2 delta, float radius)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / SlideStep));
        Vector2 step = delta / steps;

        for (int i = 0; i < steps; i++)
            position = PushOut(position + step, radius);

        return position;
    }

    /// <summary>벽에 겹친 원을 밀어낸다. 가장 깊이 겹친 칸부터 — 이어진 벽의 칸 경계에 걸리지 않는다.</summary>
    public Vector2 PushOut(Vector2 world, float radius)
    {
        Vector2 p = world - Origin;

        for (int i = 0; i < SlideIterations; i++)
        {
            float bestDepth = 1e-4f;
            Vector2 push = Vector2.zero;

            for (int y = Mathf.FloorToInt(p.y - radius); y <= Mathf.FloorToInt(p.y + radius); y++)
            for (int x = Mathf.FloorToInt(p.x - radius); x <= Mathf.FloorToInt(p.x + radius); x++)
            {
                if (!IsWall(x, y)) continue;

                Vector2 closest = new(Mathf.Clamp(p.x, x, x + 1f), Mathf.Clamp(p.y, y, y + 1f));
                Vector2 away = p - closest;
                float distance = away.magnitude;

                if (distance > 1e-5f)
                {
                    float depth = radius - distance;
                    if (depth <= bestDepth) continue;

                    bestDepth = depth;
                    push = away / distance * depth;
                }
                else if (TryExit(p, x, y, radius, out Vector2 exit) && exit.magnitude > bestDepth)
                {
                    bestDepth = exit.magnitude;
                    push = exit;
                }
            }

            if (push == Vector2.zero) break;
            p += push;
        }

        return p + Origin;
    }

    // 중심이 벽 칸 안 — 열린 이웃 쪽으로 가장 짧은 길. 사방이 막혔으면 못 나간다(false).
    private bool TryExit(Vector2 p, int x, int y, float radius, out Vector2 exit)
    {
        exit = default;
        float best = float.MaxValue;

        for (int i = 0; i < 4; i++)
        {
            Vector2Int d = i switch { 0 => Vector2Int.right, 1 => Vector2Int.left, 2 => Vector2Int.up, _ => Vector2Int.down };
            if (IsWall(x + d.x, y + d.y)) continue;

            float length = d.x > 0 ? x + 1f - p.x : d.x < 0 ? p.x - x : d.y > 0 ? y + 1f - p.y : p.y - y;
            if (length >= best) continue;

            best = length;
            exit = (Vector2)d * (length + radius);
        }

        return best < float.MaxValue;
    }

    #endregion
}
