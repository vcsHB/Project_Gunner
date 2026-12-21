using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 지도 위의 네모 점 묶음(재사용). 매 프레임 <see cref="Begin"/> → <see cref="Add"/>… → <see cref="End"/>. 자리는 부모의 왼쪽 아래 기준.
/// </summary>
public sealed class MapDots
{
    private readonly RectTransform _root;
    private readonly List<Image> _dots = new();
    private int _used;

    public MapDots(RectTransform root) => _root = root;

    public void Begin() => _used = 0;

    public void Add(Vector2 at, float size, Color color)
    {
        if (_used == _dots.Count) _dots.Add(Create());

        Image dot = _dots[_used++];
        dot.enabled = true;
        dot.color = color;
        dot.rectTransform.anchoredPosition = at;
        dot.rectTransform.sizeDelta = new Vector2(size, size);
    }

    public void End()
    {
        for (int i = _used; i < _dots.Count; i++) _dots[i].enabled = false;
    }

    private Image Create()
    {
        GameObject go = new("Dot", typeof(RectTransform), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(_root, false);
        rt.anchorMin = rt.anchorMax = Vector2.zero;

        Image image = go.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }
}
