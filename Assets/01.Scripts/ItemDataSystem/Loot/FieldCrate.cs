using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 필드에 놓인 상자. 맵의 상자 자리(<see cref="MapDataSO.Crates"/>)에 <see cref="FieldMap"/>이 판마다 새로 놓고 <see cref="Roll"/>로 채운다.
/// 여는 일·탐색·창은 잔해와 같다(<see cref="LootContainer"/>). 저장 없음 — 필드를 떠나면 남은 것은 사라진다.
///
/// 무엇이 들어가나 (자원 분리 — 잔해와 같은 규칙)
/// <list type="bullet">
/// <item><b>고철</b> 조금(늘).</item>
/// <item><b>특수 부품</b>(<see cref="SalvageDataSO"/>) 하나 — 확률, 등급은 위협을 따라 오른다(<see cref="RegionThreat.SalvageTier"/>).</item>
/// <item>그 밖의 표(<see cref="_loot"/>) — 수리 키트 등.</item>
/// </list>
/// 가공재는 나오지 않는다(기지에서만). 굴림은 <see cref="GameRandom.World"/>, 호출 횟수는 결과와 상관없이 고정.
/// </summary>
[RequireComponent(typeof(LootContainer))]
public class FieldCrate : MonoBehaviour
{
    [SerializeField] private ItemDataSO _scrap;
    [SerializeField] private Vector2Int _scrapCount = new(1, 3);

    [Tooltip("특수 부품이 하나 들어 있을 확률.")]
    [SerializeField, Range(0f, 1f)] private float _salvageChance = 0.5f;

    [Tooltip("위협 1일 때 특수 부품 등급. 위협이 오르면 같이 오른다(최대 3).")]
    [SerializeField, Range(1, 3)] private int _salvageTier = 1;

    [SerializeField] private List<LootEntry> _loot = new();

    private static readonly List<ItemStack> s_buffer = new();

    public LootContainer Container => GetComponent<LootContainer>();

    // 땅에 선 물체 — 벽 윗면·건물과 같은 정렬(1칸, V-2 리뷰).
    private void Start() => StructureSort.ApplyFootprint(gameObject, transform.position, 1f);

    /// <summary>굴려서 채운다. 놓은 직후 한 번.</summary>
    public void Roll(int threat)
    {
        s_buffer.Clear();
        Roll(threat, s_buffer);
        Container.Fill(s_buffer);
        s_buffer.Clear();
    }

    private void Roll(int threat, List<ItemStack> results)
    {
        int scrap = GameRandom.World.Range(Mathf.Min(_scrapCount.x, _scrapCount.y), Mathf.Max(_scrapCount.x, _scrapCount.y) + 1);
        if (scrap > 0 && _scrap != null && _scrap.IsRegistered) results.Add(new ItemStack(_scrap.Id, scrap));

        bool salvage = GameRandom.World.Value < _salvageChance;
        SalvageFamilyType family = (SalvageFamilyType)GameRandom.World.Range(0, 3);
        if (salvage)
        {
            SalvageDataSO part = SalvageDataSO.Find(family, RegionThreat.SalvageTier(_salvageTier, threat));
            if (part != null && part.IsRegistered) results.Add(new ItemStack(part.Id, 1));
        }

        for (int i = 0; i < _loot.Count; i++)
        {
            // 줄마다 늘 두 번 뽑는다(확률·개수) — 결과·빈 줄과 무관하게 호출 수가 같아야 뒤 순번이 갈리지 않는다(시드 동기).
            LootEntry entry = _loot[i];
            float roll = GameRandom.World.Value;
            int count = GameRandom.World.Range(entry.MinCount, entry.MaxCount + 1);
            if (!entry.IsValid || roll >= entry.chance || !entry.item.IsRegistered) continue;
            if (count > 0) UnitDataSO.AddLoot(results, entry.item, count);
        }
    }
}
