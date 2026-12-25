using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 조준점 모양. 값은 저장(코어 SO)에 박히므로 재사용 금지, 뒤에만 추가.
/// 51~55(무기별 GunAim_*)·150~152(Scrope_*)는 폐기 — 조준점은 코어가 정한다(2026-12-26). 코어 계열은 200부터.
/// </summary>
public enum PlayerAimPointStateType
{
    /// <summary>"지정 안 함" — 코어 SO의 기본값. <see cref="PlayerAimPoint"/>의 기본 모양을 쓴다. 그려지는 모양이 아니다.</summary>
    Unset = -1,

    /// <summary>기본(빈 손) 모양. 유효한 모양이라 "지정 안 함"으로 쓰지 않는다.</summary>
    None = 0,
    Check,
    Break,
    Use,
    Ping,

    MeleeAim = 50,

    CoreStandard = 200,
}

/// <summary>
/// 월드에 그려지는 조준점. 커서를 따라가고, 든 무기에 맞는 모양으로 바뀐다.
///
/// 마우스 시점(<see cref="PlayerAimController.MouseLook"/>)에서는 조준점을 숨기고
/// <b>조준 보조선 + 정면 목표의 타게팅 마크</b>(<see cref="AimGuide"/>)를 그린다 — 조준이 늘 화면 위 정면이라 점은 정보가 없다.
///
/// 조준 로직은 갖지 않는다. <see cref="PlayerAimController"/>가 계산해 둔 값을 읽어 오기만 한다.
/// 표현이 시뮬레이션을 끌고 가면 나중에 서버 권한 구조로 옮길 수 없다.
/// </summary>
[DefaultExecutionOrder(AimExecutionOrder.AimPoint)]
public class PlayerAimPoint : MonoBehaviour
{
    [System.Serializable]
    private struct AimPointVisualData
    {
        [Header("Default")]
        public AimPointVisual None;
        public AimPointVisual Check;
        public AimPointVisual Break;
        public AimPointVisual Use;
        public AimPointVisual Ping;

        [Header("OnWeapon")]
        public AimPointVisual Melee;
        [Header("Core")]
        [FormerlySerializedAs("GunDefault")] public AimPointVisual CoreStandard;

    }
    [System.Serializable]
    private class AimPointVisual
    {
        public Sprite icon;
        public Vector2 visualOffset;
    }
    [SerializeField] private AimPointVisualData _aimPointVisualData;
    [SerializeField] private GameObject _aimPointVisualGroup;
    [SerializeField] private Transform _aimPointVisualTrm;
    [SerializeField] private SpriteRenderer _aimPointRenderer;
    [SerializeField] private PlayerAimPointStateType _defaultStateType;
    [SerializeField] private PlayerAimPointStateType _currentState;
    private bool _isVisualEnable = true;

    [Header("마우스 시점 — 보조선·타게팅 마크")]
    [SerializeField] private Color _guideColor = new(1f, 1f, 1f, 0.35f);
    [SerializeField] private Color _markColor = new(1f, 0.35f, 0.3f, 0.9f);
    [SerializeField] private string _guideSortingLayer = "Effect_Front";

    private AimGuide _guide;
    private Player _player;

    private PlayerAimController _aimController;
    private EquipmentController _equipment;
    private Health _health;

    private void Awake()
    {
        // Set Default
        SetAimPointEnable(_isVisualEnable);

        // _currentState는 인스펙터에 저장되어 있다. 같은 값이면 SetAimPointState가 빠져나가므로
        // 스프라이트가 한 번도 적용되지 않은 채로 시작할 수 있다. 여기서 강제로 그린다.
        // 씬·SO에 폐기된 값(51~55·150~152)이나 Unset이 남아 있으면 기본 모양(None)으로.
        if (!IsDrawable(_defaultStateType)) _defaultStateType = PlayerAimPointStateType.None;
        _currentState = _defaultStateType;
        ApplyVisual(_defaultStateType);
    }

    /// <summary>그릴 수 있는 모양인가 — 정의된 값이고 Unset이 아님. 폐기된 값은 enum에서 지워져 false.</summary>
    private static bool IsDrawable(PlayerAimPointStateType type)
        => type != PlayerAimPointStateType.Unset && System.Enum.IsDefined(typeof(PlayerAimPointStateType), type);

    // 플레이어의 컴포넌트 초기화가 Awake에서 끝나므로 Start에서 붙는다. HUD와 같은 방식이다.
    private void Start()
    {
        if (_aimController == null)
            Bind(PlayerPilot.LocalMecha);

        // 갈아타면 다시 붙는다.
        PlayerPilot.OnLocalMechaChangedEvent += Bind;
    }

    public void Bind(Player player)
    {
        Unbind();

        // 내렸다(씬을 떠나는 중·기체 없음). 경고할 일이 아니다.
        if (player == null)
        {
            return;
        }

        _player = player;
        _aimController = player.GetCompo<PlayerAimController>();
        _equipment = player.GetCompo<EquipmentController>();

        if (_equipment != null)
        {
            _equipment.OnEquipChangedEvent += HandleEquipChanged;
            ApplyCore(_equipment.Get<CoreDataSO>(EquipSlotType.Core));
        }

        _health = player.GetCompo<Health>();
        if (_health != null)
        {
            _health.OnDeadEvent += RefreshEnable;
            _health.OnRevivedEvent += RefreshEnable;
        }

        UIInputBlocker.OnBlockedChangedEvent += HandleInputBlocked;
        HandleInputBlocked(UIInputBlocker.IsBlocked);
    }

    public void Unbind()
    {
        if (_equipment != null)
        {
            _equipment.OnEquipChangedEvent -= HandleEquipChanged;
            _equipment = null;
        }

        if (_health != null)
        {
            _health.OnDeadEvent -= RefreshEnable;
            _health.OnRevivedEvent -= RefreshEnable;
            _health = null;
        }

        UIInputBlocker.OnBlockedChangedEvent -= HandleInputBlocked;
        _aimController = null;
        _player = null;
        _guide?.SetVisible(false);
    }

    // 인벤토리를 열면 조준선을 숨긴다. 마우스로 UI를 다루는 중에 조준선이 따라다니면 방해가 된다.
    // 죽어 있어도 숨긴다(사망 연출). 둘 중 하나라도 걸리면 꺼진다.
    private void HandleInputBlocked(bool blocked) => RefreshEnable();

    private void RefreshEnable()
        => SetAimPointEnable(!UIInputBlocker.IsBlocked && (_health == null || !_health.IsDead));

    private void OnDestroy()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= Bind;
        Unbind();
        _guide?.Destroy();
    }

    // 조준 계산이 Update에서 끝난 뒤에 따라가야 한 프레임 밀리지 않는다.
    private void LateUpdate()
    {
        bool look = _aimController != null && _aimController.MouseLook;

        if (_aimPointVisualGroup != null) _aimPointVisualGroup.SetActive(_isVisualEnable && !look);
        UpdateGuide(look && _isVisualEnable);

        if (_aimController == null || !_isVisualEnable) return;

        SetAimPointPosition(_aimController.AimPosition);
    }

    private void UpdateGuide(bool visible)
    {
        if (!visible)
        {
            _guide?.SetVisible(false);
            return;
        }

        _guide ??= new AimGuide(_guideSortingLayer);
        _guide.SetColors(_guideColor, _markColor);
        _guide.SetVisible(true);
        _guide.Update(_aimController.Origin, _aimController.AimDirection, _aimController.AimRange, _player);
    }

    private void HandleEquipChanged(EquipSlotType slot, ItemStack stack)
    {
        if (slot != EquipSlotType.Core) return;

        ApplyCore(stack.Resolve<CoreDataSO>());
    }

    /// <summary>
    /// 조준점은 <b>코어가 정한다.</b> 무기별로 두면 좌우 무장이 서로 다른 조준점을 주장하고,
    /// 둘 다 활성이라 어느 쪽을 띄울지 매 프레임 골라야 한다.
    ///
    /// 코어에 지정이 없으면(<see cref="PlayerAimPointStateType.Unset"/>) 기본값을 쓴다. None은 기본 모양이라는 유효한 값.
    /// </summary>
    private void ApplyCore(CoreDataSO core)
    {
        PlayerAimPointStateType state = core != null && core.AimPoint != PlayerAimPointStateType.Unset
            ? core.AimPoint
            : _defaultStateType;

        SetAimPointState(state);
    }

    public void SetAimPointPosition(Vector2 position)
    {
        transform.position = position;
    }
    public void SetAimPointEnable(bool value)
    {
        _isVisualEnable = value;

        if (_aimPointVisualGroup != null)
            _aimPointVisualGroup.SetActive(value);
    }

    public void SetAimPointState(PlayerAimPointStateType type)
    {
        if (!IsDrawable(type)) type = _defaultStateType; // Unset·폐기된 값 → 기본 모양
        if (_currentState == type) return;

        _currentState = type;
        ApplyVisual(type);
    }

    private void ApplyVisual(PlayerAimPointStateType type)
    {
        AimPointVisual aimPointVisualData = _aimPointVisualData.None;
        switch (type)
        {
            case PlayerAimPointStateType.Check:
                aimPointVisualData = _aimPointVisualData.Check;
                break;
            case PlayerAimPointStateType.Break:
                aimPointVisualData = _aimPointVisualData.Break;
                break;
            case PlayerAimPointStateType.Use:
                aimPointVisualData = _aimPointVisualData.Use;
                break;
            case PlayerAimPointStateType.Ping:
                aimPointVisualData = _aimPointVisualData.Ping;
                break;
            case PlayerAimPointStateType.MeleeAim:
                aimPointVisualData = _aimPointVisualData.Melee;
                break;
            case PlayerAimPointStateType.CoreStandard:
                aimPointVisualData = _aimPointVisualData.CoreStandard;
                break;
        }

        if (aimPointVisualData == null) return;

        if (_aimPointRenderer != null)
            _aimPointRenderer.sprite = aimPointVisualData.icon;

        // 오브젝트 자체가 커서를 따라 움직이므로 오프셋은 로컬이어야 한다.
        // 월드로 넣으면 조준점이 매 프레임 원점 근처로 끌려간다.
        if (_aimPointVisualTrm != null)
            _aimPointVisualTrm.localPosition = aimPointVisualData.visualOffset;
    }
}
