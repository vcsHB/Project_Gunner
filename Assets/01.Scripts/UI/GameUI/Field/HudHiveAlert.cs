using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 하이브 경계 줄 — 필드 오른쪽 위, 미니맵 아래. "하이브 경계 2/4 · 다음 1:23" + 다음 단계까지 진행 칸.
/// 단계가 오르면 붉게 깜빡인다(<see cref="HiveAlert.OnStepRaisedEvent"/>). 훈련 중(시계 멈춤)·경계 없음이면 숨는다.
/// <see cref="GarrisonUILoader"/>가 필드에서 만든다.
/// </summary>
public class HudHiveAlert : MonoBehaviour
{
    [SerializeField] private CanvasGroup _group;
    [SerializeField] private Image _background;
    [SerializeField] private TextMeshProUGUI _text;
    [SerializeField] private Image _fill;

    [Tooltip("단계가 오른 뒤 깜빡이는 시간(초, unscaled).")]
    [SerializeField, Min(0f)] private float _flashSeconds = 3f;

    private Color _backgroundColor;
    private float _flashUntil;
    private int _shownStep = -1;
    private long _shownSecond = -1;

    /// <summary>마지막으로 그린 글(확인용).</summary>
    public string Shown => _text != null ? _text.text : null;

    public bool IsFlashing => Time.unscaledTime < _flashUntil;

    private void Awake()
    {
        if (_background != null) _backgroundColor = _background.color;
        SetVisible(false);
    }

    private void OnEnable() => HiveAlert.OnStepRaisedEvent += Flash;
    private void OnDisable() => HiveAlert.OnStepRaisedEvent -= Flash;

    private void Flash(int step) => _flashUntil = Time.unscaledTime + _flashSeconds;

    private void Update()
    {
        HiveAlert alert = HiveAlert.Current;
        bool show = alert != null && !(alert.Suppressed && alert.ElapsedMs == 0);
        SetVisible(show);
        if (!show || _text == null) return;

        UIPaletteSO palette = UIPaletteSO.Current;
        int step = alert.Step;
        long second = alert.ElapsedMs / 1000;
        if (step != _shownStep || second != _shownSecond) // 글은 1초에 한 번만 다시 만든다
        {
            _shownStep = step;
            _shownSecond = second;
            _text.text = step >= HiveAlert.MaxStep
                ? Localization.Format("ui.hive.meterMax", "하이브 경계 {0}/{1} · 최고", step, HiveAlert.MaxStep)
                : Localization.Format("ui.hive.meter", "하이브 경계 {0}/{1} · 다음 {2}", step, HiveAlert.MaxStep, HudRaid.Clock(alert.NextStepInMs));
        }
        _text.color = step == 0 ? palette.textDim : step >= 3 ? palette.bad : palette.text;

        if (_fill != null)
        {
            // 스프라이트 없는 Image라 Filled 대신 오른쪽 앵커로 늘린다.
            _fill.rectTransform.anchorMax = new Vector2(alert.StepProgress, 1f);
            _fill.color = step >= 3 ? palette.bad : palette.accent;
        }

        if (_background == null) return;
        if (IsFlashing)
        {
            Color bad = palette.bad;
            float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f);
            _background.color = Color.Lerp(_backgroundColor, new Color(bad.r * 0.7f, bad.g * 0.3f, bad.b * 0.3f, 0.95f), t);
        }
        else _background.color = _backgroundColor;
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
