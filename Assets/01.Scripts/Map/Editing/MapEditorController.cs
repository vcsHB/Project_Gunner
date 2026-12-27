using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 맵 에디터 씬(<see cref="SceneFlow.MapEditorScene"/>)의 중심 — 문서(<see cref="MapDocument"/>)·그림·도구·마우스 칠하기·단축키·파일.
///
/// 그림: 문서 → 그림용 <see cref="MapGrid"/>(원점 0, 칸 = 월드 좌표)에 옮겨 적고 <see cref="MapChunkView.RefreshCells"/>(바뀐 청크만).
/// 크기가 바뀌면 격자를 새로 만들어 다시 묶는다. <see cref="MapGrid.Current"/>는 건드리지 않는다(필드 판정용).
///
/// | 입력 | 하는 일 |
/// |---|---|
/// | 왼쪽 누르기 | 도구 — 붓·지우개는 끄는 동안 한 획, 선·사각형은 뗀 칸까지, 채우기·스포이트는 누른 칸 |
/// | Ctrl+Z / Ctrl+Y(Ctrl+Shift+Z) | 되돌리기 / 다시 |
/// | Ctrl+S | 저장 |
/// | G · [ ] · 1~7 | 격자 · 붓 크기 ±1 · 붓 크기 |
///
/// 저장 = <see cref="MapLibrary.UserSavePath"/>(같은 이름이면 덮어쓰기, null = 자리 없음 → 토스트, 저장 안 함). 실패는 전부 토스트.
///
/// 검사(<see cref="Validate"/>) = 문서 → 런타임 맵 → <see cref="MapValidator"/>, 목록 <see cref="Issues"/>(칸은 덧그림이 그린다). 저장은 막지 않는다.
/// 시험 출격(<see cref="TestSortie"/>) = 오류 없을 때만. 문서·파일·카메라를 static에 맡겨 두고 필드로 — 돌아와 <see cref="Start"/>에서 다시 편다.
/// </summary>
public class MapEditorController : MonoBehaviour
{
    [SerializeField] private MapChunkView _view;
    [SerializeField] private MapEditorCamera _camera;
    [SerializeField] private MapEditorOverlay _overlay;

    [Header("새 맵 기본")]
    [SerializeField] private int _defaultWidth = 96;
    [SerializeField] private int _defaultHeight = 64;

    public const int MaxEnemyCount = MapFile.MaxEnemyCount;

    public MapDocument Document { get; private set; }
    public MapGrid Grid { get; private set; }
    public MapChunkView View => _view;
    public MapEditorCamera EditorCamera => _camera;

    /// <summary>열었거나 마지막으로 저장한 파일. 새 맵 = null.</summary>
    public string FilePath { get; private set; }

    /// <summary>저장 뒤 바뀐 것이 있나.</summary>
    public bool IsDirty { get; private set; }

    public MapLayerType Layer { get; private set; } = MapLayerType.Terrain;
    public MapToolType Tool { get; private set; } = MapToolType.Brush;
    public int BrushSize { get; private set; } = 1;
    public bool ShowGrid { get; private set; } = true;

    /// <summary>적 표시에 붙는 수(1~50) — 소대는 1.</summary>
    public int EnemyCount { get; private set; } = 1;
    public bool Boss { get; private set; }

    /// <summary>층마다 고른 값(팔레트 줄). 적 수·보스는 <see cref="CurrentPaint"/>에서 붙인다.</summary>
    private readonly MapPaint[] _layerPaint =
    {
        MapPaint.Floor(0), MapPaint.Terrain(TerrainType.OuterWall), MapPaint.OreOf(0), MapPaint.MarkerOf(MapMarker.Of(MapMarkerType.Spawn)),
    };

    public bool HasCursor { get; private set; }
    public Vector2Int CursorCell { get; private set; }

    /// <summary>선·사각형 끌기 시작 칸. 끌고 있지 않으면 null.</summary>
    public Vector2Int? DragStart { get; private set; }

    public bool UsesBrushSize => Tool is MapToolType.Brush or MapToolType.Eraser or MapToolType.Line && !CurrentPaint.PlacesMarker;

    /// <summary>도구·층·값·문서·기록이 바뀌었다 — 화면이 다시 그린다.</summary>
    public event Action OnStateChangedEvent;

    /// <summary>칸이 바뀐 범위(문서 교체·크기 변경이면 맵 전체). 표시 그림·미니맵이 받는다.</summary>
    public event Action<RectInt> OnCellsChangedEvent;

    private readonly List<string> _warnings = new();
    private readonly List<MapIssue> _issues = new();

    /// <summary>마지막 검사 결과. 문서를 바꿔도 다시 검사할 때까지 남는다(새 문서·열기면 비운다).</summary>
    public IReadOnlyList<MapIssue> Issues => _issues;

    /// <summary>검사를 했다 — 목록이 비었어도 "문제 없음"으로 그린다.</summary>
    public bool HasValidated { get; private set; }

    public int ErrorCount { get; private set; }

    /// <summary>검사 결과가 바뀌었다.</summary>
    public event Action OnIssuesChangedEvent;

    // 시험 출격 동안 맡겨 둔 것 — 에디터 씬이 다시 열리면 Start가 가져간다.
    private static MapDocument s_stashDoc;
    private static string s_stashPath;
    private static bool s_stashDirty;
    private static Vector3 s_stashCameraPos;
    private static float s_stashCameraSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ClearStash();

    /// <summary>시험 출격 동안 맡겨 둔 문서를 버린다 — 에디터로 못 돌아가 타이틀로 물러날 때(<see cref="SceneFlow.ReturnToMapEditor"/>).</summary>
    public static void ClearStash()
    {
        s_stashDoc = null;
        s_stashPath = null;
        s_stashDirty = false;
    }

    #region 상태

    /// <summary>지금 칠할 값 — 지우개면 그 층의 지운 값.</summary>
    public MapPaint CurrentPaint
    {
        get
        {
            if (Tool == MapToolType.Eraser) return MapPaint.Erase(Layer);
            MapPaint paint = _layerPaint[(int)Layer];
            if (paint.Layer == MapLayerType.Marker && paint.Marker.Kind == MapMarkerType.Enemy)
            {
                paint.Marker.Boss = Boss;
                paint.Marker.Count = string.IsNullOrEmpty(paint.Marker.Squad) ? EnemyCount : 1;
            }
            return paint;
        }
    }

    public MapPaint LayerPaint(MapLayerType layer) => _layerPaint[(int)layer];

    public void SetLayer(MapLayerType layer)
    {
        if (Layer == layer) return;
        CancelDrag();
        Layer = layer;
        Changed();
    }

    public void SetTool(MapToolType tool)
    {
        if (Tool == tool) return;
        CancelDrag();
        if (tool == MapToolType.Picker) _toolBeforePicker = Tool;
        Tool = tool;
        Changed();
    }

    // 스포이트로 바꾸기 전 도구 — I로 끄면 그대로(지우개 포함), 값을 집으면(팔레트·스포이트) 돌아가되 지우개였으면 붓.
    private MapToolType _toolBeforePicker = MapToolType.Brush;

    private MapToolType AfterPick => _toolBeforePicker == MapToolType.Eraser ? MapToolType.Brush : _toolBeforePicker;

    /// <summary>I — 스포이트 켜고 끄기. 끄면 바로 그 전 도구로.</summary>
    public void TogglePicker() => SetTool(Tool == MapToolType.Picker ? _toolBeforePicker : MapToolType.Picker);

    /// <summary>도구 단축키(B·G·L·E·I) — 사각형 둘은 없음. 화면 버튼 글에도 붙인다.</summary>
    public static string ToolKey(MapToolType tool) => tool switch
    {
        MapToolType.Brush => "B",
        MapToolType.Fill => "G",
        MapToolType.Line => "L",
        MapToolType.Eraser => "E",
        MapToolType.Picker => "I",
        _ => null,
    };

    public void SetBrushSize(int size)
    {
        size = MapBrush.ClampSize(size);
        if (BrushSize == size) return;
        BrushSize = size;
        Changed();
    }

    /// <summary>팔레트 줄 고르기 — 그 층의 값. 지우개였으면 붓, 스포이트였으면 그 전 도구로. <paramref name="keepTool"/> = Alt+클릭 집기(도구 그대로).</summary>
    public void SetPaint(MapPaint paint, bool keepTool = false)
    {
        _layerPaint[(int)paint.Layer] = paint;
        Layer = paint.Layer;
        if (!keepTool && Tool == MapToolType.Eraser) Tool = MapToolType.Brush;
        else if (!keepTool && Tool == MapToolType.Picker) Tool = AfterPick;
        Changed();
    }

    public void SetEnemyCount(int count)
    {
        count = Mathf.Clamp(count, 1, MaxEnemyCount);
        if (EnemyCount == count) return;
        EnemyCount = count;
        Changed();
    }

    public void SetBoss(bool boss)
    {
        if (Boss == boss) return;
        Boss = boss;
        Changed();
    }

    public void ToggleGrid()
    {
        ShowGrid = !ShowGrid;
        if (_overlay != null) _overlay.MarkGridDirty();
        Changed();
    }

    private void Changed() => OnStateChangedEvent?.Invoke();

    #endregion

    #region 시작·문서

    /// <summary>새 맵 기본 이름.</summary>
    public static string DefaultMapName => Localization.Get("ui.mapEditor.defaultName", "새 맵");

    private void Awake()
    {
        Camera cam = _camera != null ? _camera.Camera : null;
        if (_view != null) _view.SetCamera(cam);
        if (_overlay != null) _overlay.SetCamera(cam);
    }

    private void Start()
    {
        if (s_stashDoc != null && RestoreStash()) return;
        if (Document == null) NewMap(DefaultMapName, _defaultWidth, _defaultHeight);
    }

    private bool RestoreStash()
    {
        MapDocument doc = s_stashDoc;
        s_stashDoc = null;
        if (doc.IsStroking) doc.EndStroke();

        SetDocument(doc, s_stashPath);
        IsDirty = s_stashDirty;
        if (_camera != null)
        {
            _camera.transform.position = s_stashCameraPos;
            if (s_stashCameraSize > 0f) _camera.Camera.orthographicSize = s_stashCameraSize;
        }

        Changed();
        return true;
    }

    private void OnDestroy() => Unbind();

    /// <summary>새 맵 — 이름·크기. 기본 지형 Floor·바닥 0.</summary>
    public bool NewMap(string name, int width, int height)
    {
        if (!MapDocument.ValidSize(width, height))
        {
            Toast.Warn(Localization.Format("ui.mapEditor.sizeRange", "크기는 1~{0}칸입니다", MapFile.MaxSide));
            return false;
        }

        var doc = new MapDocument(width, height) { WallRefs = MapRefs.Default };
        MapDocProperties props = MapDocProperties.Default;
        props.Name = MapFile.SanitizeName(name);
        doc.SetProperties(props);
        doc.History.Clear();
        SetDocument(doc, null);
        return true;
    }

    /// <summary>파일 열기. 실패 = 토스트, 지금 문서 그대로. 고친 것이 있으면 첫 경고를 토스트로.</summary>
    public bool Open(string path)
    {
        _warnings.Clear();
        MapFileData data = MapFile.Load(path, _warnings);
        MapDocument doc = data != null ? MapDocument.FromFileData(data, MapRefs.Default, _warnings) : null;
        if (doc == null)
        {
            Toast.Warn(_warnings.Count > 0
                ? Localization.Format("ui.mapEditor.openFail", "열 수 없습니다: {0}", _warnings[0])
                : Localization.Get("ui.mapEditor.openBad", "열 수 없는 맵 파일입니다"));
            return false;
        }

        SetDocument(doc, path);
        if (_warnings.Count > 0) Toast.Warn(Localization.Format("ui.mapEditor.openFixed", "고쳐 읽음({0}): {1}", _warnings.Count, _warnings[0]));
        else Toast.Show(Localization.Format("ui.mapEditor.opened", "{0} 열기", doc.Name));
        return true;
    }

    /// <summary>저장 — 사용자 맵 폴더. 이름 없음·자리 없음·쓰기 실패는 토스트, 저장 안 함.</summary>
    public bool Save()
    {
        if (Document == null) return false;
        if (string.IsNullOrWhiteSpace(Document.Name))
        {
            Toast.Warn(Localization.Get("ui.mapEditor.needName", "맵 이름을 먼저 정하세요"));
            return false;
        }

        string path = MapLibrary.UserSavePath(Document.Name);
        if (path == null)
        {
            Toast.Warn(Localization.Get("ui.mapEditor.nameTaken", "같은 파일 이름의 다른 맵이 너무 많습니다 — 이름을 바꿔 주세요"));
            return false;
        }

        if (!MapFile.Save(path, Document.ToFileData(MapRefs.Default), out string error))
        {
            Toast.Warn(Localization.Format("ui.mapEditor.saveFail", "저장 실패: {0}", error));
            return false;
        }

        FilePath = path;
        IsDirty = false;
        Toast.Show(Localization.Format("ui.mapEditor.saved", "{0} 저장", Document.Name));
        Changed();
        return true;
    }

    /// <summary>이름 바꾸기 — 되돌리기 기록에 남는다.</summary>
    public void Rename(string name)
    {
        if (Document == null) return;
        MapDocProperties props = Document.Properties;
        props.Name = MapFile.SanitizeName(name);
        if (props.Name == Document.Name) return;
        Document.SetProperties(props);
    }

    public void Undo()
    {
        if (Document == null || Document.IsStroking) return;
        CancelDrag();
        if (!Document.Undo()) Toast.Show(Localization.Get("ui.mapEditor.noUndo", "되돌릴 것이 없습니다"));
    }

    public void Redo()
    {
        if (Document == null || Document.IsStroking) return;
        CancelDrag();
        if (!Document.Redo()) Toast.Show(Localization.Get("ui.mapEditor.noRedo", "다시 할 것이 없습니다"));
    }

    #region 검사·시험 출격

    /// <summary>검사 — 결과는 <see cref="Issues"/>. 오류가 없으면 true. 저장과 무관.</summary>
    public bool Validate()
    {
        MapDataSO map = BuildMap();
        SortieMap.Discard(map);
        return ErrorCount == 0;
    }

    // 문서 → 런타임 맵 → 검사. 맵은 부르는 쪽이 지운다(시험 출격이면 넘긴다).
    private MapDataSO BuildMap()
    {
        _issues.Clear();
        ErrorCount = 0;
        HasValidated = true;

        MapDataSO map = Document != null ? MapFileConvert.ToMap(Document.ToFileData(MapRefs.Default), MapRefs.Default) : null;
        if (map == null || !map.IsValid) _issues.Add(MapIssue.Plain(true, Localization.Get("ui.map.empty", "맵이 비었습니다")));
        else MapValidator.Validate(map, _issues);

        for (int i = 0; i < _issues.Count; i++)
            if (_issues[i].Error) ErrorCount++;

        OnIssuesChangedEvent?.Invoke();
        return map;
    }

    /// <summary>검사 칸으로 카메라를 옮긴다.</summary>
    public void FocusIssue(int index)
    {
        if (index < 0 || index >= _issues.Count || !_issues[index].HasCell || _camera == null || Grid == null) return;
        _camera.CenterOn(Grid.CellCenter(_issues[index].Cell));
    }

    /// <summary>시험 출격 — 검사 오류가 있으면 막고 토스트. 없으면 문서를 맡겨 두고 필드로(기본 기체, 주둔지 없음).</summary>
    public bool TestSortie()
    {
        if (Document == null || Document.IsStroking) return false;
        CancelDrag();

        MapDataSO map = BuildMap();
        if (ErrorCount > 0)
        {
            SortieMap.Discard(map);
            Toast.Warn(Localization.Format("ui.mapEditor.testBlocked", "오류 {0}개 — 고친 뒤 시험 출격할 수 있습니다", ErrorCount));
            return false;
        }

        map.name = string.IsNullOrEmpty(Document.Name) ? Localization.Get("ui.mapEditor.testMapName", "시험 맵") : Document.Name;
        s_stashDoc = Document;
        s_stashPath = FilePath;
        s_stashDirty = IsDirty;
        if (_camera != null)
        {
            s_stashCameraPos = _camera.transform.position;
            s_stashCameraSize = _camera.Camera.orthographicSize;
        }

        if (SceneFlow.TestSortie(map)) return true;

        s_stashDoc = null;
        return false;
    }

    #endregion

    private void SetDocument(MapDocument doc, string path)
    {
        Unbind();
        if (!ReferenceEquals(doc, Document))
        {
            _issues.Clear();
            ErrorCount = 0;
            HasValidated = false;
            OnIssuesChangedEvent?.Invoke();
        }

        Document = doc;
        FilePath = path;
        IsDirty = false;
        Document.OnChangedEvent += HandleChanged;
        Document.OnResizedEvent += HandleResized;
        Document.OnPropertiesChangedEvent += HandlePropertiesChanged;
        RebuildGrid();
        if (_camera != null) _camera.Frame(doc.Width, doc.Height);
        Changed();
    }

    private void Unbind()
    {
        if (Document == null) return;
        if (Document.IsStroking) Document.EndStroke();
        Document.OnChangedEvent -= HandleChanged;
        Document.OnResizedEvent -= HandleResized;
        Document.OnPropertiesChangedEvent -= HandlePropertiesChanged;
    }

    private void RebuildGrid()
    {
        Grid = new MapGrid(Document.Width, Document.Height, Vector2.zero);
        CopyCells(new RectInt(0, 0, Document.Width, Document.Height));
        if (_view != null) _view.Bind(Grid);
        OnCellsChangedEvent?.Invoke(new RectInt(0, 0, Document.Width, Document.Height));
    }

    private void CopyCells(RectInt rect)
    {
        int w = Document.Width;
        int x0 = Mathf.Max(0, rect.xMin), y0 = Mathf.Max(0, rect.yMin);
        int x1 = Mathf.Min(w, rect.xMax), y1 = Mathf.Min(Document.Height, rect.yMax);
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            var c = new Vector2Int(x, y);
            Grid.WriteCell(y * w + x, (byte)Document.TerrainAt(c), Document.FloorAt(c), Document.WallAt(c));
        }
    }

    // 획 중에는 프레임마다(FlushPending) 온다 — 칸만 고치고, 상태 알림(버튼·팔레트)은 처음 더러워질 때·획 끝에만.
    private void HandleChanged(RectInt rect)
    {
        bool wasDirty = IsDirty;
        IsDirty = true;
        if (rect.width > 0 && rect.height > 0)
        {
            CopyCells(rect);
            if (_view != null) _view.RefreshCells(rect);
            OnCellsChangedEvent?.Invoke(rect);
        }
        if (!Document.IsStroking || !wasDirty) Changed();
    }

    // 크기 바뀜 — 문서는 OnChangedEvent를 따로 안 보낸다. 격자·칸 텍스처를 한 번만 통째로.
    private void HandleResized()
    {
        IsDirty = true;
        RebuildGrid();
        Changed();
    }

    private void HandlePropertiesChanged()
    {
        IsDirty = true;
        Changed();
    }

    #endregion

    #region 입력

    /// <summary>글 입력 칸에 포커스가 있나 — 단축키·WASD를 안 받는다.</summary>
    public static bool IsTyping
    {
        get
        {
            EventSystem es = EventSystem.current;
            GameObject selected = es != null ? es.currentSelectedGameObject : null;
            if (selected == null) return false;
            var input = selected.GetComponent<TMPro.TMP_InputField>();
            return input != null && input.isFocused;
        }
    }

    public static bool PointerOverUI()
    {
        EventSystem es = EventSystem.current;
        return es != null && es.IsPointerOverGameObject();
    }

    private bool _painting;

    /// <summary>상자(새 맵·열기)가 떠 있다 — 단축키·칠하기를 안 받는다. 화면(<see cref="PanelMapEditor"/>)이 켠다.</summary>
    public bool InputBlocked
    {
        get => _inputBlocked;
        set
        {
            if (_inputBlocked == value) return;
            _inputBlocked = value;
            if (value && Document != null) CancelDrag();
        }
    }
    private bool _inputBlocked;

    private void Update()
    {
        if (Document == null) return;
        if (_inputBlocked)
        {
            HasCursor = false;
            return;
        }
        HandleKeys();
        HandleMouse();
        Document.FlushPending(); // 획 중 바뀐 칸 — 프레임에 한 번 모아서
    }

    private void HandleKeys()
    {
        Keyboard k = Keyboard.current;
        if (k == null || IsTyping) return;

        bool ctrl = k.ctrlKey.isPressed;
        if (ctrl && k.zKey.wasPressedThisFrame)
        {
            if (k.shiftKey.isPressed) Redo();
            else Undo();
            return;
        }
        if (ctrl && k.yKey.wasPressedThisFrame) { Redo(); return; }
        if (ctrl && k.sKey.wasPressedThisFrame) { Save(); return; }
        if (ctrl && k.gKey.wasPressedThisFrame) { ToggleGrid(); return; } // G는 채우기라 격자는 Ctrl+G
        if (ctrl) return;

        // 도구 — E는 카메라(WASD·화살표)와 안 겹친다. Alt(집기 중)·획/끌기 중엔 안 받음(바꾸면 CancelDrag가 획을 끊는다)
        if (!k.altKey.isPressed && !_painting && !DragStart.HasValue)
        {
            if (k.bKey.wasPressedThisFrame) SetTool(MapToolType.Brush);
            if (k.gKey.wasPressedThisFrame) SetTool(MapToolType.Fill);
            if (k.lKey.wasPressedThisFrame) SetTool(MapToolType.Line);
            if (k.eKey.wasPressedThisFrame) SetTool(MapToolType.Eraser);
            if (k.iKey.wasPressedThisFrame) TogglePicker();
        }
        if (k.leftBracketKey.wasPressedThisFrame) SetBrushSize(BrushSize - 1);
        if (k.rightBracketKey.wasPressedThisFrame) SetBrushSize(BrushSize + 1);
        if (k.escapeKey.wasPressedThisFrame) CancelDrag();

        for (int i = 1; i <= MapBrush.MaxSize; i++)
            if (k[Key.Digit1 + (i - 1)].wasPressedThisFrame) SetBrushSize(i);
    }

    private void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        Camera cam = _camera != null ? _camera.Camera : null;
        if (mouse == null || cam == null) { HasCursor = false; return; }

        Vector2 world = cam.ScreenToWorldPoint(mouse.position.ReadValue());
        Vector2Int cell = new(Mathf.FloorToInt(world.x), Mathf.FloorToInt(world.y));
        bool overUI = PointerOverUI();
        HasCursor = !overUI || _painting || DragStart.HasValue;
        if (cell != CursorCell)
        {
            CursorCell = cell;
            if (_painting) Document.StrokeTo(cell);
        }

        Keyboard k = Keyboard.current;
        bool alt = k != null && k.altKey.isPressed && !IsTyping;
        if (mouse.leftButton.wasPressedThisFrame && !overUI) Press(cell, alt);
        if (mouse.leftButton.wasReleasedThisFrame) Release(cell);
        // 뗀 프레임을 놓쳤으면(알트탭) — 붓은 거기까지로 닫고, 선·사각형은 끝 칸을 모르니 취소
        else if (!mouse.leftButton.isPressed)
        {
            if (_painting) Release(cell);
            else if (DragStart.HasValue) CancelDrag();
        }
        if (mouse.rightButton.wasPressedThisFrame) CancelDrag();
    }

    /// <summary>누른 칸 — 테스트·리플렉션에서도 이 길로. <paramref name="pick"/> = Alt+클릭: 그 칸 값을 집고 도구는 그대로(칠하지 않음).</summary>
    public void Press(Vector2Int cell, bool pick = false)
    {
        CursorCell = cell;
        if (pick) // 스포이트 자신이어도 그대로 스포이트
        {
            Pick(cell, true);
            return;
        }
        MapPaint paint = CurrentPaint;
        switch (Tool)
        {
            case MapToolType.Brush:
            case MapToolType.Eraser:
                if (Report(Document.BeginStroke(paint, BrushSize)) != MapEditResult.Done) return;
                _painting = true;
                Document.StrokeTo(cell);
                break;
            case MapToolType.Fill:
                if (!Document.Contains(cell)) return;
                Report(Document.Fill(cell, paint));
                break;
            case MapToolType.Picker:
                Pick(cell);
                break;
            default:
                DragStart = cell;
                break;
        }
    }

    // 스포이트 — 빈 칸(광석·표시 층)이면 무시하고 도구 그대로. 적 표시면 수·보스도 가져온다.
    private void Pick(Vector2Int cell, bool keepTool = false)
    {
        if (!Document.Contains(cell)) return;
        MapPaint picked = Document.Pick(Layer, cell);
        if (Layer == MapLayerType.Ore && picked.Ore == 0) return;
        if (Layer == MapLayerType.Marker && picked.Marker.Kind == MapMarkerType.None) return;

        if (picked.Layer == MapLayerType.Marker && picked.Marker.Kind == MapMarkerType.Enemy)
        {
            Boss = picked.Marker.Boss;
            if (string.IsNullOrEmpty(picked.Marker.Squad)) EnemyCount = Mathf.Clamp(picked.Marker.Count, 1, MaxEnemyCount);
        }
        SetPaint(picked, keepTool);
    }

    public void Release(Vector2Int cell)
    {
        if (_painting)
        {
            _painting = false;
            Report(Document.EndStroke());
            return;
        }

        if (DragStart is not Vector2Int start) return;
        DragStart = null;
        MapPaint paint = CurrentPaint;
        switch (Tool)
        {
            case MapToolType.Line: Report(Document.Line(start, cell, paint, BrushSize)); break;
            case MapToolType.Rect: Report(Document.Rect(start, cell, paint, false)); break;
            case MapToolType.FilledRect: Report(Document.Rect(start, cell, paint, true)); break;
        }
    }

    private void CancelDrag()
    {
        DragStart = null;
        if (_painting)
        {
            _painting = false;
            Report(Document.EndStroke());
        }
    }

    private static MapEditResult Report(MapEditResult result)
    {
        switch (result)
        {
            case MapEditResult.NotSupported: Toast.Warn(Localization.Get("ui.mapEditor.notSupported", "이 층·값에는 이 도구를 쓸 수 없습니다")); break;
            case MapEditResult.TooLarge: Toast.Warn(Localization.Format("ui.mapEditor.tooLarge", "영역이 너무 큽니다(최대 {0}칸)", MapDocument.DefaultAreaLimit)); break;
            case MapEditResult.LimitReached: Toast.Warn(Localization.Format("ui.mapEditor.limitHit", "자리 상한({0})에 걸려 일부만 칠했습니다", MapFile.MaxSpots)); break;
        }
        return result;
    }

    #endregion
}
