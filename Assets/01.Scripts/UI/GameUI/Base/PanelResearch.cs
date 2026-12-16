using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 연구 창 — <see cref="ResearchLab"/>의 "열기". 구역:
///
/// | 구역 | 내용 |
/// |---|---|
/// | 탭 | 페이지 셋(<see cref="TechPageType"/>) |
/// | 트리 | 노드 = 편집기에서 놓은 자리(<see cref="TechNodeSO.Position"/>), 같은 페이지 선행 = 선. 끌어서 움직인다(ScrollRect) |
/// | 오른쪽 | 고른 노드 — 설명·다음 단계 효과·선행(✓/✗)·"연구" 줄(비용) + 진행 중 연구(취소) |
///
/// 노드 색 = 상태(잠김·걸 수 있음·연구 중·열림·최대). 줄 견본(<see cref="_rowTemplate"/>)은 탭·연구 줄·진행 줄이 같이 쓴다.
/// </summary>
public class PanelResearch : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textMessage;
    [SerializeField] private TextMeshProUGUI _textDetail;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI + CostStrip.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _tabRoot;
    [SerializeField] private RectTransform _actionRoot;
    [SerializeField] private RectTransform _jobRoot;

    [Header("트리")]
    [Tooltip("ScrollRect의 Content. 왼쪽 위 기준.")]
    [SerializeField] private RectTransform _treeContent;

    [Tooltip("노드 견본. 꺼 둔다. Button + Image + 자식 TextMeshProUGUI.")]
    [SerializeField] private UnityEngine.UI.Button _nodeTemplate;

    [Tooltip("선 견본. 꺼 둔다. Image.")]
    [SerializeField] private UnityEngine.UI.Image _lineTemplate;

    [SerializeField] private Vector2 _treeMargin = new(140f, 80f);

    [Header("노드 색")]
    [SerializeField] private Color _colorLocked = new(0.2f, 0.21f, 0.24f, 1f);
    [SerializeField] private Color _colorAvailable = new(0.24f, 0.33f, 0.45f, 1f);
    [SerializeField] private Color _colorRunning = new(0.45f, 0.38f, 0.15f, 1f);
    [SerializeField] private Color _colorOpened = new(0.2f, 0.42f, 0.27f, 1f);
    [SerializeField] private Color _colorMaxed = new(0.16f, 0.32f, 0.2f, 1f);
    [SerializeField] private Color _colorLine = new(0.5f, 0.52f, 0.58f, 0.8f);

    [SerializeField, Min(1f)] private float _closeDistance = 5f;

    private readonly List<UnityEngine.UI.Button> _tabs = new();
    private readonly List<UnityEngine.UI.Button> _actionRows = new();
    private readonly List<UnityEngine.UI.Button> _jobRows = new();
    private readonly Dictionary<TechNodeSO, UnityEngine.UI.Button> _nodes = new();
    private readonly List<UnityEngine.UI.Image> _lines = new();
    private readonly StringBuilder _sb = new();

    private ResearchLab _lab;
    private TechPageType _page;
    private TechPageType _builtPage = (TechPageType)(-1);
    private TechNodeSO _selected;
    private string _message;
    private Color _textColor = Color.white;
    private float _refreshTimer;

    private static CostWallet Wallet => StorageRoute.LocalWallet;
    private static ResearchState State => BaseState.Current.Research;

    private static readonly TechPageType[] Pages = { TechPageType.Construction, TechPageType.Weapon, TechPageType.Augment };

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }

        if (_nodeTemplate != null) _nodeTemplate.gameObject.SetActive(false);
        if (_lineTemplate != null) _lineTemplate.gameObject.SetActive(false);

        ResearchState.OnLevelsChangedEvent += HandleChanged;
        ResearchState.OnJobsChangedEvent += HandleChanged;
    }

    private void OnDestroy()
    {
        ResearchState.OnLevelsChangedEvent -= HandleChanged;
        ResearchState.OnJobsChangedEvent -= HandleChanged;
    }

    public void Open(ResearchLab lab)
    {
        _lab = lab;
        _message = null;

        if (IsShown) Render();
        else Show();
    }

    protected override void OnShow() => Render();

    private void HandleChanged()
    {
        if (IsShown) Render();
    }

    private void Update()
    {
        if (!IsShown) return;

        Player mecha = PlayerPilot.LocalMecha;
        if (_lab == null || !_lab.Building.IsOperational
            || (mecha != null && ((Vector2)mecha.transform.position - _lab.InteractPosition).sqrMagnitude > _closeDistance * _closeDistance))
        {
            Hide();
            return;
        }

        // 진행률이 흐른다.
        if (State.Jobs.Count == 0) return;
        _refreshTimer -= Time.unscaledDeltaTime;
        if (_refreshTimer > 0f) return;
        _refreshTimer = 0.25f;

        RenderNodes();
        RenderJobs();
    }

    #region 그리기

    private void Render()
    {
        if (_lab == null) return;

        if (_textTitle != null) _textTitle.text = $"{Localization.Get("ui.research.title", "연구")} — {Localization.Get("ui.research.slots", "동시 연구")} {State.Jobs.Count}/{_lab.Slots}";
        if (_textMessage != null) _textMessage.text = _message ?? Localization.Get("ui.research.hint", "노드를 골라 연구합니다. 연구는 기지 전체에 열립니다.");

        RenderTabs();
        if (_builtPage != _page) BuildTree();
        if (_selected == null || _selected.Page != _page) _selected = FirstOf(_page);

        RenderNodes();
        RenderDetail();
        RenderJobs();
    }

    private void RenderTabs()
    {
        EnsureRows(_tabs, _tabRoot, Pages.Length, HandleTab);

        for (int i = 0; i < _tabs.Count; i++)
        {
            // 줄 견본은 세로 목록용 — 탭은 가로로 고정 폭.
            UnityEngine.UI.LayoutElement layout = _tabs[i].GetComponent<UnityEngine.UI.LayoutElement>();
            if (layout != null) { layout.preferredWidth = 220f; layout.minWidth = 220f; layout.preferredHeight = 44f; layout.minHeight = 44f; }

            TechPageType page = Pages[i];
            int opened = 0, total = 0;
            IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
            for (int n = 0; n < all.Count; n++)
            {
                if (all[n].Page != page) continue;
                total++;
                if (State.LevelOf(all[n]) > 0) opened++;
            }

            string label = $"{PageName(page)}  <size=80%>{opened}/{total}</size>";
            SetRow(_tabs[i], page == _page ? $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.accent)}>{label}</color>" : label, true, null);
        }
    }

    private void BuildTree()
    {
        _builtPage = _page;

        foreach (UnityEngine.UI.Button b in _nodes.Values) if (b != null) Destroy(b.gameObject);
        _nodes.Clear();
        for (int i = 0; i < _lines.Count; i++) if (_lines[i] != null) Destroy(_lines[i].gameObject);
        _lines.Clear();

        if (_treeContent == null || _nodeTemplate == null) return;

        Vector2 size = (_nodeTemplate.transform as RectTransform).sizeDelta;
        Vector2 max = Vector2.zero;

        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO node = all[i];
            if (node.Page != _page) continue;

            // 선을 먼저(노드 밑에 깔린다).
            for (int p = 0; p < node.Prereqs.Count; p++)
            {
                TechNodeSO from = node.Prereqs[p].node;
                if (from != null && from.Page == _page) AddLine(Center(from), Center(node));
            }

            max = Vector2.Max(max, node.Position + size);
        }

        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO node = all[i];
            if (node.Page != _page) continue;

            UnityEngine.UI.Button button = Instantiate(_nodeTemplate, _treeContent);
            button.gameObject.SetActive(true);
            button.name = $"Node_{node.Id}";
            RectTransform rt = button.transform as RectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(node.Position.x, -node.Position.y) + new Vector2(_treeMargin.x * 0.5f, -_treeMargin.y * 0.5f);
            button.onClick.AddListener(() => Select(node));
            _nodes[node] = button;
        }

        _treeContent.sizeDelta = max + _treeMargin;
        _treeContent.anchoredPosition = Vector2.zero;
    }

    private Vector2 Center(TechNodeSO node)
    {
        Vector2 size = (_nodeTemplate.transform as RectTransform).sizeDelta;
        return new Vector2(node.Position.x + size.x * 0.5f, -(node.Position.y + size.y * 0.5f)) + new Vector2(_treeMargin.x * 0.5f, -_treeMargin.y * 0.5f);
    }

    private void AddLine(Vector2 a, Vector2 b)
    {
        if (_lineTemplate == null) return;

        UnityEngine.UI.Image line = Instantiate(_lineTemplate, _treeContent);
        line.gameObject.SetActive(true);
        line.color = _colorLine;
        line.raycastTarget = false;

        RectTransform rt = line.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = a;
        Vector2 d = b - a;
        rt.sizeDelta = new Vector2(d.magnitude, 4f);
        rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        rt.SetAsFirstSibling();
        _lines.Add(line);
    }

    private void RenderNodes()
    {
        foreach (KeyValuePair<TechNodeSO, UnityEngine.UI.Button> pair in _nodes)
        {
            TechNodeSO node = pair.Key;
            UnityEngine.UI.Button button = pair.Value;
            int level = State.LevelOf(node);
            ResearchJob job = State.FindJob(node.Id);

            Color color;
            if (job != null) color = _colorRunning;
            else if (level >= node.MaxLevel) color = _colorMaxed;
            else if (level > 0) color = _colorOpened;
            else if (TechEffects.PrereqsMet(node)) color = _colorAvailable;
            else color = _colorLocked;

            UnityEngine.UI.Image image = button.targetGraphic as UnityEngine.UI.Image;
            if (image != null) image.color = node == _selected ? Color.Lerp(color, UIPaletteSO.Current.accent, 0.35f) : color;

            _sb.Clear();
            _sb.Append(node.DisplayName).Append('\n').Append("<size=80%>");
            if (job != null) _sb.Append((job.Progress * 100f).ToString("0")).Append("%  ").Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)));
            else if (node.IsBarrier && level == 0) _sb.Append(Localization.Get("ui.research.barrierShort", "앞 줄")).Append(' ').Append(TechEffects.CountOpenedBefore(node)).Append('/').Append(node.BarrierCount);
            else _sb.Append(level).Append(" / ").Append(node.MaxLevel);
            _sb.Append("</size>");

            TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = node.IsBarrier ? $"◆ {_sb}" : _sb.ToString();
                text.color = color == _colorLocked ? UIPaletteSO.Current.textDim : _textColor;
            }
        }
    }

    private void RenderDetail()
    {
        TechNodeSO node = _selected;
        _sb.Clear();

        if (node == null)
        {
            if (_textDetail != null) _textDetail.text = Localization.Get("ui.research.empty", "노드가 없습니다");
            EnsureRows(_actionRows, _actionRoot, 0, HandleAction);
            return;
        }

        int level = State.LevelOf(node);
        _sb.Append("<b>").Append(node.DisplayName).Append("</b>   ").Append(level).Append(" / ").Append(node.MaxLevel).Append('\n');
        if (!string.IsNullOrEmpty(node.Description)) _sb.Append("<size=85%>").Append(node.Description).Append("</size>\n");

        if (node.IsBarrier)
            _sb.Append(Mark(TechEffects.CountOpenedBefore(node) >= node.BarrierCount)).Append(' ')
               .Append(string.Format(Localization.Get("ui.research.barrier", "앞 줄 {0}/{1} 열기"), TechEffects.CountOpenedBefore(node), node.BarrierCount)).Append('\n');

        for (int i = 0; i < node.Prereqs.Count; i++)
        {
            TechPrereq p = node.Prereqs[i];
            if (p.node == null) continue;
            int need = Mathf.Max(1, p.level);
            _sb.Append(Mark(State.LevelOf(p.node) >= need)).Append(' ');
            if (p.node.Page != node.Page) _sb.Append(PageName(p.node.Page)).Append(" · ");
            _sb.Append(p.node.DisplayName);
            if (need > 1) _sb.Append(' ').Append(need);
            _sb.Append('\n');
        }

        // 지금까지 연 효과 / 다음 단계 효과.
        if (level > 0)
        {
            _sb.Append('\n').Append(Localization.Get("ui.research.current", "지금")).Append('\n');
            for (int l = 1; l <= level; l++) AppendEffects(node.GetLevel(l));
        }

        TechLevel next = node.GetLevel(level + 1);
        if (next != null)
        {
            _sb.Append('\n').Append(Localization.Get("ui.research.next", "다음 단계")).Append(' ').Append(level + 1)
               .Append("  ").Append(PanelBuild.FormatSeconds(next.seconds));
            if (next.requiredLabLevel > 1) _sb.Append("  ").Append(Localization.Get("ui.research.labLevel", "연구소")).Append(" Lv").Append(next.requiredLabLevel);
            _sb.Append('\n');
            AppendEffects(next);
        }

        if (_textDetail != null) _textDetail.text = _sb.ToString();

        // "연구" 줄 — 비용 칸.
        EnsureRows(_actionRows, _actionRoot, 1, HandleAction);
        if (next == null)
        {
            SetRow(_actionRows[0], Localization.Get("ui.workshop.maxed", "최대 단계"), false, null);
            return;
        }

        string reason = _lab.BlockReason(node, Wallet);
        string label = reason == null
            ? $"{Localization.Get("ui.research.start", "연구")} {level + 1}"
            : $"{Localization.Get("ui.research.start", "연구")} {level + 1}   <size=80%><color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)}>{reason}</color></size>";
        SetRow(_actionRows[0], label, reason == null, next.cost);
    }

    private void AppendEffects(TechLevel level)
    {
        if (level == null) return;
        for (int i = 0; i < level.effects.Count; i++)
        {
            string text = Describe(level.effects[i]);
            if (!string.IsNullOrEmpty(text)) _sb.Append("  · ").Append(text).Append('\n');
        }
    }

    private void RenderJobs()
    {
        List<ResearchJob> jobs = State.Jobs;
        EnsureRows(_jobRows, _jobRoot, jobs.Count, HandleJob);

        for (int i = 0; i < _jobRows.Count; i++)
        {
            bool used = i < jobs.Count;
            _jobRows[i].gameObject.SetActive(used);
            if (!used) continue;

            ResearchJob job = jobs[i];
            TechNodeSO node = TechNodeSO.Find(job.nodeId);

            _sb.Clear();
            _sb.Append(node != null ? node.DisplayName : $"#{job.nodeId}").Append(' ').Append(job.targetLevel)
               .Append("  ").Append((job.Progress * 100f).ToString("0")).Append("%  ")
               .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)))
               .Append("   <size=80%>").Append(Localization.Get("ui.fab.clickCancel", "눌러서 취소")).Append("</size>");

            SetRow(_jobRows[i], _sb.ToString(), true, null);
        }
    }

    #endregion

    #region 누르기

    private void HandleTab(UnityEngine.UI.Button row)
    {
        int index = _tabs.IndexOf(row);
        if (index < 0) return;

        _page = Pages[index];
        _selected = null;
        Render();
    }

    private void Select(TechNodeSO node)
    {
        _selected = node;
        _message = null;
        Render();
    }

    private void HandleAction(UnityEngine.UI.Button row)
    {
        if (_selected == null) return;

        _message = _lab.StartResearch(_selected, Wallet, out string reason) ? null : reason;
        if (_message != null) Toast.Warn(_message);
        Render();
    }

    private void HandleJob(UnityEngine.UI.Button row)
    {
        int index = _jobRows.IndexOf(row);
        if (index < 0 || index >= State.Jobs.Count) return;

        _lab.Cancel(State.Jobs[index], Wallet);
        Render();
    }

    #endregion

    #region 글

    public static string PageName(TechPageType page) => page switch
    {
        TechPageType.Construction => Localization.Get("ui.research.page.Construction", "건설"),
        TechPageType.Weapon => Localization.Get("ui.research.page.Weapon", "무기"),
        TechPageType.Augment => Localization.Get("ui.research.page.Augment", "증강"),
        _ => page.ToString(),
    };

    /// <summary>효과 한 줄 — "제작법: Burster", "작업장 Lv2", "피해량 +3%".</summary>
    public static string Describe(TechEffect fx)
    {
        switch (fx.type)
        {
            case TechEffectType.Recipe:
                return fx.recipe != null && fx.recipe.Output != null
                    ? $"{Localization.Get("ui.research.fx.recipe", "제작법")}: {fx.recipe.Output.DisplayName}"
                    : null;
            case TechEffectType.Building:
                if (fx.building == null) return null;
                return fx.buildingLevel <= 1
                    ? $"{Localization.Get("ui.research.fx.building", "건물")}: {fx.building.DisplayName}"
                    : $"{fx.building.DisplayName} Lv{fx.buildingLevel}";
            case TechEffectType.Upgrade:
                return string.Format(Localization.Get("ui.research.fx.upgrade", "개량 {0} {1}단계까지"),
                    fx.upgrade != null ? fx.upgrade.DisplayName : Localization.Get("ui.research.fx.allUpgrades", "전부"), fx.upgradeLevel);
            case TechEffectType.AgentStat:
                return fx.agent.IsValid ? $"{ItemText.StatName(fx.agent.type)} {Signed(fx.agent.value, fx.agent.mode)}" : null;
            case TechEffectType.WeaponStat:
                return fx.weapon.IsValid ? $"{Localization.Get("ui.research.fx.allWeapons", "모든 무기")} {ItemText.StatName(fx.weapon.type)} {Signed(fx.weapon.value, fx.weapon.mode)}" : null;
            case TechEffectType.CraftTime:
                return string.Format(Localization.Get("ui.research.fx.craftTime", "제작·가공 시간 −{0}%"), (fx.permille / 10f).ToString("0.#"));
            default:
                return null;
        }
    }

    private static string Signed(float value, ModifierMode mode)
    {
        string sign = value >= 0f ? "+" : string.Empty;
        return mode == ModifierMode.Percent ? $"{sign}{value * 100f:0.#}%" : $"{sign}{value:0.##}";
    }

    private static string Mark(bool ok)
        => ok ? $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.good)}>✓</color>"
              : $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)}>×</color>";

    #endregion

    private static TechNodeSO FirstOf(TechPageType page)
    {
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        TechNodeSO best = null;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Page != page) continue;
            if (best == null || all[i].Tier < best.Tier || (all[i].Tier == best.Tier && all[i].Position.x < best.Position.x)) best = all[i];
        }
        return best;
    }

    private void SetRow(UnityEngine.UI.Button row, string label, bool interactable, IReadOnlyList<ItemAmount> cost)
    {
        row.gameObject.SetActive(true);
        row.interactable = interactable;

        TextMeshProUGUI text = row.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text != null)
        {
            text.text = label;
            text.color = interactable ? _textColor : UIPaletteSO.Current.textDim;
        }

        CostStrip strip = row.GetComponentInChildren<CostStrip>(true);
        if (strip != null)
        {
            if (cost != null) strip.Set(cost, Wallet);
            else strip.Clear();
        }
    }

    private void EnsureRows(List<UnityEngine.UI.Button> rows, RectTransform root, int count, System.Action<UnityEngine.UI.Button> onClick)
    {
        if (_rowTemplate == null || root == null) return;

        while (rows.Count < count)
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, root);
            row.gameObject.SetActive(true);
            row.onClick.AddListener(() => onClick(row));
            rows.Add(row);
        }

        for (int i = count; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
    }
}
