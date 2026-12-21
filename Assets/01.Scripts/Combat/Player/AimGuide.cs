using UnityEngine;

/// <summary>
/// 마우스 시점의 조준 표시 — 조준점(커서 모양) 대신:
///
/// | 표시 | 무엇 |
/// |---|---|
/// | <b>조준 보조선</b> | 조준 원점에서 조준 방향으로, 표시한 목표까지(없으면 조준 거리까지). 끝으로 갈수록 옅다 |
/// | <b>타게팅 마크</b> | 정면 <see cref="MarkAngle"/>도 안, 조준 거리 안의 적대 대상 중 조준선에 가장 가까운 하나. 고리가 숨 쉬듯 커졌다 작아진다 |
///
/// <b>표시만 한다</b> — 마크가 있다고 탄이 그쪽으로 꺾이지 않는다(조준 보정 없음). 고르는 규칙은 <see cref="AimTargeting"/>(자동 조준과 같다).
/// 자동 조준이 대상을 잡으면 조준 방향이 그 대상을 가리키므로 마크도 자연히 그 대상에 붙는다.
/// 에셋 없이 런타임에 만든다(선 = LineRenderer, 고리 = 코드로 만든 텍스처). 그림이 생기면 갈아 끼운다.
/// <see cref="PlayerAimPoint"/>가 들고 그린다.
/// </summary>
public sealed class AimGuide
{
    public const float MarkAngle = 12f;

    private readonly LineRenderer _line;
    private readonly SpriteRenderer _mark;
    private readonly Transform _root;

    public TargetBase Marked { get; private set; }

    public AimGuide(string sortingLayer)
    {
        GameObject root = new("[AimGuide]");
        _root = root.transform;

        Material material = new(Shader.Find("Sprites/Default"));

        GameObject lineGo = new("GuideLine");
        lineGo.transform.SetParent(_root, false);
        _line = lineGo.AddComponent<LineRenderer>();
        _line.sharedMaterial = material;
        _line.positionCount = 2;
        _line.useWorldSpace = true;
        _line.numCapVertices = 2;
        _line.startWidth = 0.05f;
        _line.endWidth = 0.03f;
        _line.sortingLayerName = sortingLayer;
        _line.sortingOrder = 40;

        GameObject markGo = new("TargetMark");
        markGo.transform.SetParent(_root, false);
        _mark = markGo.AddComponent<SpriteRenderer>();
        _mark.sprite = RingSprite();
        _mark.sharedMaterial = material;
        _mark.sortingLayerName = sortingLayer;
        _mark.sortingOrder = 41;

        SetVisible(false);
    }

    public void SetColors(Color line, Color mark)
    {
        Color end = line;
        end.a = 0f;
        _line.startColor = line;
        _line.endColor = end;
        _mark.color = mark;
    }

    public void SetVisible(bool visible)
    {
        if (_root == null) return;

        _root.gameObject.SetActive(visible);
        if (!visible) Marked = null;
    }

    public void Destroy()
    {
        if (_root != null) Object.Destroy(_root.gameObject);
    }

    /// <summary>프레임마다. <paramref name="self"/>는 자기 자신 — 표시에서 뺀다.</summary>
    public void Update(Vector2 origin, Vector2 direction, float range, Agent self)
    {
        Marked = AimTargeting.Find(origin, direction, range, MarkAngle, self);

        Vector2 end = origin + direction * range;
        if (Marked != null)
        {
            // 표시한 목표까지만 — 선이 목표를 뚫고 지나가면 어디를 노리는지 흐려진다.
            float along = Vector2.Dot(Marked.AimPosition - origin, direction);
            end = origin + direction * Mathf.Clamp(along, 0f, range);
        }

        end = MapGrid.ClipLine(origin, end);

        _line.SetPosition(0, origin);
        _line.SetPosition(1, end);

        _mark.enabled = Marked != null;
        if (Marked == null) return;

        float pulse = 1f + Mathf.Sin(Time.unscaledTime * 8f) * 0.08f;
        _mark.transform.position = Marked.AimPosition;
        _mark.transform.localScale = Vector3.one * (0.9f * pulse);
    }

    private static Sprite s_ring;

    // 고리 하나 — 에셋 없이. 64px, 두께 6px.
    private static Sprite RingSprite()
    {
        if (s_ring != null) return s_ring;

        const int size = 64;
        Texture2D tex = new(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        float r = size * 0.5f - 1f;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
            float a = Mathf.Clamp01(1f - Mathf.Abs(d - (r - 3f)) / 3f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }

        tex.Apply();
        s_ring = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return s_ring;
    }
}
