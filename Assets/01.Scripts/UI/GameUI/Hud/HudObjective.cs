using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 목표 줄 + 화면 끝 화살표. 왼쪽 위. <see cref="GarrisonUILoader"/>가 두 씬에서 만든다.
/// 필드: "목표 · [의뢰 목표] → 탈출" + 가장 가까운 탈출구 화살표(늘) + <see cref="FieldGuide"/> 자리(의뢰·보스) 화살표.
/// 주둔지: 받은 의뢰 줄(목표·보상). 화살표 없음.
/// </summary>
public class HudObjective : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private TextMeshProUGUI _line;
    [Tooltip("화살표 견본(꺼 둔 자식). 마름모 Image + 거리 글(자식 TMP).")]
    [SerializeField] private RectTransform _arrowTemplate;

    [Tooltip("화면 끝에서 화살표를 둘 안쪽 여백(px, 캔버스 기준).")]
    [SerializeField, Min(0f)] private float _edgeMargin = 70f;
    [Tooltip("이보다 가까우면 화살표를 숨긴다(월드 칸).")]
    [SerializeField, Min(0f)] private float _hideWithin = 5f;
    [Tooltip("의뢰·보스 화살표 최대 수(탈출구 제외).")]
    [SerializeField, Min(0)] private int _maxTargets = 3;
    [SerializeField, Min(0.1f)] private float _textInterval = 0.5f;
    [Tooltip("목표 줄 최대 너비(px) — 넘으면 줄바꿈. 위 가운데 자원 줄·보스 체력(±380~480)에 닿지 않게.")]
    [SerializeField, Min(100f)] private float _maxLineWidth = 620f;

    private sealed class ArrowView
    {
        public RectTransform root;
        public Image icon;
        public TextMeshProUGUI distance;
    }

    private readonly List<ArrowView> _arrows = new();
    private readonly List<FieldGuide.Target> _picked = new();
    private readonly StringBuilder _sb = new();
    private RectTransform _rect;
    private float _nextText;
    private bool _field;

    /// <summary>마지막으로 쓴 목표 줄(확인용).</summary>
    public string Shown => _line != null ? _line.text : null;

    /// <summary>지금 보이는 화살표 수(확인용).</summary>
    public int ArrowsShown { get; private set; }

    public static HudObjective Current { get; private set; }

    private void Awake()
    {
        Current = this;
        _rect = (RectTransform)transform;
        if (_arrowTemplate != null) _arrowTemplate.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    private void Start()
    {
        _field = FieldMap.Current != null;
        // 주둔지 — 열린 메인 의뢰를 받은 상태로(지금까지는 행성 지도를 열어야 들어갔다). 게스트는 호스트 것을 비춘다.
        if (!_field && !BaseAuthority.IsMirror) ContractService.Sync();
    }

    private void Update()
    {
        bool covered = PanelDeathScreen.IsShown;
        Player mecha = _field ? PlayerPilot.LocalMecha : null;
        bool show = !covered && (_field ? mecha != null && !mecha.IsDead : HasGarrisonLines());
        if (_group != null) _group.alpha = show ? 1f : 0f;
        if (!show) { HideArrows(0); return; }

        if (Time.unscaledTime >= _nextText)
        {
            _nextText = Time.unscaledTime + _textInterval;
            if (_line != null) SetLine(_field ? FieldLine() : GarrisonLines());
        }

        if (_field) DrawArrows(mecha.transform.position);
        else HideArrows(0);
    }

    #region 글

    private void SetLine(string text)
    {
        if (_line.text == text) return;
        _line.text = text;
        LayoutElement layout = _line.GetComponent<LayoutElement>();
        if (layout != null) layout.preferredWidth = Mathf.Min(_maxLineWidth, _line.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x);
    }

    private string FieldLine()
    {
        ContractTracker tracker = ContractTracker.Current;
        ContractDataSO open = tracker != null ? tracker.FirstOpen : null;
        string label = Localization.Get("ui.objective.label", "목표");

        if (open != null)
        {
            ActiveContract a = ContractService.State?.Find(open.Id);
            return Localization.Format("ui.objective.contract", "{0} · {1} → 탈출", label, ContractService.ObjectiveText(open, a, extractSuffix: false));
        }

        if (tracker != null && tracker.AnyAwaitingExtraction)
            return Localization.Format("ui.objective.met", "{0} · 탈출 — 의뢰 달성, 나가면 완료", label);

        return Localization.Format("ui.objective.extract", "{0} · 챙길 것 챙겨서 탈출 — 들고 나와야 내 것", label);
    }

    private static bool HasGarrisonLines()
    {
        ContractState state = ContractService.State;
        return state != null && state.active.Count > 0;
    }

    private string GarrisonLines()
    {
        ContractState state = ContractService.State;
        _sb.Clear();
        _sb.Append(Localization.Get("ui.objective.contracts", "받은 의뢰"));
        if (state == null) return _sb.ToString();

        for (int i = 0; i < state.active.Count; i++)
        {
            ActiveContract a = state.active[i];
            ContractDataSO c = ContractDatabaseSO.Find(a.contractId);
            if (c == null) continue;

            _sb.Append('\n').Append("· ").Append(c.DisplayName).Append(" — ").Append(ContractService.ObjectiveText(c));
            string reward = RewardText(c);
            if (reward.Length > 0) _sb.Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.accent)).Append('>')
                .Append(Localization.Format("ui.objective.reward", "보상 {0}", reward)).Append("</color>");
        }
        return _sb.ToString();
    }

    private static string RewardText(ContractDataSO c)
    {
        StringBuilder sb = new();
        for (int i = 0; i < c.Rewards.Count; i++)
        {
            ItemAmount r = c.Rewards[i];
            if (!r.IsValid) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(r.item.DisplayName).Append(" ×").Append(r.count);
        }
        return sb.ToString();
    }

    #endregion

    #region 화살표

    private void DrawArrows(Vector2 from)
    {
        Camera cam = Camera.main;
        if (cam == null || _arrowTemplate == null) { HideArrows(0); return; }

        _picked.Clear();

        // 탈출구 — 켜진 것 중 가장 가까운 하나는 늘.
        IReadOnlyList<ExtractionZone> exits = ExtractionZone.All;
        float bestSqr = float.MaxValue;
        Vector2 bestExit = Vector2.zero;
        for (int i = 0; i < exits.Count; i++)
        {
            ExtractionZone z = exits[i];
            if (z == null || !z.isActiveAndEnabled || !z.IsOpen) continue; // 닫힌 탈출구는 안 가리킨다(R-3)
            float d = ((Vector2)z.transform.position - from).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; bestExit = z.transform.position; }
        }
        if (bestSqr < float.MaxValue) _picked.Add(new FieldGuide.Target { position = bestExit, type = GuideTargetType.Exit });

        // 보스 먼저, 그다음 의뢰 — 상한에 걸려도 보스는 빠지지 않게.
        int extra = 0;
        for (int pass = 0; pass < 2; pass++)
            foreach (FieldGuide.Target t in FieldGuide.Targets.Values)
            {
                if (extra >= _maxTargets) break;
                if ((t.type == GuideTargetType.Boss) != (pass == 0)) continue;
                _picked.Add(t);
                extra++;
            }

        UIPaletteSO palette = UIPaletteSO.Current;
        Vector2 size = _rect.rect.size;
        int shown = 0;
        for (int i = 0; i < _picked.Count; i++)
        {
            FieldGuide.Target t = _picked[i];
            float dist = Vector2.Distance(from, t.position);
            if (dist < _hideWithin) continue;

            ArrowView view = ArrowAt(shown++);
            Vector3 vp = cam.WorldToViewportPoint(t.position);
            Vector2 local = new((vp.x - 0.5f) * size.x, (vp.y - 0.5f) * size.y);
            Vector2 half = size * 0.5f - new Vector2(_edgeMargin, _edgeMargin);
            bool offScreen = Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y;
            if (offScreen)
            {
                float sx = local.x != 0f ? half.x / Mathf.Abs(local.x) : float.MaxValue;
                float sy = local.y != 0f ? half.y / Mathf.Abs(local.y) : float.MaxValue;
                local *= Mathf.Min(sx, sy);
            }
            else local.y += 40f; // 화면 안 — 그 자리 조금 위

            view.root.anchoredPosition = local;
            float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
            // 견본: Pointer(돌리고 늘림) > Shape(45도 네모 = 마름모). 밖이면 바깥쪽으로 길쭉한 마름모가 가리킨다.
            Transform pointer = view.icon.transform.parent;
            pointer.localRotation = Quaternion.Euler(0f, 0f, offScreen ? angle - 90f : 0f);
            pointer.localScale = offScreen ? new Vector3(0.75f, 1.5f, 1f) : Vector3.one;
            Color color = t.type == GuideTargetType.Exit ? palette.good : t.type == GuideTargetType.Boss ? palette.bad : palette.accent;
            view.icon.color = color;
            view.distance.color = color;
            view.distance.text = Localization.Format("ui.objective.distance", "{0}m", Mathf.RoundToInt(dist));
        }

        HideArrows(shown);
    }

    private ArrowView ArrowAt(int index)
    {
        while (_arrows.Count <= index)
        {
            RectTransform rt = Instantiate(_arrowTemplate, _arrowTemplate.parent);
            _arrows.Add(new ArrowView
            {
                root = rt,
                icon = rt.GetComponentInChildren<Image>(true),
                distance = rt.GetComponentInChildren<TextMeshProUGUI>(true),
            });
        }

        ArrowView view = _arrows[index];
        if (!view.root.gameObject.activeSelf) view.root.gameObject.SetActive(true);
        return view;
    }

    private void HideArrows(int from)
    {
        ArrowsShown = from;
        for (int i = from; i < _arrows.Count; i++)
            if (_arrows[i].root.gameObject.activeSelf) _arrows[i].root.gameObject.SetActive(false);
    }

    #endregion
}
