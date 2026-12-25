using UnityEngine;

/// <summary>
/// 기체 본체. 체력·장갑·적재 칸 수는 <see cref="PartDataSO.Deltas"/>로 주고,
/// 여기에는 <b>스탯으로 표현되지 않는 것</b>만 둔다.
///
/// 조준점이 무기가 아니라 코어에 붙는 이유는 좌우 무기가 동시에 활성이기 때문이다.
/// 무기별로 두면 어느 쪽 조준점을 띄울지 매 프레임 판단해야 한다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/CoreData")]
public class CoreDataSO : PartDataSO
{
    [Header("Aim")]
    [Tooltip("이 코어를 달았을 때의 조준점 모양(코어 계열). Unset = 조준점의 기본 모양.")]
    [SerializeField] private PlayerAimPointStateType _aimPoint = PlayerAimPointStateType.Unset;

    [Tooltip("조준점을 기체에서 얼마나 멀리 둘 수 있는가. 탄이 날아가는 거리(Range)와는 별개다.")]
    [SerializeField, Min(1f)] private float _aimRange = 15f;

    [Header("Shield")]
    [Tooltip("원형 실드 특성. 실드 양은 Deltas(MaxShield)로.")]
    [SerializeField] private ShieldTraits _shieldTraits;

    [Header("Player")]
    [Tooltip("적 기체만 쓰는 코어. 조립기 제작 목록에 안 나온다. 구성 재료는 잔해 드롭에만 쓰인다.")]
    [SerializeField] private bool _enemyOnly;

    public ShieldTraits ShieldTraits => _shieldTraits;
    public bool EnemyOnly => _enemyOnly;

    public PlayerAimPointStateType AimPoint => _aimPoint;
    public float AimRange => _aimRange;
}
