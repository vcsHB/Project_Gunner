using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>창의 자리(2026-12-16, UI 틀). 같은 자리에는 하나만 뜬다 — 새로 열면 떠 있던 것이 닫힌다.</summary>
public enum UIWindowSlot
{
    /// <summary>자리 규칙 없음(HUD·도구 막대·전체 화면).</summary>
    None = 0,

    /// <summary>정보 창 — 화면 오른쪽. 건물·기체·코어 창.</summary>
    Info = 1,

    /// <summary>작업 창 — 화면 가운데. 제작·조립.</summary>
    Work = 2,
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
/// <b>자리</b>(<see cref="UIWindowSlot"/>, 2026-12-16) — 정보 창·작업 창은 같은 자리에 하나만 뜬다. 열 때 같은 자리의 다른 창을 닫는다.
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

        // 떠 있는 채로 껐다 켜면 OnDisable에서 뺐던 것을 다시 밀어야 한다.
        ApplyBlock(IsShown);
    }

    protected virtual void OnDisable()
    {
        Localization.OnChangedEvent -= RefreshLocalization;

        s_cancelStack.Remove(this);
        s_slotted.Remove(this);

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
        SetShown(true);
        PlayShowAnimation();
        OnShow();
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

        s_cancelStack.Remove(this);
        if (value && _closesOnCancel) s_cancelStack.Add(this);

        s_slotted.Remove(this);
        if (value && _windowSlot != UIWindowSlot.None) s_slotted.Add(this);

        if (canvasGroup == null) return;

        if (applyAlpha) canvasGroup.alpha = value ? 1f : 0f;
        canvasGroup.interactable = value;
        canvasGroup.blocksRaycasts = value;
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
    }

    private void ApplyBlock(bool shown)
    {
        if (!_blocksGameplayInput) return;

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
