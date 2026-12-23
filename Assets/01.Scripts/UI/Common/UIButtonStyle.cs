using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>버튼의 종류(UI 틀).</summary>
public enum UIButtonKind
{
    /// <summary>주 — 그 창에서 가장 하려는 일(출격·제작·받기).</summary>
    Primary = 0,

    /// <summary>보조 — 나머지.</summary>
    Secondary = 1,

    /// <summary>위험 — 되돌리기 어려운 것(헐기·취소·중단).</summary>
    Danger = 2,
}

/// <summary>
/// 버튼 3종(주·보조·위험)의 색을 팔레트(<see cref="UIPaletteSO"/>)에서 입힌다(UI 틀). 버튼 오브젝트에 붙인다.
/// 꺼진 버튼(interactable false)은 <see cref="Selectable"/>의 색 틴트가 흐리게 한다 — 여기서는 바탕색만 정한다.
/// </summary>
[RequireComponent(typeof(UnityEngine.UI.Button))]
public class UIButtonStyle : MonoBehaviour
{
    [SerializeField] private UIButtonKind _kind = UIButtonKind.Secondary;

    private static readonly Color DisabledTint = new(0.38f, 0.38f, 0.38f, 0.75f);

    public UIButtonKind Kind
    {
        get => _kind;
        set { _kind = value; Apply(); }
    }

    private void Awake() => Apply();

    public void Apply()
    {
        UnityEngine.UI.Button button = GetComponent<UnityEngine.UI.Button>();
        if (button == null || button.targetGraphic == null) return;

        UIPaletteSO palette = UIPaletteSO.Current;
        button.targetGraphic.color = _kind switch
        {
            UIButtonKind.Primary => palette.buttonPrimary,
            UIButtonKind.Danger => palette.buttonDanger,
            _ => palette.buttonSecondary,
        };

        // 기본 꺼짐 틴트(0.78)로는 주 버튼(주황)이 켜진 것처럼 보인다 — 확실히 어둡게.
        ColorBlock colors = button.colors;
        colors.disabledColor = DisabledTint;
        button.colors = colors;

        TextMeshProUGUI label = GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.color = _kind == UIButtonKind.Primary ? new Color(0.1f, 0.08f, 0.04f, 1f) : palette.text;
    }
}
