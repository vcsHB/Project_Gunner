using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 주둔지 미니맵 — 오른쪽 위. 텍스처 한 픽셀 = 격자 <see cref="CellsPerTexel"/>×<see cref="CellsPerTexel"/>칸(작은 격자는 1칸), 점 필터로 키워 그린다.
/// 큰 맵(주둔지 512칸)은 칸을 모아 칠한다 — 한 픽셀 안에 건물이 있으면 건물 색, 없으면 블록, 땅, 벽 순(작은 건물도 1픽셀은 남는다).
/// 다시 칠하기는 바뀐 픽셀만 — 건물 이벤트 = 그 자리, 블록 이벤트·1초마다 = 건물·블록이 있던 픽셀(<c>_content</c>). 처음 한 번만 전체.
/// 카메라 사각형·기체·드론·적 점은 매 프레임(<see cref="MapOverlay"/>, 점은 최소 3~4px).
/// 누르거나 M → 전체 지도(<see cref="PanelBaseMap"/>). 전체 지도도 이 텍스처를 쓴다(격자 전체를 덮는다).
/// <see cref="GarrisonUILoader"/>가 주둔지에 들어올 때 만든다.
/// </summary>
public class HudMinimap : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private RawImage _image;
    [SerializeField] private RectTransform _overlayRoot;

    [Tooltip("한 칸 픽셀 수(미니맵 크기 = 격자 × 이 값).")]
    [SerializeField, Min(1)] private int _pixelsPerCell = 4;

    [Tooltip("미니맵 최대 크기(UI 픽셀). 큰 맵(주둔지 512칸)은 칸을 모아 한 픽셀로 줄여 이 안에 맞춘다.")]
    [SerializeField] private Vector2 _maxSize = new(200f, 144f);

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

    /// <summary>격자 전체를 덮는 텍스처(점 필터). 격자가 없으면 null.</summary>
    public Texture2D Texture => _texture;

    /// <summary>텍스처 한 픽셀이 덮는 칸 수(한 변).</summary>
    public int CellsPerTexel => _k;

    private Texture2D _texture;
    private Color32[] _pixels;
    private int _k = 1;
    private int _texW, _texH;
    private BuildGrid _paintedGrid;

    // 다시 칠할 픽셀. _paintAll = 전체.
    private bool _paintAll = true;
    private bool _repaintContent;
    private bool[] _dirtyMark;
    private readonly List<int> _dirty = new();

    // 건물·블록이 있는 픽셀 — 블록 손 채굴·공사 단계는 이벤트가 따로 없어 1초마다 여기만 다시 칠한다.
    private bool[] _contentMark;
    private readonly List<int> _content = new();

    private MapOverlay _overlay;
    private System.Func<Vector2, Vector2> _toLocal; // 매 프레임 람다를 새로 만들지 않게(GC)

    private void Awake()
    {
        Current = this;
        BaseState.OnBuildingChangedEvent += MarkBuilding;
        BaseState.OnBuildingRemovedEvent += MarkBuilding;
        BaseState.OnNodeChangedEvent += MarkNodeDirty;
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        BaseState.OnBuildingChangedEvent -= MarkBuilding;
        BaseState.OnBuildingRemovedEvent -= MarkBuilding;
        BaseState.OnNodeChangedEvent -= MarkNodeDirty;
        if (_paintedGrid != null) _paintedGrid.OnCellsChangedEvent -= MarkCells;
        if (_texture != null) Destroy(_texture);
    }

    // 건물 자리(크기만큼)의 픽셀. 옮긴 건물은 옛 자리도 _content로 다시 칠해진다.
    private void MarkBuilding(BuildingRecord record)
    {
        if (record == null || _dirtyMark == null) { _paintAll = true; return; }

        int x0 = Mathf.Max(0, record.cell.x) / _k, y0 = Mathf.Max(0, record.cell.y) / _k;
        int x1 = Mathf.Min(_texW - 1, (record.cell.x + record.size - 1) / _k);
        int y1 = Mathf.Min(_texH - 1, (record.cell.y + record.size - 1) / _k);
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
            MarkTexel(y * _texW + x);
        _repaintContent = true; // 옮김·지움 — 전에 있던 자리
    }

    private void MarkNodeDirty(int a, int b) => _repaintContent = true;

    // 벽 ↔ 바닥(맵 칸 바뀜), 비워 둘 자리 — 그 칸들의 텍셀.
    private void MarkCells(RectInt cells)
    {
        if (_dirtyMark == null) return;
        int x0 = Mathf.Max(0, cells.xMin) / _k, y0 = Mathf.Max(0, cells.yMin) / _k;
        int x1 = Mathf.Min(_texW - 1, (cells.xMax - 1) / _k), y1 = Mathf.Min(_texH - 1, (cells.yMax - 1) / _k);
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
            MarkTexel(y * _texW + x);
    }

    private void MarkTexel(int t)
    {
        if (t < 0 || t >= _dirtyMark.Length || _dirtyMark[t]) return;
        _dirtyMark[t] = true;
        _dirty.Add(t);
    }

    private float _nextRefresh;
    private float _ppc = 1f; // UI 픽셀 / 칸

    private void Update()
    {
        Keyboard();

        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        if (grid == null) return;

        if (Time.unscaledTime >= _nextRefresh) { _nextRefresh = Time.unscaledTime + 1f; _repaintContent = true; }

        if (_texture == null || _paintedGrid != grid) CreateTexture(grid);
        if (_paintAll || _repaintContent || _dirty.Count > 0) Paint(grid);

        if (_image != null)
        {
            _image.texture = _texture;
            _image.rectTransform.sizeDelta = new Vector2(grid.Width, grid.Height) * _ppc;
        }

        _overlay ??= new MapOverlay(_overlayRoot != null ? _overlayRoot : (RectTransform)transform);
        _toLocal ??= cell => cell * _ppc;
        _overlay.Draw(grid, _toLocal, _ppc);
    }

    private static void Keyboard()
    {
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null || !kb.mKey.wasPressedThisFrame || UITyping.IsTyping) return;

        PanelBaseMap.Toggle();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Middle) { PanelBaseMap.Toggle(); return; }

        // 휠클릭 = 그 자리에 핑(U-4). 겹그림 뿌리 왼쪽 아래 기준 = 칸 × _ppc.
        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        RectTransform root = _overlayRoot != null ? _overlayRoot : (RectTransform)transform;
        if (grid == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, eventData.position, eventData.pressEventCamera, out Vector2 p)) return;

        if (TryLocalToWorld(p - root.rect.min, out Vector2 world)) PopupMapPing.Open(world); // 땅 밖은 Open이 거른다
    }

    /// <summary>미니맵 UI 좌표(겹그림 뿌리 왼쪽 아래 기준) → 월드. 아직 안 그렸으면(배율 0) false.</summary>
    public bool TryLocalToWorld(Vector2 local, out Vector2 world)
    {
        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        world = Vector2.zero;
        if (grid == null || _ppc <= 0f) return false;
        world = grid.Origin + local / _ppc * grid.CellSize;
        return true;
    }

    private void CreateTexture(BuildGrid grid)
    {
        if (_texture != null) Destroy(_texture);
        if (_paintedGrid != null) _paintedGrid.OnCellsChangedEvent -= MarkCells;
        _paintedGrid = grid;
        _paintedGrid.OnCellsChangedEvent += MarkCells;

        // 한 칸이 1픽셀보다 작아지면 k×k칸을 한 픽셀로 모은다. 화면 픽셀 = 텍스처 픽셀 × 정수(점 필터가 고르게).
        float fit = Mathf.Min(_pixelsPerCell, _maxSize.x / grid.Width, _maxSize.y / grid.Height);
        _k = fit >= 1f ? 1 : Mathf.CeilToInt(Mathf.Max(grid.Width / _maxSize.x, grid.Height / _maxSize.y));
        _texW = (grid.Width + _k - 1) / _k;
        _texH = (grid.Height + _k - 1) / _k;
        _ppc = _k == 1 ? Mathf.Max(1f, Mathf.Floor(fit)) : Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(_maxSize.x / _texW, _maxSize.y / _texH))) / (float)_k;

        _texture = new Texture2D(_texW, _texH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "BaseMinimap" };
        _pixels = new Color32[_texW * _texH];
        _dirtyMark = new bool[_pixels.Length];
        _contentMark = new bool[_pixels.Length];
        _dirty.Clear();
        _content.Clear();
        _paintAll = true;
    }

    private void Paint(BuildGrid grid)
    {
        BaseState state = BaseState.Current;
        BaseBuilder builder = BaseBuilder.Current;
        ResourceFieldGenerator nodes = ResourceFieldGenerator.Base;

        if (_paintAll)
        {
            _paintAll = false;
            _content.Clear();
            for (int t = 0; t < _pixels.Length; t++)
            {
                _contentMark[t] = false;
                PaintTexel(grid, t, state, builder, nodes);
            }
        }
        else
        {
            if (_repaintContent)
                for (int i = 0; i < _content.Count; i++) MarkTexel(_content[i]);

            for (int i = 0; i < _dirty.Count; i++) PaintTexel(grid, _dirty[i], state, builder, nodes);

            // 더는 건물·블록이 없는 픽셀은 목록에서 뺀다.
            for (int i = _content.Count - 1; i >= 0; i--)
                if (!_contentMark[_content[i]]) _content.RemoveAt(i);
        }

        for (int i = 0; i < _dirty.Count; i++) _dirtyMark[_dirty[i]] = false;
        _dirty.Clear();
        _repaintContent = false;

        _texture.SetPixels32(_pixels);
        _texture.Apply(false);
    }

    // k×k칸 중 가장 앞선 것: 센터타워 > 건물 > 블록 > 다 캔 블록 > 땅 > 벽·비워 둔 자리. 같으면 먼저 본 칸(왼쪽 아래부터).
    private void PaintTexel(BuildGrid grid, int t, BaseState state, BaseBuilder builder, ResourceFieldGenerator nodes)
    {
        int tx = t % _texW, ty = t / _texW;
        int x0 = tx * _k, y0 = ty * _k;
        int x1 = Mathf.Min(grid.Width, x0 + _k), y1 = Mathf.Min(grid.Height, y0 + _k);

        int bestRank = -1;
        Color best = _reserved;
        for (int y = y0; y < y1 && bestRank < RankCore; y++)
        for (int x = x0; x < x1; x++)
        {
            int owner = grid[new Vector2Int(x, y)];
            int rank = RankOf(owner);
            if (rank <= bestRank) continue;

            Color c = ColorOf(owner, state, builder, nodes, ref rank);
            if (rank <= bestRank) continue;
            bestRank = rank;
            best = c;
        }

        _pixels[t] = best;

        bool content = bestRank >= RankDepleted;
        if (content && !_contentMark[t]) _content.Add(t);
        _contentMark[t] = content;
    }

    private const int RankWall = 0, RankGround = 1, RankDepleted = 2, RankNode = 3, RankBuilding = 4, RankCore = 5;

    // 칸 주인만으로 아는 등급(블록·건물은 ColorOf가 다 캔 블록·센터타워로 고친다).
    private static int RankOf(int owner)
    {
        if (owner == BuildGrid.Empty) return RankGround;
        if (owner == BuildGrid.Reserved || owner == BuildGrid.Wall) return RankWall;
        return owner < 0 ? RankNode : RankBuilding;
    }

    private Color ColorOf(int owner, BaseState state, BaseBuilder builder, ResourceFieldGenerator nodes, ref int rank)
    {
        if (owner == BuildGrid.Empty) return _ground;
        if (owner == BuildGrid.Reserved || owner == BuildGrid.Wall) return _reserved;

        if (owner < 0)
        {
            int index = -owner - 1;
            if (nodes == null || !nodes.TryGetNode(index, out ResourceNode node) || node == null) { rank = RankWall; return _reserved; }
            Color c = node.Color;
            if (!node.IsDepleted) return c;
            rank = RankDepleted;
            return Color.Lerp(_ground, c, _depletedDim);
        }

        BuildingRecord record = state != null ? state.Find(owner) : null;
        if (record != null && record.IsBroken) return Color.Lerp(_ground, UIPaletteSO.Current.bad, 0.5f);

        BuildingDataSO data = record != null && builder != null ? builder.FindData(record.dataId) : null;
        if (data == null) { rank = RankWall; return _reserved; }

        bool core = data.Prefab != null && data.Prefab.GetComponent<CenterTower>() != null;
        if (core) rank = RankCore;
        Color color = core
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
/// 지도 위에 겹치는 것 — 카메라가 보는 영역(돌아간 사각형), 기체 점, 드론 점. 미니맵·전체 지도가 같이 쓴다.
/// <c>toLocal</c> = 칸 좌표(실수) → 부모 안의 UI 좌표.
/// </summary>
public sealed class MapOverlay
{
    private readonly RectTransform _root;
    private readonly RectTransform _view;
    private readonly MapDots _dots;

    public MapOverlay(RectTransform root)
    {
        _root = root;
        _dots = new MapDots(root);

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

        _dots.Begin();
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsDead) continue;
            // 남의 기체(협동)는 하늘색
            Color color = mecha.IsRemoteView ? new Color(0.45f, 0.8f, 1f, 1f) : new Color(0.4f, 1f, 0.5f, 1f);
            _dots.Add(toLocal(WorldToCell(grid, mecha.transform.position)), Mathf.Max(4f, pixelsPerCell * 1.5f), color);
        }

        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null)
        {
            IReadOnlyList<ConstructionDrone> drones = builder.Drones;
            for (int i = 0; i < drones.Count; i++)
                if (drones[i] != null)
                    _dots.Add(toLocal(WorldToCell(grid, drones[i].transform.position)), Mathf.Max(3f, pixelsPerCell * 0.8f), new Color(0.6f, 0.9f, 1f, 1f));
        }

        // 적 = 붉은 점. 전초기지 본체는 자리만큼 크게.
        for (int i = 0; i < TargetBase.Active.Count; i++)
        {
            TargetBase t = TargetBase.Active[i];
            if (t == null || t.Owner == null || t.Faction != FactionType.Enemy || !t.IsTargetable) continue;
            _dots.Add(toLocal(WorldToCell(grid, t.AimPosition)), Mathf.Max(4f, pixelsPerCell * 1.2f), Hostile);
        }

        OutpostSite outpost = OutpostSite.Current;
        bool rebuilding = false;
        if (outpost != null && outpost.IsPlaced)
        {
            rebuilding = !outpost.IsStanding;
            Vector2 at = toLocal(WorldToCell(grid, outpost.Center));
            _dots.Add(at, OutpostSite.Size * pixelsPerCell, rebuilding ? new Color(0.35f, 0.2f, 0.2f, 0.9f) : new Color(0.8f, 0.2f, 0.2f, 0.9f));
            if (rebuilding) Label(at, HudRaid.Clock(outpost.RebuildLeftMs));
        }

        if (_label != null) _label.gameObject.SetActive(rebuilding);

        // 지도 핑(U-4) — 색 마름모 자리.
        IReadOnlyList<MapPing> pings = MapPings.Active;
        for (int i = 0; i < pings.Count; i++)
            _dots.Add(toLocal(WorldToCell(grid, pings[i].World)), Mathf.Max(6f, pixelsPerCell * 2f), MapPings.ColorOf(pings[i].Color));

        _dots.End();

        DrawRaidSide(grid, toLocal);
    }

    private static readonly Color Hostile = new(1f, 0.3f, 0.25f, 1f);

    private Image _raidArrow;
    private TMPro.TextMeshProUGUI _label;

    // 습격이 올 변에서 안쪽을 가리킨다.
    private void DrawRaidSide(BuildGrid grid, System.Func<Vector2, Vector2> toLocal)
    {
        RaidDirector raid = RaidDirector.Current;
        if (raid == null || !raid.ShowsSide)
        {
            if (_raidArrow != null) _raidArrow.enabled = false;
            return;
        }

        if (_raidArrow == null)
        {
            GameObject go = new("RaidArrow", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            _raidArrow = go.GetComponent<Image>();
            _raidArrow.raycastTarget = false;
            _raidArrow.sprite = RaidArrow.Sprite;
            _raidArrow.rectTransform.anchorMin = _raidArrow.rectTransform.anchorMax = Vector2.zero;
            _raidArrow.rectTransform.sizeDelta = new Vector2(26f, 26f);
        }

        Vector2 size = new(grid.Width, grid.Height);
        Vector2 side = raid.Side;

        _raidArrow.enabled = true;
        _raidArrow.transform.SetAsLastSibling();
        _raidArrow.color = new Color(Hostile.r, Hostile.g, Hostile.b, 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 6f));
        _raidArrow.rectTransform.anchoredPosition = toLocal((size + side * size) * 0.5f) - side * 16f;
        _raidArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-side.y, -side.x) * Mathf.Rad2Deg - 90f);
    }

    private void Label(Vector2 at, string text)
    {
        if (_label == null)
        {
            GameObject go = new("OutpostLabel", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
            go.transform.SetParent(_root, false);
            _label = go.GetComponent<TMPro.TextMeshProUGUI>();
            _label.raycastTarget = false;
            _label.fontSize = 18f;
            _label.alignment = TMPro.TextAlignmentOptions.Center;
            _label.rectTransform.anchorMin = _label.rectTransform.anchorMax = Vector2.zero;
            _label.rectTransform.sizeDelta = new Vector2(90f, 24f);
        }

        _label.text = text;
        _label.transform.SetAsLastSibling();
        _label.rectTransform.anchoredPosition = at;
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
}
