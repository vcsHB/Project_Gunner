using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <b>목록 줄</b>(2026-12-16, UI 틀) — 아이콘 · 이름 · 보조 글 · 오른쪽 상태. 누르면 고른다(<see cref="OnClickedEvent"/>).
/// 고른 줄은 팔레트의 <see cref="UIPaletteSO.rowSelected"/> 바탕. 견본 하나를 복제해 쓴다(<see cref="EnsureRows"/>).
/// </summary>
[RequireComponent(typeof(UnityEngine.UI.Button))]
public class UIListRow : MonoBehaviour
{
    [SerializeField] private Image _icon;
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private TextMeshProUGUI _sub;
    [SerializeField] private TextMeshProUGUI _state;

    private UnityEngine.UI.Button _button;
    private Image _background;

    public event Action<UIListRow> OnClickedEvent;

    /// <summary>줄이 가리키는 것(부르는 쪽이 넣어 둔다).</summary>
    public object Payload { get; set; }

    private void Awake()
    {
        _button = GetComponent<UnityEngine.UI.Button>();
        _background = _button.targetGraphic as Image;
        _button.onClick.AddListener(() => OnClickedEvent?.Invoke(this));
    }

    public void Set(Sprite icon, string title, string sub, string state, bool selected)
    {
        if (_icon != null)
        {
            _icon.sprite = icon;
            _icon.enabled = icon != null;
        }

        if (_title != null) _title.text = title;
        if (_sub != null) { _sub.text = sub; _sub.gameObject.SetActive(!string.IsNullOrEmpty(sub)); }
        if (_state != null) _state.text = state;

        UIPaletteSO palette = UIPaletteSO.Current;
        if (_background == null && _button != null) _background = _button.targetGraphic as Image;
        if (_background != null) _background.color = selected ? palette.rowSelected : palette.rowNormal;
        if (_title != null) _title.color = palette.text;
        if (_sub != null) _sub.color = palette.textDim;
    }

    /// <summary>견본을 복제해 줄 수를 맞춘다. 남는 줄은 끈다. 견본은 꺼 둔다.</summary>
    public static void EnsureRows(System.Collections.Generic.List<UIListRow> rows, UIListRow template, Transform root, int count, Action<UIListRow> onClick)
    {
        if (template == null || root == null) return;

        template.gameObject.SetActive(false);
        while (rows.Count < count)
        {
            UIListRow row = Instantiate(template, root);
            row.gameObject.SetActive(true);
            if (onClick != null) row.OnClickedEvent += onClick;
            rows.Add(row);
        }

        for (int i = 0; i < rows.Count; i++)
            rows[i].gameObject.SetActive(i < count);
    }
}
