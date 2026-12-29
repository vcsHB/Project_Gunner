using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 건설 창 — 건설 모드(<see cref="BuildPlacementController"/>)가 켜져 있는 동안 화면 왼쪽에 좁게 뜬다(U-2).
///
/// | 위→아래 | |
/// |---|---|
/// | 정보 | 고른(커서를 올린) 건물 — 이름·크기·시간, 재료 칸(<see cref="CostStrip"/>), 못 짓는 까닭 |
/// | 분류 탭 | 그림만(<see cref="BuildingCategoryType"/>). 커서를 올리면 분류 이름. 그림 = 슬롯 <c>UI_BuildCat_*</c>, 없으면 그 분류 첫 건물 그림 |
/// | 건물 칸 | 4열(<see cref="GridLayoutGroup"/>). 순서 = <see cref="BuildingDataSO.Order"/> → 목록 순서 |
///
/// 칸 규칙 — 연구가 안 풀린 건물은 아예 안 보인다. 재료가 모자라면 흐리게(고를 수는 있다 — 자리를 미리 보고 모으러 간다).
/// 다른 조건(이미 있음·조립기 Lv 필요)은 검은 덮개(칸 견본의 자식 "Blocked") + 까닭은 정보 칸에.
/// 조작 안내는 화면 가운데 아래 한 줄(<see cref="_hintRoot"/> — 창 부모로 옮겨 단다). 공사 일시정지(P)도 거기.
/// 건설 모드는 B로만 꺼진다 — ESC로 이 창이 닫히지 않는다(<c>_closesOnCancel</c> 끔).
/// </summary>
public class PanelBuild : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;

    [Header("정보")]
    [SerializeField] private TextMeshProUGUI _textInfo;
    [SerializeField] private CostStrip _cost;
    [SerializeField] private TextMeshProUGUI _textReason;
    [SerializeField] private TextMeshProUGUI _textStatus;

    [Header("조작 안내 — 화면 가운데 아래")]
    [Tooltip("안내 줄(바탕 + 글). 열릴 때 창의 부모(캔버스 층)로 옮겨 단다 — 앵커는 그 부모 기준.")]
    [SerializeField] private RectTransform _hintRoot;
    [SerializeField] private TextMeshProUGUI _textHint;

    [Header("칸")]
    [Tooltip("칸 견본. 꺼 둔다. Button + 자식 Icon(Image) + 자식 Blocked(덮개).")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _rowRoot;

    [Header("탭")]
    [Tooltip("탭 견본. 꺼 둔다. Button + 자식 Icon(Image).")]
    [SerializeField] private UnityEngine.UI.Button _tabTemplate;

    [SerializeField] private RectTransform _tabRoot;

    [Tooltip("탭에 커서를 올리면 뜨는 분류 이름.")]
    [SerializeField] private TextMeshProUGUI _tabTooltip;

    [Tooltip("재료가 모자란 칸의 그림 알파.")]
    [SerializeField, Range(0f, 1f)] private float _dimAlpha = 0.35f;

    private readonly List<UnityEngine.UI.Button> _rows = new();
    private readonly List<BuildingDataSO> _rowData = new();
    private readonly List<UnityEngine.UI.Button> _tabs = new();
    private readonly List<BuildingCategoryType> _tabCategory = new();
    private readonly List<BuildingCategoryType> _categories = new();
    private readonly List<BuildingDataSO> _visible = new();
    private readonly List<BuildingDataSO> _sorted = new();
    private BuildingCategoryType _category;
    private bool _categoryChosen;
    private BuildingDataSO _hovered;
    private readonly StringBuilder _sb = new();

    private BuildPlacementController _controller;

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
        if (_tabTemplate != null) _tabTemplate.gameObject.SetActive(false);
        if (_tabTooltip != null) _tabTooltip.gameObject.SetActive(false);

        // 안내 줄은 창 밖(화면 가운데) — 창 부모로 옮긴다. 앵커는 프리팹에서 가운데 아래.
        if (_hintRoot != null && transform.parent != null)
        {
            _hintRoot.SetParent(transform.parent, false);
            _hintRoot.gameObject.SetActive(false);
        }

        // 처음 건설 모드에 들어갈 때 만들어진다(GarrisonUILoader) — Start를 기다리지 않고 바로 듣는다.
        _controller = BuildPlacementController.Current;
        if (_controller == null) return;

        _controller.OnModeChangedEvent += HandleModeChanged;
        _controller.OnSelectionChangedEvent += HandleSelectionChanged;
        PanelInventory.OnShownChangedEvent += HandleInventory;
        TutorialDirector.OnStepChangedEvent += HandleTutorialStep;
    }

    private void OnDestroy()
    {
        PanelInventory.OnShownChangedEvent -= HandleInventory;
        TutorialDirector.OnStepChangedEvent -= HandleTutorialStep;
        if (_hintRoot != null && _hintRoot.parent != transform) Destroy(_hintRoot.gameObject);
        if (_controller == null) return;

        _controller.OnModeChangedEvent -= HandleModeChanged;
        _controller.OnSelectionChangedEvent -= HandleSelectionChanged;
    }

    private void HandleModeChanged(bool active)
    {
        if (active) Show();
        else Hide();
    }

    private void HandleSelectionChanged(BuildingDataSO _) => Render();

    // 창을 연 채 안내 단계가 바뀌면 탭·칸 고리를 바로 다시 정한다(Render가 안 열렸으면 그냥 돌아감).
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
        if (_hintRoot != null) _hintRoot.gameObject.SetActive(IsShown && !_hiddenByInventory);
        if (canvasGroup == null || !IsShown) return;
        canvasGroup.alpha = _hiddenByInventory ? 0f : 1f;
        canvasGroup.blocksRaycasts = !_hiddenByInventory;
        canvasGroup.interactable = !_hiddenByInventory;
    }

    protected override void OnShow()
    {
        Render();
        ApplyInventoryHide();
    }

    // ESC로 닫혔다 — 건설 모드도 끈다.
    protected override void OnHide()
    {
        _hovered = null;
        if (_tabTooltip != null) _tabTooltip.gameObject.SetActive(false);
        if (_hintRoot != null) _hintRoot.gameObject.SetActive(false);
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
        else
        {
            RenderStatus();
            RenderHint();
        }
    }

    private void Render()
    {
        if (!IsShown || _controller == null) return;

        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        if (_textTitle != null) _textTitle.text = Localization.Get("ui.build.title", "건설");

        SortCatalog(builder.Catalog);
        RenderTabs();

        _visible.Clear();
        foreach (BuildingDataSO d in _sorted)
            if (d.Category == _category) _visible.Add(d);

        EnsureRows(_visible.Count);

        CostWallet storage = StorageRoute.LocalWallet; // 비용 = 기지 창고 + 내 개인 창고
        UIPaletteSO palette = UIPaletteSO.Current;

        _rowData.Clear();
        for (int i = 0; i < _rows.Count; i++)
        {
            bool used = i < _visible.Count;
            _rows[i].gameObject.SetActive(used);
            if (!used) { _rowData.Add(null); continue; }

            BuildingDataSO data = _visible[i];
            _rowData.Add(data);
            BuildingDataSO.Level first = data.GetLevel(1);

            bool blocked = !builder.MeetsRequirement(data, out _);
            bool afford = BaseBuilder.CanAfford(storage, first);
            bool selected = data == _controller.Selected;

            Image icon = IconOf(_rows[i]);
            if (icon != null)
            {
                icon.sprite = BuildingPreviewCache.Icon(data, out Color tint);
                icon.preserveAspect = true;
                tint.a *= afford || blocked ? 1f : _dimAlpha;
                icon.color = tint;
            }

            if (_rows[i].targetGraphic != null) _rows[i].targetGraphic.color = selected ? palette.rowSelected : palette.rowNormal;

            RenderBlocked(_rows[i], blocked);
            MarkTutorial(_rows[i], data.TutorialTarget);
            if (blocked && selected) _controller.Select(null);

            // 재료가 모자라도 고를 수는 있다 — 놓을 때 까닭을 알린다. 막힌 칸은 까닭만(정보 칸).
            _rows[i].onClick.RemoveAllListeners();
            _rows[i].onClick.AddListener(() => ClickRow(data));
            _rows[i].interactable = first != null;
        }

        // 탭이 바뀌어 칸이 다른 건물을 보이면 떠남이 안 온다 — 보이는 목록에 없으면 내려놓는다.
        if (_hovered != null && !_visible.Contains(_hovered)) _hovered = null;

        RenderInfo(builder, storage);
        RenderStatus();
        RenderHint();
    }

    private void ClickRow(BuildingDataSO data)
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null && !builder.MeetsRequirement(data, out string reason))
        {
            Toast.Warn(reason);
            return;
        }

        _controller.Select(_controller.Selected == data ? null : data);
    }

    // 정보 칸 — 커서를 올린 건물, 없으면 고른 건물.
    private void RenderInfo(BaseBuilder builder, CostWallet storage)
    {
        BuildingDataSO data = _hovered != null ? _hovered : _controller.Selected;
        BuildingDataSO.Level first = data != null ? data.GetLevel(1) : null;
        UIPaletteSO palette = UIPaletteSO.Current;

        if (_textInfo != null)
        {
            if (data == null)
            {
                _textInfo.text = Localization.Get("ui.build.pick", "지을 건물을 고르세요");
                _textInfo.color = palette.textDim;
            }
            else
            {
                _sb.Clear();
                _sb.Append("<size=22>").Append(data.DisplayName).Append("</size>\n")
                   .Append(data.Size).Append('×').Append(data.Size);
                if (first != null) _sb.Append("   ").Append(FormatSeconds(first.buildSeconds));
                _textInfo.text = _sb.ToString();
                _textInfo.color = data == _controller.Selected ? palette.accent : palette.text;
            }
        }

        if (_cost != null)
        {
            _cost.gameObject.SetActive(first != null);
            if (first != null) _cost.Set(first.cost, storage);
        }

        if (_textReason != null)
        {
            string reason = null;
            // 조건 까닭이 먼저, 조건이 되면 재료.
            if (data != null && builder.MeetsRequirement(data, out reason) && first != null && !BaseBuilder.CanAfford(storage, first))
                reason = Localization.Get("ui.build.short", "재료가 모자랍니다");

            _textReason.text = reason ?? string.Empty;
            _textReason.color = palette.bad;
        }
    }

    private void RenderStatus()
    {
        if (_textStatus == null) return;

        // 드론 수는 센터타워 창에만 — 여기는 지금 놓은 계획이 밀려 있는지, 공사가 멈췄는지만.
        BaseState state = BaseState.Current;
        _sb.Clear();

        int waiting = state.WaitingCount;
        if (waiting > 0) _sb.Append(Localization.Get("ui.build.waiting", "대기")).Append(' ').Append(waiting);
        if (state.IsWorkPaused)
        {
            if (_sb.Length > 0) _sb.Append("   ");
            _sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.warn)).Append('>')
               .Append(Localization.Get("ui.build.paused", "공사 멈춤")).Append("</color>");
        }

        _textStatus.text = _sb.ToString();
    }

    // 짧게 — 이동(WASD)·줌(휠)은 적지 않는다.
    private void RenderHint()
    {
        if (_textHint == null || _controller == null) return;

        BuildingDataSO selected = _controller.Selected;
        string pause = BaseState.Current.IsWorkPaused
            ? Localization.Get("ui.build.hintResume", "P 공사 잇기")
            : Localization.Get("ui.build.hintPause", "P 공사 멈춤");

        string line = selected == null
            ? Localization.Get("ui.build.hintCommand2", "클릭 정보   우클릭(끌기) 철거")
            : selected.Rotatable
                ? Localization.Get("ui.build.hintPlaceRotate2", "좌클릭(끌기) 깔기   R 돌리기   우클릭 취소")
                : Localization.Get("ui.build.hintPlace2", "좌클릭 짓기   우클릭 취소");

        _textHint.text = line + "   " + pause;
    }

    // 칸 견본의 자식 "Blocked"(검은 덮개). 없으면 아무것도 안 한다.
    private static void RenderBlocked(UnityEngine.UI.Button row, bool blocked)
    {
        Transform cover = row.transform.Find(BlockedName);
        if (cover == null) return;

        cover.gameObject.SetActive(blocked);
        if (blocked) cover.SetAsLastSibling();
    }

    private const string BlockedName = "Blocked";
    private const string IconName = "Icon";

    private static Image IconOf(UnityEngine.UI.Button button)
    {
        Transform t = button.transform.Find(IconName);
        return t != null ? t.GetComponent<Image>() : null;
    }

    // 안내 "이걸 지어라" — 그 건물 칸(BuildingDataSO.TutorialTarget)과 (다른 탭을 보고 있으면) 그 분류 탭에 고리. 고리는 지금 단계 강조와 같을 때만 보인다.
    // 칸·탭은 재사용되니 매번 대상을 다시 정한다.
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
    private TutorialTargetType TabTarget(BuildingCategoryType category)
    {
        TutorialStepSO step = TutorialDirector.Current != null ? TutorialDirector.Current.Step : null;
        if (step == null || step.Highlight == TutorialTargetType.None) return TutorialTargetType.None;

        for (int i = 0; i < _sorted.Count; i++)
            if (_sorted[i].Category == category && _sorted[i].TutorialTarget == step.Highlight) return step.Highlight;
        return TutorialTargetType.None;
    }

    #region 목록

    // 보이는 건물 — 연구가 안 풀린 것은 빼고, 타워(센터타워·거점 핵심)는 그 터에 선 것만. 순서 = Order → 목록 순서.
    private void SortCatalog(IReadOnlyList<BuildingDataSO> catalog)
    {
        _sorted.Clear();
        for (int i = 0; i < catalog.Count; i++)
        {
            BuildingDataSO d = catalog[i];
            if (d == null || !Shows(d)) continue;

            int at = _sorted.Count;
            while (at > 0 && _sorted[at - 1].Order > d.Order) at--; // 안정 삽입 — 같은 Order는 목록 순서
            _sorted.Insert(at, d);
        }
    }

    private static bool Shows(BuildingDataSO data)
    {
        if (BaseBuilder.IsTower(data)) return BaseState.Current.Has(data.Id);
        return !TechEffects.IsLocked(data, 1, out _);
    }

    #endregion

    #region 탭

    private void RenderTabs()
    {
        _categories.Clear();
        for (int i = 0; i < _sorted.Count; i++)
            if (!_categories.Contains(_sorted[i].Category)) _categories.Add(_sorted[i].Category);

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
            int index = _tabs.Count;
            AddHover(tab.gameObject, () => ShowTabTooltip(index), HideTabTooltip);
            _tabs.Add(tab);
            _tabCategory.Add(BuildingCategoryType.Etc);
        }

        UIPaletteSO palette = UIPaletteSO.Current;
        for (int i = 0; i < _tabs.Count; i++)
        {
            bool used = i < _categories.Count;
            _tabs[i].gameObject.SetActive(used);
            if (!used) continue;

            BuildingCategoryType category = _categories[i];
            _tabCategory[i] = category;
            bool selected = category == _category;

            Image icon = IconOf(_tabs[i]);
            if (icon != null)
            {
                icon.sprite = CategoryIcon(category, out Color tint);
                icon.preserveAspect = true;
                icon.color = tint;
            }

            if (_tabs[i].targetGraphic != null) _tabs[i].targetGraphic.color = selected ? palette.buttonPrimary : palette.buttonSecondary;
            MarkTutorial(_tabs[i], selected ? TutorialTargetType.None : TabTarget(category));

            _tabs[i].onClick.RemoveAllListeners();
            _tabs[i].onClick.AddListener(() => SelectCategory(category));
        }
    }

    /// <summary>탭 그림 — 슬롯 <c>UI_BuildCat_{분류}</c>, 없으면 그 분류 첫 건물 그림.</summary>
    private Sprite CategoryIcon(BuildingCategoryType category, out Color tint)
    {
        tint = Color.white;
        Sprite art = ArtSlotTableSO.GetArt("UI_BuildCat_" + category);
        if (art != null) return art;

        for (int i = 0; i < _sorted.Count; i++)
            if (_sorted[i].Category == category) return BuildingPreviewCache.Icon(_sorted[i], out tint);
        return null;
    }

    private void ShowTabTooltip(int index)
    {
        if (_tabTooltip == null || index >= _tabs.Count || !_tabs[index].gameObject.activeSelf) return;

        RectTransform over = (RectTransform)_tabs[index].transform;
        _tabTooltip.text = CategoryName(_tabCategory[index]);
        _tabTooltip.gameObject.SetActive(true);
        _tabTooltip.transform.position = over.position + new Vector3(0f, over.rect.height * over.lossyScale.y * 0.5f, 0f);
    }

    private void HideTabTooltip()
    {
        if (_tabTooltip != null) _tabTooltip.gameObject.SetActive(false);
    }

    // 올라옴/떠남만 받는다 — EventTrigger는 스크롤·끌기까지 삼켜 ScrollRect 휠이 막힌다. 꺼질 때도 떠남(UIHover.OnDisable).
    private static void AddHover(GameObject go, System.Action enter, System.Action exit)
    {
        UIHover hover = go.GetComponent<UIHover>();
        if (hover == null) hover = go.AddComponent<UIHover>();
        hover.OnHoverEvent += (_, over) => { if (over) enter(); else exit(); };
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
            int index = _rows.Count;
            AddHover(row.gameObject, () => HoverRow(index, true), () => HoverRow(index, false));
            _rows.Add(row);
        }
    }

    // 칸에 커서 — 정보 칸이 그 건물을 보인다. 벗어나면 고른 건물로(다른 칸에 이미 올라갔으면 그대로).
    private void HoverRow(int index, bool over)
    {
        BuildingDataSO data = index >= 0 && index < _rowData.Count ? _rowData[index] : null;
        if (over) _hovered = data;
        else if (data == null || data == _hovered) _hovered = null;
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null) RenderInfo(builder, StorageRoute.LocalWallet);
    }
}
