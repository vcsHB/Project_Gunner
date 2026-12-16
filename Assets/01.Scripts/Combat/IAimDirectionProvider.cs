using UnityEngine;

/// <summary>
/// "이 유닛이 어디를 겨누고 있는가". 무기가 탄을 어느 쪽으로 보낼지 물어보는 창구다.
///
/// 무기가 <see cref="PlayerAimController"/>를 직접 찾으면 <b>적은 무기를 쓸 수 없다.</b>
/// 플레이어는 커서로, 적은 AI가 고른 대상으로 정하지만 무기 입장에서는 같은 질문이다.
///
/// 회전(표현)과는 다르다. 기체가 아직 다 돌지 않았어도 탄은 겨눈 곳으로 나간다 —
/// 표현이 판정을 끌고 가면 "보이는 곳과 맞는 곳이 다른" 문제를 연출로 덮게 된다.
/// </summary>
public interface IAimDirectionProvider
{
    /// <summary>겨누는 방향(정규화). 논리 공간이다 — 리소스 방향 보정이 들어가지 않은 값.</summary>
    Vector2 AimDirection { get; }
}

/// <summary>
/// 겨누는 <b>점</b>까지 아는 쪽(플레이어). 팔마다 총구 → 조준점으로 쏘고(<see cref="PlayerRangedWeapon.FireDirection"/>) 팔을 그쪽으로 돌린다(<see cref="MechaArmAim"/>).
/// 조준점이 몸에서 <see cref="AimPointRule.MinDistance"/> 안이면 점을 쓰지 않고 방향(<see cref="IAimDirectionProvider.AimDirection"/>)만 쓴다 — 가까우면 좌우 팔이 안쪽으로 꺾여 엇갈린다.
/// </summary>
public interface IAimPointProvider
{
    /// <summary>조준점(월드, 반동 포함).</summary>
    Vector2 AimPosition { get; }

    /// <summary>조준선의 시작점(몸).</summary>
    Vector2 Origin { get; }
}

public static class AimPointRule
{
    public const float MinDistance = 2f;

    /// <summary>조준점을 쓸 만큼 몸에서 떨어져 있나.</summary>
    public static bool UsesPoint(IAimPointProvider p) => p != null && (p.AimPosition - p.Origin).sqrMagnitude > MinDistance * MinDistance;
}

/// <summary>
/// 지금 노리는 <b>대상</b>. 방향(<see cref="IAimDirectionProvider"/>)만으로 모자란 무기 — 유도탄이 쫓을 대상을 실어 보낸다.
/// 적은 AI가 고른 대상, 플레이어는 아직 없다(락온이 생기면 그쪽).
/// </summary>
public interface IAimTargetProvider
{
    /// <summary>노리는 대상. 없으면 null.</summary>
    TargetBase AimTarget { get; }
}
