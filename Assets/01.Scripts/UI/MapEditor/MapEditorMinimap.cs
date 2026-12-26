using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 맵 에디터 미니맵 — 맵 전체 그림(지형 색, 바닥은 바닥 색, 광석은 <see cref="MapEditorMarkers.OreColor"/> 점) + 표시 점(<see cref="MapEditorMarkers.ShapeOf"/> 색) + 카메라가 보는 틀.
/// 큰 맵은 줄여 그린다(한 변 최대 <see cref="_maxTexture"/>픽셀, 픽셀 하나 = 블록 왼쪽 아래 칸). 칸이 바뀐 범위만 다시 칠한다.
/// 누르거나 끌면 카메라가 그 자리로.
/// </summary>
public class MapEditorMinimap : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    [SerializeField] private MapEditorController _controller;
    [Tooltip("그림 칸 — 이 안에 맵 비율대로 맞춘다")]
    [SerializeField] private RectTransform _box;
    [SerializeField] private RawImage _image;
    [Tooltip("점 부모 — 그림의 자식, 꽉 채움")]
    [SerializeField] private RectTransform _dotRoot;
    [SerializeField] private RectTransform _viewFrame;
    [SerializeField] private int _maxTexture = 512;
    [SerializeField] private Color _empty = new(0f, 0f, 0f, 0f);
    [SerializeField] private Color _frameColor = new(1f, 1f, 1f, 0.9f);

    private Texture2D _texture;
    private Color32[] _pixels;
    private int _scale = 1, _texWidth, _texHeight;
    private int _docWidth = -1, _docHeight = -1;
    private bool _textureDirty, _dotsDirty = true;
    private MapDots _dots;
    private Image[] _frameEdges;

    public Texture2D Texture => _texture;
    public int Scale => _scale;

    private void Awake()
    {
        _dots = new MapDots(_dotRoot != null ? _dotRoot : (RectTransform)_image.transform);
        BuildFrame();
    }

    private void OnEnable()
    {
        if (_controller != null) _controller.OnCellsChangedEvent += HandleCellsChanged;
        _docWidth = -1;
    }

    private void OnDisable()
    {
        if (_controller != null) _controller.OnCellsChangedEvent -= HandleCellsChanged;
    }

    private void OnDestroy()
    {
        if (_texture != null) Destroy(_texture);
    }

    private void HandleCellsChanged(RectInt rect)
    {
        MapDocument doc = _controller.Document;
        if (doc == null) return;
        if (doc.Width != _docWidth || doc.Height != _docHeight) { _docWidth = -1; return; } // LateUpdate가 통째로
        Paint(doc, rect);
        _dotsDirty = true;
    }

    private void LateUpdate()
    {
        MapDocument doc = _controller != null ? _controller.Document : null;
        if (doc == null || _image == null) return;

        if (doc.Width != _docWidth || doc.Height != _docHeight) Rebuild(doc);
        if (_textureDirty)
        {
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
            _textureDirty = false;
        }
        if (_dotsDirty) DrawDots(doc);
        DrawFrame(doc);
    }

    private void Rebuild(MapDocument doc)
    {
        _docWidth = doc.Width;
        _docHeight = doc.Height;
        _scale = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(doc.Width, doc.Height) / (float)Mathf.Max(16, _maxTexture)));
        _texWidth = (doc.Width + _scale - 1) / _scale;
        _texHeight = (doc.Height + _scale - 1) / _scale;

        if (_texture != null) Destroy(_texture);
        _texture = new Texture2D(_texWidth, _texHeight, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "MapEditorMinimap",
        };
        _pixels = new Color32[_texWidth * _texHeight];
        _image.texture = _texture;
        Fit(doc);
        Paint(doc, new RectInt(0, 0, doc.Width, doc.Height));
        _dotsDirty = true;
    }

    /// <summary>그림 칸 안에 맵 비율대로.</summary>
    private void Fit(MapDocument doc)
    {
        RectTransform rt = _image.rectTransform;
        Vector2 box = _box != null ? _box.rect.size : rt.rect.size;
        float k = Mathf.Min(box.x / doc.Width, box.y / doc.Height);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(doc.Width * k, doc.Height * k);
    }

    private void Paint(MapDocument doc, RectInt rect)
    {
        MapTileSetSO tiles = _controller.View != null ? _controller.View.TileSet : null;
        FloorDatabaseSO floors = FloorDatabaseSO.Instance;

        int px0 = Mathf.Max(0, rect.xMin) / _scale, py0 = Mathf.Max(0, rect.yMin) / _scale;
        int px1 = Mathf.Min(_texWidth - 1, (Mathf.Min(doc.Width, rect.xMax) - 1) / _scale);
        int py1 = Mathf.Min(_texHeight - 1, (Mathf.Min(doc.Height, rect.yMax) - 1) / _scale);

        for (int py = py0; py <= py1; py++)
        for (int px = px0; px <= px1; px++)
        {
            var cell = new Vector2Int(px * _scale, py * _scale);
            _pixels[py * _texWidth + px] = CellColor(doc, cell, tiles, floors);
        }

        int ox0 = px0 * _scale, oy0 = py0 * _scale, ox1 = (px1 + 1) * _scale, oy1 = (py1 + 1) * _scale;
        doc.ForEachOre((c, ore) =>
        {
            if (c.x < ox0 || c.y < oy0 || c.x >= ox1 || c.y >= oy1) return;
            _pixels[c.y / _scale * _texWidth + c.x / _scale] = MapEditorMarkers.OreColor(ore);
        });
        _textureDirty = true;
    }

    private Color32 CellColor(MapDocument doc, Vector2Int cell, MapTileSetSO tiles, FloorDatabaseSO floors)
    {
        TerrainType terrain = doc.TerrainAt(cell);
        if (terrain == TerrainType.Empty) return _empty;
        if (terrain == TerrainType.Floor && floors != null)
        {
            FloorDefSO floor = floors.Find(doc.FloorAt(cell));
            if (floor != null) return floor.MapColor;
        }
        MapTileSetSO.Entry e = tiles != null ? tiles.Find(terrain) : null;
        return e != null ? e.mapColor : Color.gray;
    }

    private void DrawDots(MapDocument doc)
    {
        _dotsDirty = false;
        RectTransform rt = _image.rectTransform;
        float k = rt.rect.width / doc.Width;
        float size = Mathf.Max(5f, k * 1.5f);
        _dots.Begin();
        doc.ForEachMarker((c, m) =>
        {
            Vector2 at = new Vector2(c.x + 0.5f, c.y + 0.5f) * k;
            if (m.Kind == MapMarkerType.Enemy && m.Boss) _dots.Add(at, size + 4f, new Color(0.85f, 0.25f, 1f));
            MapEditorMarkers.ShapeOf(m, out _, out _, out Color color);
            _dots.Add(at, size, color);
        });
        _dots.End();
    }

    #region 카메라 틀

    private void BuildFrame()
    {
        if (_viewFrame == null) return;
        _frameEdges = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            var go = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_viewFrame, false);
            Image img = go.GetComponent<Image>();
            img.color = _frameColor;
            img.raycastTarget = false;
            // 0 아래 1 위 2 왼 3 오른
            rt.anchorMin = i switch { 1 => new Vector2(0, 1), 3 => new Vector2(1, 0), _ => Vector2.zero };
            rt.anchorMax = i switch { 0 => new Vector2(1, 0), 2 => new Vector2(0, 1), _ => Vector2.one };
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = i < 2 ? new Vector2(0, 2) : new Vector2(2, 0);
            rt.anchoredPosition = Vector2.zero;
            _frameEdges[i] = img;
        }
    }

    private void DrawFrame(MapDocument doc)
    {
        if (_viewFrame == null || _controller.EditorCamera == null) return;
        Camera cam = _controller.EditorCamera.Camera;
        RectTransform rt = _image.rectTransform;
        float k = rt.rect.width / doc.Width;

        Vector2 center = cam.transform.position;
        Vector2 half = new(cam.orthographicSize * cam.aspect, cam.orthographicSize);
        Vector2 min = Vector2.Max(center - half, Vector2.zero);
        Vector2 max = Vector2.Min(center + half, new Vector2(doc.Width, doc.Height));
        bool visible = max.x > min.x && max.y > min.y;
        _viewFrame.gameObject.SetActive(visible);
        if (!visible) return;

        _viewFrame.SetParent(rt, false);
        _viewFrame.anchorMin = _viewFrame.anchorMax = Vector2.zero;
        _viewFrame.pivot = Vector2.zero;
        _viewFrame.anchoredPosition = min * k;
        _viewFrame.sizeDelta = (max - min) * k;
    }

    #endregion

    #region 클릭

    public void OnPointerDown(PointerEventData e) => MoveCamera(e);
    public void OnDrag(PointerEventData e) => MoveCamera(e);

    private void MoveCamera(PointerEventData e)
    {
        MapDocument doc = _controller != null ? _controller.Document : null;
        if (doc == null || _controller.EditorCamera == null || e.button != PointerEventData.InputButton.Left) return;
        RectTransform rt = _image.rectTransform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out Vector2 local)) return;
        Vector2 uv = Rect.PointToNormalized(rt.rect, local);
        _controller.EditorCamera.CenterOn(new Vector2(uv.x * doc.Width, uv.y * doc.Height));
    }

    #endregion
}
