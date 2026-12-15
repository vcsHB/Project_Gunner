using UnityEngine;

/// <summary>특수 부품의 계열 — 어디에 쓰이나(2026-12-16). 값 재사용 금지, 뒤에만 추가.</summary>
public enum SalvageFamilyType
{
    Weapon = 0,
    Propulsion = 1,
    Core = 2,
}

/// <summary>
/// <b>특수 부품</b>(2026-12-16) — 적 잔해에서만 나온다. 기지(공장)에서는 만들 수 없다. 강한 장비 제작법·건물 업그레이드의 비용으로 든다.
/// "강한 장비 = 공장 재료(양) + 특수 부품(질)"의 질 쪽이다(PLAN 게임의 고리).
///
/// | | |
/// |---|---|
/// | 계열 <see cref="Family"/> | 무기·추진·코어 — 적의 그 부위를 부수면 그 계열이 나온다(<see cref="PartWreckLoot"/>) |
/// | 등급 <see cref="Tier"/> | 1~3. 표시 색은 <see cref="ItemDataSO.ItemGrade"/>(1=Normal, 2=Rare, 3=Unique) |
/// | 창고 | 개인(<see cref="ItemDataSO.IsBaseStock"/> false). 비용은 지갑(<see cref="CostWallet"/>)이 개인 창고에서 낸다 |
///
/// 겹쳐 쌓이고 개체 상태가 없다. 분해되지 않는다 — 그래서 다른 아이템의 재료 구성(<see cref="ItemDataSO.Composition"/>)에 넣지 않는다(분해로 복제되면 안 된다).
/// Id 대역: 11000~11999 (<see cref="ItemDatabaseSO"/>).
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/SalvageData")]
public class SalvageDataSO : ItemDataSO
{
    [SerializeField] private SalvageFamilyType _family;

    [SerializeField, Range(1, 3)] private int _tier = 1;

    public SalvageFamilyType Family => _family;
    public int Tier => _tier;

    public override bool RequiresInstance => false;

    /// <summary>특수 부품은 개인 것이다(2026-12-14 결정).</summary>
    public override bool IsBaseStock => false;

    /// <summary>이 계열·등급의 부품. 없으면 null.</summary>
    public static SalvageDataSO Find(SalvageFamilyType family, int tier)
    {
        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        if (db == null) return null;

        for (int i = 0; i < db.All.Count; i++)
            if (db.All[i] is SalvageDataSO s && s.Family == family && s.Tier == tier) return s;

        return null;
    }
}
