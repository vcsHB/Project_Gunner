using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화면 위쪽 가운데의 습격 줄 — 남은 시간 / 예고(붉게) / "파도 2/3 · 남은 적 7". 예고부터 화면 가장자리에 올 방향 화살표.
/// 화살표는 카메라가 돌아도(탑승) 월드 방향을 가리킨다.
/// </summary>
public class HudRaid : MonoBehaviour
{
    [SerializeField] private Image _background;
    [SerializeField] private TextMeshProUGUI _text;

    [Tooltip("화살표. 화면 전체를 덮는 부모 안에서 가운데가 앵커.")]
    [SerializeField] private RectTransform _arrow;

    [Tooltip("화살표를 화면 끝에서 이만큼 들인다.")]
    [SerializeField, Min(0f)] private float _edgeMargin = 90f;

    private Color _backgroundColor;
    private Image _arrowImage;

    // 글은 보이는 값이 바뀔 때만 다시 만든다 — 매 프레임 문자열을 만들면 프레임마다 GC.
    private RaidPhase _shownPhase;
    private long _shownKey = long.MinValue;
    private LanguageType _shownLanguage;

    private void Awake()
    {
        if (_background != null) _backgroundColor = _background.color;
        if (_arrow == null) return;

        _arrowImage = _arrow.GetComponent<Image>();
        _arrowImage.sprite = RaidArrow.Sprite;
        _arrow.gameObject.SetActive(false);
    }

    private void Update()
    {
        RaidDirector raid = RaidDirector.Current;
        if (raid == null || _text == null) return;

        bool shown = !BaseState.Current.ActiveSite.Pending; // 확보 방어 중(C-3) — 습격은 확보가 끝난 뒤부터
        if (_text.enabled != shown)
        {
            _text.enabled = shown;
            if (_background != null) _background.enabled = shown;
        }
        if (!shown)
        {
            DrawArrow(false, Vector2Int.zero, Color.clear);
            return;
        }

        UIPaletteSO palette = UIPaletteSO.Current;
        bool alert = raid.ShowsSide;

        _text.color = raid.Phase == RaidPhase.None ? palette.textDim : palette.text;

        long key = raid.Phase == RaidPhase.Active
            ? ((long)raid.Wave << 40) | ((long)raid.WaveCount << 20) | (uint)raid.EnemiesLeft
            : raid.Phase == RaidPhase.None ? 0 : ((raid.RemainingMs + 999) / 1000 << 8) | (uint)((raid.Side.x + 1) * 3 + raid.Side.y + 1);
        if (raid.Phase != _shownPhase || key != _shownKey || Localization.Language != _shownLanguage)
        {
            _shownPhase = raid.Phase;
            _shownKey = key;
            _shownLanguage = Localization.Language;
            _text.text = BuildText(raid);
        }

        if (_background != null)
        {
            Color bad = palette.bad;
            _background.color = alert ? new Color(bad.r * 0.6f, bad.g * 0.35f, bad.b * 0.35f, 0.9f) : _backgroundColor;
        }

        DrawArrow(alert, raid.Side, palette.bad);
    }

    private static string BuildText(RaidDirector raid)
    {
        return raid.Phase switch
        {
            RaidPhase.Active => Localization.Format("ui.raid.wave", "파도 {0}/{1} · 남은 적 {2}", raid.Wave, raid.WaveCount, raid.EnemiesLeft),
            RaidPhase.Warning => $"{Localization.Get("ui.raid.incoming", "습격 임박")} {Clock(raid.RemainingMs)} · {RaidDirector.SideName(raid.Side)}",
            RaidPhase.Counting => $"{Localization.Get("ui.raid.next", "다음 습격")} {Clock(raid.RemainingMs)}",
            _ => Localization.Get("ui.raid.none", "습격 없음"),
        };
    }

    private void DrawArrow(bool show, Vector2Int side, Color color)
    {
        if (_arrow == null) return;

        Camera cam = Camera.main;
        show &= cam != null;
        if (_arrow.gameObject.activeSelf != show) _arrow.gameObject.SetActive(show);
        if (!show) return;

        Vector2 dir = Quaternion.Inverse(cam.transform.rotation) * (Vector2)side;
        Vector2 half = ((RectTransform)_arrow.parent).rect.size * 0.5f - Vector2.one * _edgeMargin;
        float scale = Mathf.Min(half.x / Mathf.Max(0.001f, Mathf.Abs(dir.x)), half.y / Mathf.Max(0.001f, Mathf.Abs(dir.y)));

        _arrow.anchoredPosition = dir * scale;
        _arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        color.a = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 6f);
        _arrowImage.color = color;
    }

    /// <summary>남은 시간 — "12:34", 한 시간부터 "1:02:03".</summary>
    public static string Clock(long ms)
    {
        long s = (ms + 999) / 1000;
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }
}

/// <summary>위를 보는 세모 스프라이트 — 코드로 한 번 만든다(HUD·지도가 같이 쓴다).</summary>
public static class RaidArrow
{
    private const int Size = 48;
    private static Sprite s_sprite;

    public static Sprite Sprite
    {
        get
        {
            if (s_sprite != null) return s_sprite;

            Texture2D tex = new(Size, Size, TextureFormat.RGBA32, false) { name = "RaidArrow", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float half = (1f - (float)y / Size) * Size * 0.5f;
                float edge = half - Mathf.Abs(x + 0.5f - Size * 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(edge)));
            }

            tex.Apply();
            s_sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
            return s_sprite;
        }
    }
}
