using UnityEngine;

/// <summary>
/// 발사 시점에 확정되는 투사체 한 발의 정보.
///
/// 무기 스탯을 참조로 들고 가지 않고 값으로 복사하는 이유는,
/// 총알이 날아가는 동안 무기를 바꾸거나 모듈을 갈아도 이미 나간 탄의 위력이 변하면 안 되기 때문이다.
/// </summary>
public struct ProjectileLaunchData
{
    /// <summary>쏜 주체. 자기 자신을 맞히지 않기 위해 캐스터에 전달된다.</summary>
    public Agent owner;

    /// <summary>정규화된 진행 방향.</summary>
    public Vector2 direction;

    public float speed;

    /// <summary>이 거리를 날아가면 사라진다. 무기의 Range 스탯이다.</summary>
    public float range;

    /// <summary>
    /// 발사자가 계산한 위력. null이면 프리팹에 붙은 이펙터가 자기 설정을 쓴다.
    /// 수류탄처럼 위력이 무기 스탯이 아니라 프리팹에 붙어 있는 경우에 비워둔다.
    /// </summary>
    public CastPower? power;

    /// <summary>추가로 뚫을 수 있는 대상 수. 0이면 하나 맞히고 사라진다.</summary>
    public int penetration;

    /// <summary>0보다 크면 사라질 때 이 반경으로 터진다. 투사체 프리팹에 폭발 캐스터가 있어야 한다.</summary>
    public float explosionRadius;

    /// <summary>
    /// 맞힐 대상 분류(지상/공중). null이면 투사체 프리팹의 캐스터 설정을 그대로 쓴다.
    /// 대공포탑처럼 무기가 대상을 정할 때 채운다 — 직격과 폭발 둘 다에 걸린다.
    /// </summary>
    public TargetType? targetTypes;

    /// <summary>
    /// 맞힐 편. null이면 프리팹 설정(보통 전부). 적의 무기는 플레이어·중립만 — 떼로 다니는 드론이 서로 맞히지 않게.
    /// </summary>
    public FactionType? hitFactions;

    /// <summary>유도탄이 쫓을 대상. 유도하지 않는 탄(<see cref="Projectile"/>의 꺾는 각도 0)은 무시한다.</summary>
    public TargetBase homingTarget;

    /// <summary>
    /// 보이기만 하는 탄 — 날고, 맞으면(벽·대상) 멈추고 터지는 연출까지만. 피해·상태이상·블록 깎기는 없다.
    /// 협동에서 판정은 호스트 몫이라 호스트가 아닌 컴퓨터의 탄(내가 쏜 것 포함)이 이렇다(D-5). 혼자면 늘 false.
    /// </summary>
    public bool visualOnly;
}
