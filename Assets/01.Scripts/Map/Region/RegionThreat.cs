using UnityEngine;

/// <summary>
/// 지역 위협 등급(1~5) — <b>저장하지 않는다.</b> (기지 시드, 지역 Id, 시간 구간)으로 늘 같은 값이 나온다 — 껐다 켜도, 협동에서 누가 봐도 같다.
/// 구간 = <see cref="PeriodMs"/>(실시간 60분, <see cref="WorldClock"/>). 정해진 주기 이벤트 구조의 첫 항목.
/// 출격할 때의 값으로 그 판이 굳는다(<see cref="FieldMap.Threat"/>) — 판 도중 바뀌지 않는다.
///
/// | 등급 | 적 수 | 체급(체력·피해) | 무기 개량 | 특수 부품 등급 |
/// |---|---|---|---|---|
/// | 1 | ×1 | - | - | 그대로 |
/// | 2 | ×1.5(올림) | +25% · +10% | 1단계 | +1 |
/// | 3 | ×2 | +50% · +20% | 2단계 | +2 |
/// | 4 | ×2.5 | +75% · +30% | 3단계 | +3(최대 3) |
/// | 5 | ×3 | +100% · +40% | 4단계 | +3 |
///
/// 상한 = 지역 <see cref="RegionDataSO.MaxThreat"/>(1~3) + 전진 게이트(<see cref="ProjectService.ThreatCapBonus"/>).
/// </summary>
public static class RegionThreat
{
    public const int Min = 1;
    public const int Max = 5;

    /// <summary>지역 SO가 고를 수 있는 상한 — 4·5는 전진 게이트로만 열린다.</summary>
    public const int RegionMax = 3;
    public const long PeriodMs = 60L * 60 * 1000;

    public static long PeriodOf(long nowMs) => nowMs / PeriodMs;

    /// <summary>다음에 바뀌는 시각.</summary>
    public static long NextChangeMs(long nowMs) => (PeriodOf(nowMs) + 1) * PeriodMs;

    public static int Of(RegionDataSO region, long nowMs) => region == null ? Min : Of(BaseState.Current.Seed, region.Id, PeriodOf(nowMs), region.MaxThreat + ProjectService.ThreatCapBonus);

    /// <summary>
    /// 상한 3 이하 = 45 · 40 · 15(%)를 상한에서 자른다. 상한 4 = 45 · 40 · 15 · 10, 5 = 여기에 · 6 (가중치 합으로 나눈다).
    /// 정수 해시 — <c>Random</c>을 쓰지 않는다.
    /// </summary>
    public static int Of(int seed, int regionId, long period, int maxThreat = RegionMax)
    {
        uint h = Mix((uint)seed ^ Mix((uint)regionId * 0x9E3779B9u ^ Mix((uint)period ^ (uint)(period >> 32))));
        int cap = Mathf.Clamp(maxThreat, Min, Max);
        int total = cap >= 5 ? 116 : cap == 4 ? 110 : 100;
        int roll = (int)(h % (uint)total);
        int threat = roll < 45 ? 1 : roll < 85 ? 2 : roll < 100 ? 3 : roll < 110 ? 4 : 5;
        return Mathf.Clamp(threat, Min, cap);
    }

    private static uint Mix(uint h)
    {
        h ^= h >> 16;
        h *= 0x7feb352du;
        h ^= h >> 15;
        h *= 0x846ca68bu;
        h ^= h >> 16;
        return h;
    }

    #region 등급이 바꾸는 것

    /// <summary>자리 하나의 적 수. 1 = 그대로, 2 = ×1.5 올림, 3 = ×2.</summary>
    public static int EnemyCount(int baseCount, int threat) => baseCount + (baseCount * (Clamp(threat) - 1) + 1) / 2;

    /// <summary>체력 비율 보너스(Percent modifier).</summary>
    public static float HealthBonus(int threat) => 0.25f * (Clamp(threat) - 1);

    public static float DamageBonus(int threat) => 0.1f * (Clamp(threat) - 1);

    /// <summary>위협 1 소대(대장·호위)의 피해 Percent — <see cref="EnemyManager"/>가 소대에만 건다. 호위도 하나 덜(<see cref="SquadDataSO.EscortsAt"/>).</summary>
    public const float FirstThreatSquadDamage = -0.25f;

    /// <summary>적 무기 하나에 거는 개량 단계 수.</summary>
    public static int UpgradeLevels(int threat) => Clamp(threat) - 1;

    /// <summary>부위 잔해의 특수 부품 등급.</summary>
    public static int SalvageTier(int baseTier, int threat) => Mathf.Clamp(baseTier + Clamp(threat) - 1, 1, 3);

    private static int Clamp(int threat) => Mathf.Clamp(threat, Min, Max);

    #endregion
}
