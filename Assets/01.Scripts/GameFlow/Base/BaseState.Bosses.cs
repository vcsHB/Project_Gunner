using System.Collections.Generic;

// 보스 처치 기록 — 한 번이라도 잡은 보스의 유닛 Id. 기지 공용(협동이면 누가 잡든 같이). 저장 = BaseSnapshot.bossKills.
public sealed partial class BaseState
{
    /// <summary>한 번 이상 잡은 보스 유닛 Id(<see cref="UnitDataSO"/>). 순서 = 처음 잡은 순.</summary>
    public List<uint> BossKills { get; private set; } = new();

    public bool HasKilledBoss(uint unitId) => BossKills.Contains(unitId);

    /// <summary>처치를 적는다. 처음이면 true(전용 보상 확정).</summary>
    public bool RecordBossKill(uint unitId)
    {
        if (unitId == 0 || BossKills.Contains(unitId)) return false;

        BossKills.Add(unitId);
        return true;
    }
}
