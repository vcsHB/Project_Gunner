using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 주둔지 미니맵(2026-12-16) — 오른쪽 위. <b>격자 한 칸 = 1픽셀</b> 텍스처(<see cref="Texture"/>)를 점 필터로 키워 그린다.
/// 텍스처는 칸이 바뀔 때만 다시 칠한다(건물·블록 이벤트 → 더러움 표시 → LateUpdate). 카메라 사각형·기체·드론 점은 매 프레임(<see cref="MapOverlay"/>).
/// 누르거나 M → 전체 지도(<see cref="PanelBaseMap"/>). 전체 지도도 이 텍스처를 쓴다.
/// <see cref="GarrisonUILoader"/>가 주둔지에 들어올 때 만든다.
/// </summary>
public class HudMinimap : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private RawImage _image;
    [SerializeField] private RectTransform _overlayRoot;

    [Tooltip("한 칸 픽셀 수(미니맵 크기 = 격자 × 이 값).")]
    [SerializeField, Min(1)] private int _pixelsPerCell = 4;

    [Header("색")]
    [SerializeField] private Color _ground = new(0.12f, 0.13f, 0.15f, 1f);
    [SerializeField] private Color _reserved = new(0.2f, 0.21f, 0.25f, 1f);
    [SerializeField] private Color _production = new(0.85f, 0.6f, 0.25f, 1f);
    [SerializeField] private Color _logistics = new(0.55f, 0.56f, 0.6f, 1f);
    [SerializeField] private Color _facility = new(0.35f, 0.6f, 0.9f, 1f);
    [SerializeField] private Color _defense = new(0.85f, 0.35f, 0.3f, 1f);
    [SerializeField] private Color _core = new(1f, 0.82f, 0.3f, 1f);

    [Tooltip("다 캔 블록에 곱한다.")]
    [SerializeField, Range(0f, 1f)] private float _depletedDim = 0.35f;

    public static HudMinimap Current { get; private set; }

    /// <summary>한 칸 = 1픽셀(점 필터). 격자가 없으면 null.</summary>
    public Texture2D Texture => _texture;

    private Texture2D _texture;
    private Color32[] _pixels;
    private bool _dirty = true;
    private MapOverlay _overlay;

    private void Awake()
    {
        Current = this;
        BaseState.OnBuildingChangedEvent += MarkDirty;
        BaseState.OnBuildingRemovedEvent += MarkDirty;
        BaseState.OnNodeChangedEvent += MarkNodeDirty;
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        BaseState.OnBuildingChangedEvent -= MarkDirty;
        BaseState.OnBuildingRemovedEvent -= MarkDirty;
        BaseState.OnNodeChangedEvent -= MarkNodeDirty;
        if (_texture != null) Destroy(_texture);
    }

    private void MarkDirty(BuildingRecord _) => _dirty = true;
    private void MarkNodeDirty(int a, int b) => _dirty = true;

    private float _nextRefresh;

    private void Update()
    {
        Keyboard();

        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        if (grid == null) return;

        // 블록 손 채굴·공사 단계는 이벤트가 따로 없어 가끔 다시 칠한다.
        if (Time.unscaledTime >= _nextRefresh) { _nextRefresh = Time.unscaledTime + 1f; _dirty = true; }

        if (_texture == null || _texture.width != grid.Width || _texture.height != grid.Height) CreateTexture(grid);
        if (_dirty) Paint(grid);

        if (_image != null)
        {
            _image.texture = _texture;
            _image.rectTransform.sizeDelta = new Vector2(grid.Width, grid.Height) * _pixelsPerCell;
        }

        _overlay ??= new MapOverlay(_overlayRoot != null ? _overlayRoot : (RectTransform)transform);
        _overlay.Draw(grid, cell => cell * _pixelsPerCell, _pixelsPerCell);
    }

    private static void Keyboard()
    {
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null || !kb.mKey.wasPressedThisFrame) return;

        PanelBaseMap.Toggle();
    }

    public void OnPointerClick(PointerEventData eventData) => PanelBaseMap.Toggle();

    private void CreateTexture(BuildGrid grid)
    {
        if (_texture != null) Destroy(_texture);
        _texture = new Texture2D(grid.Width, grid.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "BaseMinimap" };
        _pixels = new Color32[grid.Width * grid.Height];
        _dirty = true;
    }

    private void Paint(BuildGrid grid)
    {
        _dirty = false;
        BaseState state = BaseState.Current;
        BaseBuilder builder = BaseBuilder.Current;
        ResourceFieldGenerator nodes = ResourceFieldGenerator.Base;

        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            int owner = grid[new Vector2Int(x, y)];
            _pixels[y * grid.Width + x] = ColorOf(owner, state, builder, nodes);
        }

        _texture.SetPixels32(_pixels);
        _texture.Apply(false);
    }

    private Color ColorOf(int owner, BaseState state, BaseBuilder builder, ResourceFieldGenerator nodes)
    {
        if (owner == BuildGrid.Empty) return _ground;
        if (owner == BuildGrid.Reserved) return _reserved;

        if (owner < 0)
        {
            int index = -owner - 1;
            if (nodes == null || !nodes.TryGetNode(index, out ResourceNode node) || node == null) return _reserved;
            Color c = node.Color;
            return node.IsDepleted ? Color.Lerp(_ground, c, _depletedDim) : c;
        }

        BuildingRecord record = state.Find(owner);
        BuildingDataSO data = record != null && builder != null ? builder.FindData(record.dataId) : null;
        if (data == null) return _reserved;

        Color color = data.Prefab != null && data.Prefab.GetComponent<CommanderCore>() != null
            ? _core
            : data.Category switch
            {
                BuildingCategoryType.Production => _production,
                BuildingCategoryType.Logistics => _logistics,
                BuildingCategoryType.Facility => _facility,
                BuildingCategoryType.Defense => _defense,
                _ => _logistics,
            };

        // 아직 안 지은 것 — 바닥과 반반.
        return record.IsOperational ? color : Color.Lerp(_ground, color, 0.45f);
    }
}

/// <summary>
/// 지도 위에 겹치는 것(2026-12-16) — 카메라가 보는 영역(돌아간 사각형), 기체 점, 드론 점. 미니맵·전체 지도가 같이 쓴다.
/// <c>toLocal</c> = 칸 좌표(실수) → 부모 안의 UI 좌표.
/// </summary>
public sealed class MapOverlay
{
    private readonly RectTransform _root;
    private readonly RectTransform _view;
    private readonly List<Image> _dots = new();

    public MapOverlay(RectTransform root)
    {
        _root = root;

        GameObject view = new("CameraView", typeof(RectTransform));
        _view = (RectTransform)view.transform;
        _view.SetParent(root, false);
        _view.pivot = new Vector2(0.5f, 0.5f);

        // 테두리 4줄.
        for (int i = 0; i < 4; i++)
        {
            GameObject edge = new("Edge", typeof(RectTransform), typeof(Image));
            RectTransform rt = (RectTransform)edge.transform;
            rt.SetParent(_view, false);
            Image image = edge.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = new Color(1f, 1f, 1f, 0.85f);

            bool horizontal = i < 2;
            rt.anchorMin = horizontal ? new Vector2(0f, i == 0 ? 0f : 1f) : new Vector2(i == 2 ? 0f : 1f, 0f);
            rt.anchorMax = horizontal ? new Vector2(1f, i == 0 ? 0f : 1f) : new Vector2(i == 2 ? 0f : 1f, 1f);
            rt.sizeDelta = horizontal ? new Vector2(0f, 1.5f) : new Vector2(1.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
        }
    }

    public RectTransform Root => _root;

    /// <summary>월드 → 칸 좌표(실수).</summary>
    public static Vector2 WorldToCell(BuildGrid grid, Vector2 world) => (world - grid.Origin) / grid.CellSize;

    public void Draw(BuildGrid grid, System.Func<Vector2, Vector2> toLocal, float pixelsPerCell)
    {
        DrawCamera(grid, toLocal);

        int used = 0;
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead) continue;
            Dot(used++, toLocal(WorldToCell(grid, mecha.transform.position)), Mathf.Max(4f, pixelsPerCell * 1.5f), new Color(0.4f, 1f, 0.5f, 1f));
        }

        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null)
        {
            IReadOnlyList<ConstructionDrone> drones = builder.Drones;
            for (int i = 0; i < drones.Count; i++)
                if (drones[i] != null)
                    Dot(used++, toLocal(WorldToCell(grid, drones[i].transform.position)), Mathf.Max(3f, pixelsPerCell * 0.8f), new Color(0.6f, 0.9f, 1f, 1f));
        }

        for (int i = used; i < _dots.Count; i++) _dots[i].enabled = false;
    }

    private void DrawCamera(BuildGrid grid, System.Func<Vector2, Vector2> toLocal)
    {
        Camera cam = Camera.main;
        if (cam == null) { _view.gameObject.SetActive(false); return; }

        Vector2 a = toLocal(WorldToCell(grid, cam.ViewportToWorldPoint(new Vector3(0f, 0f, 0f))));
        Vector2 b = toLocal(WorldToCell(grid, cam.ViewportToWorldPoint(new Vector3(1f, 0f, 0f))));
        Vector2 c = toLocal(WorldToCell(grid, cam.ViewportToWorldPoint(new Vector3(0f, 1f, 0f))));
        Vector2 d = toLocal(WorldToCell(grid, cam.ViewportToWorldPoint(new Vector3(1f, 1f, 0f))));

        _view.gameObject.SetActive(true);
        _view.anchorMin = _view.anchorMax = Vector2.zero;
        _view.anchoredPosition = (a + d) * 0.5f - LocalOffset();
        _view.sizeDelta = new Vector2((b - a).magnitude, (c - a).magnitude);
        _view.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
    }

    // toLocal은 부모의 왼쪽 아래 기준 — 앵커(0,0)에 맞춘다.
    private static Vector2 LocalOffset() => Vector2.zero;

    private void Dot(int index, Vector2 at, float size, Color color)
    {
        while (_dots.Count <= index)
        {
            GameObject dot = new("Dot", typeof(RectTransform), typeof(Image));
            RectTransform rt = (RectTransform)dot.transform;
            rt.SetParent(_root, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            Image image = dot.GetComponent<Image>();
            image.raycastTarget = false;
            _dots.Add(image);
        }

        Image d = _dots[index];
        d.enabled = true;
        d.color = color;
        d.rectTransform.anchoredPosition = at;
        d.rectTransform.sizeDelta = new Vector2(size, size);
    }
}
