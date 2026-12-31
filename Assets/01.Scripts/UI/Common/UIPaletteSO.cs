using UnityEngine;

/// <summary>
/// <b>UI 색 한 곳</b>(UI 틀). 창마다 흩어져 있던 색 상수(모자람 빨강·흐린 글·강조)를 여기서 읽는다.
/// 에셋은 <c>Resources/UI/UIPalette</c> 하나. 없으면 코드 기본값을 쓴다(창이 깨지지 않게).
///
/// 상태색 넷(보통·좋음·주의·나쁨) + 흐린 글 + 강조 + 버튼 3종 + 등급색(<see cref="ItemGradeType"/> 순서).
/// 꾸밈(최종 색)은 마지막 단계에서 이 에셋만 고친다.
/// </summary>
[CreateAssetMenu(menuName = "SO/UI/Palette")]
public class UIPaletteSO : ScriptableObject
{
    public const string ResourcePath = "UI/UIPalette";

    [Header("글")]
    public Color text = Color.white;
    public Color textDim = new(0.55f, 0.57f, 0.62f, 1f);
    public Color accent = new(1f, 0.82f, 0.3f, 1f);

    [Header("상태")]
    public Color good = new(0.45f, 0.9f, 0.55f, 1f);
    public Color info = new(0.55f, 0.85f, 1f, 1f);
    public Color warn = new(1f, 0.75f, 0.3f, 1f);
    public Color bad = new(1f, 0.45f, 0.4f, 1f);

    [Header("창")]
    public Color windowBackground = new(0.09f, 0.1f, 0.13f, 0.94f);
    [Tooltip("전체 화면 창 바탕 — 불투명. 뒤가 비치지 않게.")]
    public Color screenBackground = new(0.06f, 0.07f, 0.09f, 1f);
    [Tooltip("모달 뒤를 덮는 어두운 바탕(UIBackdrop) — 알파가 어둡기.")]
    public Color modalDim = new(0.02f, 0.03f, 0.05f, 0.6f);
    public Color header = new(0.16f, 0.18f, 0.23f, 1f);
    public Color rowNormal = new(0.15f, 0.17f, 0.21f, 0.9f);
    public Color rowSelected = new(0.32f, 0.27f, 0.12f, 1f);

    [Header("버튼")]
    public Color buttonPrimary = new(0.85f, 0.62f, 0.18f, 1f);
    public Color buttonSecondary = new(0.24f, 0.27f, 0.33f, 1f);
    public Color buttonDanger = new(0.7f, 0.24f, 0.2f, 1f);

    [Header("등급 (ItemGradeType 순서: None, Common, Normal, Rare, Unique, Legend)")]
    public Color[] grades =
    {
        new(0.8f, 0.8f, 0.8f, 1f),
        new(0.8f, 0.8f, 0.8f, 1f),
        new(0.45f, 0.9f, 0.55f, 1f),
        new(0.4f, 0.65f, 1f, 1f),
        new(0.8f, 0.5f, 1f, 1f),
        new(1f, 0.7f, 0.25f, 1f),
    };

    public Color Grade(ItemGradeType grade)
    {
        int i = (int)grade;
        return grades != null && i >= 0 && i < grades.Length ? grades[i] : text;
    }

    private static UIPaletteSO s_current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_current = null;

    /// <summary>쓰는 팔레트. 에셋이 없으면 기본값으로 하나 만든다.</summary>
    public static UIPaletteSO Current
    {
        get
        {
            if (s_current != null) return s_current;

            s_current = Resources.Load<UIPaletteSO>(ResourcePath);
            if (s_current == null) s_current = CreateInstance<UIPaletteSO>();
            return s_current;
        }
    }

    /// <summary>리치 텍스트 색 태그용.</summary>
    public static string Hex(Color color) => ColorUtility.ToHtmlStringRGB(color);
}
