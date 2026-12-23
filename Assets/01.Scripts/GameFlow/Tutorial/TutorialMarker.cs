using UnityEngine;

/// <summary>
/// 안내 강조의 표시 — 그 자리(월드 오브젝트·UI)에 붙여 <see cref="_target"/>을 정해 둔다. 상태는 <see cref="Highlight"/>(종류 <see cref="HighlightType.Tutorial"/>),
/// 찍는 쪽은 <see cref="TutorialDirector"/>. 그림 = 깜빡이는 고리(코드로 만든 텍스처) — 월드면 SpriteRenderer, UI면 Image.
/// 이 오브젝트는 켜 둔다(꺼지면 알림을 못 듣는다) — 그림은 자식.
/// </summary>
public class TutorialMarker : HighlighterBase
{
    /// <summary><see cref="HighlightKey.Of"/>의 대역 — 안내 대상. 재사용 금지.</summary>
    public const uint HighlightBand = 2;

    [SerializeField] private TutorialTargetType _target;

    [Tooltip("월드 고리 반지름(유닛). UI면 무시 — 부모 크기 + 여백.")]
    [SerializeField] private float _worldRadius = 2.4f;

    [Tooltip("UI 고리가 부모보다 바깥으로 나가는 여백(px).")]
    [SerializeField] private float _uiPadding = 10f;

    private GameObject _visual;
    private Transform _visualTransform;
    private SpriteRenderer _renderer;
    private UnityEngine.UI.Image _image;

    private static Sprite s_ring;
    private static Sprite s_worldRing;

    // 월드 고리 — 필드의 주황·빨강 사거리 원(Effect_Back)·바닥 무늬와 섞이지 않게 더 밝고 두껍게, 더 크게 뛴다(다듬기 P-2).
    private static readonly Color WorldColor = new(1f, 0.55f, 0.1f, 1f);
    private const float WorldThickness = 10f;
    private const int WorldSortingOrder = 100;

    public TutorialTargetType Target => _target;

    public static HighlightKey KeyOf(TutorialTargetType target)
        => target == TutorialTargetType.None ? HighlightKey.None : HighlightKey.Of(HighlightBand, (uint)target);

    private void Awake()
    {
        _highlightType = HighlightType.Tutorial;
        BuildVisual();
        SetKey(KeyOf(_target));
    }

    /// <summary>코드로 붙인 표시(재사용하는 목록 줄) — 대상·UI 여백을 바꾼다. None이면 안 보인다.</summary>
    public void SetTarget(TutorialTargetType target, float uiPadding)
    {
        _target = target;
        if (!Mathf.Approximately(_uiPadding, uiPadding))
        {
            _uiPadding = uiPadding;
            if (_visualTransform is RectTransform rt)
            {
                rt.offsetMin = new Vector2(-uiPadding, -uiPadding);
                rt.offsetMax = new Vector2(uiPadding, uiPadding);
            }
        }
        SetKey(KeyOf(target));
    }

    protected override void Apply(int count)
    {
        if (_visual != null && _visual.activeSelf != count > 0) _visual.SetActive(count > 0);
    }

    private void Update()
    {
        if (_visual == null || !_visual.activeSelf) return;

        float t = Time.unscaledTime;
        float wave = Mathf.Sin(t * 6f);
        bool world = _renderer != null;
        _visualTransform.localScale = Vector3.one * (1f + (world ? 0.12f : 0.08f) * wave);

        Color c = world ? WorldColor : UIPaletteSO.Current.accent;
        c.a = world ? 0.8f + 0.2f * wave : 0.65f + 0.35f * wave;
        if (_renderer != null) _renderer.color = c;
        if (_image != null) _image.color = c;
    }

    private void BuildVisual()
    {
        if (_visual != null) return;

        _visual = new GameObject("TutorialRing");
        _visualTransform = _visual.transform;

        if (transform is RectTransform)
        {
            // AddComponent<RectTransform>은 Transform을 갈아 끼운다 — 앞서 잡은 transform은 파괴된 것이 되니 다시 잡는다.
            RectTransform rt = _visual.AddComponent<RectTransform>();
            _visualTransform = rt;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-_uiPadding, -_uiPadding);
            rt.offsetMax = new Vector2(_uiPadding, _uiPadding);
            _image = _visual.AddComponent<UnityEngine.UI.Image>();
            _image.sprite = Ring();
            _image.type = UnityEngine.UI.Image.Type.Sliced;
            _image.raycastTarget = false;
            // 줄·탭에 레이아웃 그룹이 있어도 끼어들지 않게.
            _visual.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
        }
        else
        {
            _visualTransform.SetParent(transform, false);
            _renderer = _visual.AddComponent<SpriteRenderer>();
            _renderer.sprite = WorldRing();
            _renderer.sortingLayerName = "Effect_Front"; // 사거리 원(UnitRangeIndicator)은 Effect_Back
            _renderer.sortingOrder = WorldSortingOrder;
            _renderer.drawMode = SpriteDrawMode.Sliced;
            _renderer.size = Vector2.one * (_worldRadius * 2f);
        }

        _visual.SetActive(false);
    }

    // 64² 고리. 테두리 9칸 슬라이스 — UI·월드 둘 다 늘여 쓴다. 월드는 더 두꺼운 것.
    private static Sprite Ring() => s_ring != null ? s_ring : s_ring = MakeRing(5f, "TutorialRing");
    private static Sprite WorldRing() => s_worldRing != null ? s_worldRing : s_worldRing = MakeRing(WorldThickness, "TutorialRingWorld");

    private static Sprite MakeRing(float thickness, string name)
    {
        const int size = 64;
        Texture2D tex = new(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = name };
        Color32[] px = new Color32[size * size];
        const float half = size * 0.5f - 1f;
        const float corner = 16f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // 둥근 사각형의 부호 거리(안 = 음수). 테두리 = -thickness..0
            float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (half - corner);
            float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (half - corner);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float dist = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
            float a = Mathf.Clamp01(0.5f - dist) * Mathf.Clamp01(dist + thickness + 0.5f);
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        tex.SetPixels32(px);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
    }
}
