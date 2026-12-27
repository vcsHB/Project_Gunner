using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 맵 에디터 화면(<see cref="SceneFlow.MapEditorScene"/>) — 전체 화면, 지도는 가운데가 비어 그 뒤로 보인다.
/// 일은 <see cref="MapEditorController"/>가 하고, 여기는 버튼·목록·상태 글만.
///
/// | 자리 | 내용 |
/// |---|---|
/// | Header | 새 맵 · 열기 · 저장 · 되돌리기 · 다시 · 격자 · 검사 · 시험 출격 · 이름 칸 · 나가기 |
/// | Content/LeftPanel/ToolGroup | "도구" · 도구 일곱(단축키 글) · 붓 크기 |
/// | Content/LeftPanel/PaletteGroup | "팔레트" · 층 탭 넷 · 적 수·보스(표시 층) · 팔레트 목록 |
/// | Footer | 커서 칸·값 · 맵 크기 · 기록 수 · 파일 |
/// | 상자 | 새 맵(이름·가로·세로) · 열기(<see cref="MapLibrary"/> 목록) · 검사 결과(오른쪽, 줄 클릭 = 그 칸으로) |
///
/// 조종권·HUD가 없는 씬이라 <see cref="UIPanelBase"/>를 쓰지 않는다(<see cref="PanelTitle"/>과 같음). Esc는 상자를 닫는다.
/// </summary>
public class PanelMapEditor : MonoBehaviour
{
#pragma warning disable CS0649
    [SerializeField] private MapEditorController _controller;

    [Header("Header")]
    [SerializeField] private UnityEngine.UI.Button _buttonNew;
    [SerializeField] private UnityEngine.UI.Button _buttonOpen;
    [SerializeField] private UnityEngine.UI.Button _buttonSave;
    [SerializeField] private UnityEngine.UI.Button _buttonUndo;
    [SerializeField] private UnityEngine.UI.Button _buttonRedo;
    [SerializeField] private UnityEngine.UI.Button _buttonGrid;
    [SerializeField] private UnityEngine.UI.Button _buttonExit;
    [SerializeField] private TMP_InputField _nameInput;

    [Header("LeftPanel")]
    [Tooltip("ToolGroup 머리 글 — 도구")]
    [SerializeField] private TextMeshProUGUI _toolsHeader;
    [Tooltip("PaletteGroup 머리 글 — 팔레트(층 탭·목록)")]
    [SerializeField] private TextMeshProUGUI _paletteHeader;
    [Tooltip("MapLayerType 순서(바닥·벽·광석·표시)")]
    [SerializeField] private UnityEngine.UI.Button[] _layerButtons;
    [Tooltip("MapToolType 순서")]
    [SerializeField] private UnityEngine.UI.Button[] _toolButtons;
    [SerializeField] private UnityEngine.UI.Button _buttonSizeDown;
    [SerializeField] private UnityEngine.UI.Button _buttonSizeUp;
    [SerializeField] private TextMeshProUGUI _sizeLabel;
    [SerializeField] private GameObject _enemyRow;
    [SerializeField] private UnityEngine.UI.Button _buttonCountDown;
    [SerializeField] private UnityEngine.UI.Button _buttonCountUp;
    [SerializeField] private TextMeshProUGUI _countLabel;
    [SerializeField] private UnityEngine.UI.Button _buttonBoss;
    [SerializeField] private UIListRow _paletteTemplate;
    [SerializeField] private Transform _paletteRoot;

    [Header("Footer")]
    [SerializeField] private TextMeshProUGUI _status;

    [Header("새 맵 상자")]
    [SerializeField] private GameObject _newBox;
    [SerializeField] private TMP_InputField _newName;
    [SerializeField] private TMP_InputField _newWidth;
    [SerializeField] private TMP_InputField _newHeight;
    [SerializeField] private UnityEngine.UI.Button _buttonNewCreate;
    [SerializeField] private UnityEngine.UI.Button _buttonNewCancel;

    [Header("열기 상자")]
    [SerializeField] private GameObject _openBox;
    [SerializeField] private UIListRow _fileTemplate;
    [SerializeField] private Transform _fileRoot;
    [SerializeField] private UnityEngine.UI.Button _buttonOpenCancel;

    [Header("검사")]
    [SerializeField] private UnityEngine.UI.Button _buttonValidate;
    [SerializeField] private UnityEngine.UI.Button _buttonTestSortie;
    [SerializeField] private GameObject _issueBox;
    [SerializeField] private TextMeshProUGUI _issueTitle;
    [SerializeField] private UIListRow _issueTemplate;
    [SerializeField] private Transform _issueRoot;
    [SerializeField] private UnityEngine.UI.Button _buttonIssueClose;
#pragma warning restore CS0649

    // 층·도구 이름 — 키 ui.mapEditor.layer.<enum>·ui.mapEditor.tool.<enum>, 대체 글자는 여기
    private static readonly string[] LayerNames = { "바닥", "벽", "광석", "표시" };
    private static readonly string[] ToolNames = { "붓", "채우기", "선", "사각형", "채운 사각형", "스포이트", "지우개" };

    private static string LayerName(MapLayerType layer)
        => Localization.Get("ui.mapEditor.layer." + layer, (int)layer < LayerNames.Length ? LayerNames[(int)layer] : layer.ToString());

    private static string ToolName(MapToolType tool)
        => Localization.Get("ui.mapEditor.tool." + tool, (int)tool < ToolNames.Length ? ToolNames[(int)tool] : tool.ToString());

    // 두 번 눌러야 하는 버튼(저장 안 한 변경을 버림) — 지금 한 번 눌린 것
    private enum ArmType { None, Exit, New, Open }

    private readonly List<MapEditorPalette.Entry> _entries = new();
    private readonly List<UIListRow> _paletteRows = new();
    private readonly List<UIListRow> _fileRows = new();
    private readonly List<MapLibrary.Entry> _files = new();
    private readonly List<UIListRow> _issueRows = new();
    private MapLayerType _builtLayer = (MapLayerType)255;
    private ArmType _armed;
    private bool _statusDirty = true;
    private Vector2Int _statusCell;
    private bool _statusHasCursor;
    private bool _validating;

    private void Awake()
    {
        Bind(_buttonNew, () => { if (ConfirmDiscard(ArmType.New)) OpenNewBox(); });
        Bind(_buttonOpen, () => { if (ConfirmDiscard(ArmType.Open)) OpenOpenBox(); });
        Bind(_buttonSave, () => _controller.Save());
        Bind(_buttonUndo, () => _controller.Undo());
        Bind(_buttonRedo, () => _controller.Redo());
        Bind(_buttonGrid, () => _controller.ToggleGrid());
        Bind(_buttonExit, () => { if (ConfirmDiscard(ArmType.Exit)) SceneFlow.LeaveMapEditor(); });
        Bind(_buttonSizeDown, () => _controller.SetBrushSize(_controller.BrushSize - 1));
        Bind(_buttonSizeUp, () => _controller.SetBrushSize(_controller.BrushSize + 1));
        Bind(_buttonCountDown, () => _controller.SetEnemyCount(_controller.EnemyCount - 1));
        Bind(_buttonCountUp, () => _controller.SetEnemyCount(_controller.EnemyCount + 1));
        Bind(_buttonBoss, () => _controller.SetBoss(!_controller.Boss));
        Bind(_buttonNewCreate, OnClickCreate);
        Bind(_buttonNewCancel, CloseBoxes);
        Bind(_buttonOpenCancel, CloseBoxes);
        Bind(_buttonValidate, OnClickValidate);
        Bind(_buttonTestSortie, OnClickTestSortie);
        Bind(_buttonIssueClose, CloseIssues);
        SetLabel(_buttonValidate, Localization.Get("ui.mapEditor.validate", "검사"));
        SetLabel(_buttonTestSortie, Localization.Get("ui.mapEditor.testSortie", "시험 출격"));

        for (int i = 0; _layerButtons != null && i < _layerButtons.Length; i++)
        {
            var layer = (MapLayerType)i;
            Bind(_layerButtons[i], () => _controller.SetLayer(layer));
            SetLabel(_layerButtons[i], LayerName(layer));
        }

        for (int i = 0; _toolButtons != null && i < _toolButtons.Length; i++)
        {
            var tool = (MapToolType)i;
            Bind(_toolButtons[i], () => _controller.SetTool(tool));
            string key = MapEditorController.ToolKey(tool);
            SetLabel(_toolButtons[i], key != null ? Localization.Format("ui.mapEditor.toolWithKey", "{0} ({1})", ToolName(tool), key) : ToolName(tool));
        }

        if (_toolsHeader != null) _toolsHeader.text = Localization.Get("ui.mapEditor.toolsHeader", "도구");
        if (_paletteHeader != null) _paletteHeader.text = Localization.Get("ui.mapEditor.paletteHeader", "팔레트");

        if (_nameInput != null) _nameInput.onEndEdit.AddListener(name => _controller.Rename(name));
        CloseBoxes();
        CloseIssues();
    }

    private void OnEnable()
    {
        if (_controller != null) _controller.OnStateChangedEvent += Refresh;
        if (_controller != null) _controller.OnIssuesChangedEvent += RenderIssues;
        if (_controller != null) _controller.OnCellsChangedEvent += MarkStatusDirty;
        Refresh();
    }

    private void OnDisable()
    {
        if (_controller != null) _controller.OnStateChangedEvent -= Refresh;
        if (_controller != null) _controller.OnIssuesChangedEvent -= RenderIssues;
        if (_controller != null) _controller.OnCellsChangedEvent -= MarkStatusDirty;
        EndValidating(); // 꺼지면 코루틴도 끊긴다
    }

    private void MarkStatusDirty(RectInt _) => _statusDirty = true;

    private static void Bind(UnityEngine.UI.Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }

    private static void SetLabel(UnityEngine.UI.Button button, string text)
    {
        if (button == null) return;
        TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = text;
    }

    private static void SetSelected(UnityEngine.UI.Button button, bool selected)
    {
        if (button == null) return;
        UIButtonStyle style = button.GetComponent<UIButtonStyle>();
        UIButtonKind kind = selected ? UIButtonKind.Primary : UIButtonKind.Secondary;
        if (style != null && style.Kind != kind) style.Kind = kind;
    }

    private void Update()
    {
        UnityEngine.InputSystem.Keyboard k = UnityEngine.InputSystem.Keyboard.current;
        if (k != null && k.escapeKey.wasPressedThisFrame) CloseBoxes();
        RefreshStatus();
    }

    #region 화면

    private void Refresh()
    {
        _statusDirty = true;
        if (_controller == null || _controller.Document == null) return;
        _armed = ArmType.None;

        for (int i = 0; _layerButtons != null && i < _layerButtons.Length; i++) SetSelected(_layerButtons[i], i == (int)_controller.Layer);
        for (int i = 0; _toolButtons != null && i < _toolButtons.Length; i++) SetSelected(_toolButtons[i], i == (int)_controller.Tool);
        SetSelected(_buttonGrid, _controller.ShowGrid);
        SetSelected(_buttonBoss, _controller.Boss);
        if (_buttonUndo != null) _buttonUndo.interactable = _controller.Document.CanUndo;
        if (_buttonRedo != null) _buttonRedo.interactable = _controller.Document.CanRedo;
        if (_sizeLabel != null) _sizeLabel.text = Localization.Format("ui.mapEditor.brushSize", "붓 {0}", _controller.BrushSize);
        if (_countLabel != null) _countLabel.text = Localization.Format("ui.mapEditor.enemyCount", "적 ×{0}", _controller.EnemyCount);
        if (_enemyRow != null) _enemyRow.SetActive(_controller.Layer == MapLayerType.Marker);
        if (_nameInput != null && !_nameInput.isFocused) _nameInput.SetTextWithoutNotify(_controller.Document.Name);

        if (_builtLayer != _controller.Layer)
        {
            _builtLayer = _controller.Layer;
            MapEditorPalette.Build(_builtLayer, _entries);
            UIListRow.EnsureRows(_paletteRows, _paletteTemplate, _paletteRoot, _entries.Count, OnClickPaletteRow);
        }

        MapPaint selected = _controller.LayerPaint(_controller.Layer);
        bool erasing = _controller.Tool == MapToolType.Eraser;
        for (int i = 0; i < _entries.Count && i < _paletteRows.Count; i++)
        {
            MapEditorPalette.Entry e = _entries[i];
            _paletteRows[i].Payload = i;
            _paletteRows[i].Set(e.Icon, e.Name, e.Sub, string.Empty, !erasing && MapEditorPalette.Matches(e, selected));
            ShowSwatch(_paletteRows[i], e);
        }
    }

    // 그림 없는 항목(지형·표시·그림 없는 바닥)은 아이콘 자리에 색 칸. 그림은 그대로 흰색.
    private static void ShowSwatch(UIListRow row, in MapEditorPalette.Entry e)
    {
        Transform t = row.transform.Find("Icon");
        UnityEngine.UI.Image icon = t != null ? t.GetComponent<UnityEngine.UI.Image>() : null;
        if (icon == null) return;
        icon.enabled = true;
        icon.color = e.Icon != null ? Color.white : e.Swatch;
    }

    // 벽 칸 — 기본 아닌 모양이면 그 이름
    private static string WallSuffix(MapDocument doc, Vector2Int c)
    {
        TerrainType t = doc.TerrainAt(c);
        byte id = doc.WallAt(c);
        if (!WallDatabaseSO.IsStyled(t) || id == WallDatabaseSO.DefaultIdFor(t)) return string.Empty;
        WallDefSO def = WallDatabaseSO.Instance != null ? WallDatabaseSO.Instance.Find(id) : null;
        return " · " + (def != null && !string.IsNullOrEmpty(def.DisplayName) ? def.DisplayName : "#" + id);
    }

    // 커서 칸·상태·칸이 바뀐 프레임에만 다시 만든다.
    private void RefreshStatus()
    {
        if (_status == null || _controller == null || _validating) return; // "검사 중…"을 덮지 않는다
        if (!_statusDirty && _statusHasCursor == _controller.HasCursor && _statusCell == _controller.CursorCell) return;
        _statusDirty = false;
        _statusHasCursor = _controller.HasCursor;
        _statusCell = _controller.CursorCell;

        MapDocument doc = _controller.Document;
        if (doc == null) { _status.text = string.Empty; return; }

        string cell = "-";
        if (_controller.HasCursor && doc.Contains(_controller.CursorCell))
        {
            Vector2Int c = _controller.CursorCell;
            MapMarker m = doc.MarkerAt(c);
            uint ore = doc.OreAt(c);
            cell = Localization.Format("ui.mapEditor.statusCell", "({0}, {1}) {2} · 바닥 {3}", c.x, c.y, MapEditorPalette.TerrainName(doc.TerrainAt(c)), doc.FloorAt(c))
                   + WallSuffix(doc, c)
                   + (ore != 0 ? Localization.Format("ui.mapEditor.statusOre", " · 광석 #{0}", ore) : string.Empty)
                   + (m.Kind != MapMarkerType.None ? " · " + MapEditorPalette.MarkerKindName(m.Kind) : string.Empty);
        }

        string file = _controller.FilePath != null ? System.IO.Path.GetFileName(_controller.FilePath) : Localization.Get("ui.mapEditor.unsaved", "저장 안 됨");
        string dirty = _controller.IsDirty ? " *" : string.Empty;
        _status.text = Localization.Format("ui.mapEditor.status", "{0}    |    {1}×{2}    |    기록 {3}/{4}    |    {5}{6}",
            cell, doc.Width, doc.Height, doc.History.UndoCount, doc.History.RedoCount, file, dirty);
    }

    private void OnClickPaletteRow(UIListRow row)
    {
        if (row.Payload is not int index || index < 0 || index >= _entries.Count) return;
        _controller.SetPaint(_entries[index].Paint);
    }

    // 저장 안 한 변경이 있으면 같은 버튼을 한 번 더 눌러야 한다(나가기·새 맵·열기). 다른 상태 변화가 있으면 다시 처음부터.
    private bool ConfirmDiscard(ArmType action)
    {
        if (!_controller.IsDirty || _armed == action)
        {
            _armed = ArmType.None;
            return true;
        }

        _armed = action;
        Toast.Warn(action switch
        {
            ArmType.Exit => Localization.Get("ui.mapEditor.confirmExit", "저장하지 않은 변경이 있습니다 — 한 번 더 누르면 나갑니다"),
            ArmType.New => Localization.Get("ui.mapEditor.confirmNew", "저장하지 않은 변경이 있습니다 — 한 번 더 누르면 새 맵을 만듭니다"),
            _ => Localization.Get("ui.mapEditor.confirmOpen", "저장하지 않은 변경이 있습니다 — 한 번 더 누르면 다른 맵을 엽니다"),
        });
        return false;
    }

    #endregion

    #region 상자

    private void CloseBoxes()
    {
        if (_newBox != null) _newBox.SetActive(false);
        if (_openBox != null) _openBox.SetActive(false);
        if (_controller != null) _controller.InputBlocked = _validating;
    }

    // 상자가 떠 있는 동안 에디터 단축키·칠하기를 막는다.
    private void ShowBox(GameObject box)
    {
        box.SetActive(true);
        if (_controller != null) _controller.InputBlocked = true;
    }

    private void OpenNewBox()
    {
        CloseBoxes();
        if (_newBox == null) return;
        MapDocument doc = _controller.Document;
        if (_newName != null) _newName.text = MapEditorController.DefaultMapName;
        if (_newWidth != null) _newWidth.text = (doc != null ? doc.Width : 96).ToString();
        if (_newHeight != null) _newHeight.text = (doc != null ? doc.Height : 64).ToString();
        ShowBox(_newBox);
    }

    private void OnClickCreate()
    {
        if (!int.TryParse(_newWidth != null ? _newWidth.text : string.Empty, out int w)
            || !int.TryParse(_newHeight != null ? _newHeight.text : string.Empty, out int h))
        {
            Toast.Warn(Localization.Get("ui.mapEditor.sizeNotNumber", "가로·세로는 숫자로 적어 주세요"));
            return;
        }

        string name = _newName != null ? _newName.text : string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            Toast.Warn(Localization.Get("ui.mapEditor.nameEmpty", "맵 이름을 적어 주세요"));
            return;
        }

        if (_controller.NewMap(name, w, h)) CloseBoxes();
    }

    private void OpenOpenBox()
    {
        CloseBoxes();
        if (_openBox == null) return;
        MapLibrary.List(_files);
        if (_files.Count == 0)
        {
            Toast.Show(Localization.Get("ui.mapEditor.noMaps", "저장된 맵이 없습니다"));
            return;
        }

        UIListRow.EnsureRows(_fileRows, _fileTemplate, _fileRoot, _files.Count, OnClickFileRow);
        for (int i = 0; i < _files.Count; i++)
        {
            _fileRows[i].Payload = i;
            _fileRows[i].Set(null, _files[i].FileName, _files[i].BuiltIn ? Localization.Get("ui.mapEditor.builtIn", "내장") : Localization.Get("ui.mapEditor.userMap", "내 맵"), string.Empty, _files[i].Path == _controller.FilePath);
        }
        ShowBox(_openBox);
    }

    private void OnClickFileRow(UIListRow row)
    {
        if (row.Payload is not int index || index < 0 || index >= _files.Count) return;
        if (_controller.Open(_files[index].Path)) CloseBoxes();
    }

    #endregion

    #region 검사

    // 큰 맵(2048²)은 검사가 1초 가까이 멈춘다 — 상태 줄에 "검사 중"을 한 프레임 그린 뒤 돌린다.
    private void OnClickValidate()
    {
        if (_validating) return;
        CloseBoxes();
        StartCoroutine(ValidateNextFrame(false));
    }

    private void OnClickTestSortie()
    {
        if (_validating) return;
        CloseBoxes();
        StartCoroutine(ValidateNextFrame(true));
    }

    private System.Collections.IEnumerator ValidateNextFrame(bool sortie)
    {
        _validating = true;
        _controller.InputBlocked = true; // 검사 전에 칠한 것이 섞이지 않게
        if (_status != null) _status.text = Localization.Get("ui.mapEditor.validating", "검사 중…");
        yield return null;
        yield return new WaitForEndOfFrame();
        EndValidating();
        if (sortie) RunTestSortie();
        else RunValidate();
    }

    // 코루틴이 끝나거나 꺼져서 끊길 때 둘 다.
    private void EndValidating()
    {
        if (!_validating) return;
        _validating = false;
        _statusDirty = true;
        if (_controller != null) _controller.InputBlocked = BoxOpen;
    }

    private bool BoxOpen => (_newBox != null && _newBox.activeSelf) || (_openBox != null && _openBox.activeSelf);

    private void RunValidate()
    {
        bool ok = _controller.Validate();
        int warnings = _controller.Issues.Count - _controller.ErrorCount;
        if (ok && warnings == 0) Toast.Show(Localization.Get("ui.mapEditor.validOk", "문제 없음"));
        else if (ok) Toast.Show(Localization.Format("ui.mapEditor.validWarn", "경고 {0}개 — 출격은 됩니다", warnings));
        else Toast.Warn(Localization.Format("ui.mapEditor.validError", "오류 {0}개 — 시험 출격·출격이 막힙니다", _controller.ErrorCount));
        if (_controller.Issues.Count > 0 && _issueBox != null) _issueBox.SetActive(true);
        else CloseIssues();
    }

    private void RunTestSortie()
    {
        if (_controller.TestSortie()) return;
        if (_controller.Issues.Count > 0 && _issueBox != null) _issueBox.SetActive(true);
    }

    private void CloseIssues()
    {
        if (_issueBox != null) _issueBox.SetActive(false);
    }

    // 결과 목록 — 오류 먼저(검사 순서 그대로), 칸이 있는 줄은 누르면 카메라가 간다.
    private void RenderIssues()
    {
        if (_controller == null) return;
        IReadOnlyList<MapIssue> issues = _controller.Issues;
        int errors = _controller.ErrorCount;

        if (_issueTitle != null)
            _issueTitle.text = issues.Count == 0
                ? Localization.Get("ui.mapEditor.issuesNone", "검사 — 문제 없음")
                : Localization.Format("ui.mapEditor.issuesTitle", "검사 — 오류 {0} · 경고 {1}", errors, issues.Count - errors);

        if (_issueTemplate == null || _issueRoot == null) return;
        UIListRow.EnsureRows(_issueRows, _issueTemplate, _issueRoot, issues.Count, OnClickIssueRow);
        int row = 0;
        for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < issues.Count; i++)
        {
            MapIssue issue = issues[i];
            if (issue.Error != (pass == 0)) continue;

            _issueRows[row].Payload = i;
            _issueRows[row].Set(null, issue.Message, issue.Error ? Localization.Get("ui.mapEditor.error", "오류") : Localization.Get("ui.mapEditor.warning", "경고"), issue.HasCell ? $"{issue.Cell.x}, {issue.Cell.y}" : string.Empty, false);
            row++;
        }

        if (issues.Count == 0) CloseIssues();
    }

    private void OnClickIssueRow(UIListRow row)
    {
        if (row.Payload is int index) _controller.FocusIssue(index);
    }

    #endregion
}
