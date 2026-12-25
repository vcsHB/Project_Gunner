using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// TMP 글 안의 <c>&lt;link="id"&gt;</c>를 누르면 id를 알린다. 본문 한 줄을 버튼처럼 쓸 때 — 프리팹에 버튼을 더하지 않는다.
/// <see cref="Ensure"/>는 raycastTarget을 켠다 — 링크가 없을 때 아래를 막으면 쓰는 쪽이 끈다(MechaDetailView: 탄종 줄이 있을 때만).
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class TextLinkClick : MonoBehaviour, IPointerClickHandler
{
    public event Action<string> OnLinkClickedEvent;

    private TMP_Text _text;

    public static TextLinkClick Ensure(TMP_Text text)
    {
        if (text == null) return null;
        if (!text.TryGetComponent(out TextLinkClick click)) click = text.gameObject.AddComponent<TextLinkClick>();
        text.raycastTarget = true;
        return click;
    }

    private void Awake() => _text = GetComponent<TMP_Text>();

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_text == null || eventData.button != PointerEventData.InputButton.Left) return;

        int index = TMP_TextUtilities.FindIntersectingLink(_text, eventData.position, eventData.pressEventCamera);
        if (index < 0 || index >= _text.textInfo.linkCount) return;

        OnLinkClickedEvent?.Invoke(_text.textInfo.linkInfo[index].GetLinkID());
    }
}
