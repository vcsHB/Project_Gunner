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

    /// <summary>확인용 — 지금 깔려 있는 창.</summary>
    public static UIPanelBase DimTarget => s_dim != null ? s_dim._target : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_dim = null;
        s_catcher = null;
        s_hits.Clear();
    }

    /// <summary>그 종류의 판이 없으면 만든다(처음 뜬 창의 부모 밑에). 자리는 다음 LateUpdate에서 맞춘다.</summary>
    public static void Ensure(UIWindowKind kind, Transform parent)
    {
        if (parent == null) return;
        if (kind == UIWindowKind.Modal && s_dim == null) s_dim = Create(kind, parent);
        else if (kind == UIWindowKind.Popup && s_catcher == null) s_catcher = Create(kind, parent);
    }

    /// <summary>창이 열리거나 닫혔다 — 판의 자리를 다시 본다.</summary>
    public static void MarkDirty()
    {
        if (s_dim != null) s_dim._dirty = true;
        if (s_catcher != null) s_catcher._dirty = true;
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
        if (_dirty)
        {
            _dirty = false;
            _target = UIPanelBase.TopOf(_kind);
        }
        else if (_target != null && (!_target.IsShown || !_target.isActiveAndEnabled))
            _target = UIPanelBase.TopOf(_kind);

        if (_target != null) Place();

        bool on = _target != null;
        _group.blocksRaycasts = on;

        // 일시정지 메뉴는 자기 바탕(거의 불투명)이 있다 — 겹쳐 두 겹이 되지 않게 이쪽은 걷는다.
        float goal = on && _kind == UIWindowKind.Modal && !PanelGamePause.IsOpen ? 1f : 0f;
        _group.alpha = Mathf.MoveTowards(_group.alpha, goal, Time.unscaledDeltaTime / FadeSeconds);
    }

    private void Place()
    {
        Transform t = _target.transform;
        if (_rect.parent != t.parent)
        {
            _rect.SetParent(t.parent, false);
            gameObject.layer = t.gameObject.layer;
        }

        int index = t.GetSiblingIndex();
        if (_rect.GetSiblingIndex() != index - 1)
        {
            _rect.SetAsLastSibling();
            _rect.SetSiblingIndex(t.GetSiblingIndex());
        }

        Canvas own = t.GetComponent<Canvas>();
        bool sort = own != null && own.overrideSorting;
        if (_canvas.overrideSorting != sort) _canvas.overrideSorting = sort;
        if (sort)
        {
            _canvas.sortingLayerID = own.sortingLayerID;
            _canvas.sortingOrder = own.sortingOrder - 1;
        }

        FitRoot();
    }

    // 부모가 창 안 작은 칸(인벤토리 Box/Popups)이어도 화면 전체를 덮는다.
    private void FitRoot()
    {
        Canvas parentCanvas = _rect.parent != null ? _rect.parent.GetComponentInParent<Canvas>() : null;
        if (parentCanvas == null) return;

        RectTransform root = (RectTransform)parentCanvas.rootCanvas.transform;
        Vector3 own = ((RectTransform)_rect.parent).lossyScale;
        Vector3 rs = root.lossyScale;
        if (Mathf.Approximately(own.x, 0f) || Mathf.Approximately(own.y, 0f)) return;

        _rect.position = root.TransformPoint(root.rect.center);
        _rect.sizeDelta = new Vector2(root.rect.width * rs.x / own.x, root.rect.height * rs.y / own.y);
    }

    // 판(또는 화면 전체 팝업 루트)을 눌렀나. 클릭 이벤트가 아니라 누름으로 본다 — 루트가 판인 팝업은 자기 클릭 처리가 따로 없다.
    private void Update()
    {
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

        _target.Hide();
        return true;
    }

    /// <summary>확인용 — 팝업 받이.</summary>
    public static UIBackdrop Catcher => s_catcher;

    /// <summary>확인용 — 모달 바탕.</summary>
    public static UIBackdrop Dim => s_dim;
}
