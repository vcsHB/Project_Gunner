using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 주둔지 전체 지도. 미니맵을 누르거나 M. 같은 틀(<see cref="UIWindowFrame"/>), ESC로 닫힌다.
///
/// | 조작 | |
/// |---|---|
/// | 휠 | 확대·축소(한 칸 4~32픽셀), 커서 자리를 기준으로 |
/// | 끌기 | 이동 |
/// | 클릭 | 카메라를 그 지점으로(<see cref="CameraFollowEffector.CenterBuildView"/>) + 닫기 |
/// | 휠클릭 | 그 지점에 핑(<see cref="PopupMapPing"/>) |
///
/// 표현 — 한 칸이 <see cref="_worldThreshold"/>픽셀 미만이면 미니맵 텍스처(칸 그림), 이상이면 <b>지도 카메라</b>가 그 영역을 RenderTexture로 그린 실제 화면.
/// 지도 카메라는 실제 화면일 때만 켠다. 겹치는 것(카메라 사각형·점)은 <see cref="MapOverlay"/>.
/// </summary>
public class PanelBaseMap : UIPanelBase, IScrollHandler, IDragHandler, IBeginDragHandler, IPointerClickHandler
{
    [SerializeField] private UIWindowFrame _frame;
    [SerializeField] private RectTransform _viewport;
    [SerializeField] private RawImage _cells;
    [SerializeField] private RawImage _world;
    [SerializeField] private RectTransform _overlayRoot;

    [SerializeField, Min(1f)] private float _minPixelsPerCell = 4f;
    [SerializeField, Min(1f)] private float _maxPixelsPerCell = 32f;

    [Tooltip("한 칸이 이 픽셀 이상이면 실제 화면(RenderTexture)으로.")]
    [SerializeField, Min(1f)] private float _worldThreshold = 16f;

    [SerializeField, Min(1.01f)] private float _zoomStep = 1.25f;

    private float _ppc = 8f;
    private Vector2 _center; // 뷰포트 가운데의 칸 좌표
    private MapOverlay _overlay;
    private Camera _mapCamera;
    private RenderTexture _rt;

    /// <summary>열려 있으면 닫고, 아니면 연다(미니맵·M).</summary>
    public static void Toggle()
    {
        GarrisonUILoader loader = GarrisonUILoader.Current;
        if (loader == null) return;

        PanelBaseMap panel = loader.Get<PanelBaseMap>();
        if (panel != null) panel.Toggle_();
    }

    private void Toggle_()
    {
        if (IsShown) Hide();
        else Show();
    }

    protected override void OnShow()
    {
        if (_frame != null) _frame.Title = Localization.Get("ui.map.title", "기지 지도");

        BuildGrid grid = Grid;
        if (grid == null) return;

        // 처음 = 기지 전체가 들어오게, 가운데 = 지금 카메라.
        Vector2 size = _viewport.rect.size;
        // 칸 그림으로 연다 — 기지가 작아 다 들어오는 배율이 실제 화면 문턱을 넘으면 문턱 아래로.
        _ppc = Mathf.Clamp(Mathf.Min(size.x / grid.Width, size.y / grid.Height, _worldThreshold * 0.75f), _minPixelsPerCell, _maxPixelsPerCell);
        _center = Camera.main != null ? MapOverlay.WorldToCell(grid, Camera.main.transform.position) : new Vector2(grid.Width, grid.Height) * 0.5f;
        Clamp(grid);
    }

    protected override void OnHide() => SetWorldMode(false);

    private void OnDestroy()
    {
        if (_mapCamera != null) Destroy(_mapCamera.gameObject);
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
    }

    private static BuildGrid Grid => BaseGrid.Current != null ? BaseGrid.Current.Grid : null;

    private void LateUpdate()
    {
        if (!IsShown) return;

        BuildGrid grid = Grid;
        if (grid == null || _viewport == null) return;

        Vector2 size = _viewport.rect.size;
        bool world = _ppc >= _worldThreshold;
        SetWorldMode(world);

        if (_cells != null)
        {
            _cells.texture = HudMinimap.Current != null ? HudMinimap.Current.Texture : null;
            _cells.enabled = !world;
            RectTransform rt = _cells.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.sizeDelta = new Vector2(grid.Width, grid.Height) * _ppc;
            rt.anchoredPosition = size * 0.5f - _center * _ppc;
        }

        if (world) RenderWorld(grid, size);

        _overlay ??= new MapOverlay(_overlayRoot != null ? _overlayRoot : _viewport);
        _overlay.Draw(grid, cell => (cell - _center) * _ppc + size * 0.5f, _ppc);
    }

    #region 실제 화면

    private void SetWorldMode(bool on)
    {
        if (_world != null) _world.enabled = on;
        if (_mapCamera != null) _mapCamera.enabled = on;
    }

    private void RenderWorld(BuildGrid grid, Vector2 size)
    {
        int w = Mathf.Max(16, Mathf.RoundToInt(size.x));
        int h = Mathf.Max(16, Mathf.RoundToInt(size.y));

        if (_rt == null || _rt.width != w || _rt.height != h)
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            _rt = new RenderTexture(w, h, 16) { name = "BaseMapRT" };
        }

        if (_mapCamera == null)
        {
            Camera main = Camera.main;
            GameObject go = new("MapCamera");
            _mapCamera = go.AddComponent<Camera>();
            if (main != null) _mapCamera.CopyFrom(main);
            _mapCamera.orthographic = true;
            _mapCamera.enabled = true;
        }

        Camera mainCam = Camera.main;
        float z = mainCam != null ? mainCam.transform.position.z : -10f;
        Vector2 world = grid.Origin + _center * grid.CellSize;

        _mapCamera.targetTexture = _rt;
        _mapCamera.orthographicSize = size.y / _ppc * grid.CellSize * 0.5f;
        _mapCamera.transform.SetPositionAndRotation(new Vector3(world.x, world.y, z), Quaternion.identity);

        if (_world != null)
        {
            _world.texture = _rt;
            RectTransform rt = _world.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }

    #endregion

    #region 조작

    private bool TryLocal(PointerEventData e, out Vector2 local)
    {
        local = default;
        if (_viewport == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, e.position, e.pressEventCamera, out Vector2 p)) return false;
        if (!_viewport.rect.Contains(p)) return false;

        local = p - _viewport.rect.min; // 왼쪽 아래 기준
        return true;
    }

    private Vector2 LocalToCell(Vector2 local) => (local - _viewport.rect.size * 0.5f) / _ppc + _center;

    /// <summary>확인용 — 뷰포트 UI 좌표(왼쪽 아래 기준) → 월드.</summary>
    public Vector2 LocalToWorld(Vector2 local)
    {
        BuildGrid grid = Grid;
        return grid != null ? grid.Origin + LocalToCell(local) * grid.CellSize : Vector2.zero;
    }

    public void OnScroll(PointerEventData e)
    {
        BuildGrid grid = Grid;
        if (grid == null || !TryLocal(e, out Vector2 local)) return;

        Vector2 before = LocalToCell(local);
        float factor = e.scrollDelta.y > 0f ? _zoomStep : 1f / _zoomStep;
        _ppc = Mathf.Clamp(_ppc * factor, _minPixelsPerCell, _maxPixelsPerCell);

        // 커서 아래 칸이 그대로 있게.
        _center += before - LocalToCell(local);
        Clamp(grid);
    }

    public void OnBeginDrag(PointerEventData e) { } // 끌기가 시작되면 유니티가 클릭을 보내지 않는다

    public void OnDrag(PointerEventData e)
    {
        BuildGrid grid = Grid;
        if (grid == null) return;

        _center -= e.delta / Mathf.Max(0.01f, CanvasScale()) / _ppc;
        Clamp(grid);
    }

    public void OnPointerClick(PointerEventData e)
    {
        BuildGrid grid = Grid;
        if (grid == null || !TryLocal(e, out Vector2 local)) return;

        Vector2 world = grid.Origin + LocalToCell(local) * grid.CellSize;
        if (e.button == PointerEventData.InputButton.Middle) { PopupMapPing.Open(world); return; } // 핑(U-4) — 지도는 둔다

        CameraFollowEffector camera = FindAnyObjectByType<CameraFollowEffector>();
        if (camera != null) camera.CenterBuildView(world);
        Hide();
    }

    private float CanvasScale()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        return canvas != null ? canvas.scaleFactor : 1f;
    }

    private void Clamp(BuildGrid grid)
    {
        _center.x = Mathf.Clamp(_center.x, 0f, grid.Width);
        _center.y = Mathf.Clamp(_center.y, 0f, grid.Height);
    }

    #endregion
}
