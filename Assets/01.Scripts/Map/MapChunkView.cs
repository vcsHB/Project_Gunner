using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 지형 그림. 16×16칸마다 메시 하나 — 칸마다 오브젝트를 두지 않는다. 카메라 둘레의 청크만 켜고, 메시는 처음 켤 때 만든다.
/// 칸이 바뀌면 그 청크(와 그림자가 걸치는 옆 청크)만 다시 만든다.
/// 충돌체는 없다 — 막기는 전부 <see cref="MapGrid"/>가 한다.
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

    private MapGrid _grid;
    private Chunk[] _chunks;
    private int _columns;
    private int _rows;
    private MaterialPropertyBlock _block;

    public MapTileSetSO TileSet => _tileSet;
    public int ChunkCount => _chunks != null ? _chunks.Length : 0;
    public int ActiveCount { get; private set; }

    public void Bind(MapGrid grid)
    {
        Clear();
        _grid = grid;
        if (_grid == null || _tileSet == null) return;

        _columns = (_grid.Width + ChunkSize - 1) / ChunkSize;
        _rows = (_grid.Height + ChunkSize - 1) / ChunkSize;
        _chunks = new Chunk[_columns * _rows];
        _grid.OnCellChangedEvent += HandleCellChanged;
        Refresh();
    }

    private void OnDestroy() => Clear();

    private void Clear()
    {
        if (_grid != null) _grid.OnCellChangedEvent -= HandleCellChanged;
        if (_chunks != null)
            foreach (Chunk chunk in _chunks)
            {
                if (chunk == null) continue;
                Destroy(chunk.Mesh);
                Destroy(chunk.Root);
            }

        _chunks = null;
        _grid = null;
        ActiveCount = 0;
    }

    private void HandleCellChanged(Vector2Int cell, TerrainType before, TerrainType after)
    {
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = cell.x + dx, y = cell.y + dy;
            if (!_grid.Contains(new Vector2Int(x, y))) continue;

            Chunk chunk = _chunks[y / ChunkSize * _columns + x / ChunkSize];
            if (chunk != null) chunk.Dirty = true;
        }
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        Camera cam = Camera.main;
        if (_chunks == null || cam == null) return;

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
        _block.SetTexture("_MainTex", _tileSet.Texture);
        view.SetPropertyBlock(_block);

        return new Chunk { Root = go, Mesh = mesh };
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

            bool shaded = !terrain.IsWall();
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
    private Color32 Shade(bool shaded, int cornerX, int cornerY)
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
