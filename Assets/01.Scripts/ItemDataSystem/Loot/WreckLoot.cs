using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적이 부서지면 그 잔해에 <b>적재함</b>(<see cref="LootContainer"/>)을 단다. 적 유닛 루트(<see cref="PartBreakFeedback"/>와 같은 오브젝트)에 붙인다.
///
/// 무엇이 들어가나 (자원 분리)
/// <list type="bullet">
/// <item>유닛 데이터의 전리품 표(<see cref="UnitDataSO.RollLoot"/>) — <b>특수 부품</b>(<see cref="SalvageDataSO"/>)을 준다.</item>
/// <item><b>고철</b> 조금.</item>
/// </list>
/// 가공재(강철·회로…)는 나오지 않는다 — 기지(가공소)에서만 만든다(PLAN 게임의 고리: 필드 = 질, 기지 = 양).
/// 달고 있던 파츠·무기가 통째로 나오지도 않는다.
///
/// 굴림은 <see cref="GameRandom.World"/>다(전리품은 월드를 만드는 판정).
/// 잔해의 모양은 <see cref="PartBreakFeedback"/>가 만든다. 여기는 그 오브젝트에 적재함을 얹고, 비지 않은 동안 사라지지 않게 붙잡는다.
/// </summary>
public class WreckLoot : MonoBehaviour
{
    [SerializeField] private ItemDataSO _scrap;
    [SerializeField] private Vector2Int _scrapCount = new(0, 2);

    private Agent _owner;
    private PartBreakFeedback _visual;

    private static readonly List<ItemStack> s_buffer = new();

    public bool HandlesLoot => isActiveAndEnabled;

    private void Start()
    {
        _owner = GetComponentInParent<Agent>();
        _visual = GetComponent<PartBreakFeedback>();

        if (_visual != null)
            _visual.OnWreckSpawnedEvent += HandleWreckSpawned;
        else
            Debug.LogWarning($"[WreckLoot] {name}에 PartBreakFeedback이 없어 잔해를 만들 수 없습니다.", this);
    }

    private void OnDestroy()
    {
        if (_visual != null)
            _visual.OnWreckSpawnedEvent -= HandleWreckSpawned;
    }

    private void HandleWreckSpawned(GameObject wreck)
    {
        s_buffer.Clear();
        Roll(s_buffer);

        if (s_buffer.Count == 0) return; // 빈 잔해는 원래대로 흐려져 사라진다

        PartDebris debris = wreck.GetComponent<PartDebris>();
        if (debris != null) debris.MakePersistent();

        LootContainer container = wreck.AddComponent<LootContainer>();
        container.Fill(s_buffer);

        s_buffer.Clear();
    }

    private void Roll(List<ItemStack> results)
    {
        if (_scrap != null && _scrap.IsRegistered)
        {
            int scrap = GameRandom.World.Range(Mathf.Min(_scrapCount.x, _scrapCount.y), Mathf.Max(_scrapCount.x, _scrapCount.y) + 1);
            if (scrap > 0) results.Add(new ItemStack(_scrap.Id, scrap));
        }

        if (_owner is Enemy enemy && enemy.Data != null)
            enemy.Data.RollLoot(results, enemy.Threat, enemy.GrantsExclusiveReward);
    }
}
