using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 건설 창 — 건설 모드(<see cref="BuildPlacementController"/>)가 켜져 있는 동안 뜬다. 지을 수 있는 건물을 줄로 늘어놓고, 누르면 고른다.
/// 위에 <b>분류 탭</b>(<see cref="BuildingCategoryType"/>) — 카탈로그에 있는 분류만 탭이 된다. 고른 건물이 있으면 그 탭이 열린다.
/// 줄마다 크기·짓는 시간 + 재료 칸(<see cref="CostStrip"/>). 고른 줄은 강조. 아래 줄에 밀린 계획 수(드론 수는 센터타워 창). 못 한 까닭은 토스트(<see cref="Toast"/>).
/// 조건이 안 되는 건물 줄은 검은 덮개(줄 견본의 자식 "Blocked") 위에 까닭, 재료만 모자라면 재료 칸이 붉다.
/// 건설 모드는 B로만 꺼진다 — ESC로 이 창이 닫히지 않는다(<c>_closesOnCancel</c> 끔). UI 임시.
/// </summary>
public class PanelBuild : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textHint;
    [SerializeField] private TextMeshProUGUI _textStatus;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _rowRoot;

    [Header("탭")]
    [Tooltip("탭 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI.")]
    [SerializeField] private UnityEngine.UI.Button _tabTemplate;

    [SerializeField] private RectTransform _tabRoot;

    private readonly List<UnityEngine.UI.Button> _rows = new();
    private readonly List<UnityEngine.UI.Button> _tabs = new();
    private readonly List<BuildingCategoryType> _categories = new();
    private readonly List<BuildingDataSO> _visible = new();
    private BuildingCategoryType _category;
    private bool _categoryChosen;
    private readonly StringBuilder _sb = new();

    private BuildPlacementController _controller;
    private Color _textColor = Color.white;

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }

        if (_tabTemplate != null) _tabTemplate.gameObject.SetActive(false);

        // 처음 건설 모드에 들어갈 때 만들어진다(GarrisonUILoader) — Start를 기다리지 않고 바로 듣는다.
        _controller = BuildPlacementController.Current;
        if (_controller == null) return;

        _controller.OnModeChangedEvent += HandleModeChanged;
        _controller.OnSelectionChangedEvent += HandleSelectionChanged;
        _controller.OnMessageEvent += HandleMessage;
        PanelInventory.OnShownChangedEvent += HandleInventory;
        TutorialDirector.OnStepChangedEvent += HandleTutorialStep;
    }

    private void OnDestroy()
    {
        PanelInventory.OnShownChangedEvent -= HandleInventory;
        TutorialDirector.OnStepChangedEvent -= HandleTutorialStep;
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

    // 창을 연 채 안내 단계가 바뀌면 탭·줄 고리를 바로 다시 정한다(Render가 안 열렸으면 그냥 돌아감).
    private void HandleTutorialStep() => Render();

    // 인벤토리가 열리면 비킨다 — 건설 모드는 켠 채로 그림·입력만. 정보·작업 창도 닫고 고르던 건물은 거둔다.
    private bool _hiddenByInventory;

    private void HandleInventory(bool open)
    {
        _hiddenByInventory = open;
        if (open)
        {
            HideSlot(UIWindowSlot.Info);
            HideSlot(UIWindowSlot.Work);
            if (_controller != null && _controller.Selected != null) _controller.Select(null);
        }

        ApplyInventoryHide();
    }

    private void ApplyInventoryHide()
    {
        if (canvasGroup == null || !IsShown) return;
        canvasGroup.alpha = _hiddenByInventory ? 0f : 1f;
        canvasGroup.blocksRaycasts = !_hiddenByInventory;
        canvasGroup.interactable = !_hiddenByInventory;
    }

    // 까닭은 토스트가 띄운다(컨트롤러가 직접). 여기는 듣기만 남겨 둔다.
    private void HandleMessage(string message) { }

    protected override void OnShow()
    {
        Render();
        ApplyInventoryHide();
    }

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
                ? (_controller.Selected.Rotatable
                    ? Localization.Get("ui.build.hintPlaceRotate", "좌클릭(끌기): 깔기   R: 돌리기   우클릭: 철거·선택 해제")
                    : Localization.Get("ui.build.hintPlace", "좌클릭: 건설 계획   우클릭: 철거·선택 해제"))
                : Localization.Get("ui.build.hintCommand", "건물·기체 클릭: 정보   우클릭(끌기): 철거\n휠: 줌   WASD: 이동");
        }

        RenderTabs(builder.Catalog);

        _visible.Clear();
        foreach (BuildingDataSO d in builder.Catalog)
            if (d != null && d.Category == _category && Shows(d)) _visible.Add(d);

        EnsureRows(_visible.Count);

        CostWallet storage = StorageRoute.LocalWallet; // 비용 = 기지 창고 + 내 개인 창고

        for (int i = 0; i < _rows.Count; i++)
        {
            bool used = i < _visible.Count;
            _rows[i].gameObject.SetActive(used);
            if (!used) continue;

            BuildingDataSO data = _visible[i];
            BuildingDataSO.Level first = data.GetLevel(1);

            TextMeshProUGUI text = _rows[i].GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = Describe(data, first, storage);
                text.color = data == _controller.Selected ? UIPaletteSO.Current.accent : _textColor;
            }

            CostStrip cost = _rows[i].GetComponentInChildren<CostStrip>(true);
            if (cost != null) cost.Set(first != null ? first.cost : null, storage);

            // 조건이 안 되면(조립기 Lv2 필요·이미 있음) 줄을 검게 덮고 까닭을 적는다. 재료만 모자라면 덮지 않는다 — 재료 칸이 붉다.
            bool blocked = !builder.MeetsRequirement(data, out string blockReason);
            RenderBlocked(_rows[i], blocked, blockReason);
            MarkTutorial(_rows[i], data.TutorialTarget);
            if (blocked && _controller.Selected == data) _controller.Select(null);

            // 재료가 모자라도 고를 수는 있다 — 놓을 때 까닭을 알린다. 미리 자리를 보고 재료를 모으러 갈 수 있게.
            _rows[i].onClick.RemoveAllListeners();
            _rows[i].onClick.AddListener(() => _controller.Select(_controller.Selected == data ? null : data));
            _rows[i].interactable = first != null && !blocked;
        }

        RenderStatus();
    }

    private void RenderStatus()
    {
        if (_textStatus == null) return;

        // 드론 수는 센터타워 창에만 — 여기는 지금 놓은 계획이 밀려 있는지만.
        BaseState state = BaseState.Current;
        _sb.Clear();

        int waiting = state.WaitingCount;
        if (waiting > 0) _sb.Append(Localization.Get("ui.build.waiting", "대기")).Append(' ').Append(waiting);

        _textStatus.text = _sb.ToString();
    }

    private string Describe(BuildingDataSO data, BuildingDataSO.Level level, CostWallet storage)
    {
        _sb.Clear();
        _sb.Append(data.DisplayName).Append("  ").Append(data.Size).Append('×').Append(data.Size);

        if (level == null) return _sb.ToString();

        _sb.Append("  ").Append(FormatSeconds(level.buildSeconds));
        return _sb.ToString();
    }

    // 줄 견본의 자식 "Blocked"(검은 덮개 + 글). 없으면 아무것도 안 한다.
    private static void RenderBlocked(UnityEngine.UI.Button row, bool blocked, string reason)
    {
        Transform cover = row.transform.Find(BlockedName);
        if (cover == null) return;

        cover.gameObject.SetActive(blocked);
        if (!blocked) return;

        cover.SetAsLastSibling();
        TextMeshProUGUI text = cover.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text != null) text.text = reason;
    }

    private const string BlockedName = "Blocked";

    // 안내 "이걸 지어라" — 그 건물 줄(BuildingDataSO.TutorialTarget)과 (다른 탭을 보고 있으면) 그 분류 탭에 고리. 고리는 지금 단계 강조와 같을 때만 보인다.
    // 줄·탭은 재사용되니 매번 대상을 다시 정한다.
    private static void MarkTutorial(UnityEngine.UI.Button button, TutorialTargetType target)
    {
        TutorialMarker marker = button.GetComponent<TutorialMarker>();
        if (marker == null)
        {
            if (target == TutorialTargetType.None) return;
            marker = button.gameObject.AddComponent<TutorialMarker>();
        }
        marker.SetTarget(target, 2f);
    }

    /// <summary>지금 안내 단계가 가리키는 건물이 이 분류에 있으면 그 자리, 없으면 None.</summary>
    private static TutorialTargetType TabTarget(IReadOnlyList<BuildingDataSO> catalog, BuildingCategoryType category)
    {
        TutorialStepSO step = TutorialDirector.Current != null ? TutorialDirector.Current.Step : null;
        if (step == null || step.Highlight == TutorialTargetType.None) return TutorialTargetType.None;

        for (int i = 0; i < catalog.Count; i++)
            if (catalog[i] != null && catalog[i].Category == category && catalog[i].TutorialTarget == step.Highlight) return step.Highlight;
        return TutorialTargetType.None;
    }

    #region 탭

    // 타워(센터타워·거점 핵심)는 그 터에 선 것만 — 다른 터의 타워 줄은 짓지도 못하니 감춘다.
    private static bool Shows(BuildingDataSO data) => !BaseBuilder.IsTower(data) || BaseState.Current.Has(data.Id);

    private void RenderTabs(IReadOnlyList<BuildingDataSO> catalog)
    {
        _categories.Clear();
        for (int i = 0; i < catalog.Count; i++)
            if (catalog[i] != null && Shows(catalog[i]) && !_categories.Contains(catalog[i].Category)) _categories.Add(catalog[i].Category);

        // 기타는 맨 뒤.
        _categories.Sort(CompareCategory);

        // 고른 건물이 있으면 그 탭, 아니면 고른 탭, 처음이면 첫 탭.
        if (_controller.Selected != null) _category = _controller.Selected.Category;
        else if (!_categoryChosen || !_categories.Contains(_category)) _category = _categories.Count > 0 ? _categories[0] : BuildingCategoryType.Etc;

        if (_tabTemplate == null || _tabRoot == null) return;

        while (_tabs.Count < _categories.Count)
        {
            UnityEngine.UI.Button tab = Instantiate(_tabTemplate, _tabRoot);
            tab.gameObject.SetActive(true);
            _tabs.Add(tab);
        }

        for (int i = 0; i < _tabs.Count; i++)
        {
            bool used = i < _categories.Count;
            _tabs[i].gameObject.SetActive(used);
            if (!used) continue;

            BuildingCategoryType category = _categories[i];
            bool selected = category == _category;

            TextMeshProUGUI text = _tabs[i].GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = CategoryName(category);
                text.color = selected ? Color.black : _textColor;
            }

            if (_tabs[i].targetGraphic != null) _tabs[i].targetGraphic.color = selected ? UIPaletteSO.Current.buttonPrimary : UIPaletteSO.Current.buttonSecondary;
            MarkTutorial(_tabs[i], selected ? TutorialTargetType.None : TabTarget(catalog, category));

            _tabs[i].onClick.RemoveAllListeners();
            _tabs[i].onClick.AddListener(() => SelectCategory(category));
        }
    }

    private void SelectCategory(BuildingCategoryType category)
    {
        _category = category;
        _categoryChosen = true;

        // 다른 탭으로 가면 고른 건물을 내려놓는다(미리보기가 남지 않게).
        if (_controller.Selected != null && _controller.Selected.Category != category) _controller.Select(null);
        Render();
    }

    private static int CompareCategory(BuildingCategoryType a, BuildingCategoryType b)
    {
        bool aEtc = a == BuildingCategoryType.Etc, bEtc = b == BuildingCategoryType.Etc;
        return aEtc != bEtc ? aEtc.CompareTo(bEtc) : a.CompareTo(b);
    }

    public static string CategoryName(BuildingCategoryType category) => category switch
    {
        BuildingCategoryType.Production => Localization.Get("ui.build.cat.production", "생산"),
        BuildingCategoryType.Logistics => Localization.Get("ui.build.cat.logistics", "운반"),
        BuildingCategoryType.Facility => Localization.Get("ui.build.cat.facility", "시설"),
        BuildingCategoryType.Defense => Localization.Get("ui.build.cat.defense", "방어"),
        _ => Localization.Get("ui.build.cat.etc", "기타"),
    };

    #endregion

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
