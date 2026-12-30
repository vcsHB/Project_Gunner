using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 지형 그림. 16×16칸마다 메시 하나 — 칸마다 오브젝트를 두지 않는다. 카메라 둘레의 청크만 켜고, 메시는 처음 켤 때 만든다.
/// 칸이 바뀌면 그 청크(와 그림자가 걸치는 옆 청크)만 다시 만든다.
/// 충돌체는 없다 — 막기는 전부 <see cref="MapGrid"/>가 한다.
/// 바닥 종류·벽 모양·경계 흐리기·바닥 그림자는 셰이더(<c>Gunner/MapTerrain</c>)가 픽셀마다 — 칸 텍스처 <see cref="CellTexture"/>(RGBA32 채널당 8비트, 칸 하나 = 텍셀 하나, R 바닥 Id·G 지형·B 벽 모양 Id)와
/// <see cref="FloorAtlas"/>(바닥·벽 그림 배열·Id 표)를 블록으로 넘긴다(<c>_MapCells</c>·<c>_MapCellsRect</c>·<c>_FloorArray</c>·<c>_FloorInfo</c>). 메시는 칸마다 사각형 + 지형 스프라이트 UV(그림 없는 벽 모양·구렁용)만.
/// 칸이 바뀌면 칸 텍스처는 그 텍셀만 고쳐 프레임에 한 번 올리고, 메시는 그 청크(+옆)만.
/// 벽 높이(V-2b): 단단한 칸(외벽·약한 벽·블록)은 윗면을 화면 위로 <c>_WallLift</c>만큼 올려 그린다(옆면 아래 끝 = 칸 아래 끝, 판정은 칸 그대로).
/// 8이웃 중 벽 아닌 칸이 있는 <b>가장자리 벽</b>만 맵 <b>줄마다</b> 덮개 렌더러(<see cref="StructureSort.LayerName"/> 층, 순서 = <see cref="StructureSort.OrderFor"/>(줄 아래 끝))가 윗면·옆면을 그려
/// 건물·광석과 줄 단위로 앞뒤가 맞는다. 둘레가 다 벽인 칸은 청크(Background)가 올린 무늬만 — 덮개 정점을 아낀다.
/// </summary>
public class MapChunkView : MonoBehaviour
{
    public const int ChunkSize = 16;

    [SerializeField] private MapTileSetSO _tileSet;
    [SerializeField] private string _sortingLayer = "Background";
    [SerializeField] private int _sortingOrder = 1;

    [Tooltip("카메라 화면 밖으로 이만큼 더 켠다(유닛).")]
    [SerializeField, Min(0f)] private float _margin = 8f;

    private sealed class Chunk
    {
        public GameObject Root;
        public Mesh Mesh;
        public bool Dirty = true;
    }

    private readonly List<Vector3> _vertices = new();
    private readonly List<Vector2> _uvs = new();
    private readonly List<Color32> _colors = new();
    private readonly List<int> _triangles = new();
    private readonly Dictionary<Sprite, Vector4> _uvRects = new();

    private sealed class WallRow
    {
        public GameObject Root;
        public Mesh Mesh;
        public bool Dirty = true;
        public bool HasCells;
    }

    private WallRow[] _wallRows;
    private MaterialPropertyBlock _overlayBlock;
    private float _wallLift;
    private readonly Vector4[] _solidRects = new Vector4[MaxSolidRects];
    private readonly Vector4[] _solidRange = new Vector4[3];
    private const int MaxSolidRects = 8; // 셰이더 _SolidRects 길이와 같게

    private const int CellStride = 4; // RGBA32: R 바닥, G 지형, B 벽 모양, A 안 씀

    private MapGrid _grid;
    private FloorAtlas _atlas;
    private WallDatabaseSO _walls;
    private Chunk[] _chunks;
    private int _columns;
    private int _rows;
    private MaterialPropertyBlock _block;
    private Texture2D _cellTexture;
    private byte[] _cellPixels;
    private bool _cellTextureDirty;
    private RectInt _cellDirty; // 올릴 칸 범위(_cellTextureDirty일 때)
    private Texture2D[] _staging; // 부분 올리기 조각(TextureRegionUpload)
    private Camera _camera;

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int MapCellsId = Shader.PropertyToID("_MapCells");
    private static readonly int MapCellsRectId = Shader.PropertyToID("_MapCellsRect");
    private static readonly int FloorArrayId = Shader.PropertyToID("_FloorArray");
    private static readonly int FloorInfoId = Shader.PropertyToID("_FloorInfo");
    private static readonly int WallShadeId = Shader.PropertyToID("_WallShade");
    private static readonly int PixelsPerCellId = Shader.PropertyToID("_PixelsPerCell");
    private static readonly int WallOverlayId = Shader.PropertyToID("_WallOverlay");
    private static readonly int WallLiftId = Shader.PropertyToID("_WallLift");
    private static readonly int SolidRectsId = Shader.PropertyToID("_SolidRects");
    private static readonly int SolidRangeId = Shader.PropertyToID("_SolidRange");

    public MapTileSetSO TileSet => _tileSet;
    public int ChunkCount => _chunks != null ? _chunks.Length : 0;
    public int ActiveCount { get; private set; }

    /// <summary>켜진 벽 줄 덮개 수(그릴 칸이 있는 것). 확인용.</summary>
    public int ActiveWallRows { get; private set; }

    /// <summary>벽 높이(칸) — 지형 머티리얼 <c>_WallLift</c>.</summary>
    public float WallLift => _wallLift;

    /// <summary>칸 텍스처(R = 바닥 Id, G = TerrainType, B = 벽 모양 Id(판정에 맞게 고친 것, 벽 아니면 0), 바이트 그대로). Point·Clamp. 맵 없으면 null.</summary>
    public Texture2D CellTexture => _cellTexture;

    /// <summary>마지막으로 올린 칸 수(통째 = 맵 전체). 확인용.</summary>
    public int LastUploadCells { get; private set; }

    /// <summary>보이는 청크를 고를 카메라. null = Camera.main(필드).</summary>
    public void SetCamera(Camera cam) => _camera = cam;

    /// <summary>격자를 붙인다. 바닥 아틀라스는 바닥 표·타일셋에만 달려 있어 다시 붙여도 그대로 쓴다.</summary>
    public void Bind(MapGrid grid)
    {
        Clear(false);
        _grid = grid;
        if (_grid == null || _tileSet == null) return;
        _walls = WallDatabaseSO.Instance;
        _atlas ??= FloorAtlas.Build(FloorDatabaseSO.Instance, _tileSet, _walls);

        _columns = (_grid.Width + ChunkSize - 1) / ChunkSize;
        _rows = (_grid.Height + ChunkSize - 1) / ChunkSize;
        _chunks = new Chunk[_columns * _rows];
        _wallRows = new WallRow[_grid.Height];
        Material material = _tileSet.Material;
        _wallLift = material != null && material.HasProperty(WallLiftId) ? Mathf.Max(0f, material.GetFloat(WallLiftId)) : 0f;
        BuildSolidTable();
        _grid.OnCellChangedEvent += HandleCellChanged;
        BuildCellTexture();
        Refresh();
    }

    private void OnDestroy()
    {
        Clear(true);
        TextureRegionUpload.Release(ref _staging);
    }

    private void Clear(bool atlas)
    {
        if (_grid != null) _grid.OnCellChangedEvent -= HandleCellChanged;
        if (_chunks != null)
            foreach (Chunk chunk in _chunks)
            {
                if (chunk == null) continue;
                Destroy(chunk.Mesh);
                Destroy(chunk.Root);
            }

        if (_wallRows != null)
            foreach (WallRow row in _wallRows)
            {
                if (row == null) continue;
                Destroy(row.Mesh);
                Destroy(row.Root);
            }

        _chunks = null;
        _wallRows = null;
        _grid = null;
        ActiveCount = 0;
        ActiveWallRows = 0;

        if (atlas)
        {
            _atlas?.Destroy();
            _atlas = null;
        }
        if (_cellTexture != null) Destroy(_cellTexture);
        _cellTexture = null;
        _cellPixels = null;
        _cellTextureDirty = false;
    }

    private void BuildCellTexture()
    {
        int w = _grid.Width, h = _grid.Height;
        _cellPixels = new byte[w * h * CellStride];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            ReadCell(x, y);

        _cellTexture = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
        {
            name = "MapCells",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        _cellTexture.SetPixelData(_cellPixels, 0);
        _cellTexture.Apply(false);
        _cellTextureDirty = false;
    }

    private void HandleCellChanged(Vector2Int cell, TerrainType before, TerrainType after)
    {
        if (_cellPixels != null)
        {
            ReadCell(cell.x, cell.y);
            MarkTexels(cell.x, cell.y, cell.x + 1, cell.y + 1);
        }

        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = cell.x + dx, y = cell.y + dy;
            if (!_grid.Contains(new Vector2Int(x, y))) continue;

            Chunk chunk = _chunks[y / ChunkSize * _columns + x / ChunkSize];
            if (chunk != null) chunk.Dirty = true;
        }
        MarkWallRows(cell.y - 1, cell.y + 1);
    }

    // 가장자리 판정이 8이웃이라 바뀐 칸 줄 ±1.
    private void MarkWallRows(int y0, int y1)
    {
        if (_wallRows == null) return;
        for (int y = Mathf.Max(0, y0); y <= Mathf.Min(_grid.Height - 1, y1); y++)
            if (_wallRows[y] != null) _wallRows[y].Dirty = true;
    }

    /// <summary>
    /// 맵 에디터 — rect 칸(바닥·지형·벽 모양)을 격자에서 다시 읽고 걸친 청크(+그림자 옆 한 칸)를 다시 만들게 한다.
    /// 칸 텍스처는 바뀐 사각형만 프레임에 한 번 올린다(<see cref="UploadCells"/>).
    /// </summary>
    public void RefreshCells(RectInt rect)
    {
        if (_grid == null || _chunks == null) return;
        int x0 = Mathf.Max(0, rect.xMin), y0 = Mathf.Max(0, rect.yMin);
        int x1 = Mathf.Min(_grid.Width, rect.xMax), y1 = Mathf.Min(_grid.Height, rect.yMax);
        if (x0 >= x1 || y0 >= y1) return;

        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
            ReadCell(x, y);
        MarkTexels(x0, y0, x1, y1);

        int cx0 = Mathf.Max(0, x0 - 1) / ChunkSize, cy0 = Mathf.Max(0, y0 - 1) / ChunkSize;
        int cx1 = Mathf.Min(_grid.Width - 1, x1) / ChunkSize, cy1 = Mathf.Min(_grid.Height - 1, y1) / ChunkSize;
        for (int cy = cy0; cy <= cy1; cy++)
        for (int cx = cx0; cx <= cx1; cx++)
        {
            Chunk chunk = _chunks[cy * _columns + cx];
            if (chunk != null) chunk.Dirty = true;
        }
        MarkWallRows(y0 - 1, y1);
    }

    // 격자 칸 하나 → 칸 텍스처 바이트. 벽 모양은 판정에 맞게(모르는 Id·판정 다른 Id = 판정 기본) — 셰이더는 고친 Id만 본다.
    private void ReadCell(int x, int y)
    {
        int i = (y * _grid.Width + x) * CellStride;
        TerrainType t = _grid.Get(x, y);
        _cellPixels[i] = _grid.GetFloor(x, y);
        _cellPixels[i + 1] = (byte)t;
        _cellPixels[i + 2] = WallDatabaseSO.ResolveId(_walls, _grid.GetWall(x, y), t);
        _cellPixels[i + 3] = 0;
    }

    // 올릴 범위에 [x0,x1)×[y0,y1)을 더한다.
    private void MarkTexels(int x0, int y0, int x1, int y1)
    {
        if (!_cellTextureDirty)
        {
            _cellTextureDirty = true;
            _cellDirty = new RectInt(x0, y0, x1 - x0, y1 - y0);
            return;
        }
        int ax = Mathf.Min(_cellDirty.xMin, x0), ay = Mathf.Min(_cellDirty.yMin, y0);
        _cellDirty = new RectInt(ax, ay, Mathf.Max(_cellDirty.xMax, x1) - ax, Mathf.Max(_cellDirty.yMax, y1) - ay);
    }

    // 바뀐 사각형만 GPU로(TextureRegionUpload).
    private void UploadCells()
    {
        _cellTextureDirty = false;
        LastUploadCells = TextureRegionUpload.Upload(_cellTexture, _cellPixels, CellStride, _cellDirty, ref _staging);
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        Camera cam = _camera != null ? _camera : Camera.main;
        if (_chunks == null || cam == null) return;

        if (_cellTextureDirty) UploadCells();

        // 화면이 돌아가므로 대각선 반지름으로.
        float reach = Mathf.Sqrt(1f + cam.aspect * cam.aspect) * cam.orthographicSize + _margin;
        Vector2 center = (Vector2)cam.transform.position - _grid.Origin;

        ActiveCount = 0;
        for (int cy = 0; cy < _rows; cy++)
        for (int cx = 0; cx < _columns; cx++)
        {
            Vector2 min = new(cx * ChunkSize, cy * ChunkSize);
            Vector2 closest = new(Mathf.Clamp(center.x, min.x, min.x + ChunkSize), Mathf.Clamp(center.y, min.y, min.y + ChunkSize));
            bool visible = (closest - center).sqrMagnitude <= reach * reach;

            int index = cy * _columns + cx;
            Chunk chunk = _chunks[index];

            if (!visible)
            {
                if (chunk != null && chunk.Root.activeSelf) chunk.Root.SetActive(false);
                continue;
            }

            ActiveCount++;
            chunk ??= _chunks[index] = Create(cx, cy);
            if (chunk.Dirty) Build(chunk, cx, cy);
            if (!chunk.Root.activeSelf) chunk.Root.SetActive(true);
        }

        RefreshWallRows(cam, reach);
    }

    // 줄은 맵 폭 전체 — 세로 거리만 본다(가로로 화면 밖인 칸은 GPU가 자름).
    private void RefreshWallRows(Camera cam, float reach)
    {
        ActiveWallRows = 0;
        if (_wallRows == null || _wallLift <= 0f) return;

        float camY = cam.transform.position.y - _grid.Origin.y;
        for (int y = 0; y < _wallRows.Length; y++)
        {
            WallRow row = _wallRows[y];
            bool visible = Mathf.Abs(y + 0.5f - camY) <= reach + 1f;
            if (!visible)
            {
                if (row != null && row.Root.activeSelf) row.Root.SetActive(false);
                continue;
            }

            row ??= _wallRows[y] = CreateWallRow(y);
            if (row.Dirty) BuildWallRow(row, y);
            bool on = row.HasCells;
            if (row.Root.activeSelf != on) row.Root.SetActive(on);
            if (on) ActiveWallRows++;
        }
    }

    private Chunk Create(int cx, int cy)
    {
        GameObject go = new($"Chunk_{cx}_{cy}", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.position = _grid.Origin + new Vector2(cx, cy) * ChunkSize;

        Mesh mesh = new() { name = go.name };
        mesh.MarkDynamic();
        go.GetComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer view = go.GetComponent<MeshRenderer>();
        view.sharedMaterial = _tileSet.Material;
        view.sortingLayerName = _sortingLayer;
        view.sortingOrder = _sortingOrder;
        view.shadowCastingMode = ShadowCastingMode.Off;
        view.receiveShadows = false;

        _block ??= new MaterialPropertyBlock();
        FillBlock(_block);
        _block.SetFloat(WallOverlayId, 0f);
        view.SetPropertyBlock(_block);

        return new Chunk { Root = go, Mesh = mesh };
    }

    private WallRow CreateWallRow(int y)
    {
        GameObject go = new($"WallRow_{y}", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.position = _grid.Origin;

        Mesh mesh = new() { name = go.name };
        mesh.MarkDynamic();
        go.GetComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer view = go.GetComponent<MeshRenderer>();
        view.sharedMaterial = _tileSet.Material;
        view.sortingLayerName = StructureSort.LayerName;
        view.sortingOrder = StructureSort.OrderFor(_grid.Origin.y + y); // 줄 아래 끝 = 칸 아래 끝 — 건물·광석과 같은 규칙
        view.shadowCastingMode = ShadowCastingMode.Off;
        view.receiveShadows = false;

        _overlayBlock ??= new MaterialPropertyBlock();
        FillBlock(_overlayBlock);
        _overlayBlock.SetFloat(WallOverlayId, 1f);
        view.SetPropertyBlock(_overlayBlock);

        return new WallRow { Root = go, Mesh = mesh };
    }

    // 가장자리 벽 칸이 이어진 구간마다 사각형 하나. 높이·옆면이 화면 어느 쪽(돈 카메라)으로 나가도 덮게 사방으로 높이만큼 늘린다.
    // uv.y = 줄 번호 — 셰이더가 이 줄 칸의 발자국만 그린다.
    private void BuildWallRow(WallRow row, int y)
    {
        row.Dirty = false;
        _vertices.Clear();
        _uvs.Clear();
        _colors.Clear();
        _triangles.Clear();

        float e = _wallLift;
        int w = _grid.Width;
        for (int x = 0; x < w; x++)
        {
            if (!IsEdgeSolid(x, y)) continue;
            int start = x;
            while (x + 1 < w && IsEdgeSolid(x + 1, y)) x++;

            int v = _vertices.Count;
            _vertices.Add(new Vector3(start - e, y - e));
            _vertices.Add(new Vector3(start - e, y + 1f + e));
            _vertices.Add(new Vector3(x + 1f + e, y + 1f + e));
            _vertices.Add(new Vector3(x + 1f + e, y - e));
            for (int i = 0; i < 4; i++)
            {
                _uvs.Add(new Vector2(0f, y));
                _colors.Add(Color.white);
            }
            _triangles.Add(v);
            _triangles.Add(v + 1);
            _triangles.Add(v + 2);
            _triangles.Add(v);
            _triangles.Add(v + 2);
            _triangles.Add(v + 3);
        }

        row.HasCells = _vertices.Count > 0;
        row.Mesh.Clear();
        if (!row.HasCells) return;
        row.Mesh.SetVertices(_vertices);
        row.Mesh.SetUVs(0, _uvs);
        row.Mesh.SetColors(_colors);
        row.Mesh.SetTriangles(_triangles, 0);
        row.Mesh.RecalculateBounds();
    }

    private static bool IsSolid(TerrainType t) => t is TerrainType.OuterWall or TerrainType.WeakWall or TerrainType.Block;

    // 단단한 칸이고 8이웃 중 벽 아닌 칸(바닥·구렁)이 있다. 맵 밖·빈 칸 = 벽 취급(셰이더 IsWallType과 같게).
    private bool IsEdgeSolid(int x, int y)
    {
        if (!IsSolid(_grid.Get(x, y))) return false;
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (dx == 0 && dy == 0) continue;
            int nx = x + dx, ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= _grid.Width || ny >= _grid.Height) continue;
            if (!_grid.Get(nx, ny).IsWall()) return true;
        }
        return false;
    }

    // 단단한 칸 지형 스프라이트 uv 표 — 셰이더가 올린 자리의 칸 그림을 고른다(Pick과 같은 해시).
    private void BuildSolidTable()
    {
        int n = 0;
        TerrainType[] kinds = { TerrainType.OuterWall, TerrainType.WeakWall, TerrainType.Block };
        for (int k = 0; k < kinds.Length; k++)
        {
            MapTileSetSO.Entry entry = _tileSet.Find(kinds[k]);
            int first = n, count = 0;
            if (entry != null)
                foreach (Sprite sprite in entry.sprites)
                {
                    if (n >= MaxSolidRects)
                    {
                        Debug.LogWarning($"[MapChunkView] 단단한 칸 스프라이트가 {MaxSolidRects}장을 넘어 뒤는 뺍니다: {kinds[k]}");
                        break;
                    }
                    // 빈 칸은 안 그리던 Pick과 해시 순서를 맞추려 null도 자리를 잡는다(흰 칸 0 크기)
                    _solidRects[n++] = sprite != null ? UvOf(sprite) : Vector4.zero;
                    count++;
                }
            _solidRange[k] = new Vector4(first, count, 0f, 0f);
        }
        for (int i = n; i < MaxSolidRects; i++) _solidRects[i] = Vector4.zero;
    }

    private void FillBlock(MaterialPropertyBlock block)
    {
        block.SetTexture(MainTexId, _tileSet.Texture);
        block.SetTexture(MapCellsId, _cellTexture);
        block.SetVector(MapCellsRectId, new Vector4(_grid.Origin.x, _grid.Origin.y, _grid.Width, _grid.Height));
        block.SetFloat(WallShadeId, _tileSet.WallShade);
        // 블록은 맵이 바뀌어도 재사용 — 바닥 값은 늘 다시 넣는다(FloorAtlas.Build는 null을 안 준다)
        block.SetTexture(FloorArrayId, _atlas.Array);
        block.SetTexture(FloorInfoId, _atlas.Info);
        block.SetFloat(PixelsPerCellId, _atlas.TileSize);
        block.SetVectorArray(SolidRectsId, _solidRects);
        block.SetVectorArray(SolidRangeId, _solidRange);
    }

    private void Build(Chunk chunk, int cx, int cy)
    {
        chunk.Dirty = false;
        _vertices.Clear();
        _uvs.Clear();
        _colors.Clear();
        _triangles.Clear();

        int x0 = cx * ChunkSize, y0 = cy * ChunkSize;
        int x1 = Mathf.Min(x0 + ChunkSize, _grid.Width), y1 = Mathf.Min(y0 + ChunkSize, _grid.Height);

        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            TerrainType terrain = _grid.Get(x, y);
            Sprite sprite = _tileSet.Pick(terrain, x, y);
            if (sprite == null) continue;

            int start = _vertices.Count;
            float lx = x - x0, ly = y - y0;
            _vertices.Add(new Vector3(lx, ly));
            _vertices.Add(new Vector3(lx, ly + 1f));
            _vertices.Add(new Vector3(lx + 1f, ly + 1f));
            _vertices.Add(new Vector3(lx + 1f, ly));

            Vector4 uv = UvOf(sprite);
            _uvs.Add(new Vector2(uv.x, uv.y));
            _uvs.Add(new Vector2(uv.x, uv.w));
            _uvs.Add(new Vector2(uv.z, uv.w));
            _uvs.Add(new Vector2(uv.z, uv.y));

            // 바닥 그림자는 셰이더가 픽셀마다. 정점 그림자는 구렁만.
            bool shaded = terrain == TerrainType.Chasm;
            _colors.Add(Shade(shaded, x, y));
            _colors.Add(Shade(shaded, x, y + 1));
            _colors.Add(Shade(shaded, x + 1, y + 1));
            _colors.Add(Shade(shaded, x + 1, y));

            _triangles.Add(start);
            _triangles.Add(start + 1);
            _triangles.Add(start + 2);
            _triangles.Add(start);
            _triangles.Add(start + 2);
            _triangles.Add(start + 3);
        }

        chunk.Mesh.Clear();
        chunk.Mesh.SetVertices(_vertices);
        chunk.Mesh.SetUVs(0, _uvs);
        chunk.Mesh.SetColors(_colors);
        chunk.Mesh.SetTriangles(_triangles, 0);
        chunk.Mesh.RecalculateBounds();
    }

    // 모서리(칸 네 개가 만나는 점)에 벽이 닿으면 어둡게.
    private Color Shade(bool shaded, int cornerX, int cornerY)
    {
        if (!shaded) return Color.white;

        bool wall = _grid.IsWall(cornerX, cornerY) || _grid.IsWall(cornerX - 1, cornerY)
            || _grid.IsWall(cornerX, cornerY - 1) || _grid.IsWall(cornerX - 1, cornerY - 1);
        float v = wall ? _tileSet.WallShade : 1f;
        return new Color(v, v, v, 1f);
    }

    private Vector4 UvOf(Sprite sprite)
    {
        if (_uvRects.TryGetValue(sprite, out Vector4 uv)) return uv;

        // 옆 그림이 새지 않게 조금 안쪽.
        const float Inset = 0.02f;
        Rect r = sprite.rect;
        Texture t = sprite.texture;
        uv = new Vector4((r.xMin + Inset) / t.width, (r.yMin + Inset) / t.height, (r.xMax - Inset) / t.width, (r.yMax - Inset) / t.height);
        _uvRects[sprite] = uv;
        return uv;
    }
}
