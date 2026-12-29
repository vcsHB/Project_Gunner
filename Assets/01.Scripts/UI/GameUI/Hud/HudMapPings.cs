using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 지도 핑 보이기(U-4) — <see cref="MapPings"/> 이벤트를 받아 핑마다 표식 하나. 주둔지·필드 둘 다(<see cref="GarrisonUILoader"/>).
///
/// | 상태 | 보임 |
/// |---|---|
/// | 화면 안 | 그 자리(월드 → 화면)에 마름모 + 글. 처음 화면에 든 순간 강조 한 번(펀치 + 퍼지는 고리) |
/// | 화면 밖, 아직 안 봄 | 화면 가장자리 화살표(길쭉한 마름모) + 글·거리 |
/// | 화면 밖, 이미 봄 | 안 보임(가장자리 표시는 한 번 보면 끝) |
///
/// HUD 층이라 줌과 상관없이 같은 크기. 끝나기 1초 전부터 흐려진다.
/// 전체 지도(<see cref="PanelBaseMap"/>·<see cref="PanelFieldMap"/>)가 떠 있으면 "봄"으로 치지 않는다 — 지도에 가려 강조가 안 보인다.
/// </summary>
public class HudMapPings : MonoBehaviour
{
    public const string ArtSlot = "UI_MapPing";

    [Tooltip("표식 견본(꺼 둔 자식). Pointer > Shape(마름모 Image) · Ring(강조 고리 Image) · Label(TMP).")]
    [SerializeField] private RectTransform _template;
    [Tooltip("화면 끝에서 가장자리 표시를 둘 안쪽 여백(px, 캔버스 기준).")]
    [SerializeField, Min(0f)] private float _edgeMargin = 60f;

    private sealed class View
    {
        public MapPing ping;
        public RectTransform root;
        public RectTransform pointer;
        public Image shape;
        public Image ring;
        public TextMeshProUGUI label;
        public CanvasGroup group;
        public bool seen;
        public Tween pulse;
        public int shownDist = int.MinValue; // 글에 쓴 거리(m, 화면 안 = -1) — 바뀔 때만 글을 새로 만든다
        public bool shownEdge;
    }

    private readonly List<View> _views = new();
    private RectTransform _rect;

    public static HudMapPings Current { get; private set; }

    /// <summary>확인용 — 가장자리 표시 중인 수 / 강조 횟수.</summary>
    public int EdgeShown { get; private set; }
    public int Pulses { get; private set; }

    private void Awake()
    {
        Current = this;
        _rect = (RectTransform)transform;
        if (_template != null) _template.gameObject.SetActive(false);
        MapPings.Clear(); // 새 판 — 지난 씬 핑 버림
    }

    private void OnEnable()
    {
        MapPings.OnPlacedEvent += HandlePlaced;
        MapPings.OnRemovedEvent += HandleRemoved;

        // 꺼져 있던 동안 생기고 없어진 것 — 지금 살아 있는 핑으로 다시 맞춘다.
        for (int i = _views.Count - 1; i >= 0; i--) DestroyView(i);
        IReadOnlyList<MapPing> active = MapPings.Active;
        for (int i = 0; i < active.Count; i++) HandlePlaced(active[i]);
    }

    private void OnDisable()
    {
        MapPings.OnPlacedEvent -= HandlePlaced;
        MapPings.OnRemovedEvent -= HandleRemoved;
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        for (int i = 0; i < _views.Count; i++) _views[i].pulse?.Kill();
    }

    private void DestroyView(int i)
    {
        _views[i].pulse?.Kill();
        if (_views[i].root != null) Destroy(_views[i].root.gameObject);
        _views.RemoveAt(i);
    }

    // 전체 지도가 떠 있다 — 만들지 않고 이미 있는 것만 본다.
    private static bool FullMapShown()
    {
        GarrisonUILoader loader = GarrisonUILoader.Current;
        if (loader == null) return false;
        return (loader.IsLoaded<PanelBaseMap>() && loader.Get<PanelBaseMap>().IsShown)
            || (loader.IsLoaded<PanelFieldMap>() && loader.Get<PanelFieldMap>().IsShown);
    }

    private void HandlePlaced(MapPing ping)
    {
        if (_template == null) return;

        RectTransform rt = Instantiate(_template, _template.parent);
        rt.gameObject.SetActive(true);
        View view = new()
        {
            ping = ping,
            root = rt,
            pointer = (RectTransform)rt.Find("Pointer"),
            ring = rt.Find("Ring") != null ? rt.Find("Ring").GetComponent<Image>() : null,
            label = rt.GetComponentInChildren<TextMeshProUGUI>(true),
            group = rt.GetComponent<CanvasGroup>(),
        };
        view.shape = view.pointer != null ? view.pointer.GetComponentInChildren<Image>(true) : null;
        Sprite art = ArtSlotTableSO.GetArt(ArtSlot);
        if (art != null && view.shape != null) view.shape.sprite = art;

        Color color = MapPings.ColorOf(ping.Color);
        if (view.shape != null) view.shape.color = color;
        if (view.label != null) view.label.color = color;
        if (view.ring != null) view.ring.color = new Color(color.r, color.g, color.b, 0f);
        _views.Add(view);
        Place(view, Camera.main, FullMapShown());
    }

    private void HandleRemoved(int id)
    {
        for (int i = _views.Count - 1; i >= 0; i--)
        {
            if (_views[i].ping.Id == id) DestroyView(i);
        }
    }

    private void LateUpdate()
    {
        MapPings.Tick();

        Camera cam = Camera.main;
        bool mapShown = _views.Count > 0 && FullMapShown();
        int edge = 0;
        for (int i = 0; i < _views.Count; i++)
            if (Place(_views[i], cam, mapShown)) edge++;
        EdgeShown = edge;
    }

    // true = 가장자리 표시 중.
    private bool Place(View view, Camera cam, bool mapShown)
    {
        if (view.root == null || cam == null) return false;

        Vector2 world = view.ping.World;
        Vector3 vp = cam.WorldToViewportPoint(world);
        Vector2 size = _rect.rect.size;
        Vector2 local = new((vp.x - 0.5f) * size.x, (vp.y - 0.5f) * size.y);
        Vector2 half = size * 0.5f - new Vector2(_edgeMargin, _edgeMargin);
        bool offScreen = Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y;

        if (!offScreen && !view.seen && !mapShown)
        {
            view.seen = true;
            Pulse(view);
        }

        bool show = !offScreen || !view.seen;
        if (view.root.gameObject.activeSelf != show) view.root.gameObject.SetActive(show);
        if (!show) return false;

        if (offScreen)
        {
            float sx = local.x != 0f ? half.x / Mathf.Abs(local.x) : float.MaxValue;
            float sy = local.y != 0f ? half.y / Mathf.Abs(local.y) : float.MaxValue;
            local *= Mathf.Min(sx, sy);
        }
        view.root.anchoredPosition = local;

        if (view.pointer != null)
        {
            float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
            view.pointer.localRotation = Quaternion.Euler(0f, 0f, offScreen ? angle - 90f : 0f);
            if (offScreen) view.pointer.localScale = new Vector3(0.75f, 1.5f, 1f);
            else if (view.pulse == null || !view.pulse.IsActive()) view.pointer.localScale = Vector3.one; // 강조 펀치를 덮지 않게
        }

        if (view.label != null)
        {
            // 글은 거리(m)·가장자리 여부가 바뀔 때만 새로 만든다(매 프레임 글 할당 없음).
            int dist = -1;
            if (offScreen)
            {
                Vector2 from = PlayerPilot.LocalMecha != null ? (Vector2)PlayerPilot.LocalMecha.transform.position : (Vector2)cam.transform.position;
                dist = Mathf.RoundToInt(Vector2.Distance(from, world));
            }
            if (dist != view.shownDist || offScreen != view.shownEdge)
            {
                view.shownDist = dist;
                view.shownEdge = offScreen;
                string text = view.ping.Text;
                if (offScreen)
                {
                    string d = Localization.Format("ui.objective.distance", "{0}m", dist);
                    text = string.IsNullOrEmpty(text) ? d : text + " " + d;
                }
                view.label.text = text;
            }
        }

        if (view.group != null)
        {
            long left = view.ping.EndMs - WorldClock.NowMs;
            view.group.alpha = Mathf.Clamp01(left / 1000f);
        }
        return offScreen;
    }

    private void Pulse(View view)
    {
        Pulses++;
        view.pulse?.Kill();
        Sequence seq = DOTween.Sequence().SetUpdate(true).SetLink(view.root.gameObject);
        if (view.pointer != null)
        {
            view.pointer.localScale = Vector3.one;
            seq.Join(view.pointer.DOPunchScale(Vector3.one * 0.6f, 0.45f, 2, 0f));
        }
        if (view.ring != null)
        {
            Color c = view.ring.color;
            view.ring.rectTransform.localScale = Vector3.one * 0.6f;
            view.ring.color = new Color(c.r, c.g, c.b, 0.9f);
            seq.Join(view.ring.rectTransform.DOScale(2.6f, 0.6f).SetEase(Ease.OutCubic));
            seq.Join(view.ring.DOFade(0f, 0.6f));
        }
        view.pulse = seq;
    }
}
