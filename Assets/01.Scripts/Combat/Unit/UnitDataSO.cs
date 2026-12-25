using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전리품 테이블 한 줄. "무엇이, 얼마나, 얼마의 확률로".
/// </summary>
[System.Serializable]
public struct LootEntry
{
    public ItemDataSO item;

    [Tooltip("떨어질 확률. 1이면 반드시 떨어진다.")]
    [Range(0f, 1f)] public float chance;

    [Tooltip("떨어질 개수 범위. 최대값을 포함한다.")]
    [Min(1)] public int minCount;
    [Min(1)] public int maxCount;

    public bool IsValid => item != null && chance > 0f;

    /// <summary>인스펙터에서 min/max를 뒤집어 넣어도 동작하게 한다.</summary>
    public int MinCount => Mathf.Min(minCount, maxCount);
    public int MaxCount => Mathf.Max(minCount, maxCount);
}

/// <summary>
/// 유닛 하나의 데이터. 몬스터·NPC가 여기서 나온다.
///
/// 유닛도 <see cref="ItemDataSO"/> 파생이다. Id 하나로 식별되어야
/// 세이브·네트워크·로그에서 아이템과 같은 방식으로 다뤄진다.
/// (Id 대역 9000~9999, <see cref="ItemCategoryType.Unit"/>)
///
/// 스탯은 여기에 <b>기본값</b>으로만 적힌다. 버프·상태이상은 런타임에
/// <see cref="Status{T}"/>의 modifier로 얹히므로 이 값을 건드리지 않는다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/UnitData")]
public class UnitDataSO : ItemDataSO
{
    [Header("Unit")]
    [Tooltip("스폰할 프리팹. 스포너가 이걸 찍어낸다.")]
    [SerializeField] private Agent _prefab;

    [Header("Stats")]
    [SerializeField, Min(1f)] private float _maxHealth = 30f;
    [SerializeField, Min(0f)] private float _moveSpeed = 3f;

    [Tooltip("공격 한 번의 위력. 실제 판정은 캐스터가 한다.")]
    [SerializeField, Min(0f)] private float _damage = 5f;

    [SerializeField, Min(0f)] private float _defense;

    [Tooltip("전투 역할 — 표시 전용(역할 테두리 색, EnemyRoleLookSO). 판정에 쓰지 않는다.")]
    [SerializeField] private EnemyRole _role;

    [Header("기체 구성")]
    [Tooltip("메카 유닛이면 여기서 구성을 굴린다. 비우면 조립하지 않는다 — " +
             "짐승·드론처럼 파츠로 만들어지지 않는 적이 그렇다.")]
    [SerializeField] private MechaLoadoutTableSO _loadoutTable;

    [Header("방어")]
    [Tooltip("파츠 없는 유닛(드론·터렛)의 장갑 특성. 메카는 낀 파츠의 값을 쓰고, 빈 슬롯에만 이게 간다.")]
    [SerializeField] private ArmorTraits _armor;

    [Tooltip("켜면 메카의 파츠 장갑도 전부 위 값으로 — 같은 무기를 들어도 이 적은 중장갑이게(방어 유형 적).")]
    [SerializeField] private bool _overridePartArmor;

    [Tooltip("원형 실드 특성 — 코어가 없는 유닛용. 메카는 코어의 값.")]
    [SerializeField] private ShieldTraits _shieldTraits;

    [Tooltip("파츠 자체 실드. 조립이 끝난 뒤 그 슬롯의 파츠에 붙는다(PartShield).")]
    [SerializeField] private List<PartShield.Spec> _partShields = new();

    [Header("전리품")]
    [Tooltip("죽을 때 떨구는 것. 줄마다 따로 굴린다 — 여러 줄이 동시에 나올 수 있다.")]
    [SerializeField] private List<LootEntry> _loot = new();

    [Tooltip("죽으면 반드시 주는 특수 부품의 기본 등급(계열은 굴린다). 0이면 없음. 지역 위협이 더한다(RegionThreat.SalvageTier). 엘리트.")]
    [SerializeField, Range(0, 3)] private int _guaranteedSalvageTier;

    [Tooltip("확정 칸에 특수 부품 대신 주는 전용 보상(보스). 비면 위 특수 부품. 보스는 처음 잡을 때만 확정, 그 뒤엔 BossController의 확률.")]
    [SerializeField] private ItemDataSO _exclusiveReward;

    [Header("Spawn")]
    [Tooltip("한 번에 몇 기가 무리로 나오는가(최소~최대). 드론처럼 떼로 다니는 적. 소대(엘리트+호위) 편성은 SquadDataSO.")]
    [SerializeField] private Vector2Int _groupSize = new(1, 1);

    public Agent Prefab => _prefab;
    public float MaxHealth => _maxHealth;
    public float MoveSpeed => _moveSpeed;
    public float Damage => _damage;
    public float Defense => _defense;
    public EnemyRole Role => _role;

    public MechaLoadoutTableSO LoadoutTable => _loadoutTable;

    public ArmorTraits Armor => _armor;
    public bool OverridePartArmor => _overridePartArmor;
    public ShieldTraits ShieldTraits => _shieldTraits;
    public IReadOnlyList<PartShield.Spec> PartShields => _partShields;

    public IReadOnlyList<LootEntry> Loot => _loot;

    public int GroupMin => Mathf.Max(1, Mathf.Min(_groupSize.x, _groupSize.y));
    public int GroupMax => Mathf.Max(1, Mathf.Max(_groupSize.x, _groupSize.y));

    /// <summary>
    /// 기본 스탯을 유닛에 적어 넣는다. 프리팹 인스펙터에 적힌 값을 덮어쓴다.
    ///
    /// modifier가 아니라 기본값을 바꾸는 것이므로, 이미 걸려 있는 버프는 그대로 살아남는다.
    /// </summary>
    public void ApplyTo(AgentStatus status)
    {
        if (status == null) return;

        status.Health.SetDefaultValue(_maxHealth);
        status.MoveSpeed.SetDefaultValue(_moveSpeed);
        status.Damage.SetDefaultValue(_damage);
        status.Defense.SetDefaultValue(_defense);
    }

    /// <summary>
    /// 전리품을 굴려 results에 담는다. 호출 전에 비워야 한다.
    ///
    /// <see cref="GameRandom.World"/>를 쓴다. 전리품은 월드를 만드는 판정이라
    /// 전투 판정(치명타·산탄)과 소스를 섞으면 호출 순서가 깨져 재현이 안 된다.
    /// </summary>
    /// <param name="exclusive">확정 칸(특수 부품 또는 <see cref="_exclusiveReward"/>)을 주나. 보스는 처음 처치·확률이 정한다(<see cref="Enemy.GrantsExclusiveReward"/>).</param>
    public void RollLoot(List<ItemStack> results, int threat = RegionThreat.Min, bool exclusive = true)
    {
        if (results == null) return;

        if (_exclusiveReward != null && _exclusiveReward.IsRegistered)
        {
            if (exclusive) results.Add(new ItemStack(_exclusiveReward.Id, 1));
        }
        else if (_guaranteedSalvageTier > 0)
        {
            // 계열 굴림도 늘 한 번(안 줄 때도) — 호출 횟수를 고정한다.
            SalvageFamilyType family = (SalvageFamilyType)GameRandom.World.Range(0, 3);
            SalvageDataSO salvage = SalvageDataSO.Find(family, RegionThreat.SalvageTier(_guaranteedSalvageTier, threat));
            if (exclusive && salvage != null && salvage.IsRegistered) results.Add(new ItemStack(salvage.Id, 1));
        }

        for (int i = 0; i < _loot.Count; i++)
        {
            LootEntry entry = _loot[i];
            if (!entry.IsValid) continue;

            // 확률은 항상 굴린다. 100%라고 건너뛰면 호출 횟수가 달라져 이후 굴림이 전부 어긋난다.
            if (GameRandom.World.Value >= entry.chance) continue;

            if (!entry.item.IsRegistered)
            {
                Debug.LogWarning(
                    $"[UnitData] {EditorName}의 전리품 '{entry.item.EditorName}'이 아직 Id를 받지 못했습니다.", this);
                continue;
            }

            int count = GameRandom.World.Range(entry.MinCount, entry.MaxCount + 1);
            if (count <= 0) continue;

            AddLoot(results, entry.item, count);
        }
    }

    /// <summary>
    /// 개체 상태를 갖는 아이템(내구도 있는 무기 등)은 겹칠 수 없으므로 하나씩 따로 만든다.
    /// </summary>
    private static void AddLoot(List<ItemStack> results, ItemDataSO item, int count)
    {
        if (!item.RequiresInstance)
        {
            results.Add(ItemInstanceRegistry.CreateStack(item, count));
            return;
        }

        for (int i = 0; i < count; i++)
            results.Add(ItemInstanceRegistry.CreateStack(item, 1));
    }
}
