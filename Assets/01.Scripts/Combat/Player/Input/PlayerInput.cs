using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 입력을 읽어 이벤트로 뿌리기만 한다. 게임 로직은 여기에 두지 않는다.
///
/// <b>조종권마다 한 벌</b> — 에셋은 틀이고, <see cref="PlayerPilot"/>가 런타임 사본을 만들어 든다.
/// 장치(키보드·마우스·패드)는 이 화면 주인의 사본만 읽는다(<see cref="BindDevices"/>). 남의 조종권 사본은 장치를 안 읽어 누가 눌러도 안 움직인다.
/// 에셋 자체는 장치를 읽지 않는다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Input/PlayerInput")]
public class PlayerInput : ScriptableObject, Controls.IPlayerActions
{
    public event Action<Vector2> OnMoveEvent;

    /// <summary>
    /// 주 동작(좌클릭). 발사·던지기·채굴이 전부 여기로 온다.
    /// <b>무엇을 하는지는 입력이 정하지 않는다.</b> 손에 든 것이 정한다.
    /// </summary>
    public event Action<bool> OnPrimaryEvent;   // true=누름, false=뗌

    /// <summary>보조 동작(우클릭). 타고 있으면 우무기, 건설 모드면 철거 끌기.</summary>
    public event Action<bool> OnSecondaryEvent;

    public event Action<bool> OnSprintEvent;
    /// <summary>활공/착륙 전환(Space). 누른 순간만 온다 — 토글이라 뗌은 의미가 없다.</summary>
    public event Action OnGlideToggleEvent;
    public event Action OnInteractEvent;

    /// <summary>R. 필드 수리를 시작한다 (<see cref="MechaRepair"/>). 누른 순간 한 번.</summary>
    public event Action OnRepairEvent;

    public event Action OnInventoryToggleEvent;

    /// <summary>B. 건설 모드 켜고 끄기(<see cref="BuildPlacementController"/>). 누른 순간 한 번. 주둔지에서만 듣는 쪽이 있다.</summary>
    public event Action OnBuildToggleEvent;

    /// <summary>휠 클릭. 자동 조준 켜고 끄기(<see cref="PlayerAimController.AutoAim"/>). 누른 순간 한 번.</summary>
    public event Action OnAutoAimToggleEvent;

    /// <summary>Home·Space. 지휘 시점을 센터타워로(<see cref="BuildPlacementController"/>). 탔을 때 Space는 활공이라 듣는 쪽이 거른다.</summary>
    public event Action OnCenterViewEvent;

    /// <summary>
    /// ESC(패드 Start). 일시정지 — 또는 떠 있는 창을 닫는다(<see cref="UIPanelBase.TryCloseTop"/>). 누른 순간 한 번.
    /// 게임플레이 입력이 막혀 있어도 온다 — 막힌 걸 풀어야 하는 키라서.
    /// </summary>
    public event Action OnPauseEvent;

    /// <summary>X. 커서 밑(없으면 고른) 칸의 아이템을 통째로 버린다(<see cref="ItemContextActions.TryDiscard"/>). 누른 순간 한 번. 인벤토리가 열려 있을 때만 듣는 쪽이 있다.</summary>
    public event Action OnDropEvent;

    /// <summary>장비 슬롯 넘기기. -1 = 이전, +1 = 다음</summary>
    public event Action<int> OnSlotCycleEvent;

    private Controls _controls;

    #region Current Values

    public Vector2 MoveInput { get; private set; }

    public bool IsPrimaryHeld { get; private set; }
    public bool IsSecondaryHeld { get; private set; }
    public bool IsSprinting { get; private set; }

    /// <summary>
    /// 조준용 화면 좌표. 지금은 마우스 전용이다.
    /// 패드로 조준하려면 Look 액션을 추가하고 여기를 갈아끼울 것.
    /// </summary>
    public Vector2 PointerPosition
        => Pointer.current != null ? Pointer.current.position.ReadValue() : Vector2.zero;

    public bool HasPointer => Pointer.current != null;

    /// <summary>이번 프레임의 마우스 이동량(픽셀). 마우스 시점(<see cref="PlayerAimController"/>)이 회전·조준 거리에 쓴다. 커서가 잠겨 있어야 끝없이 나온다.</summary>
    public Vector2 PointerDelta
        => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

    /// <summary>버리기 키 표시 글("X"). 바인딩을 바꾸면 메뉴 글도 따라간다. 입력이 아직 없으면 빈 글.</summary>
    public string DropKeyLabel => _controls != null ? _controls.Player.Drop.GetBindingDisplayString() : string.Empty;

    #endregion

    /// <summary>장치를 읽고 있는가 — 이 화면 주인의 입력.</summary>
    public bool ReadsDevices => _controls != null;

    /// <summary>장치를 읽기 시작한다. 이 화면 주인의 조종권만 부른다.</summary>
    public void BindDevices()
    {
        if (_controls != null) return;

        _controls = new Controls();
        _controls.Player.SetCallbacks(this);
        _controls.Player.Enable();
    }

    /// <summary>글 쓰는 중(<see cref="UITyping"/>) — ESC(Pause)만 남기고 게임 액션을 끈다. 끄는 순간 눌린 것은 canceled로 풀린다.</summary>
    public bool IsTypingBlocked { get; private set; }

    public void SetTyping(bool typing)
    {
        if (_controls == null || typing == IsTypingBlocked) return;

        IsTypingBlocked = typing;
        InputAction pause = _controls.Player.Pause;
        foreach (InputAction action in _controls.Player.Get().actions)
        {
            if (action == pause) continue;
            if (typing) action.Disable();
            else action.Enable();
        }
    }

    private void OnDisable() => ReleaseDevices();

    /// <summary>장치를 놓고 눌린 상태를 지운다. 사본이 없어질 때(OnDisable) 저절로.</summary>
    public void ReleaseDevices()
    {
        if (_controls == null) return;

        _controls.Player.Disable();

        // Dispose는 내부적으로 Destroy를 부른다.
        // 이 OnDisable은 플레이 모드를 빠져나올 때(도메인 리로드)도 불리는데,
        // 그 시점엔 이미 에디트 모드라 Destroy가 에러를 낸다. 그때는 그냥 두면 리로드가 정리한다.
        if (Application.isPlaying)
            _controls.Dispose();

        _controls = null;
        IsTypingBlocked = false;

        // 플레이 모드를 나가도 SO는 살아있으므로 눌린 상태가 남지 않게 정리한다.
        MoveInput = Vector2.zero;
        IsPrimaryHeld = false;
        IsSecondaryHeld = false;
        IsSprinting = false;
    }

    #region Controls.IPlayerActions

    public void OnMove(InputAction.CallbackContext context)
    {
        MoveInput = context.ReadValue<Vector2>();
        OnMoveEvent?.Invoke(MoveInput);
    }

    // 액션 이름은 Attack이지만 의미는 "주 동작"이다.
    // 기존 바인딩(패드·터치·XR)을 그대로 살리려고 이름만 남겨뒀다.
    public void OnAttack(InputAction.CallbackContext context)
    {
        if (context.performed)
            SetPrimary(true);
        else if (context.canceled)
            SetPrimary(false);
    }

    public void OnSecondary(InputAction.CallbackContext context)
    {
        if (context.performed)
            SetSecondary(true);
        else if (context.canceled)
            SetSecondary(false);
    }

    public void OnInteract(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnInteractEvent?.Invoke();
    }

    public void OnSprint(InputAction.CallbackContext context)
    {
        if (context.performed)
            SetSprinting(true);
        else if (context.canceled)
            SetSprinting(false);
    }

    public void OnGlide(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnGlideToggleEvent?.Invoke();
    }

    public void OnRepair(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnRepairEvent?.Invoke();
    }

    public void OnInventory(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnInventoryToggleEvent?.Invoke();
    }

    public void OnBuild(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnBuildToggleEvent?.Invoke();
    }

    public void OnAutoAim(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnAutoAimToggleEvent?.Invoke();
    }

    public void OnCenterView(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnCenterViewEvent?.Invoke();
    }

    public void OnDrop(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnDropEvent?.Invoke();
    }

    public void OnPause(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnPauseEvent?.Invoke();
    }

    public void OnInventoryScroll(InputAction.CallbackContext context)
    {
        if (!context.performed) return;

        // 마우스 휠은 Vector2(DeltaControl), 패드 축은 float으로 들어온다.
        // 어느 쪽에 바인딩하든 터지지 않도록 실제 값 타입을 보고 읽는다.
        float value = context.valueType == typeof(Vector2)
            ? context.ReadValue<Vector2>().y
            : context.ReadValue<float>();

        if (Mathf.Approximately(value, 0f)) return;

        // 굴린 양과 무관하게 한 칸씩 넘긴다.
        // 위로 굴리면 왼쪽(이전) 칸이다. 휠을 "목록을 위로 올린다"로 읽는 쪽에 맞춘다.
        OnSlotCycleEvent?.Invoke(value > 0f ? -1 : 1);
    }

    #endregion

    private void SetPrimary(bool value)
    {
        if (IsPrimaryHeld == value) return;

        IsPrimaryHeld = value;
        OnPrimaryEvent?.Invoke(value);
    }

    private void SetSecondary(bool value)
    {
        if (IsSecondaryHeld == value) return;

        IsSecondaryHeld = value;
        OnSecondaryEvent?.Invoke(value);
    }

    private void SetSprinting(bool value)
    {
        if (IsSprinting == value) return;

        IsSprinting = value;
        OnSprintEvent?.Invoke(value);
    }

}
