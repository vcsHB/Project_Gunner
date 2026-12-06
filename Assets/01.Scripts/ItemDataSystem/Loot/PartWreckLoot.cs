using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 부서져 떨어져 나간 <b>부위 조각</b>에 적재함(<see cref="LootContainer"/>)을 단다 (2026-12-06). 유닛 루트(<see cref="PartBreakFeedback"/>와 같은 오브젝트)에 붙인다. 적·플레이어 공통.
///
/// 부서진 파츠는 사라진다(<see cref="MechaPartHealth"/>). 대신 그 자리에 잔해가 남고, <b>그 파츠 재료(<see cref="ItemDataSO.Composition"/>)의 일부</b>가
/// 파손된 채 들어 있다 — 재료마다 <see cref="_compositionShare"/> 비율. 파츠가 통째로 돌아오지는 않는다.
/// 비지 않은 동안 남고, 비면 <see cref="LootContainer"/>의 규칙대로 흐려져 사라진다. 아무것도 안 나오면 조각은 원래대로 흐려진다.
///
/// 굴림은 <see cref="GameRandom.World"/>다(전리품은 월드를 만드는 판정). 기체 전체의 잔해는 <see cref="WreckLoot"/>가 따로 맡는다.
/// </summary>
public class PartWreckLoot : MonoBehaviour
{
    [Tooltip("파츠 재료 하나하나에서 남는 비율(최소~최대). 부서진 것이라 분해보다 적게.")]
    [SerializeField] private Vector2 _compositionShare = new(0.25f, 0.5f);

    private Agent _owner;
    private PartBreakFeedback _visual;
    private EquipmentController _equipment;

    private static readonly List<ItemStack> s_buffer = new();

    private void Start()
    {
        _owner = GetComponentInParent<Agent>();
        _visual = GetComponent<PartBreakFeedback>();
        _equipment = _owner != null ? _owner.GetCompo<EquipmentController>() : null;

        if (_visual != null)
            _visual.OnPartWreckSpawnedEvent += HandlePartWreckSpawned;
        else
            Debug.LogWarning($"[PartWreckLoot] {name}에 PartBreakFeedback이 없어 부위 잔해를 만들 수 없습니다.", this);
    }

    private void OnDestroy()
    {
        if (_visual != null)
            _visual.OnPartWreckSpawnedEvent -= HandlePartWreckSpawned;
    }

    // 이 순간에는 부서진 파츠가 아직 슬롯에 있다(MechaPartHealth.OnPartDestroyedEvent 안).
    private void HandlePartWreckSpawned(EquipSlotType slot, GameObject debris)
    {
        ItemDataSO part = _equipment != null ? _equipment.Get(slot) : null;
        if (part == null) return;

        s_buffer.Clear();
        Roll(part, s_buffer);

        if (s_buffer.Count > 0)
        {
            PartDebris pieces = debris.GetComponent<PartDebris>();
            if (pieces != null) pieces.MakePersistent();

            debris.AddComponent<LootContainer>().Fill(s_buffer);
        }

        s_buffer.Clear();
    }

    private void Roll(ItemDataSO part, List<ItemStack> results)
    {
        IReadOnlyList<ItemAmount> composition = part.Composition;
        float min = Mathf.Min(_compositionShare.x, _compositionShare.y);
        float max = Mathf.Max(_compositionShare.x, _compositionShare.y);

        for (int i = 0; i < composition.Count; i++)
        {
            ItemAmount entry = composition[i];
            if (!entry.IsValid || !entry.item.IsRegistered) continue;

            float share = GameRandom.World.Range(min, max);
            int count = Mathf.RoundToInt(entry.count * share);
            if (count > 0) results.Add(new ItemStack(entry.item.Id, count));
        }
    }
}
