using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>마우스가 올라왔다/떠났다를 알린다 — 줄 견본에 붙여 미리보기 등에 쓴다.</summary>
public class UIHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    /// <summary>(이 줄, 올라왔나).</summary>
    public event Action<UIHover, bool> OnHoverEvent;

    public void OnPointerEnter(PointerEventData eventData) => OnHoverEvent?.Invoke(this, true);
    public void OnPointerExit(PointerEventData eventData) => OnHoverEvent?.Invoke(this, false);

    private void OnDisable() => OnHoverEvent?.Invoke(this, false);
}
