using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 지도 핑 입력(U-4) — 지도(미니맵·전체 지도)에서 휠클릭하면 뜬다. 글(선택, <see cref="MapPings.MaxText"/>자) + 색 다섯(팔레트) → Enter·찍기.
/// ESC·X = 안 찍고 닫기. 떠 있는 동안 게임 입력을 막는다(<c>_blocksGameplayInput</c>) — M 등 단축키는 <see cref="IsTyping"/>을 본다.
/// </summary>
public class PopupMapPing : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;
    [SerializeField] private TMP_InputField _input;
    [Tooltip("색 칸 견본(꺼 둔 자식, Button + Image). 색 수만큼 복제.")]
    [SerializeField] private UnityEngine.UI.Button _swatchTemplate;
    [Tooltip("고른 색 칸에 켜는 테두리(견본 자식 이름).")]
    [SerializeField] private string _selectedChild = "Selected";
    [SerializeField] private UnityEngine.UI.Button _buttonPlace;
    [SerializeField] private TextMeshProUGUI _placeText;

    private readonly List<UnityEngine.UI.Button> _swatches = new();
    private Vector2 _world;
    private int _color;

    /// <summary>입력 창이 떠 있다 — 글자 키를 단축키로 쓰지 않는다.</summary>
    public static bool IsTyping { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => IsTyping = false;

    /// <summary>그 자리에 찍을 핑 입력을 연다. 땅 밖(<see cref="MapPings.InBounds(Vector2)"/>)이면 안 연다(false).</summary>
    public static bool Open(Vector2 world)
    {
        if (!MapPings.InBounds(world)) return false;

        GarrisonUILoader loader = GarrisonUILoader.Current;
        PopupMapPing popup = loader != null ? loader.Get<PopupMapPing>() : null;
        if (popup == null) return MapPings.Place(world, string.Empty, MapPings.LastColor); // 창이 없으면 바로

        popup._world = world;
        if (popup.IsShown) popup.Focus();
        else popup.Show();
        return true;
    }

    protected override void Awake()
    {
        base.Awake();
        BuildSwatches();
        if (_buttonPlace != null) _buttonPlace.onClick.AddListener(Submit);
        if (_input != null)
        {
            _input.characterLimit = MapPings.MaxText;
            _input.onSubmit.AddListener(_ => Submit());
        }
    }

    // 떠 있는 채로 꺼지거나 파괴돼도(씬 전환) 입력이 막힌 채로 남지 않게.
    protected override void OnDisable()
    {
        base.OnDisable();
        IsTyping = false;
    }

    protected override void OnShow()
    {
        transform.SetAsLastSibling(); // 지도 창 위
        IsTyping = true;
        RefreshLocalization();
        if (_input != null) _input.text = string.Empty;
        Select(MapPings.LastColor);
        Focus();
    }

    protected override void OnHide()
    {
        IsTyping = false;
        if (_input == null) return;

        // 숨겨도 고른 채로 남으면 다른 입력 칸처럼 보인다(UITyping).
        _input.DeactivateInputField();
        UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null && es.currentSelectedGameObject == _input.gameObject) es.SetSelectedGameObject(null);
    }

    protected override void RefreshLocalization()
    {
        if (_frame != null) _frame.Title = Localization.Get("ui.ping.title", "핑 찍기");
        if (_placeText != null) _placeText.text = Localization.Get("ui.ping.place", "찍기");
        if (_input != null && _input.placeholder is TMP_Text hint) hint.text = Localization.Get("ui.ping.hint", "글(비워도 됨)");
    }

    private void Focus()
    {
        if (_input == null) return;
        _input.Select();
        _input.ActivateInputField();
    }

    private void BuildSwatches()
    {
        if (_swatchTemplate == null) return;

        _swatchTemplate.gameObject.SetActive(false);
        for (int i = 0; i < MapPings.ColorCount; i++)
        {
            UnityEngine.UI.Button b = Instantiate(_swatchTemplate, _swatchTemplate.transform.parent);
            b.name = "Swatch" + i;
            b.gameObject.SetActive(true);
            b.targetGraphic.color = MapPings.ColorOf(i);
            int index = i;
            b.onClick.AddListener(() => { Select(index); Focus(); });
            _swatches.Add(b);
        }
    }

    private void Select(int index)
    {
        _color = Mathf.Clamp(index, 0, MapPings.ColorCount - 1);
        for (int i = 0; i < _swatches.Count; i++)
        {
            Transform mark = _swatches[i].transform.Find(_selectedChild);
            if (mark != null) mark.gameObject.SetActive(i == _color);
        }
    }

    private void Submit()
    {
        if (!IsShown) return;
        MapPings.Place(_world, _input != null ? _input.text : string.Empty, _color);
        Hide();
    }
}
