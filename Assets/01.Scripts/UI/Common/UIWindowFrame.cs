using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <b>창 틀</b>(UI 틀) — 모든 창이 같은 머리(제목·닫기 X)와 바탕을 쓴다. 창 루트(<see cref="UIPanelBase"/>)에 붙인다.
///
/// | 부분 | |
/// |---|---|
/// | 머리 <see cref="_header"/> | 위쪽 띠. 제목(<see cref="Title"/>)과 닫기 버튼 |
/// | 본문 | 창마다 다르다 — 머리 아래 |
/// | 아래 버튼 줄 | 창마다(있으면 <c>Footer</c>) |
///
/// 바탕·머리 색은 팔레트(<see cref="UIPaletteSO"/>)에서 읽는다. 크기는 S/M/L 셋 중 하나(<see cref="UIWindowSize"/>) — 프리팹을 만들 때 정한다.
/// 닫기 X는 <see cref="UIPanelBase.Hide"/>. ESC는 창의 <c>_closesOnCancel</c>이 맡는다.
/// </summary>
[RequireComponent(typeof(UIPanelBase))]
public class UIWindowFrame : MonoBehaviour
{
    [SerializeField] private Image _background;
    [SerializeField] private Image _header;
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private UnityEngine.UI.Button _buttonClose;
    [Tooltip("전체 화면 창(지도 등) — 루트를 화면 끝까지 늘리고 바탕을 불투명(screenBackground)으로. 레이아웃은 프리팹에서.")]
    [SerializeField] private bool _fullScreen;

    private UIPanelBase _panel;

    public string Title
    {
        get => _title != null ? _title.text : string.Empty;
        set { if (_title != null) _title.text = value; }
    }

    private void Awake()
    {
        _panel = GetComponent<UIPanelBase>();
        if (_buttonClose != null) _buttonClose.onClick.AddListener(Close);
        ApplyPalette();
    }

    private void Close()
    {
        if (_panel != null) _panel.Hide();
    }

    public void ApplyPalette()
    {
        UIPaletteSO palette = UIPaletteSO.Current;
        if (_background != null) _background.color = _fullScreen ? palette.screenBackground : palette.windowBackground;
        if (_header != null) _header.color = palette.header;
        if (_title != null) _title.color = palette.text;
    }
}

/// <summary>창 크기 셋. 프리팹을 만들 때 기준 — 런타임에 바꾸지 않는다.</summary>
public enum UIWindowSize
{
    /// <summary>480 × 내용 — 확인·작은 정보.</summary>
    S = 0,

    /// <summary>560 × 내용 — 정보 창(건물·기체).</summary>
    M = 1,

    /// <summary>1100~1240 × 760~860 — 작업 창(제작·코어 격납고).</summary>
    L = 2,
}
