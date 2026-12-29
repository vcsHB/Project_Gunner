using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// 연속 처치 — 필드 화면 오른쪽 가운데 "3 연속 처치". 2부터 보이고, 잡을 때마다 툭 커졌다 돌아온다.
/// 창(<see cref="KillFeedback.StreakWindow"/>)이 끝나면 흐려진다. <see cref="GarrisonUILoader"/>가 필드에서 만든다.
/// </summary>
public class HudKillStreak : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private TextMeshProUGUI _text;

    [Tooltip("이 수부터 보인다.")]
    [SerializeField, Min(1)] private int _showFrom = 2;
    [SerializeField, Min(0f)] private float _fadeSeconds = 0.4f;

    /// <summary>마지막으로 그린 글(확인용).</summary>
    public string Shown => _text != null ? _text.text : null;

    private Tween _fade;
    private Tween _punch;

    private void Awake()
    {
        if (_group != null) _group.alpha = 0f;
    }

    private void OnEnable() => KillFeedback.OnStreakEvent += HandleStreak;

    private void OnDisable()
    {
        KillFeedback.OnStreakEvent -= HandleStreak;
        _fade?.Kill();
        _punch?.Kill();
    }

    private void HandleStreak(int count)
    {
        if (_group == null || _text == null) return;

        if (count < _showFrom)
        {
            if (_group.alpha > 0f && (_fade == null || !_fade.IsActive()))
                _fade = _group.DOFade(0f, _fadeSeconds).SetUpdate(true);
            return;
        }

        _fade?.Kill();
        _group.alpha = 1f;
        _text.text = Localization.Format("ui.hud.killStreak", "{0} 연속 처치", count);

        _punch?.Kill();
        _text.rectTransform.localScale = Vector3.one;
        _punch = _text.rectTransform.DOPunchScale(Vector3.one * 0.25f, 0.18f, 1, 0f).SetUpdate(true);
    }
}
