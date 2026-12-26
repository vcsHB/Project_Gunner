using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 에디터 선 그림 — 격자(켜고 끄기)·맵 테두리·커서 칸·선/사각형 미리보기. 선 메시(<see cref="MeshTopology.Lines"/>) 두 개, 정점 색.
/// 격자: 칸 선은 가까이 볼 때만(<see cref="_cellGridMaxSize"/>), 청크(16칸) 선은 늘. 테두리는 격자를 꺼도 보인다.
/// </summary>
public class MapEditorOverlay : MonoBehaviour
{
    [SerializeField] private MapEditorController _controller;
    [Tooltip("Default는 배경(Background) 뒤라 안 보인다")]
    [SerializeField] private string _sortingLayer = "Effect_Front";
    [SerializeField] private int _sortingOrder = 100;
    [Tooltip("카메라 크기가 이보다 크면 칸 선은 감춘다(겹쳐 회색 판이 된다)")]
    [SerializeField] private float _cellGridMaxSize = 40f;
    [SerializeField] private Color _cellLine = new(1f, 1f, 1f, 0.08f);
    [SerializeField] private Color _chunkLine = new(1f, 1f, 1f, 0.22f);
    [SerializeField] private Color _border = new(1f, 0.82f, 0.3f, 0.9f);
    [SerializeField] private Color _cursor = new(1f, 1f, 1f, 0.9f);
    [SerializeField] private Color _issueError = new(1f, 0.25f, 0.2f, 1f);
    [SerializeField] private Color _issueWarning = new(1f, 0.85f, 0.2f, 0.9f);

    // 검사 칸 표시 상한 — 넘으면 앞에서부터만.
    private const int MaxIssueMarks = 256;

    private Mesh _gridMesh, _cursorMesh;
    private MeshRenderer _gridRenderer;
    private Material _material;
    private int _gridWidth = -1, _gridHeight = -1;
    private bool _gridHasCells;

    private readonly List<Vector3> _verts = new();
    private readonly List<Color> _colors = new();
    private readonly List<int> _indices = new();

    private void Awake()
    {
        _material = new Material(Shader.Find("Sprites/Default")) { name = "MapEditorLines" };
        _gridMesh = new Mesh { name = "MapEditorGrid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        _cursorMesh = new Mesh { name = "MapEditorCursor" };
        _gridRenderer = MakeChild("Grid", _gridMesh, _sortingOrder);
        MakeChild("Cursor", _cursorMesh, _sortingOrder + 1);
    }

    private void OnDestroy()
    {
        Destroy(_gridMesh);
        Destroy(_cursorMesh);
        Destroy(_material);
    }

    private MeshRenderer MakeChild(string name, Mesh mesh, int order)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _material;
        r.sortingLayerName = _sortingLayer;
        r.sortingOrder = order;
        return r;
    }

    private Camera _camera;

    /// <summary>격자 칸 선 켜기(줌)를 볼 카메라 — 에디터 카메라. 없으면 Camera.main.</summary>
    public void SetCamera(Camera cam) => _camera = cam;

    private void LateUpdate()
    {
        MapDocument doc = _controller != null ? _controller.Document : null;
        Camera cam = _camera != null ? _camera : Camera.main;
        if (doc == null || cam == null) return;

        bool cells = cam.orthographicSize <= _cellGridMaxSize;
        if (doc.Width != _gridWidth || doc.Height != _gridHeight || cells != _gridHasCells) BuildGrid(doc.Width, doc.Height, cells);
        _gridRenderer.enabled = true;
        BuildCursor(doc);
    }

    private void BuildGrid(int w, int h, bool cells)
    {
        _gridWidth = w;
        _gridHeight = h;
        _gridHasCells = cells;
        Begin();
        bool grid = _controller.ShowGrid;
        if (grid)
        {
            int step = cells ? 1 : MapChunkView.ChunkSize;
            for (int x = step; x < w; x += step) AddLine(new Vector2(x, 0), new Vector2(x, h), x % MapChunkView.ChunkSize == 0 ? _chunkLine : _cellLine);
            for (int y = step; y < h; y += step) AddLine(new Vector2(0, y), new Vector2(w, y), y % MapChunkView.ChunkSize == 0 ? _chunkLine : _cellLine);
        }
        AddBox(new Vector2(0, 0), new Vector2(w, h), _border);
        End(_gridMesh);
    }

    /// <summary>격자 켜고 끄기 뒤 다시 만들게.</summary>
    public void MarkGridDirty() => _gridWidth = -1;

    private void BuildCursor(MapDocument doc)
    {
        Begin();
        AddIssues();
        if (_controller.HasCursor)
        {
            Vector2Int c = _controller.CursorCell;
            if (_controller.DragStart is Vector2Int start)
            {
                if (_controller.Tool == MapToolType.Line)
                    AddLine(start + new Vector2(0.5f, 0.5f), c + new Vector2(0.5f, 0.5f), _cursor);
                else
                    AddBox(Vector2.Min(start, c), Vector2.Max(start, c) + Vector2.one, _cursor);
            }

            int size = _controller.UsesBrushSize ? _controller.BrushSize : 1;
            int lo = (size - 1) / 2, hi = size / 2;
            AddBox(new Vector2(c.x - lo, c.y - lo), new Vector2(c.x + hi + 1, c.y + hi + 1), _cursor);
        }
        End(_cursorMesh);
    }

    // 검사 칸 — 칸 둘레 두 겹(오류 빨강·경고 노랑). 줌을 빼도 보이게 바깥 겹은 3칸.
    private void AddIssues()
    {
        IReadOnlyList<MapIssue> issues = _controller.Issues;
        int drawn = 0;
        for (int i = 0; i < issues.Count && drawn < MaxIssueMarks; i++)
        {
            MapIssue issue = issues[i];
            if (!issue.HasCell) continue;

            Color color = issue.Error ? _issueError : _issueWarning;
            Vector2 c = issue.Cell;
            AddBox(c, c + Vector2.one, color);
            AddBox(c - Vector2.one, c + new Vector2(2f, 2f), color);
            drawn++;
        }
    }

    private void Begin()
    {
        _verts.Clear();
        _colors.Clear();
        _indices.Clear();
    }

    private void End(Mesh mesh)
    {
        mesh.Clear();
        mesh.SetVertices(_verts);
        mesh.SetColors(_colors);
        mesh.SetIndices(_indices, MeshTopology.Lines, 0);
        mesh.RecalculateBounds();
    }

    private void AddLine(Vector2 a, Vector2 b, Color color)
    {
        _indices.Add(_verts.Count);
        _verts.Add(a);
        _colors.Add(color);
        _indices.Add(_verts.Count);
        _verts.Add(b);
        _colors.Add(color);
    }

    private void AddBox(Vector2 min, Vector2 max, Color color)
    {
        AddLine(new Vector2(min.x, min.y), new Vector2(max.x, min.y), color);
        AddLine(new Vector2(max.x, min.y), new Vector2(max.x, max.y), color);
        AddLine(new Vector2(max.x, max.y), new Vector2(min.x, max.y), color);
        AddLine(new Vector2(min.x, max.y), new Vector2(min.x, min.y), color);
    }
}
