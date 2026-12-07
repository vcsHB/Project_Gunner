using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 토스트를 그린다. 가운데 위에 놓고, 줄 견본(<see cref="_rowTemplate"/>)을 자식으로 둔다(꺼 둔다).
///
/// | 규칙 | |
/// |---|---|
/// | 쌓임 | 새 것이 맨 아래 자리, 먼저 뜬 것은 한 칸씩 위로 밀려 올라가며 흐려진다(로그처럼) |
/// | 개수 | 최대 <see cref="_maxCount"/>개. 넘치면 가장 오래된 것이 바로 사라진다 |
/// | 시간 | <see cref="_seconds"/> 뒤 흐려지며 사라진다 |
/// | 같은 말 | 맨 아래 것과 같으면 새로 쌓지 않고 시간을 다시 채우고 "×N"을 붙인다(연속 클릭) |
///
/// 시간 멈춤(일시정지)과 무관하게 흐른다.
/// </summary>
public class ToastView : MonoBehaviour
{
    [Tooltip("줄 견본. 꺼 둔다. CanvasGroup + 자식 TextMeshProUGUI(배경 Image는 있어도 된다).")]
    [SerializeField] private RectTransform _rowTemplate;

    [SerializeField, Min(1)] private int _maxCount = 3;
    [SerializeField, Min(0.5f)] private float _seconds = 2.8f;
    [SerializeField, Min(0.05f)] private float _fadeSeconds = 0.4f;

    [Tooltip("줄 사이 간격(픽셀, 위로).")]
    [SerializeField, Min(0f)] private float _spacing = 52f;

    [Tooltip("위로 밀린 줄의 투명도(한 칸마다 곱한다).")]
    [SerializeField, Range(0.2f, 1f)] private float _olderAlpha = 0.7f;

    [SerializeField, Min(1f)] private float _moveSpeed = 14f;

    [SerializeField] private Color _infoColor = Color.white;
    [SerializeField] private Color _warningColor = new(1f, 0.55f, 0.45f, 1f);

    private sealed class Entry
    {
        public RectTransform rect;
        public CanvasGroup group;
        public TextMeshProUGUI text;
        public string message;
        public int repeat;
        public float until;
        public float y;
    }

    private readonly List<Entry> _active = new(); // [0] = 가장 새것
    private readonly Stack<Entry> _pool = new();

    private void Awake()
    {
        if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
    }

    private void OnEnable() => Toast.OnShowEvent += Push;
    private void OnDisable() => Toast.OnShowEvent -= Push;

    private void Push(string message, ToastType type)
    {
        if (_rowTemplate == null) return;

        float now = Time.unscaledTime;

        // 같은 말을 거듭 — 쌓지 않고 다시 채운다.
        if (_active.Count > 0 && _active[0].message == message && _active[0].until > now)
        {
            Entry top = _active[0];
            top.repeat++;
            top.until = now + _seconds;
            top.text.text = $"{message}  <size=80%>×{top.repeat}</size>";
            return;
        }

        while (_active.Count >= _maxCount)
            Recycle(_active[^1]);

        Entry entry = _pool.Count > 0 ? _pool.Pop() : Create();
        entry.message = message;
        entry.repeat = 1;
        entry.until = now + _seconds;
        entry.y = -_spacing * 0.5f; // 조금 아래에서 올라오며 나타난다
        entry.text.text = message;
        entry.text.color = type == ToastType.Warning ? _warningColor : _infoColor;
        entry.group.alpha = 0f;
        entry.rect.anchoredPosition = new Vector2(0f, entry.y);
        entry.rect.gameObject.SetActive(true);
        entry.rect.SetAsLastSibling();

        _active.Insert(0, entry);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;
        float k = 1f - Mathf.Exp(-_moveSpeed * dt);

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Entry e = _active[i];

            float left = e.until - now;
            if (left <= 0f)
            {
                Recycle(e);
                continue;
            }

            e.y = Mathf.Lerp(e.y, i * _spacing, k);
            e.rect.anchoredPosition = new Vector2(0f, e.y);

            float fade = Mathf.Clamp01(left / _fadeSeconds);
            float target = Mathf.Pow(_olderAlpha, i) * fade;
            e.group.alpha = Mathf.MoveTowards(e.group.alpha, target, dt / Mathf.Max(0.01f, _fadeSeconds) * 2f);
        }
    }

    private Entry Create()
    {
        RectTransform rect = Instantiate(_rowTemplate, _rowTemplate.parent);
        CanvasGroup group = rect.GetComponent<CanvasGroup>();
        if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        return new Entry { rect = rect, group = group, text = rect.GetComponentInChildren<TextMeshProUGUI>(true) };
    }

    private void Recycle(Entry e)
    {
        _active.Remove(e);
        e.rect.gameObject.SetActive(false);
        _pool.Push(e);
    }
}
