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
/// | 트리 | 노드 = 편집기에서 놓은 자리(<see cref="TechNodeSO.Position"/>), 같은 페이지 선행 = 꺾인 선, 다른 페이지 선행 = 노드 안 꼬리표. 고른 노드의 선행·후행은 테두리. 끌어서 움직인다(ScrollRect) |
/// | 오른쪽 | 고른 노드 — 설명·다음 단계 효과·선행(✓/✗)·"연구" 줄(비용) + 진행 중 연구(취소) |
///
/// 보이는 노드 = 열림·연구 중·바로 걸 수 있음(<see cref="IsVisible"/>) — 그 너머는 노드·선 다 숨김(자리는 편집기 자리 그대로, 당겨 채우지 않음). 보이는 집합이 바뀌면 트리를 다시 짓는다(스크롤 유지).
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
    private readonly HashSet<TechNodeSO> _builtVisible = new();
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
        if (_builtPage != _page) BuildTree(true);
        else if (VisibleChanged()) BuildTree(false);
        if (_selected == null || _selected.Page != _page || !_nodes.ContainsKey(_selected)) _selected = FirstOf(_page);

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
                // 분모도 보이는 것만 — 숨은 노드 개수를 탭에서 드러내지 않는다.
                if (all[n].Page != page || !IsVisible(all[n])) continue;
                total++;
                if (State.LevelOf(all[n]) > 0) opened++;
            }

            string label = $"{PageName(page)}  <size=80%>{opened}/{total}</size>";
            SetRow(_tabs[i], page == _page ? $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.accent)}>{label}</color>" : label, true, null);
        }
    }

    // 선행 하나 = 꺾인 선 세 토막 + 받는 쪽 머리. 색은 RenderNodes에서(충족·고른 노드와의 관계).
    private struct Edge
    {
        public TechNodeSO from;
        public TechNodeSO to;
        public int level;
        public UnityEngine.UI.Image[] parts;
    }

    private readonly List<Edge> _edges = new();
    private readonly Dictionary<TechNodeSO, Vector2> _nodeSizes = new();

    private Vector2 Offset => new(_treeMargin.x * 0.5f, -_treeMargin.y * 0.5f);

    /// <summary>열림·연구 중·선행(배리어 포함) 충족 = 바로 걸 수 있음. 공용 연구 상태 기준(협동도 같다).</summary>
    public static bool IsVisible(TechNodeSO node)
        => node != null && (State.LevelOf(node) > 0 || State.FindJob(node.Id) != null || TechEffects.PrereqsMet(node));

    private bool VisibleChanged()
    {
        int count = 0;
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Page != _page || !IsVisible(all[i])) continue;
            if (!_builtVisible.Contains(all[i])) return true;
            count++;
        }
        return count != _builtVisible.Count;
    }

    private void BuildTree(bool resetScroll)
    {
        _builtPage = _page;
        _builtVisible.Clear();

        foreach (UnityEngine.UI.Button b in _nodes.Values) if (b != null) Destroy(b.gameObject);
        _nodes.Clear();
        for (int i = 0; i < _lines.Count; i++) if (_lines[i] != null) Destroy(_lines[i].gameObject);
        _lines.Clear();
        _edges.Clear();
        _nodeSizes.Clear();

        if (_treeContent == null || _nodeTemplate == null) return;

        Vector2 baseSize = (_nodeTemplate.transform as RectTransform).sizeDelta;
        Vector2 max = Vector2.zero;

        // 크기 먼저 — 다른 페이지 선행 꼬리표만큼 키가 크다. 선 끝이 크기를 쓴다.
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO node = all[i];
            if (node.Page != _page || !IsVisible(node)) continue;

            _builtVisible.Add(node);
            Vector2 size = baseSize + new Vector2(0f, CrossPageCount(node) * CrossLineHeight);
            _nodeSizes[node] = size;
            max = Vector2.Max(max, node.Position + size);
        }

        // 선을 먼저(노드 밑에 깔린다).
        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO node = all[i];
            if (!_builtVisible.Contains(node)) continue;

            for (int p = 0; p < node.Prereqs.Count; p++)
            {
                TechNodeSO from = node.Prereqs[p].node;
                if (from != null && from.Page == _page && _builtVisible.Contains(from)) AddEdge(from, node, Mathf.Max(1, node.Prereqs[p].level));
            }
        }

        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO node = all[i];
            if (!_builtVisible.Contains(node)) continue;

            UnityEngine.UI.Button button = Instantiate(_nodeTemplate, _treeContent);
            button.gameObject.SetActive(true);
            button.name = $"Node_{node.Id}";
            RectTransform rt = button.transform as RectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(node.Position.x, -node.Position.y) + Offset;
            rt.sizeDelta = _nodeSizes[node];

            // 테두리 — 고른 노드의 선행·후행 표시.
            UnityEngine.UI.Outline outline = button.GetComponent<UnityEngine.UI.Outline>();
            if (outline == null) outline = button.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = false;

            button.onClick.AddListener(() => Select(node));
            _nodes[node] = button;
        }

        _treeContent.sizeDelta = max + _treeMargin;
        if (resetScroll) _treeContent.anchoredPosition = Vector2.zero;
        else ClampScroll();
    }

    // 다시 짓기로 내용이 줄면(거울 단계 낮춤 등) 남은 위치가 빈 곳을 가리킨다 — 새 크기 안으로.
    private void ClampScroll()
    {
        UnityEngine.UI.ScrollRect scroll = _treeContent.GetComponentInParent<UnityEngine.UI.ScrollRect>();
        if (scroll != null) scroll.StopMovement();

        RectTransform viewport = scroll != null && scroll.viewport != null ? scroll.viewport : _treeContent.parent as RectTransform;
        if (viewport == null) return;

        Vector2 over = Vector2.Max(Vector2.zero, _treeContent.rect.size - viewport.rect.size);
        Vector2 pos = _treeContent.anchoredPosition;
        pos.x = Mathf.Clamp(pos.x, -over.x, 0f);
        pos.y = Mathf.Clamp(pos.y, 0f, over.y);
        _treeContent.anchoredPosition = pos;
    }

    private const float CrossLineHeight = 18f;
    private const float LineWidth = 3f;

    private static int CrossPageCount(TechNodeSO node)
    {
        int n = 0;
        for (int i = 0; i < node.Prereqs.Count; i++)
            if (node.Prereqs[i].node != null && node.Prereqs[i].node.Page != node.Page) n++;
        return n;
    }

    // 위 노드 아래 가운데 → 가운데 높이에서 꺾어 → 아래 노드 위 가운데.
    private void AddEdge(TechNodeSO from, TechNodeSO to, int level)
    {
        if (_lineTemplate == null) return;

        Vector2 fromSize = _nodeSizes[from], toSize = _nodeSizes[to];
        Vector2 a = new Vector2(from.Position.x + fromSize.x * 0.5f, -(from.Position.y + fromSize.y)) + Offset;
        Vector2 b = new Vector2(to.Position.x + toSize.x * 0.5f, -to.Position.y) + Offset;
        float midY = (a.y + b.y) * 0.5f;

        Edge edge = new() { from = from, to = to, level = level, parts = new UnityEngine.UI.Image[4] };
        edge.parts[0] = AddSegment(a, new Vector2(a.x, midY));
        edge.parts[1] = AddSegment(new Vector2(a.x, midY), new Vector2(b.x, midY));
        edge.parts[2] = AddSegment(new Vector2(b.x, midY), b);

        // 받는 쪽 머리 — 45° 돌린 작은 네모(◆)가 노드 위 가장자리에 걸친다.
        UnityEngine.UI.Image head = NewLineImage();
        head.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        head.rectTransform.anchoredPosition = b + new Vector2(0f, 2f);
        head.rectTransform.sizeDelta = new Vector2(10f, 10f);
        head.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        edge.parts[3] = head;

        _edges.Add(edge);
    }

    private UnityEngine.UI.Image AddSegment(Vector2 a, Vector2 b)
    {
        UnityEngine.UI.Image line = NewLineImage();
        RectTransform rt = line.rectTransform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = (a + b) * 0.5f;
        // 꺾이는 곳이 비지 않게 두께만큼 늘린다.
        rt.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x) + LineWidth, Mathf.Abs(b.y - a.y) + LineWidth);
        return line;
    }

    private UnityEngine.UI.Image NewLineImage()
    {
        UnityEngine.UI.Image line = Instantiate(_lineTemplate, _treeContent);
        line.gameObject.SetActive(true);
        line.color = _colorLine;
        line.raycastTarget = false;
        RectTransform rt = line.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.localRotation = Quaternion.identity;
        rt.SetAsFirstSibling();
        _lines.Add(line);
        return line;
    }

    private void RenderNodes()
    {
        Color accent = UIPaletteSO.Current.accent;
        Color good = UIPaletteSO.Current.good;

        // 고른 노드의 선행(바로 위)·후행(바로 아래).
        foreach (KeyValuePair<TechNodeSO, UnityEngine.UI.Button> pair in _nodes)
        {
            UnityEngine.UI.Outline outline = pair.Value.GetComponent<UnityEngine.UI.Outline>();
            if (outline == null) continue;

            bool isPrereq = false, isNext = false;
            for (int i = 0; i < _edges.Count; i++)
            {
                if (_edges[i].to == _selected && _edges[i].from == pair.Key) isPrereq = true;
                if (_edges[i].from == _selected && _edges[i].to == pair.Key) isNext = true;
            }

            outline.enabled = pair.Key == _selected || isPrereq || isNext;
            outline.effectColor = pair.Key == _selected ? accent
                : isPrereq ? accent * new Color(1f, 1f, 1f, 0.8f)
                : new Color(accent.r, accent.g, accent.b, 0.35f);
        }

        // 선 — 고른 노드로 들어오는 것 = 강조, 나가는 것 = 옅은 강조, 그 밖은 충족(초록)/미충족(회색).
        for (int i = 0; i < _edges.Count; i++)
        {
            Edge e = _edges[i];
            bool met = State.LevelOf(e.from) >= e.level;
            Color c = e.to == _selected ? accent
                : e.from == _selected ? Color.Lerp(_colorLine, accent, 0.5f)
                : met ? Color.Lerp(_colorLine, good, 0.6f)
                : _colorLine;
            if (_selected != null && e.to != _selected && e.from != _selected) c.a *= 0.45f;
            for (int p = 0; p < e.parts.Length; p++) if (e.parts[p] != null) e.parts[p].color = c;
        }

        foreach (KeyValuePair<TechNodeSO, UnityEngine.UI.Button> pair in _nodes)
        {
            TechNodeSO node = pair.Key;
            UnityEngine.UI.Button button = pair.Value;
            int level = State.LevelOf(node);
            ResearchJob job = State.FindJob(node.Id);

            Color color;
            if (job != null) color = _colorRunning;
            else if (node.IsMaxed(level)) color = _colorMaxed;
            else if (level > 0) color = _colorOpened;
            else if (TechEffects.PrereqsMet(node)) color = _colorAvailable;
            else color = _colorLocked;

            UnityEngine.UI.Image image = button.targetGraphic as UnityEngine.UI.Image;
            if (image != null) image.color = node == _selected ? Color.Lerp(color, accent, 0.35f) : color;

            _sb.Clear();
            if (node.IsBarrier) _sb.Append("◆ ");
            _sb.Append("<b>").Append(node.DisplayName).Append("</b>\n<size=80%>");
            if (job != null) _sb.Append((job.Progress * 100f).ToString("0")).Append("%  ").Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)));
            else if (node.IsBarrier && level == 0) _sb.Append(Localization.Get("ui.research.barrierShort", "앞 줄")).Append(' ').Append(TechEffects.CountOpenedBefore(node)).Append('/').Append(node.BarrierCount);
            else _sb.Append(level).Append(" / ").Append(node.MaxText);
            _sb.Append("</size>");

            // 다른 페이지 선행 — 노드 안 꼬리표. 충족이면 초록, 아니면 흐리게.
            for (int p = 0; p < node.Prereqs.Count; p++)
            {
                TechPrereq pr = node.Prereqs[p];
                if (pr.node == null || pr.node.Page == node.Page) continue;
                int need = Mathf.Max(1, pr.level);
                bool met = State.LevelOf(pr.node) >= need;
                _sb.Append("\n<size=72%><color=#").Append(ColorUtility.ToHtmlStringRGB(met ? good : UIPaletteSO.Current.textDim)).Append('>')
                   .Append(Mark(met)).Append(' ').Append(PageName(pr.node.Page)).Append(" · ").Append(pr.node.DisplayName);
                if (need > 1) _sb.Append(' ').Append(need);
                _sb.Append("</color></size>");
            }

            TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = _sb.ToString();
                text.color = color == _colorLocked ? UIPaletteSO.Current.textDim : _textColor;
            }
        }
    }

    private static bool PageHasNodes(TechPageType page)
    {
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int i = 0; i < all.Count; i++) if (all[i].Page == page) return true;
        return false;
    }

    private void RenderDetail()
    {
        TechNodeSO node = _selected;
        _sb.Clear();

        if (node == null)
        {
            if (_textDetail != null) _textDetail.text = PageHasNodes(_page)
                ? Localization.Get("ui.research.hiddenAll", "선행 연구가 필요합니다")
                : Localization.Get("ui.research.empty", "노드가 없습니다");
            EnsureRows(_actionRows, _actionRoot, 0, HandleAction);
            return;
        }

        int level = State.LevelOf(node);
        _sb.Append("<b>").Append(node.DisplayName).Append("</b>   ").Append(level).Append(" / ").Append(node.MaxText).Append('\n');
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
            // 무한 연구는 되풀이한 단계를 한 줄로 — ×n.
            int listed = node.IsRepeatable ? Mathf.Min(level, node.MaxLevel - 1) : level;
            for (int l = 1; l <= listed; l++) AppendEffects(node.GetLevel(l));
            if (listed < level) AppendEffects(node.GetLevel(node.MaxLevel), level - listed);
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

    private void AppendEffects(TechLevel level, int times = 1)
    {
        if (level == null) return;
        for (int i = 0; i < level.effects.Count; i++)
        {
            string text = Describe(level.effects[i]);
            if (string.IsNullOrEmpty(text)) continue;
            _sb.Append("  · ").Append(text);
            if (times > 1) _sb.Append(" ×").Append(times);
            _sb.Append('\n');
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

        _message = BaseCommands.Run(BaseCommands.At(BaseCommandType.ResearchStart, _lab, _selected.Id), out string reason) ? null : reason;
        if (_message != null) Toast.Warn(_message);
        Render();
    }

    private void HandleJob(UnityEngine.UI.Button row)
    {
        int index = _jobRows.IndexOf(row);
        if (index < 0 || index >= State.Jobs.Count) return;

        if (!BaseCommands.Run(BaseCommands.At(BaseCommandType.ResearchCancel, _lab, State.Jobs[index].nodeId, index), out string reason) && BaseCommands.IsRemote && reason != null) Toast.Warn(reason);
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
            if (all[i].Page != page || !IsVisible(all[i])) continue;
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
