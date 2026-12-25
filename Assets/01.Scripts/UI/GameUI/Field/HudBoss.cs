using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 보스 체력 바 — 필드 위 가운데. <see cref="BossController.Current"/>가 싸우는 중(<see cref="BossController.IsEngaged"/>)일 때만 뜬다.
/// 이름 · 부위(부서진 수/전체) · 체력(뒤따라 줄어드는 잔상 칸) · 페이즈 눈금 · 주저앉음 표시.
/// <see cref="GarrisonUILoader"/>가 필드에서 만든다.
/// </summary>
public class HudBoss : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private TextMeshProUGUI _name;
    [SerializeField] private TextMeshProUGUI _parts;
    [SerializeField] private TextMeshProUGUI _status;
    [SerializeField] private Image _fill;
    [SerializeField] private Image _trail;

    [Tooltip("페이즈 눈금 견본. 바 안에서 왼쪽 기준으로 늘어놓는다.")]
    [SerializeField] private RectTransform _tickTemplate;

    [Tooltip("잔상 칸이 따라 줄어드는 속도(바 전체 = 1, 초당).")]
    [SerializeField, Min(0.01f)] private float _trailSpeed = 0.6f;

    [Tooltip("맞은 뒤 잔상이 따라가기 시작할 때까지.")]
    [SerializeField, Min(0f)] private float _trailDelay = 0.35f;

    private readonly List<RectTransform> _ticks = new();
    private BossController _boss;
    private float _shown;
    private float _trailValue;
    private float _trailHoldUntil;

    private void Awake()
    {
        if (_tickTemplate != null) _tickTemplate.gameObject.SetActive(false);

        UIPaletteSO palette = UIPaletteSO.Current;
        if (_fill != null) _fill.color = palette.bad;
        if (_trail != null) { Color c = palette.text; c.a = 0.75f; _trail.color = c; }
        if (_name != null) _name.color = palette.text;
        if (_parts != null) _parts.color = palette.textDim;

        SetVisible(false);
    }

    private void OnEnable() => BossController.OnBossKilledEvent += ShowKill;
    private void OnDisable() => BossController.OnBossKilledEvent -= ShowKill;

    private static void ShowKill(string name, bool first)
    {
        Toast.Show(first
            ? Localization.Format("ui.boss.killedFirst", "{0} 격파 — 첫 처치! 살아 돌아가면 기록됩니다", name)
            : Localization.Format("ui.boss.killed", "{0} 격파", name));
    }

    private void Update()
    {
        BossController boss = BossController.Current;
        bool show = boss != null && boss.IsEngaged && boss.Health != null;
        SetVisible(show);
        if (!show) { _boss = null; return; }

        if (boss != _boss) Bind(boss);

        UIPaletteSO palette = UIPaletteSO.Current;
        float ratio = boss.Health.Normalized;

        if (ratio < _shown) _trailHoldUntil = Time.unscaledTime + _trailDelay;
        _shown = ratio;
        if (Time.unscaledTime >= _trailHoldUntil)
            _trailValue = Mathf.MoveTowards(_trailValue, ratio, _trailSpeed * Time.unscaledDeltaTime);
        if (_trailValue < ratio) _trailValue = ratio;

        if (_fill != null) _fill.fillAmount = ratio;
        if (_trail != null) _trail.fillAmount = _trailValue;

        int total = boss.Parts?.Count ?? 0;
        if (_parts != null)
        {
            _parts.gameObject.SetActive(total > 0);
            _parts.text = Localization.Format("ui.boss.parts", "부위 {0}/{1}", total - boss.BrokenCount, total);
        }

        if (_status != null)
        {
            bool collapsed = boss.IsCollapsed;
            _status.gameObject.SetActive(collapsed);
            if (collapsed)
            {
                // 키만 있고 기본 문구가 비었으면 보스 모양을 모르니 중립 문구(주저앉음은 거미 쪽 말이다).
                _status.text = boss.CollapseStatusKey != null
                    ? Localization.Get(boss.CollapseStatusKey, !string.IsNullOrEmpty(boss.CollapseStatusText) ? boss.CollapseStatusText
                        : boss.HasCollapseWeakPoints ? "약점 노출" : "무방비")
                    : boss.HasCollapseWeakPoints
                        ? Localization.Get("ui.boss.collapsed", "주저앉음 — 약점 노출")
                        : Localization.Get("ui.boss.collapsedPlain", "주저앉음");
                Color c = palette.accent;
                c.a = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 8f);
                _status.color = c;
            }
        }
    }

    private void Bind(BossController boss)
    {
        _boss = boss;
        _shown = _trailValue = boss.Health.Normalized;
        _trailHoldUntil = 0f;

        if (_name != null) _name.text = boss.DisplayName;
        BuildTicks(boss.PhaseThresholds);
    }

    private void BuildTicks(IReadOnlyList<float> thresholds)
    {
        for (int i = 0; i < _ticks.Count; i++) if (_ticks[i] != null) Destroy(_ticks[i].gameObject);
        _ticks.Clear();
        if (_tickTemplate == null || thresholds == null) return;

        for (int i = 0; i < thresholds.Count; i++)
        {
            RectTransform tick = Instantiate(_tickTemplate, _tickTemplate.parent, false);
            tick.gameObject.SetActive(true);
            float x = Mathf.Clamp01(thresholds[i]);
            tick.anchorMin = new Vector2(x, 0f);
            tick.anchorMax = new Vector2(x, 1f);
            tick.anchoredPosition = Vector2.zero;
            _ticks.Add(tick);
        }
    }

    private void SetVisible(bool on)
    {
        if (_group == null) return;
        float a = on ? 1f : 0f;
        if (Mathf.Approximately(_group.alpha, a)) return;
        _group.alpha = a;
        _group.blocksRaycasts = false;
        _group.interactable = false;
    }
}
