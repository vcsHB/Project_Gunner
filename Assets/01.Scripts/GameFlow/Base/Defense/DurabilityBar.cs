using UnityEngine;

/// <summary>구조물 위의 작은 내구도 막대(월드). 가득이면 숨긴다. 색 = 남은 비율(팔레트).</summary>
public class DurabilityBar : MonoBehaviour
{
    private const float Height = 0.14f;
    private const string Layer = "Effect_Front";

    private static Sprite s_white;

    private SpriteRenderer _back;
    private SpriteRenderer _fill;
    private float _width;

    /// <param name="size">구조물 한 변(월드). 막대는 위쪽 변 바로 안쪽에 선다.</param>
    public static DurabilityBar Create(Transform parent, float size)
    {
        GameObject go = new("DurabilityBar");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, size * 0.5f - Height, 0f);

        DurabilityBar bar = go.AddComponent<DurabilityBar>();
        bar._width = size * 0.8f;
        bar._back = bar.Part("Back", 40, new Color(0f, 0f, 0f, 0.7f));
        bar._fill = bar.Part("Fill", 41, Color.white);
        bar._back.transform.localScale = new Vector3(bar._width + 0.06f, Height, 1f);
        go.SetActive(false);
        return bar;
    }

    public void Set(int current, int max)
    {
        bool show = max > 0 && current < max;
        if (gameObject.activeSelf != show) gameObject.SetActive(show);
        if (!show) return;

        float ratio = Mathf.Clamp01((float)current / max);
        UIPaletteSO palette = UIPaletteSO.Current;
        _fill.color = ratio > 0.6f ? palette.good : ratio > 0.3f ? palette.warn : palette.bad;
        _fill.transform.localScale = new Vector3(_width * ratio, Height - 0.05f, 1f);
        _fill.transform.localPosition = new Vector3(_width * (ratio - 1f) * 0.5f, 0f, 0f);
    }

    private SpriteRenderer Part(string partName, int order, Color color)
    {
        GameObject go = new(partName);
        go.transform.SetParent(transform, false);
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = White();
        r.color = color;
        r.sortingLayerName = Layer;
        r.sortingOrder = order;
        return r;
    }

    private static Sprite White()
    {
        if (s_white != null) return s_white;

        Texture2D tex = new(1, 1) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        s_white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return s_white;
    }
}
