using System;
using UnityEngine;

/// <summary>
/// 같은 아이템이라도 개체마다 달라지는 상태.
/// ItemStack은 (Id, 개수)뿐이라 모딩된 무기 두 정을 구분하지 못한다. 그 구분을 여기가 담당한다.
///
/// 겹치는 아이템(자원 등)은 인스턴스를 만들지 않는다. 수천 개에 객체를 붙일 이유가 없다.
/// </summary>
public abstract class ItemInstance
{
    /// <summary>(현재, 최대). 내구도가 바뀌면 슬롯 표시가 따라가야 한다.</summary>
    public event Action<int, int> OnDurabilityChangedEvent;

    /// <summary>
    /// 내구도의 최대값. <b>만분율</b>이다 — 실제 체력이 아니라 비율을 정수로 적는다(RULES — 동기화·저장 상태는 정수).
    /// 비율로 두는 이유는 밸런스로 부위 체력·코어 체력의 최대치가 바뀌어도 어긋나지 않게.
    /// </summary>
    public const int DurabilityMax = 10000;

    private int _durability = DurabilityMax;

    public uint InstanceId { get; internal set; }
    public uint ItemId { get; internal set; }

    public ItemDataSO Data
        => ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(ItemId, out ItemDataSO data)
            ? data
            : null;

    /// <summary>
    /// <b>내구도 = 부위 체력</b>. 팔·추진체는 부위 체력, 코어는 기체 체력이 곧 이 값이다.
    /// 장착 중에는 <see cref="MechaPartHealth"/>가 계속 써 넣는다 — 깎인 팔을 떼었다 다른 기체에 끼워도 깎인 채고, 탈출하면 그대로 다음 판에 간다.
    /// 0이 되면 그 파츠는 부서져 <b>사라진다</b>(되살아나지 않는다). 세이브 복원에도 이걸 쓴다.
    /// </summary>
    public bool HasDurability => Data is EquipableItemDataSO equip && equip.HasDurability;

    public int MaxDurability => DurabilityMax;

    /// <summary>남은 내구도(0 ~ <see cref="DurabilityMax"/>).</summary>
    public int Durability => _durability;

    /// <summary>내구도가 있는 아이템인데 다 닳았는지.</summary>
    public bool IsBroken => HasDurability && _durability <= 0;

    /// <summary>표시·전투 계산용 비율(0~1). 저장되는 값은 <see cref="Durability"/>(정수)다.</summary>
    public float DurabilityNormalized => (float)_durability / DurabilityMax;

    public void RepairFull() => SetDurability(DurabilityMax);

    /// <summary>
    /// 전투 쪽 실수 체력(현재/최대)을 내구도로 적는다. <b>살아 있으면 0으로 내리지 않는다</b> —
    /// 반올림으로 0이 되면 남은 체력이 있는데 부서진 것으로 읽힌다.
    /// </summary>
    public void SetDurabilityFrom(float current, float max)
    {
        if (max <= 0f) return;

        float ratio = Mathf.Clamp01(current / max);
        int value = Mathf.RoundToInt(ratio * DurabilityMax);
        if (value <= 0 && current > 0f) value = 1;

        SetDurability(value);
    }

    /// <summary>세이브 복원에도 이걸 쓴다.</summary>
    public void SetDurability(int value)
    {
        int clamped = Mathf.Clamp(value, 0, DurabilityMax);
        if (_durability == clamped) return;

        _durability = clamped;
        OnDurabilityChangedEvent?.Invoke(clamped, DurabilityMax);
    }
}
