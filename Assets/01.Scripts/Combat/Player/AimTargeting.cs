using UnityEngine;

/// <summary>
/// 조준선 근처의 적대 대상 찾기. 타게팅 마크(<see cref="AimGuide"/>, 표시)와 자동 조준(<see cref="PlayerAimController.AutoAim"/>, 판정)이 같은 규칙을 쓴다 —
/// 둘이 따로 고르면 마크가 붙은 적과 자동 조준이 쏘는 적이 갈린다.
/// </summary>
public static class AimTargeting
{
    /// <summary>
    /// <paramref name="direction"/>에서 <paramref name="maxAngle"/>도 안, <paramref name="range"/> 안의 적대 대상 중 조준선에 가장 가까운 하나.
    /// 벽 너머와 중립(폭발통·엄폐물)은 빼고, 플레이어끼리는 넣는다(PVPVE).
    /// </summary>
    public static TargetBase Find(Vector2 origin, Vector2 direction, float range, float maxAngle, Agent self)
    {
        TargetBase best = null;
        float bestAngle = maxAngle;

        var targets = TargetBase.Active;
        for (int i = 0; i < targets.Count; i++)
        {
            TargetBase t = targets[i];
            if (!IsCandidate(t, self)) continue;

            Vector2 to = t.AimPosition - origin;
            float distance = to.magnitude;
            if (distance > range || distance < 0.01f) continue;

            float angle = Vector2.Angle(direction, to);
            if (angle > bestAngle || MapGrid.IsBlocked(origin, t.AimPosition)) continue;

            bestAngle = angle;
            best = t;
        }

        return best;
    }

    /// <summary>이미 고른 대상을 계속 잡고 있어도 되나 — 살아 있고, 거리·각도 안, 벽에 안 가림.</summary>
    public static bool StillValid(TargetBase t, Vector2 origin, Vector2 direction, float range, float maxAngle, Agent self)
    {
        if (!IsCandidate(t, self)) return false;

        Vector2 to = t.AimPosition - origin;
        float distance = to.magnitude;
        return distance <= range && distance >= 0.01f && Vector2.Angle(direction, to) <= maxAngle && !MapGrid.IsBlocked(origin, t.AimPosition);
    }

    private static bool IsCandidate(TargetBase t, Agent self)
    {
        if (t == null || !t.isActiveAndEnabled || !t.IsTargetable || t.Owner == self) return false;
        if (t.Faction == FactionType.Player && t.Owner == null) return false; // 우리 건물은 조준이 끌리지 않는다
        return (t.Faction & (FactionType.Enemy | FactionType.Player)) != 0 && t.Damageable != null;
    }
}
