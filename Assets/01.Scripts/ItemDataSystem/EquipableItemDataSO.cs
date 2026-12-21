using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 장착할 수 있는 아이템의 베이스. 무기·도구·파츠가 여기서 파생된다.
/// EquipmentController는 이 타입만 알면 되므로, 새 장비 종류가 생겨도 컨트롤러를 고치지 않는다.
/// </summary>
public abstract class EquipableItemDataSO : ItemDataSO
{
    [Header("Equip")]
    [Tooltip("들어갈 수 있는 슬롯. 여러 개면 어느 쪽에든 장착된다.")]
    [SerializeField] private List<EquipSlotType> _allowedSlots = new();

    [Tooltip("기체에 부위로 붙었을 때의 체력(팔·추진체). 0이면 부서지지 않는 부위다 — 맞은 피해는 본체로 간다. " +
             "코어는 이 값을 쓰지 않는다 — 코어 체력은 AgentStatus.Health(Deltas)다.")]
    [SerializeField, Min(0f)] private float _partHealth;

    [Tooltip("부위로 붙었을 때의 장갑 특성(경·중장갑, 내화). 코어면 본체 장갑. 모듈로 바꾸는 길은 모딩 일반화 때.")]
    [SerializeField] private ArmorTraits _armor;

    public IReadOnlyList<EquipSlotType> AllowedSlots => _allowedSlots;

    /// <summary>부위 체력의 최대치. 남은 양은 파츠 아이템의 내구도(<see cref="ItemInstance.Durability"/>, 만분율)다 — 부위 체력이 곧 내구도.</summary>
    public float PartHealth => _partHealth;

    /// <summary>이 파츠에 맞은 장갑 몫을 어떻게 받나(<see cref="Health.ApplyDamage"/>).</summary>
    public ArmorTraits Armor => _armor;

    /// <summary>
    /// 장비는 전부 개체다 — 손상(<see cref="ItemInstance.Durability"/> = 부위 체력)이 파츠마다 다르고, 판 밖으로 그대로 들고 나간다.
    /// 그래서 장비는 겹치지 않는다. 만들 때는 <see cref="ItemInstanceRegistry.CreateStack"/>으로(RULES — 개체 상태 있는 아이템은 AddStack).
    /// </summary>
    public override bool RequiresInstance => true;

    /// <summary>내구도(= 부위 체력)가 있는가. 부위가 아닌 장비(프로토타입 모듈)는 끈다.</summary>
    public virtual bool HasDurability => true;

    public bool CanEquipTo(EquipSlotType slot)
        => slot != EquipSlotType.None && _allowedSlots.Contains(slot);

    /// <summary>지정 없이 장착할 때 쓸 기본 슬롯.</summary>
    public EquipSlotType DefaultSlot
        => _allowedSlots.Count > 0 ? _allowedSlots[0] : EquipSlotType.None;
}
