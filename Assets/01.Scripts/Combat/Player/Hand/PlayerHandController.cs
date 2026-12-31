using UnityEngine;

/// <summary>
/// 플레이어의 팔. 만들고 붙이는 일은 <see cref="HandController"/>가 하고,
/// 여기는 <b>입력을 슬롯별로 고정 배분</b>한다.
///
/// 좌클릭은 왼팔, 우클릭은 오른팔. 이 배분표는 여기에만 있다.
/// 구독하는 쪽이 각자 "내가 나설 차례인가"를 판단하면 조건이 흩어지고,
/// 결국 둘 다 반응하거나 아무도 반응하지 않는 상태가 생긴다.
///
/// 공급원은 <see cref="EquipmentController"/>다. 핫바는 없다 — 들고 들어간 것만 쓴다.
/// </summary>
public class PlayerHandController : HandController
{
    private Player _player;

    public override void Initialize(Agent owner)
    {
        base.Initialize(owner);

        _player = owner as Player;
    }

    public override void AfterInitialize()
    {
        base.AfterInitialize();

        if (_player != null)
        {
            _player.OnInputChangedEvent += HandleInputChanged;
            HandleInputChanged(null, _player.Input);
        }

        UIInputBlocker.OnBlockedChangedEvent += HandleInputBlocked;
        OnHandChangedEvent += HandleHandSwapped;
    }

    // 팔이 갈렸다 — 새 손은 눌린 적이 없다. 다음 Update가 원하는 상태로 다시 누른다.
    private void HandleHandSwapped(EquipSlotType slot, HandActionBase hand)
    {
        int i = SlotIndex(slot);
        if (i >= 0) _pressed[i] = false;
    }

    public override void Dispose()
    {
        if (_player != null)
        {
            _player.OnInputChangedEvent -= HandleInputChanged;
            HandleInputChanged(_player.Input, null);
        }

        UIInputBlocker.OnBlockedChangedEvent -= HandleInputBlocked;
        OnHandChangedEvent -= HandleHandSwapped;

        base.Dispose();
    }

    #region 입력 배분

    /// <summary>탔다·내렸다. 내리는 순간 누르고 있던 방아쇠를 놓는다 — 빈 기체가 계속 쏘지 않게.</summary>
    private void HandleInputChanged(PlayerInput previous, PlayerInput current)
    {
        if (previous != null)
        {
            previous.OnPrimaryEvent -= HandlePrimary;
            previous.OnSecondaryEvent -= HandleSecondary;
            ReleaseAll();
            _manual[0] = _manual[1] = _auto[0] = _auto[1] = _pressed[0] = _pressed[1] = false;
        }

        if (current == null) return;

        current.OnPrimaryEvent += HandlePrimary;
        current.OnSecondaryEvent += HandleSecondary;
    }

    private void HandlePrimary(bool pressed) => Route(EquipSlotType.ArmLeft, pressed);

    private void HandleSecondary(bool pressed) => Route(EquipSlotType.ArmRight, pressed);

    private void Route(EquipSlotType slot, bool pressed)
    {
        // 인벤토리를 열어둔 채로 누른 것은 무시한다. 팝업이 떠 있으면 그 누름은 팝업을 닫는 데 쓰인다(UIBackdrop).
        // 떼는 것은 막지 않는다 — 막힌 동안 뗀 것을 무시하면 계속 눌린 상태로 남는다.
        if (pressed && (UIInputBlocker.IsBlocked || UIBackdrop.IsCatching)) return;

        int i = SlotIndex(slot);
        if (i < 0) return;

        _manual[i] = pressed;
        Apply(i, slot);
    }

    /// <summary>
    /// 막히기 시작하면 누르고 있던 것을 놓아준다.
    /// 안 그러면 연사가 인벤토리를 연 채로 계속 돌고, 차지가 걸린 채로 남는다.
    /// </summary>
    private void HandleInputBlocked(bool blocked)
    {
        if (!blocked) return;

        _manual[0] = _manual[1] = false;
        _auto[0] = _auto[1] = false;
        ReleaseAll();
        _pressed[0] = _pressed[1] = false;
    }

    #endregion

    #region 자동 사격

    // 팔마다 — 손으로 누른 것, 자동 조준이 누른 것, 실제로 눌려 있는 것. 손을 떼도 자동이 쥐고 있으면 놓지 않고, 반대도 같다.
    private readonly bool[] _manual = new bool[2];
    private readonly bool[] _auto = new bool[2];
    private readonly bool[] _pressed = new bool[2];

    private PlayerAimController _aim;

    private static int SlotIndex(EquipSlotType slot) => slot == EquipSlotType.ArmLeft ? 0 : slot == EquipSlotType.ArmRight ? 1 : -1;

    /// <summary>
    /// 자동 조준(<see cref="PlayerAimController.AutoFiring"/>)이 대상을 잡고 있으면 <b>무기</b>만 방아쇠를 당긴다 — 도구(드릴)는 적을 쏘는 것이 아니라서 뺀다(판정 분리).
    /// </summary>
    private void Update()
    {
        _aim ??= _player != null ? _player.GetCompo<PlayerAimController>() : null;
        bool fire = _aim != null && _aim.AutoFiring && !UIInputBlocker.IsBlocked && _player.Input != null;

        for (int i = 0; i < 2; i++)
        {
            EquipSlotType slot = i == 0 ? EquipSlotType.ArmLeft : EquipSlotType.ArmRight;
            _auto[i] = fire && Get(slot) is PlayerWeaponBase;
            Apply(i, slot);
        }
    }

    private void Apply(int i, EquipSlotType slot)
    {
        bool want = _manual[i] || _auto[i];
        if (want == _pressed[i]) return;

        HandActionBase hand = Get(slot);
        _pressed[i] = want && hand != null;
        if (hand == null) return;

        if (want) hand.OnUsePressed();
        else hand.OnUseReleased();
    }

    #endregion
}
