using UnityEngine;

/// <summary>
/// 도구 — 팔 슬롯에 무기 대신 다는 것. 드릴(채굴·약한 벽·블록 거두기 — <see cref="ToolHandAction"/>), 설치기(<see cref="PlacerHandAction"/>).
///
/// <b>팔 슬롯은 무기와 같이 쓰지만 판정은 처음부터 따로다</b>(CLAUDE.md). 도구는 캐스터·투사체·편 가르기를 쓰지 않고,
/// 자원(<see cref="ResourceNode"/>)만 본다. 그래서 적을 못 때리고, 무기는 자원을 못 캔다.
/// 드릴을 단 팔로는 못 쏜다 — 전투력을 내주고 자원을 더 얻는 리스크는 의도다.
///
/// Id 대역: 5000~5999 (<see cref="ItemDatabaseSO"/>, 예약돼 있던 "도구").
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/ToolData")]
public class ToolDataSO : EquipableItemDataSO, IHandItemData
{
    [Header("Tool")]
    [SerializeField] private HandActionBase _handPrefab;

    [Tooltip("초당 캐는 양. 자원의 단단함(초/개)과 곱해 1이 차면 하나 나온다.")]
    [SerializeField, Min(0.01f)] private float _mineRate = 1f;

    [Tooltip("도구 끝에서 이만큼 안의 자원을 캔다(유닛).")]
    [SerializeField, Min(0.1f)] private float _reach = 1.2f;

    [Header("Placer — 설치기만")]
    [Tooltip("블록 한 칸에 드는 재료(적재함에서).")]
    [SerializeField] private ItemDataSO _blockCostItem;
    [SerializeField, Min(1)] private int _blockCostCount = 2;
    [Tooltip("드릴로 거두면 돌려주는 수.")]
    [SerializeField, Min(0)] private int _blockRefundCount = 1;
    [Tooltip("몸에서 이만큼 안의 칸에만 놓는다(유닛).")]
    [SerializeField, Min(1f)] private float _placeRange = 5f;
    [Tooltip("누르고 있을 때 놓는 간격(초).")]
    [SerializeField, Min(0.05f)] private float _placeInterval = 0.25f;

    public HandActionBase HandPrefab => _handPrefab;
    public ItemDataSO BlockCostItem => _blockCostItem;
    public int BlockCostCount => _blockCostCount;
    public int BlockRefundCount => _blockRefundCount;
    public float PlaceRange => _placeRange;
    public float PlaceInterval => _placeInterval;
    public float MineRate => _mineRate;
    public float Reach => _reach;
}
