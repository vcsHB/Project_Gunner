using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 제작법 하나 — 재료 → 결과, 걸리는 실제 시간, 필요한 제작소 레벨(2026-12-01).
/// 재료 구성(<see cref="ItemDataSO.Composition"/>)과 따로다 — 그쪽은 분해할 때 나오는 것, 이쪽은 만들 때 드는 것.
///
/// <b>Id는 재사용 금지</b>(RULES 식별자). 제작 대기열은 결과 아이템 Id를 같이 적어 두므로 제작법을 지워도 걸린 제작은 끝난다.
/// 지금 값은 전부 임시.
/// </summary>
[CreateAssetMenu(menuName = "SO/Base/Recipe")]
public class RecipeSO : ScriptableObject
{
    [Tooltip("재사용 금지. 1부터.")]
    [SerializeField, Min(1)] private int _id = 1;

    [SerializeField] private List<ItemAmount> _inputs = new();

    [SerializeField] private ItemDataSO _output;
    [SerializeField, Min(1)] private int _outputCount = 1;

    [Tooltip("실제 초. 게임을 꺼도 흐른다.")]
    [SerializeField, Min(0f)] private float _seconds = 30f;

    [Tooltip("이 레벨 이상의 제작소에서만.")]
    [SerializeField, Min(1)] private int _requiredLevel = 1;

    public int Id => _id;
    public IReadOnlyList<ItemAmount> Inputs => _inputs;
    public ItemDataSO Output => _output;
    public int OutputCount => _outputCount;
    public float Seconds => _seconds;
    public int RequiredLevel => _requiredLevel;
}
