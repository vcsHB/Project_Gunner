using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>행성 그림(RawImage) 위의 입력 — 끌기 = 돌리기, 끌지 않고 떼기 = 고르기. 뷰포트 좌표(0~1)로 넘긴다. <see cref="PanelPlanetMap"/>가 듣는다.</summary>
[RequireComponent(typeof(RectTransform))]
public class PlanetViewport : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerClickHandler
{
    public event Action<Vector2> OnDragEvent;
    public event Action<Vector2> OnClickEvent;

    private RectTransform _rect;

    private void Awake() => _rect = (RectTransform)transform;

    public void OnPointerDown(PointerEventData eventData) { }

    public void OnDrag(PointerEventData eventData) => OnDragEvent?.Invoke(eventData.delta);

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.dragging) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, eventData.position, eventData.pressEventCamera, out Vector2 local)) return;

        Rect r = _rect.rect;
        OnClickEvent?.Invoke(new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height));
    }
}
