using TMPro;
using UnityEngine;

/// <summary>
/// 캐릭터 장착 칸. 어느 슬롯인지 이름이 붙고, 비어 있으면 + 표시가 뜬다.
/// 드래그·선택 동작은 전부 CellInventorySlot 것을 그대로 쓴다.
/// </summary>
public class CellEquipmentSlot : CellInventorySlot
{
    [Header("Equipment")]
    [SerializeField] private EquipSlotType _slotType = EquipSlotType.None;

    [Tooltip("표(ui.slot.{슬롯})에 줄이 없을 때의 원문. 비워두면 ItemText.SlotName의 기본 원문.")]
    [SerializeField] private string _displayName;

    [SerializeField] private TextMeshProUGUI _textSlotName;

    [Tooltip("빈 칸일 때 활성화된다.")]
    [SerializeField] private GameObject _plusMark;

    [Tooltip("잠겨 있을 때(필드) 켜진다. 칸 오른쪽 위 자물쇠.")]
    [SerializeField] private GameObject _lockMark;

    private EquipmentController _equipment;

    public EquipSlotType SlotType => _slotType;

    protected override void Awake()
    {
        base.Awake();

        RefreshSlotName();
        Localization.OnChangedEvent += RefreshSlotName;
    }

    // 키는 슬롯 타입에서(ui.slot.{슬롯}) — 프리팹에 키 필드를 두지 않는다.
    private void RefreshSlotName()
    {
        if (_textSlotName == null) return;

        _textSlotName.text = string.IsNullOrEmpty(_displayName)
            ? ItemText.SlotName(_slotType)
            : Localization.Get(ItemText.SlotKey(_slotType), _displayName);
    }

    /// <summary>이 칸이 담당하는 장착 슬롯으로 컨테이너에 연결한다.</summary>
    public void Bind(EquipmentController equipment)
    {
        if (_equipment != null) _equipment.OnLockChangedEvent -= HandleLockChanged;

        _equipment = equipment;
        if (_equipment != null) _equipment.OnLockChangedEvent += HandleLockChanged;

        Bind(equipment, (int)_slotType);
        HandleLockChanged(false);
    }

    // 전체 잠금이 아니라 이 칸의 잠금을 본다 — 주둔지에서는 코어만 잠긴다.
    private void HandleLockChanged(bool _)
    {
        bool locked = _equipment != null && _equipment.IsSlotLocked(_slotType);
        if (_lockMark != null) _lockMark.SetActive(locked);
    }

    protected override void OnDestroy()
    {
        if (_equipment != null) _equipment.OnLockChangedEvent -= HandleLockChanged;
        Localization.OnChangedEvent -= RefreshSlotName;

        base.OnDestroy();
    }

    protected override void OnStackChanged()
    {
        // 아이콘 자체는 베이스가 이미 껐다. 여기서는 빈 칸 표시만 얹는다.
        if (_plusMark != null)
            _plusMark.SetActive(IsEmpty);
    }
}
