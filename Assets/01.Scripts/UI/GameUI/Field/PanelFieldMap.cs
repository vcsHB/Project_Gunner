using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 필드 전체 지도. 미니맵을 누르거나 M, ESC로 닫힌다. 그림과 점은 <see cref="HudFieldMinimap"/>의 것 — 가 본 곳만 보인다.
/// 맵 전체를 창에 맞춘다(확대·이동 없음). 떠 있어도 게임은 멈추지 않는다.
/// </summary>
public class PanelFieldMap : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;
    [SerializeField] private RectTransform _viewport;
    [SerializeField] private RawImage _cells;
    [SerializeField] private RectTransform _overlayRoot;

    private MapDots _dots;

    protected override void OnShow() => RefreshLocalization();

    protected override void RefreshLocalization()
    {
        if (_frame == null) return;

        MapDataSO data = FieldMap.Current != null ? FieldMap.Current.Data : null;
        _frame.Title = data != null ? data.DisplayName : Localization.Get("ui.map.field", "지도");
    }

    private void LateUpdate()
    {
        HudFieldMinimap map = HudFieldMinimap.Current;
        if (!IsShown || map == null || map.Texture == null) return;

        Vector2 cells = new(map.Texture.width, map.Texture.height);
        Vector2 size = _viewport.rect.size;
        float ppc = Mathf.Min(size.x / cells.x, size.y / cells.y);
        Vector2 min = (size - cells * ppc) * 0.5f;

        _cells.texture = map.Texture;
        RectTransform rt = _cells.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.sizeDelta = cells * ppc;
        rt.anchoredPosition = min;

        _dots ??= new MapDots(_overlayRoot);
        map.DrawMarks(_dots, cell => min + cell * ppc, ppc);
    }
}
