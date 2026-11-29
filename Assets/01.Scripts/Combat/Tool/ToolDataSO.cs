using UnityEngine;

/// <summary>
/// 도구 — 팔 슬롯에 무기 대신 다는 것. 지금은 드릴(채굴) 하나.
///
/// <b>팔 슬롯은 무기와 같이 쓰지만 판정은 처음부터 따로다</b>(CLAUDE.md). 도구는 캐스터·투사체·편 가르기를 쓰지 않고,
/// 자원(<see cref="ResourceNode"/>)만 본다. 그래서 적을 못 때리고, 무기는 자원을 못 캔다.
/// 드릴을 단 팔로는 못 쏜다 — 전투력을 내주고 자원을 더 얻는 리스크는 의도다(2026-11-27).
///
/// Id 대역: 5000~5999 (<see cref="ItemDatabaseSO"/>, 예약돼 있던 "도구").
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/ToolData")]
public class ToolDataSO : EquipableItemDataSO, IHandItemData
{
    [Header("Tool")]
    [SerializeField] private ToolHandAction _handPrefab;

    [Tooltip("초당 캐는 양. 자원의 단단함(초/개)과 곱해 1이 차면 하나 나온다.")]
    [SerializeField, Min(0.01f)] private float _mineRate = 1f;

    [Tooltip("도구 끝에서 이만큼 안의 자원을 캔다(유닛).")]
    [SerializeField, Min(0.1f)] private float _reach = 1.2f;

    public HandActionBase HandPrefab => _handPrefab;
    public float MineRate => _mineRate;
    public float Reach => _reach;
}
