using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 창 뒤에 깔리는 판. 둘뿐이다 — <b>모달 바탕</b>(어둡게, 팔레트 <see cref="UIPaletteSO.modalDim"/>)과 <b>팝업 받이</b>(투명).
/// 맨 위에 떠 있는 모달(팝업) 바로 밑 형제로 옮겨 다닌다 — 모달이 겹쳐도 바탕은 한 겹.
///
/// 판은 레이캐스트를 받는다 → 그 밑의 HUD·옆 창·월드에 클릭이 새지 않고 <c>IsPointerOverGameObject</c>가 참이 된다(건설 고르기·휠 줌이 멈춘다).
/// 판을 누르면 모달은 <c>_closesOnCancel</c>일 때만 닫히고(아니면 먹기만), 팝업은 닫힌다. 팝업 루트가 화면 전체 투명 판이면 그 루트를 눌러도 밖으로 본다.
///
/// 옮기기·크기·페이드는 LateUpdate에서 — 창이 열고 닫히는 그 순간(파괴 중일 수도 있다)에 부모를 바꾸지 않는다.
/// 크기는 부모와 상관없이 뿌리 캔버스 전체. 맨 위 창이 자기 정렬 캔버스(override sorting)를 가지면 한 칸 밑 순서로 맞춘다.
/// </summary>
public class UIBackdrop : MonoBehaviour
{
    private const float FadeSeconds = 0.15f;

    private static UIBackdrop s_dim;
    private static UIBackdrop s_catcher;
    private static readonly List<RaycastResult> s_hits = new();

    private UIWindowKind _kind;
    private RectTransform _rect;
    private CanvasGroup _group;
    private Canvas _canvas;
    private Image _image;
    private UIPanelBase _target;
    private bool _dirty = true;
    private PointerEventData _pointer;

    // 지난 자리 — 바뀐 게 없으면 Place를 건너뛴다(매 프레임 쓰면 캔버스가 매번 다시 그린다).
    private UIPanelBase _placedFor;
    private Canvas _targetCanvas;
    private RectTransform _rootRect;
    private Vector2 _rootSize;
    private Vector3 _rootScale;

    // 판이 죽었나(부모째 파괴·꺼짐) 보는 숨은 하나. 판은 창 부모 밑에 살아서 같이 사라질 수 있다.
    private static UIBackdrop s_host;
    private static bool s_check;
    private bool _isHost;

    /// <summary>확인용 — 지금 깔려 있는 창.</summary>
    public static UIPanelBase DimTarget => s_dim != null ? s_dim._target : null;

    /// <summary>확인용 — Place가 실제로 돈 횟수.</summary>
    public static int PlaceCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_dim = null;
        s_catcher = null;
        s_host = null;
        s_check = false;
        PlaceCount = 0;
        s_hits.Clear();
    }

    /// <summary>창이 열리거나 닫혔다(꺼지고 켜짐 포함) — 판의 자리를 다시 보고, 판이 없거나 죽었으면 프레임 끝에 다시 만든다.
    /// 여기서 바로 만들지 않는다 — 부모가 켜지고 꺼지는 중엔 계층을 못 바꾼다.</summary>
    public static void MarkDirty()
    {
        if (s_dim != null) s_dim._dirty = true;
        if (s_catcher != null) s_catcher._dirty = true;

        if (!Application.isPlaying) return;
        s_check = true;
        if (s_host == null)
        {
            GameObject go = new("UIBackdropHost");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            s_host = go.AddComponent<UIBackdrop>();
            s_host._isHost = true;
        }
    }

    // 맨 위 창이 있는데 판이 없거나 꺼진 부모 밑에 있으면 그 창 부모 밑에 새로.
    private static void Revive(UIWindowKind kind, ref UIBackdrop field)
    {
        UIPanelBase top = UIPanelBase.TopOf(kind);
        if (top == null || top.transform.parent == null) return;
        if (field != null && field.isActiveAndEnabled) return;

        if (field != null) Destroy(field.gameObject);
        field = Create(kind, top.transform.parent);
        field.Tick(); // 만든 프레임엔 자기 LateUpdate가 안 돈다
    }

    private static UIBackdrop Create(UIWindowKind kind, Transform parent)
    {
        bool dim = kind == UIWindowKind.Modal;
        GameObject go = new(dim ? "ModalDim" : "PopupCatcher", typeof(RectTransform));
        go.layer = parent.gameObject.layer; // UI 레이어여야 UI 카메라가 그린다
        go.transform.SetParent(parent, false);

        UIBackdrop b = go.AddComponent<UIBackdrop>();
        b._kind = kind;
        b._rect = (RectTransform)go.transform;
        b._rect.anchorMin = b._rect.anchorMax = b._rect.pivot = new Vector2(0.5f, 0.5f);
        b._group = go.AddComponent<CanvasGroup>();
        b._group.alpha = 0f;
        b._group.blocksRaycasts = false;
        b._group.interactable = false;
        // 맨 위 창이 정렬 캔버스를 가질 때 순서를 맞추려고 — 평소엔 override를 꺼서 형제 순서를 따른다.
        b._canvas = go.AddComponent<Canvas>();
        go.AddComponent<GraphicRaycaster>();
        b._image = go.AddComponent<Image>();
        b._image.color = dim ? UIPaletteSO.Current.modalDim : new Color(0f, 0f, 0f, 0f);
        b._image.raycastTarget = true;
        return b;
    }

    private void LateUpdate()
    {
        if (_isHost)
        {
            if (!s_check) return;
            s_check = false;
            Revive(UIWindowKind.Modal, ref s_dim);
            Revive(UIWindowKind.Popup, ref s_catcher);
            return;
        }

        Tick();
    }

    private void Tick()
    {
        bool force = _dirty;
        if (_dirty)
        {
            _dirty = false;
            _target = UIPanelBase.TopOf(_kind);
        }
        else if (_target != null && (!_target.IsShown || !_target.isActiveAndEnabled))
            _target = UIPanelBase.TopOf(_kind);

        if (_target != null && (force || NeedsPlace())) Place();

        bool on = _target != null;
        // 일시정지 메뉴가 떠 있으면 판은 클릭을 받지 않는다 — 메뉴가 판 밑 층에 있어도 눌리게.
        _group.blocksRaycasts = on && !PanelGamePause.IsOpen;

        // 일시정지 메뉴는 자기 바탕(거의 불투명)이 있다 — 겹쳐 두 겹이 되지 않게 이쪽은 걷는다.
        float goal = on && _kind == UIWindowKind.Modal && !PanelGamePause.IsOpen ? 1f : 0f;
        if (_group.alpha != goal) _group.alpha = Mathf.MoveTowards(_group.alpha, goal, Time.unscaledDeltaTime / FadeSeconds);
    }

    // 대상·부모·형제 순서·뿌리 캔버스 크기·정렬 순서 중 하나라도 바뀌었나. 다 할당 없는 읽기.
    private bool NeedsPlace()
    {
        Transform t = _target.transform;
        if (_target != _placedFor || _rect.parent != t.parent) return true;
        if (_rect.GetSiblingIndex() != t.GetSiblingIndex() - 1) return true;
        if (_rootRect == null || _rootRect.rect.size != _rootSize || _rootRect.lossyScale != _rootScale) return true;
        if (_targetCanvas != null && _targetCanvas.overrideSorting && _canvas.sortingOrder != _targetCanvas.sortingOrder - 1) return true;
        return false;
    }

    private void Place()
    {
        PlaceCount++;
        Transform t = _target.transform;
        if (_target != _placedFor)
        {
            _placedFor = _target;
            _targetCanvas = t.GetComponent<Canvas>();
        }

        if (_rect.parent != t.parent)
        {
            _rect.SetParent(t.parent, false);
            gameObject.layer = t.gameObject.layer;
            _rootRect = null;
        }

        int index = t.GetSiblingIndex();
        if (_rect.GetSiblingIndex() != index - 1)
        {
            _rect.SetAsLastSibling();
            _rect.SetSiblingIndex(t.GetSiblingIndex());
        }

        bool sort = _targetCanvas != null && _targetCanvas.overrideSorting;
        if (_canvas.overrideSorting != sort) _canvas.overrideSorting = sort;
        if (sort)
        {
            _canvas.sortingLayerID = _targetCanvas.sortingLayerID;
            _canvas.sortingOrder = _targetCanvas.sortingOrder - 1;
        }

        FitRoot();
    }

    // 부모가 창 안 작은 칸(인벤토리 Box/Popups)이어도 화면 전체를 덮는다.
    private void FitRoot()
    {
        if (_rootRect == null)
        {
            Canvas parentCanvas = _rect.parent != null ? _rect.parent.GetComponentInParent<Canvas>() : null;
            if (parentCanvas == null) return;
            _rootRect = (RectTransform)parentCanvas.rootCanvas.transform;
        }

        RectTransform root = _rootRect;
        Vector3 own = ((RectTransform)_rect.parent).lossyScale;
        Vector3 rs = root.lossyScale;
        _rootSize = root.rect.size;
        _rootScale = rs;
        if (Mathf.Approximately(own.x, 0f) || Mathf.Approximately(own.y, 0f)) return;

        _rect.position = root.TransformPoint(root.rect.center);
        _rect.sizeDelta = new Vector2(root.rect.width * rs.x / own.x, root.rect.height * rs.y / own.y);
    }

    // 판(또는 화면 전체 팝업 루트)을 눌렀나. 클릭 이벤트가 아니라 누름으로 본다 — 루트가 판인 팝업은 자기 클릭 처리가 따로 없다.
    private void Update()
    {
        if (_isHost) return;
        if (_target == null || !_target.IsShown || !_group.blocksRaycasts) return;
        if (Time.frameCount == _target.ShownFrame) return; // 연 그 누름

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        bool left = mouse.leftButton.wasPressedThisFrame;
        bool other = mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
        if (left || other) Press(mouse.position.ReadValue(), left);
    }

    /// <summary>화면 한 점을 눌렀다. 판(밖)이었으면 닫고 true. 모달은 왼쪽만, 팝업은 아무 버튼.</summary>
    public bool Press(Vector2 screen, bool left)
    {
        if (_target == null || !_target.IsShown) return false;
        if (_kind == UIWindowKind.Modal && !left) return false;

        EventSystem es = EventSystem.current;
        if (es == null) return false;

        _pointer ??= new PointerEventData(es);
        _pointer.Reset();
        _pointer.position = screen;
        es.RaycastAll(_pointer, s_hits);
        if (s_hits.Count == 0) return false;

        GameObject top = s_hits[0].gameObject;
        s_hits.Clear();

        bool outside = top == gameObject || (_kind == UIWindowKind.Popup && top == _target.gameObject);
        if (!outside) return false;
        if (_kind == UIWindowKind.Modal && !_target.ClosesOnCancel) return false;

        // 팝업 위 팝업이면 한 번에 다 닫는다 — 받이는 맨 위 밑에만 깔려 밑의 팝업도 이미 "밖"이다.
        if (_kind == UIWindowKind.Popup) UIPanelBase.HideAllPopups();
        else _target.Hide();
        return true;
    }

    /// <summary>팝업이 떠 있다 — 이번 누름은 받이가 먹는다(닫기). 월드 쪽 누름 입력(발사·수리)이 같은 누름에 반응하지 않게 본다.
    /// 팝업은 입력 막기(<see cref="UIInputBlocker"/>)를 밀지 않는다 — 떠 있는 동안 조준·이동은 그대로.</summary>
    public static bool IsCatching => UIPanelBase.TopOf(UIWindowKind.Popup) != null;

    /// <summary>확인용 — 팝업 받이.</summary>
    public static UIBackdrop Catcher => s_catcher;

    /// <summary>확인용 — 모달 바탕.</summary>
    public static UIBackdrop Dim => s_dim;
}
