using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 건설 창 — 건설 모드(<see cref="BuildPlacementController"/>)가 켜져 있는 동안 뜬다. 지을 수 있는 건물을 줄로 늘어놓고, 누르면 고른다.
/// 줄마다 크기·비용(창고 보유/필요)·짓는 시간. 고른 줄은 강조. 아래 줄에 드론 상태와 알릴 말.
/// ESC로 닫히면 건설 모드도 꺼진다. UI 임시(2026-12-01).
/// </summary>
public class PanelBuild : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textHint;
    [SerializeField] private TextMeshProUGUI _textStatus;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _rowRoot;

    [SerializeField] private Color _selectedTextColor = new(1f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color _lackColor = new(1f, 0.45f, 0.4f, 1f);

    [Tooltip("알릴 말이 떠 있는 시간(초).")]
    [SerializeField, Min(0.5f)] private float _messageSeconds = 2.5f;

    private readonly List<UnityEngine.UI.Button> _rows = new();
    private readonly StringBuilder _sb = new();

    private BuildPlacementController _controller;
    private Color _textColor = Color.white;
    private string _message;
    private float _messageUntil;

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }
    }

    private void Start()
    {
        _controller = BuildPlacementController.Current;
        if (_controller == null) return;

        _controller.OnModeChangedEvent += HandleModeChanged;
        _controller.OnSelectionChangedEvent += HandleSelectionChanged;
        _controller.OnMessageEvent += HandleMessage;
    }

    private void OnDestroy()
    {
        if (_controller == null) return;

        _controller.OnModeChangedEvent -= HandleModeChanged;
        _controller.OnSelectionChangedEvent -= HandleSelectionChanged;
        _controller.OnMessageEvent -= HandleMessage;
    }

    private void HandleModeChanged(bool active)
    {
        if (active) Show();
        else Hide();
    }

    private void HandleSelectionChanged(BuildingDataSO _) => Render();

    private void HandleMessage(string message)
    {
        _message = message;
        _messageUntil = Time.unscaledTime + _messageSeconds;
        RenderStatus();
    }

    protected override void OnShow() => Render();

    // ESC로 닫혔다 — 건설 모드도 끈다.
    protected override void OnHide()
    {
        if (_controller != null && _controller.IsActive) _controller.SetActive(false);
    }

    // 보유 개수가 바뀌는 길이 많다(채굴·환불·창고 정리) — 가볍게 주기적으로 다시 그린다.
    private float _nextRender;

    private void Update()
    {
        if (!IsShown) return;

        if (Time.unscaledTime >= _nextRender)
        {
            _nextRender = Time.unscaledTime + 0.5f;
            Render();
        }
        else RenderStatus();
    }

    private void Render()
    {
        if (!IsShown || _controller == null) return;

        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        if (_textTitle != null) _textTitle.text = Localization.Get("ui.build.title", "건설");
        if (_textHint != null)
        {
            _textHint.text = _controller.Selected != null
                ? Localization.Get("ui.build.hintPlace", "좌클릭: 건설 계획   우클릭: 선택 해제")
                : Localization.Get("ui.build.hintPick", "건물을 고르세요. 지은 건물을 클릭하면 업그레이드·철거   우클릭: 닫기");
        }

        IReadOnlyList<BuildingDataSO> catalog = builder.Catalog;
        EnsureRows(catalog.Count);

        Inventory storage = PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Storage : null;

        for (int i = 0; i < _rows.Count; i++)
        {
            bool used = i < catalog.Count && catalog[i] != null;
            _rows[i].gameObject.SetActive(used);
            if (!used) continue;

            BuildingDataSO data = catalog[i];
            BuildingDataSO.Level first = data.GetLevel(1);

            TextMeshProUGUI text = _rows[i].GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = Describe(data, first, storage);
                text.color = data == _controller.Selected ? _selectedTextColor : _textColor;
            }

            // 모자라도 고를 수는 있다 — 놓을 때 까닭을 알린다. 미리 자리를 보고 재료를 모으러 갈 수 있게.
            _rows[i].onClick.RemoveAllListeners();
            _rows[i].onClick.AddListener(() => _controller.Select(_controller.Selected == data ? null : data));
            _rows[i].interactable = first != null;
        }

        RenderStatus();
    }

    private void RenderStatus()
    {
        if (_textStatus == null) return;

        BaseState state = BaseState.Current;
        _sb.Clear();
        _sb.Append(Localization.Get("ui.build.drones", "건설 드론")).Append(' ')
           .Append(state.WorkingCount).Append(" / ").Append(state.DroneCount);

        int waiting = state.WaitingCount;
        if (waiting > 0) _sb.Append("   ").Append(Localization.Get("ui.build.waiting", "대기")).Append(' ').Append(waiting);

        if (!string.IsNullOrEmpty(_message) && Time.unscaledTime < _messageUntil)
            _sb.Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(_lackColor)).Append('>').Append(_message).Append("</color>");

        _textStatus.text = _sb.ToString();
    }

    private string Describe(BuildingDataSO data, BuildingDataSO.Level level, Inventory storage)
    {
        _sb.Clear();
        _sb.Append(data.DisplayName).Append("  ").Append(data.Size).Append('×').Append(data.Size);

        if (level == null) return _sb.ToString();

        _sb.Append("  ").Append(FormatSeconds(level.buildSeconds)).Append('\n');
        AppendCost(_sb, level.cost, storage, _lackColor);

        // 조건이 안 되면 까닭을 붙인다(조립기 Lv2 필요·이미 있음).
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null && !builder.MeetsRequirement(data, out string reason))
            _sb.Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(_lackColor)).Append('>').Append(reason).Append("</color>");

        return _sb.ToString();
    }

    /// <summary>"구리 3/5, 주석 2/2" — 모자란 것은 붉게. 건물 정보 창·제작 창이 같이 쓴다.</summary>
    public static void AppendCost(StringBuilder sb, IReadOnlyList<ItemAmount> cost, Inventory storage, Color lackColor)
    {
        if (cost == null || cost.Count == 0)
        {
            sb.Append(Localization.Get("ui.build.free", "재료 없음"));
            return;
        }

        bool first = true;
        for (int i = 0; i < cost.Count; i++)
        {
            ItemAmount c = cost[i];
            if (!c.IsValid) continue;

            int have = storage != null ? storage.CountOf(c.item.Id) : 0;
            if (!first) sb.Append(", ");
            first = false;

            bool lack = have < c.count;
            if (lack) sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(lackColor)).Append('>');
            sb.Append(c.item.DisplayName).Append(' ').Append(have).Append('/').Append(c.count);
            if (lack) sb.Append("</color>");
        }
    }

    public static string FormatSeconds(double seconds)
    {
        if (seconds < 60) return $"{seconds:0}초";
        if (seconds < 3600) return $"{(int)(seconds / 60)}분 {(int)(seconds % 60)}초";
        return $"{(int)(seconds / 3600)}시간 {(int)(seconds % 3600 / 60)}분";
    }

    private void EnsureRows(int count)
    {
        if (_rowTemplate == null || _rowRoot == null) return;

        while (_rows.Count < count)
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, _rowRoot);
            row.gameObject.SetActive(true);
            _rows.Add(row);
        }
    }
}
