using UnityEngine;

/// <summary>
/// 추진체. 이동과 연료를 담당한다.
///
/// 이동속도와 연료 최대치는 <see cref="PartDataSO.Deltas"/>(MoveSpeed, 연료 스탯)로 준다.
/// 여기에는 스탯으로 표현되지 않는 부스터(Shift 길게)·대시(Shift 짧게) 특성만 둔다.
/// <see cref="PlayerMoveController"/>가 장착한 추진체에서 읽는다 — 값의 출처는 여기 하나.
/// </summary>
[CreateAssetMenu(menuName = "SO/Item/BoosterData")]
public class BoosterDataSO : PartDataSO
{
    [Header("Boost")]
    [Tooltip("부스터를 켰을 때 이동속도에 곱해지는 값. 1.4면 +40%(비율 modifier로 더해진다).")]
    [SerializeField, Min(1f)] private float _boostMultiplier = 1.4f;

    [Tooltip("부스터가 초당 소모하는 연료.")]
    [SerializeField, Min(0f)] private float _fuelPerSecond = 15f;

    [Header("Dash")]
    [Tooltip("대시 거리(월드 유닛). 벽에 막히면 짧아진다. 걸리는 시간은 기체 쪽(PlayerMoveController)이 정한다.")]
    [SerializeField, Min(0f)] private float _dashDistance = 3.5f;

    [Tooltip("대시 한 번에 드는 연료.")]
    [SerializeField, Min(0f)] private float _dashFuel = 12f;

    [Tooltip("대시 쿨다운(초). 대시가 시작된 때부터 잰다.")]
    [SerializeField, Min(0f)] private float _dashCooldown = 1.5f;

    public float BoostMultiplier => _boostMultiplier;
    public float FuelPerSecond => _fuelPerSecond;
    public float DashDistance => _dashDistance;
    public float DashFuel => _dashFuel;
    public float DashCooldown => _dashCooldown;
}
