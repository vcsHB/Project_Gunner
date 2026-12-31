using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>창의 자리(UI 틀). 같은 자리에는 하나만 뜬다 — 새로 열면 떠 있던 것이 닫힌다.</summary>
public enum UIWindowSlot
{
    /// <summary>자리 규칙 없음(HUD·도구 막대·전체 화면).</summary>
    None = 0,

    /// <summary>정보 창 — 화면 오른쪽. 건물·기체·센터타워 창.</summary>
    Info = 1,

    /// <summary>작업 창 — 화면 가운데. 제작·조립.</summary>
    Work = 2,
}

/// <summary>창의 종류. 값은 뒤에만 더한다(프리팹에 숫자로 저장).</summary>
public enum UIWindowKind
{
    /// <summary>규칙 없음(HUD·도구 막대·일시정지 — 일시정지는 자기 어두운 바탕이 있다).</summary>
    None = 0,

    /// <summary>큰 작업 창. 뒤를 어둡게 덮고(<see cref="UIBackdrop"/>) 월드 입력을 막는다. 한 번에 하나 — 열면 다른 모달이 닫힌다(<c>_overModal</c>은 예외).</summary>
    Modal = 1,

    /// <summary>옆 창(정보 창). 어둡게 하지 않고 월드는 그대로 조작된다.</summary>
    Side = 2,

    /// <summary>작은 팝업. 밖을 누르면 닫히고, 그 클릭은 월드에 닿지 않는다.</summary>
    Popup = 3,
}

/// <summary>
/// 켜고 끄는 UI(Panel·Popup)의 바탕. 오브젝트를 끄지 않고 CanvasGroup으로 숨긴다.
///
/// <b>ESC로 닫히는 창</b>(<c>_closesOnCancel</c>)은 열린 순서대로 쌓인다. ESC는 맨 위 하나를 닫고(<see cref="TryCloseTop"/>),
/// 닫을 게 없을 때만 일시정지가 뜬다(<see cref="PanelGamePause"/>). 인벤토리를 연 채 ESC를 누르면 인벤토리가 닫힌다.
///
/// <b>애니메이션</b> — 같은 오브젝트에 <see cref="UIAnimationPlayer"/>가 있으면 열 때 Show, 닫을 때 Hide 클립을 튼다.
/// 닫힘은 <b>논리가 먼저</b>다: <see cref="IsShown"/>·입력 막기·클릭은 바로 꺼지고, 화면(alpha)만 클립이 끝난 뒤에 사라진다.
/// 닫히는 중에 다시 열면 Hide를 끊고 Show를 튼다.
///
/// <b>자리</b>(<see cref="UIWindowSlot"/>) — 정보 창·작업 창은 같은 자리에 하나만 뜬다. 열 때 같은 자리의 다른 창을 닫는다.
///
/// <b>종류</b>(<see cref="UIWindowKind"/>) — 모달은 열 때 다른 모달을 닫고 같은 층 맨 앞으로 오며, 맨 위 모달 바로 밑에 어두운 바탕 한 겹이 깔린다.
/// 팝업은 맨 위 팝업 바로 밑에 투명한 받이가 깔려 밖 클릭을 먹고 닫는다. 바탕·받이는 <see cref="UIBackdrop"/>이 프레임 끝에 맞춘다.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class UIPanelBase : MonoBehaviour, IWindowPanel
{
    [SerializeField] private bool _shownOnStart;

    [Tooltip("떠 있는 동안 조준·발사 같은 게임플레이 입력을 막는다. 인벤토리처럼 화면을 잡는 패널만 켠다.")]
    [SerializeField] private bool _blocksGameplayInput;

    [Tooltip("ESC로 닫힌다. 열린 순서대로 쌓여 맨 위부터 닫힌다.")]
    [SerializeField] private bool _closesOnCancel;

    [Tooltip("같은 자리에는 하나만 뜬다(정보 = 오른쪽, 작업 = 가운데).")]
    [SerializeField] private UIWindowSlot _windowSlot;

    [Tooltip("모달 = 어두운 바탕·월드 입력 막기·한 번에 하나. 옆 창 = 월드 그대로. 팝업 = 밖을 누르면 닫힘.")]
    [SerializeField] private UIWindowKind _windowKind;

    [Tooltip("모달인데 다른 모달을 닫지 않고 그 위에 겹친다(도감 — 인벤토리·제작 창에서 연다).")]
    [SerializeField] private bool _overModal;

    // 떠 있는 모달·팝업. 나중에 열린 것이 뒤 — 바탕은 마지막 것 밑에 깔린다.
    private static readonly List<UIPanelBase> s_modals = new();
    private static readonly List<UIPanelBase> s_popups = new();

    public UIWindowKind Kind => _windowKind;

    public bool ClosesOnCancel => _closesOnCancel;

    /// <summary>마지막으로 열린 프레임. 연 그 클릭이 곧바로 "밖 클릭"으로 닫지 않게(<see cref="UIBackdrop"/>).</summary>
    public int ShownFrame { get; private set; } = -1;

    private bool BlocksInput => _blocksGameplayInput || _windowKind == UIWindowKind.Modal;

    /// <summary>코드가 종류를 정하는 창(프리팹 값을 덮는다). 뜨기 전 Awake에서만 부른다 — 떠 있는 동안 바꾸면 입력 막기 셈이 어긋난다.</summary>
    protected void SetKind(UIWindowKind kind, bool overModal)
    {
        if (IsShown) return;
        _windowKind = kind;
        _overModal = overModal;
    }

    // 자리가 있는 떠 있는 창.
    private static readonly List<UIPanelBase> s_slotted = new();

    public UIWindowSlot Slot => _windowSlot;

    // ESC로 닫을 수 있는 열린 창. 나중에 열린 것이 뒤에 있다.
    private static readonly List<UIPanelBase> s_cancelStack = new();

    public CanvasGroup canvasGroup;

    [Tooltip("비우면 같은 오브젝트에서 찾는다. 없으면 애니메이션 없이 바로 켜고 끈다.")]
    [SerializeField] private UIAnimationPlayer _animation;

    public bool IsShown { get; private set; }

    /// <summary>닫힘이 화면까지 끝났다(닫는 클립이 있으면 그 뒤). 처음 쓸 때 만든 창을 놓아줄 때 쓴다(<see cref="GarrisonUILoader"/>).</summary>
    public event Action<UIPanelBase> OnHideCompletedEvent;

    /// <summary>
    /// 닫히면 없애도 되는 창인가 — 처음 쓸 때 만든 창만 본다(씬에 놓인 창은 상관없다). 다시 열 때 새로 만든다.
    /// 자주 여닫는 창은 false(씬 동안 둔다), 한 번 보고 마는 창은 true.
    /// </summary>
    public virtual bool ReleaseWhenHidden => false;

    /// <summary>다른 모달이 열려도 닫히지 않고 그 위에 남는 모달(결과 화면 — 주둔지에 들어오자마자 다른 창이 떠도 먼저 보이게).</summary>
    protected virtual bool StaysOverModals => false;

    // 두 번 밀거나 두 번 빼면 카운터가 어긋난다. 실제로 밀었는지 기억한다.
    private bool _pushedBlock;

    protected virtual void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        // 없으면 Show/Hide가 조용히 아무 일도 안 한다.
        // "패널이 안 숨겨지는데 에러도 없다"가 가장 찾기 어려운 부류라 여기서 보장한다.
        // alpha 1 / interactable true로 붙으므로 있던 화면이 달라지지는 않는다.
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        if (_animation == null) _animation = GetComponent<UIAnimationPlayer>();

        SetShown(_shownOnStart);
    }

    // LocalizedText는 자기가 알아서 갈아끼우지만, 코드가 조립하는 문구는 아무도 다시 그려주지 않는다.
    // 언어를 바꿨을 때 잔탄 라벨만 이전 언어로 남는 걸 막는다.
    protected virtual void OnEnable()
    {
        Localization.OnChangedEvent += RefreshLocalization;

        // 떠 있는 채로 껐다 켜면 OnDisable에서 뺐던 것(입력 막기·목록)을 다시 넣어야 한다.
        ApplyBlock(IsShown);
        if (IsShown)
        {
            Register(true);
            UIBackdrop.MarkDirty();
        }
    }

    protected virtual void OnDisable()
    {
        Localization.OnChangedEvent -= RefreshLocalization;

        s_cancelStack.Remove(this);
        s_slotted.Remove(this);
        if (s_modals.Remove(this) | s_popups.Remove(this)) UIBackdrop.MarkDirty();

        // 열린 채로 꺼지거나 파괴되면 아무도 빼주지 않아 조작이 영영 막힌다.
        ReleaseBlock();

        // 닫히는 클립 도중에 꺼지면 완료 콜백이 오지 않는다 — 화면을 여기서 마저 지운다.
        if (!IsShown && canvasGroup != null) canvasGroup.alpha = 0f;
    }

    /// <summary>
    /// 언어가 바뀌었을 때 다시 그린다.
    /// 코드가 문자열을 조립하는 패널만 오버라이드하면 된다.
    /// </summary>
    protected virtual void RefreshLocalization() { }

    public void Show()
    {
        if (IsShown) return;

        CloseSameSlot();
        if (_windowKind == UIWindowKind.Modal)
        {
            if (!_overModal) CloseOtherModals();
            transform.SetAsLastSibling(); // 같은 층의 옆 창보다 앞 — 바탕 밑으로 깔리게
        }
        // 팝업은 늘, 옆 창은 모달이 떠 있을 때 — 먼저 만든 창은 형제 순서가 앞이라 바탕 밑에 숨는다.
        else if (_windowKind == UIWindowKind.Popup || (_windowKind == UIWindowKind.Side && HasModal))
            transform.SetAsLastSibling();

        SetShown(true);
        if (_windowKind == UIWindowKind.Modal) RaiseStayingModals();
        ShownFrame = Time.frameCount;
        PlayShowAnimation();
        OnShow();

        UIBackdrop.MarkDirty(); // 판이 없으면 프레임 끝에 만든다
    }

    public void Hide()
    {
        if (!IsShown) return;

        // 클립이 있으면 화면은 끝난 뒤에 지운다. 논리(IsShown·입력)는 지금 꺼진다.
        bool animated = _animation != null && _animation.isActiveAndEnabled && _animation.HasHide;

        SetShown(false, applyAlpha: !animated);
        if (animated && !_animation.PlayHide(HandleHideAnimationDone))
            HandleHideAnimationDone();

        OnHide();
        UIBackdrop.MarkDirty();

        if (!animated) OnHideCompletedEvent?.Invoke(this);
    }

    private void PlayShowAnimation()
    {
        if (_animation == null || !_animation.isActiveAndEnabled) return;

        if (_animation.HasShow) _animation.PlayShow();
        else if (_animation.HasHide && _animation.Current == _animation.HideClip) _animation.SampleAt(_animation.HideClip, 0f); // 닫히던 것을 되돌린다
    }

    private void HandleHideAnimationDone()
    {
        if (IsShown || canvasGroup == null) return;

        canvasGroup.alpha = 0f;

        // Show 클립이 없으면 다음에 열 때 Hide 끝 모양(작아짐 등)으로 뜬다 — 처음 모양으로 돌려 둔다.
        if (_animation != null && !_animation.HasShow)
        {
            _animation.SampleAt(_animation.HideClip, 0f);
            canvasGroup.alpha = 0f;
        }

        OnHideCompletedEvent?.Invoke(this);
    }

    public void Toggle()
    {
        if (IsShown) Hide();
        else Show();
    }

    /// <summary>보여진 직후. 데이터 갱신 같은 걸 여기서 한다.</summary>
    protected virtual void OnShow() { }

    protected virtual void OnHide() { }

    // 오브젝트를 끄지 않고 CanvasGroup으로 처리한다.
    // SetActive를 쓰면 꺼진 동안 이벤트 구독이 유지되지 않는 컴포넌트가 생긴다.
    private void SetShown(bool value, bool applyAlpha = true)
    {
        IsShown = value;
        ApplyBlock(value);
        Register(value);
        if (value) UIBackdrop.MarkDirty(); // 처음부터 뜬 창(_shownOnStart)도 판을 받게

        if (canvasGroup == null) return;

        if (applyAlpha) canvasGroup.alpha = value ? 1f : 0f;
        canvasGroup.interactable = value;
        canvasGroup.blocksRaycasts = value;
    }

    // ESC 쌓임·자리·모달/팝업 목록. 여러 번 불러도 한 번만 들어간다(빼고 넣는다 — 맨 뒤로).
    private void Register(bool value)
    {
        s_cancelStack.Remove(this);
        if (value && _closesOnCancel) s_cancelStack.Add(this);

        s_slotted.Remove(this);
        if (value && _windowSlot != UIWindowSlot.None) s_slotted.Add(this);

        s_modals.Remove(this);
        s_popups.Remove(this);
        if (value && _windowKind == UIWindowKind.Modal) s_modals.Add(this);
        if (value && _windowKind == UIWindowKind.Popup) s_popups.Add(this);
    }

    private void CloseSameSlot()
    {
        if (_windowSlot == UIWindowSlot.None) return;

        for (int i = s_slotted.Count - 1; i >= 0; i--)
        {
            if (i >= s_slotted.Count) continue; // 닫히며 다른 창을 닫았을 수 있다
            UIPanelBase other = s_slotted[i];
            if (other == null) { s_slotted.RemoveAt(i); continue; }
            if (other != this && other._windowSlot == _windowSlot && other.IsShown) other.Hide();
        }
    }

    private void CloseOtherModals()
    {
        for (int i = s_modals.Count - 1; i >= 0; i--)
        {
            if (i >= s_modals.Count) continue;
            UIPanelBase other = s_modals[i];
            if (other == null) { s_modals.RemoveAt(i); continue; }
            if (other != this && other.IsShown && !other.StaysOverModals) other.Hide();
        }
    }

    // 남는 모달을 다시 맨 위로 — 형제 순서·모달 목록(바탕 자리)·ESC 순서 모두.
    private void RaiseStayingModals()
    {
        for (int i = s_modals.Count - 1; i >= 0; i--)
        {
            UIPanelBase other = s_modals[i];
            if (other == null || other == this || !other.IsShown || !other.StaysOverModals) continue;
            if (other.transform.parent == transform.parent) other.transform.SetAsLastSibling();
            other.Register(true);
            return; // 하나뿐(결과 화면)
        }
    }

    /// <summary>맨 위(마지막에 열린) 떠 있는 모달 또는 팝업. 없으면 null.</summary>
    public static UIPanelBase TopOf(UIWindowKind kind)
    {
        List<UIPanelBase> list = kind == UIWindowKind.Modal ? s_modals : kind == UIWindowKind.Popup ? s_popups : null;
        if (list == null) return null;

        for (int i = list.Count - 1; i >= 0; i--)
            if (list[i] != null && list[i].IsShown && list[i].isActiveAndEnabled) return list[i];
        return null;
    }

    /// <summary>떠 있는 팝업을 모두 닫는다(밖 클릭 한 번).</summary>
    public static void HideAllPopups()
    {
        for (int i = s_popups.Count - 1; i >= 0; i--)
        {
            if (i >= s_popups.Count) continue; // 닫히며 다른 창을 닫았을 수 있다
            UIPanelBase p = s_popups[i];
            if (p == null) { s_popups.RemoveAt(i); continue; }
            if (p.IsShown) p.Hide();
        }
    }

    /// <summary>모달이 하나라도 떠 있다 — 월드 쪽 시점 이동 같은 것을 멈출 때.</summary>
    public static bool HasModal => TopOf(UIWindowKind.Modal) != null;

    /// <summary>그 자리에 떠 있는 창을 닫는다.</summary>
    public static void HideSlot(UIWindowSlot slot)
    {
        for (int i = s_slotted.Count - 1; i >= 0; i--)
        {
            if (i >= s_slotted.Count) continue;
            UIPanelBase other = s_slotted[i];
            if (other != null && other._windowSlot == slot && other.IsShown) other.Hide();
        }
    }

    /// <summary>ESC로 닫히는 창이 하나라도 떠 있는가.</summary>
    public static bool HasCancelable => s_cancelStack.Count > 0;

    /// <summary>ESC. 맨 위 창 하나를 닫는다. 닫았으면 true — 그때는 일시정지를 띄우지 않는다.</summary>
    public static bool TryCloseTop()
    {
        for (int i = s_cancelStack.Count - 1; i >= 0; i--)
        {
            UIPanelBase top = s_cancelStack[i];
            s_cancelStack.RemoveAt(i);

            if (top == null || !top.IsShown) continue;

            top.Hide();
            return true;
        }

        return false;
    }

    // 정적이라 플레이 모드를 나가도 남는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_cancelStack.Clear();
        s_slotted.Clear();
        s_modals.Clear();
        s_popups.Clear();
    }

    private void ApplyBlock(bool shown)
    {
        if (!BlocksInput) return;

        if (shown && !_pushedBlock)
        {
            UIInputBlocker.Push();
            _pushedBlock = true;
            return;
        }

        if (!shown)
            ReleaseBlock();
    }

    private void ReleaseBlock()
    {
        if (!_pushedBlock) return;

        _pushedBlock = false;
        UIInputBlocker.Pop();
    }
}
