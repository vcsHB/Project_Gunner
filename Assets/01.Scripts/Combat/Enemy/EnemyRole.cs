/// <summary>
/// 적의 전투 역할 — 한눈에 구별하는 표시(<see cref="EnemyRoleLookSO"/>)용. 판정에 쓰지 않는다.
/// 값은 재사용·재배치 금지(에셋에 정수로 저장된다). 뒤에만 더한다.
/// </summary>
public enum EnemyRole
{
    /// <summary>정하지 않음 — 기본 적 테두리(<see cref="HostileLook"/>의 색).</summary>
    None = 0,
    /// <summary>앞에서 버티거나 붙는 적 — 장갑병·방패·매복.</summary>
    Rusher = 1,
    /// <summary>떨어져 쏘는 적 — 포병·포탑·시험 기체.</summary>
    Ranged = 2,
    /// <summary>동료를 돕는 적 — 수선.</summary>
    Support = 3,
    /// <summary>작고 빠른 떼 — 드론·버즈.</summary>
    Drone = 4,
    /// <summary>엘리트·보스·소대 대장.</summary>
    Elite = 5,
}
