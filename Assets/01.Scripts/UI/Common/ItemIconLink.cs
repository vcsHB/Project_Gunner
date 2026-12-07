using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 아이템 아이콘을 누르면 그 아이템의 코덱스(<see cref="PopupItemCodex"/>)를 연다(2026-12-08).
/// 자원 표기(<see cref="CostStrip"/>)의 아이콘마다 붙는다 — 아이콘 Image의 raycastTarget이 켜져 있어야 한다.
/// 부모가 버튼(건설 창의 줄)이어도 아이콘을 누르면 여기서 끝난다(가장 안쪽 클릭 받는 것이 받는다).
/// </summary>
public class ItemIconLink : MonoBehaviour, IPointerClickHandler
{
    public ItemDataSO Item { get; set; }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (Item == null || eventData.button != PointerEventData.InputButton.Left) return;
        PopupItemCodex.Open(Item);
    }
}
