using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 필드 미니맵 — 오른쪽 위, 기체 둘레만. <b>한 칸 = 1픽셀</b> 텍스처(<see cref="Texture"/>)를 전체 지도(<see cref="PanelFieldMap"/>)와 같이 쓴다. 누르거나 M → 전체 지도.
///
/// <b>안개</b> — 기체에서 <see cref="_revealRadius"/> 안에 들어온 칸을 밝힌다. 지역 맵이면 밝힌 칸을 지역 탐사 기록(<see cref="RegionRecord"/>, 기지 저장)에 같이 적는다 —
/// 판이 다시 시작돼도, 다음 출격에도 밝힌 채다. 행성 지도의 탐사도·미리보기가 이것. 지역이 없는 맵(시험 맵)은 이 판에만.
/// 적은 지금 가까이 있는 것만, 광석은 밝힌 칸만, 탈출 지점은 늘 보인다.
/// <see cref="GarrisonUILoader"/>가 필드에 들어올 때 만든다.
/// </summary>
public class HudFieldMinimap : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private RawImage _image;
    [SerializeField] private RectTransform _overlayRoot;

    [Tooltip("보이는 칸 수(가로·세로).")]
    [SerializeField] private Vector2Int _window = new(50, 36);

    [Tooltip("밝히는 반경(칸).")]
    [SerializeField, Min(1)] private int _revealRadius = 20;

    [Header("색")]
    [SerializeField] private Color _hidden = new(0.02f, 0.02f, 0.03f, 1f);
    [SerializeField] private Color _mecha = new(0.4f, 1f, 0.5f, 1f);
    [SerializeField] private Color _enemy = new(1f, 0.3f, 0.25f, 1f);
    [SerializeField] private Color _exit = new(0.4f, 0.85f, 1f, 1f);

    public static HudFieldMinimap Current { get; private set; }

    /// <summary>한 칸 = 1픽셀(점 필터). 맵이 없으면 null.</summary>
    public Texture2D Texture { get; private set; }

    private MapGrid _grid;
    private bool[] _seen;
    private bool[] _scanned;   // 이 판에 반경 안에 들어온 칸 — 다시 훑지 않게(그리기 전용). 의뢰용 판 탐사는 FieldRunScan
    private RegionRecord _record;
    private byte[] _terrain;
    private Color32[] _pixels;
    private bool _dirty;
    private Vector2Int _lastCell;
    private MapDots _dots;
    private Vector2 _windowMin, _windowScale; // 지난번 그린 창 — 휠클릭 자리 계산

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        if (_grid != null) _grid.OnCellChangedEvent -= HandleCellChanged;
        if (Texture != null) Destroy(Texture);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.mKey.wasPressedThisFrame && !UITyping.IsTyping) ToggleMap();

        MapGrid grid = MapGrid.Current;
        if (grid == null) return;
        if (_grid != grid) Bind(grid);

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha != null) Reveal(_grid.WorldToCell(mecha.transform.position));

        if (_dirty)
        {
            _dirty = false;
            Texture.SetPixels32(_pixels);
            Texture.Apply(false);
        }

        DrawWindow(mecha);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Middle) { ToggleMap(); return; }

        // 휠클릭 = 그 자리에 핑(U-4).
        if (_grid == null || _overlayRoot == null
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRoot, eventData.position, eventData.pressEventCamera, out Vector2 p)) return;
        if (TryLocalToWorld(p - _overlayRoot.rect.min, out Vector2 world)) PopupMapPing.Open(world); // 땅 밖은 Open이 거른다
    }

    /// <summary>미니맵 UI 좌표(겹그림 뿌리 왼쪽 아래 기준) → 월드. 지난 프레임에 그린 창 기준 — 아직 안 그렸으면 false.</summary>
    public bool TryLocalToWorld(Vector2 local, out Vector2 world)
    {
        world = Vector2.zero;
        if (_grid == null || _windowScale.x <= 0f || _windowScale.y <= 0f) return false;
        world = _grid.Origin + _windowMin + new Vector2(local.x / _windowScale.x, local.y / _windowScale.y);
        return true;
    }

    /// <summary>전체 지도 쪽 — 칸 좌표 → 월드.</summary>
    public Vector2 CellToWorld(Vector2 cell) => _grid != null ? _grid.Origin + cell : cell;

    private static void ToggleMap()
    {
        if (GarrisonUILoader.Current == null) return;

        PanelFieldMap panel = GarrisonUILoader.Current.Get<PanelFieldMap>();
        if (panel != null) panel.Toggle();
    }

    #region 안개

    /// <summary>전부 밝힌다(치트).</summary>
    public void RevealAll()
    {
        if (_grid == null) return;

        for (int i = 0; i < _seen.Length; i++) { Mark(i); _scanned[i] = true; }
        PaintAll();
    }

    public bool IsSeen(Vector2Int cell) => _grid != null && _grid.Contains(cell) && _seen[cell.y * _grid.Width + cell.x];

    private void Bind(MapGrid grid)
    {
        if (_grid != null) _grid.OnCellChangedEvent -= HandleCellChanged;
        _grid = grid;
        _grid.OnCellChangedEvent += HandleCellChanged;

        if (Texture != null) Destroy(Texture);
        Texture = new Texture2D(grid.Width, grid.Height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "FieldMinimap",
        };

        _pixels = new Color32[grid.Width * grid.Height];
        _seen = new bool[_pixels.Length];
        _scanned = new bool[_pixels.Length];

        FieldMap field = FieldMap.Current;
        _record = null;
        _terrain = null;
        if (field != null && field.Region != null && field.Data != null && field.Data.Width == grid.Width && field.Data.Height == grid.Height)
        {
            _terrain = field.Data.Terrain;
            _record = BaseState.Current.Regions.Prepare(field.Region.Id, field.Data);
            for (int i = 0; i < _seen.Length; i++) _seen[i] = _record.IsSeen(i);
        }

        _lastCell = new Vector2Int(int.MinValue, 0);
        PaintAll();
    }

    private void Reveal(Vector2Int center)
    {
        if (center == _lastCell) return;
        _lastCell = center;

        int r = _revealRadius;
        for (int y = Mathf.Max(0, center.y - r); y <= Mathf.Min(_grid.Height - 1, center.y + r); y++)
        for (int x = Mathf.Max(0, center.x - r); x <= Mathf.Min(_grid.Width - 1, center.x + r); x++)
        {
            int i = y * _grid.Width + x;
            int dx = x - center.x;
            int dy = y - center.y;
            if (_scanned[i] || dx * dx + dy * dy > r * r) continue;

            _scanned[i] = true;
            if (_seen[i]) continue;

            Mark(i);
            Paint(x, y);
        }
    }

    private void Mark(int i)
    {
        _seen[i] = true;
        _record?.Mark(i, _terrain[i] != (byte)TerrainType.Empty);
    }

    private void HandleCellChanged(Vector2Int cell, TerrainType before, TerrainType after) => Paint(cell.x, cell.y);

    private void PaintAll()
    {
        for (int y = 0; y < _grid.Height; y++)
        for (int x = 0; x < _grid.Width; x++)
            Paint(x, y);
    }

    private void Paint(int x, int y)
    {
        int i = y * _grid.Width + x;
        MapTileSetSO.Entry entry = _seen[i] && FieldMap.Current != null && FieldMap.Current.TileSet != null
            ? FieldMap.Current.TileSet.Find(_grid.Get(x, y))
            : null;

        _pixels[i] = entry != null ? entry.mapColor : _hidden;
        _dirty = true;
    }

    #endregion

    private void DrawWindow(Player mecha)
    {
        if (_image == null || _overlayRoot == null) return;

        // 맵 끝에서는 창이 멈추고 점이 움직인다.
        Vector2 center = CellOf(mecha != null ? (Vector2)mecha.transform.position : FieldMap.Current.SpawnPosition);
        Vector2 window = new(Mathf.Min(_window.x, _grid.Width), Mathf.Min(_window.y, _grid.Height));
        Vector2 min = new(
            Mathf.Clamp(center.x - window.x * 0.5f, 0f, _grid.Width - window.x),
            Mathf.Clamp(center.y - window.y * 0.5f, 0f, _grid.Height - window.y));

        _image.texture = Texture;
        _image.uvRect = new Rect(min.x / _grid.Width, min.y / _grid.Height, window.x / _grid.Width, window.y / _grid.Height);

        Vector2 size = _overlayRoot.rect.size;
        Vector2 scale = new(size.x / window.x, size.y / window.y);
        _windowMin = min;
        _windowScale = scale;

        _dots ??= new MapDots(_overlayRoot);
        DrawMarks(_dots, cell => Vector2.Scale(cell - min, scale), scale.x);
    }

    /// <summary>광석·탈출 지점·적·기체. 전체 지도도 이것을 쓴다. <paramref name="toLocal"/> = 칸 좌표(실수) → 부모의 왼쪽 아래 기준 UI 좌표.</summary>
    public void DrawMarks(MapDots dots, Func<Vector2, Vector2> toLocal, float pixelsPerCell)
    {
        dots.Begin();
        if (_grid == null) { dots.End(); return; }

        ResourceFieldGenerator ores = ResourceFieldGenerator.Field;
        if (ores != null)
        {
            for (int i = 0; i < ores.Nodes.Count; i++)
            {
                ResourceNode node = ores.Nodes[i];
                if (node == null || node.IsDepleted || !IsSeen(_grid.WorldToCell(node.transform.position))) continue;
                dots.Add(toLocal(CellOf(node.transform.position)), Mathf.Max(4f, pixelsPerCell * 1.5f), node.Color);
            }
        }

        for (int i = 0; i < ExtractionZone.All.Count; i++)
            dots.Add(toLocal(CellOf(ExtractionZone.All[i].transform.position)), Mathf.Max(8f, pixelsPerCell * 3f),
                ExtractionZone.All[i].IsOpen ? _exit : new Color(0.45f, 0.45f, 0.48f, 0.6f)); // 닫힌 탈출구 = 회색

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha != null)
        {
            Vector2 at = mecha.transform.position;
            for (int i = 0; i < TargetBase.Active.Count; i++)
            {
                TargetBase target = TargetBase.Active[i];
                if (target == null || target.Owner == null || target.Faction != FactionType.Enemy || !target.IsTargetable) continue;
                if ((target.AimPosition - at).sqrMagnitude > _revealRadius * _revealRadius) continue;
                dots.Add(toLocal(CellOf(target.AimPosition)), Mathf.Max(4f, pixelsPerCell * 1.2f), _enemy);
            }

            dots.Add(toLocal(CellOf(at)), Mathf.Max(6f, pixelsPerCell * 1.8f), _mecha);
        }

        // 지도 핑(U-4).
        IReadOnlyList<MapPing> pings = MapPings.Active;
        for (int i = 0; i < pings.Count; i++)
            dots.Add(toLocal(CellOf(pings[i].World)), Mathf.Max(6f, pixelsPerCell * 2f), MapPings.ColorOf(pings[i].Color));

        dots.End();
    }

    public Vector2 CellOf(Vector2 world) => world - _grid.Origin;
}
