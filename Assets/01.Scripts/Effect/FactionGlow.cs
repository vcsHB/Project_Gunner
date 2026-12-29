using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 진영 강조색 발광(E-4) — 유닛 루트에 둔다. 밑의 SpriteRenderer를 진영 재질로 바꾼다.
/// <c>Gunner/CommonUnit</c> 재질 → 그 재질의 진영 복사본, <c>Sprite-Lit-Default</c> → <see cref="_flatMaterial"/>(두께 0 CommonUnit)의 진영 복사본.
/// 셰이더가 그림 안의 채도 높은 픽셀(또는 스프라이트 보조 텍스처 <c>_Emission</c>)을 골라 조명 뒤에 진영색으로 덮는다 — 어두운 곳에서도 보인다.
/// <see cref="_outline"/> > 0이면 실루엣 가장자리 한 픽셀도 덮는다(R-5 — 강조색 픽셀이 없는 적 그림이 검은 덩어리로 보였다).
///
/// 복사본은 (원본, 색, 세기)마다 하나 — 같은 진영끼리 묶어 그리기(SRP Batcher)가 유지된다. 런타임에만 만든다(에셋 아님).
/// 그림자·실드(유닛 실드·파츠 실드 껍질)는 뺀다. Start와 조립(<see cref="MechaAssembler.OnAssembledEvent"/>) 때 다시 건다 — 새 파츠가 기본 재질로 들어온다.
/// 번쩍임(<see cref="HitFlashFeedback"/>)은 CommonUnit이면 재질을 안 바꾸고 _HitBlinkLevel만 올린다 → 셰이더가 번쩍이는 동안 발광을 뺀다.
/// </summary>
public class FactionGlow : MonoBehaviour
{
    private const string CommonUnitShader = "Gunner/CommonUnit";
    private const string LitDefaultShader = "Universal Render Pipeline/2D/Sprite-Lit-Default";

    private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
    private static readonly int GlowOutlineId = Shader.PropertyToID("_GlowOutline");

    private static readonly Dictionary<(Material, Color32, int, int), Material> s_variants = new();
    private static readonly Dictionary<Material, Material> s_sourceOf = new();
    private static readonly List<SpriteRenderer> s_buffer = new();

    [Tooltip("강조색. 플레이어 = 시안, 적 = 붉은색.")]
    [SerializeField] private Color _color = new(1f, 0.22f, 0.16f, 1f);

    [Tooltip("덮는 세기(0 = 안 빛남, 1 = 강조색 픽셀을 진영색으로 다 덮음).")]
    [SerializeField, Range(0f, 1f)] private float _strength = 1f;

    [Tooltip("실루엣 가장자리 한 픽셀을 강조색으로(R-5) — 강조색 픽셀이 없는 어두운 그림도 읽히게. 적 = 1, 플레이어 = 0.")]
    [SerializeField, Range(0f, 1f)] private float _outline = 1f;

    [Tooltip("Sprite-Lit-Default 렌더러를 바꿀 두께 0 CommonUnit 재질(Unit_Flat). 비우면 그 렌더러는 그대로.")]
    [SerializeField] private Material _flatMaterial;

    private MechaAssembler _assembler;

    private void Awake()
    {
        _assembler = GetComponentInChildren<MechaAssembler>(true);
        if (_assembler != null) _assembler.OnAssembledEvent += Apply;
    }

    private void OnDestroy()
    {
        if (_assembler != null) _assembler.OnAssembledEvent -= Apply;
    }

    private void Start() => Apply();

    public void Apply()
    {
        GetComponentsInChildren(true, s_buffer);
        for (int i = 0; i < s_buffer.Count; i++)
        {
            SpriteRenderer r = s_buffer[i];
            if (Excluded(r)) continue;

            Material current = r.sharedMaterial;
            if (current == null || current != HitFlashFeedback.OriginalMaterial(r)) continue; // 번쩍임이 재질을 바꾼 중 — 다음 조립에

            Material source = s_sourceOf.TryGetValue(current, out Material src) ? src : current;
            string shader = source.shader.name;
            if (shader == LitDefaultShader) source = _flatMaterial;
            else if (shader != CommonUnitShader) continue;
            if (source == null) continue;

            r.sharedMaterial = Variant(source);
        }
        s_buffer.Clear();
    }

    private Material Variant(Material source)
    {
        var key = (source, (Color32)_color, Mathf.RoundToInt(_strength * 100f), Mathf.RoundToInt(_outline * 100f));
        if (s_variants.TryGetValue(key, out Material v) && v != null) return v;

        v = new Material(source) { name = source.name + "_Glow", hideFlags = HideFlags.DontSave };
        v.SetColor(GlowColorId, _color);
        v.SetFloat(GlowStrengthId, _strength);
        v.SetFloat(GlowOutlineId, _outline);
        s_variants[key] = v;
        s_sourceOf[v] = source;
        return v;
    }

    /// <summary>진영 복사본이면 그 원본(발광 0), 아니면 그대로. 잔해처럼 발광을 뺀 복제에 — 블록 없이 원본 재질끼리 묶여 그려진다.</summary>
    public static Material SourceOf(Material m)
        => m != null && s_sourceOf.TryGetValue(m, out Material src) ? src : m;

    /// <summary>그림자·실드(유닛 실드 = ShieldHitArea 밑, 깨짐 잔상 ShieldBreakGhost 포함 / 파츠 실드 껍질 = PartShieldVisual).</summary>
    private static bool Excluded(SpriteRenderer r)
        => r.name == PartShield.VisualName
        || r.GetComponentInParent<Shadow>(true) != null || r.GetComponentInParent<ShieldHitArea>(true) != null;

    /// <summary>도메인 리로드를 끈 플레이에서도 지난 판 복사본이 남지 않게.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        foreach (Material v in s_variants.Values)
            if (v != null) Destroy(v);
        s_variants.Clear();
        s_sourceOf.Clear();
        s_buffer.Clear();
    }

#if UNITY_EDITOR
    // 플레이를 끝낼 때 — 다음 플레이 전까지 에디터에 복사본이 떠 있지 않게.
    [UnityEditor.InitializeOnLoadMethod]
    private static void HookPlayModeExit()
        => UnityEditor.EditorApplication.playModeStateChanged += s =>
        {
            if (s != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            foreach (Material v in s_variants.Values)
                if (v != null) DestroyImmediate(v);
            s_variants.Clear();
            s_sourceOf.Clear();
        };
#endif
}
