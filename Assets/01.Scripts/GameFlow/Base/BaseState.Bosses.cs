using System.Collections.Generic;

// 보스 처치 기록 — 한 번이라도 잡고 살아 돌아온 보스의 유닛 Id. 기지 공용(협동이면 누가 잡든 같이). 저장 = BaseSnapshot.bossKills.
// 판 안의 처치는 대기(PendingBossKills, 저장 안 함) → 탈출해 돌아오면 확정(EndRunBossKills(true)), 부서지면 버림(결정 J).
public sealed partial class BaseState
{
    /// <summary>한 번 이상 잡고 돌아온 보스 유닛 Id(<see cref="UnitDataSO"/>). 순서 = 처음 확정된 순.</summary>
    public List<uint> BossKills { get; private set; } = new();

    /// <summary>이번 판에 잡은 보스(아직 확정 전). 저장하지 않는다 — 출격 중 끄면 잃는다.</summary>
    public List<uint> PendingBossKills { get; } = new();

    /// <summary>이번 판에 잡은 보스 전부(처음 아니어도) — 결과 화면 줄. 저장 안 함, <see cref="EndRunBossKills"/>가 비운다.</summary>
    public List<BossKillEntry> RunBossKillLog { get; } = new();

    public bool HasKilledBoss(uint unitId) => BossKills.Contains(unitId);

    /// <summary>지금 잡으면 "처음"인가 — 확정 기록에도, 이번 판 대기에도 없다.</summary>
    public bool IsFirstBossKill(uint unitId) => unitId != 0 && !BossKills.Contains(unitId) && !PendingBossKills.Contains(unitId);

    /// <summary>판 안의 처치를 대기에 적는다. 처음이면 true(전용 보상 확정). 기록은 <see cref="EndRunBossKills"/>에서.</summary>
    public bool MarkBossKill(uint unitId, string displayName = null)
    {
        bool first = IsFirstBossKill(unitId);
        RunBossKillLog.Add(new BossKillEntry(displayName, first));
        if (!first) return false;

        PendingBossKills.Add(unitId);
        return true;
    }

    /// <summary>판 끝 — 탈출했으면 대기를 확정 기록으로, 아니면 버린다. 판 시작에도 false로 비운다.</summary>
    public void EndRunBossKills(bool extracted)
    {
        if (extracted)
            for (int i = 0; i < PendingBossKills.Count; i++) RecordBossKill(PendingBossKills[i]);

        PendingBossKills.Clear();
        RunBossKillLog.Clear();
    }

    /// <summary>확정 기록에 바로 적는다(불러오기·치트). 처음이면 true.</summary>
    public bool RecordBossKill(uint unitId)
    {
        if (unitId == 0 || BossKills.Contains(unitId)) return false;

        BossKills.Add(unitId);
        return true;
    }
}

/// <summary>판 안의 보스 처치 한 줄 — 이름(표시)과 그때 처음이었나.</summary>
public sealed class BossKillEntry
{
    public readonly string name;
    public readonly bool first;

    public BossKillEntry(string name, bool first)
    {
        this.name = name;
        this.first = first;
    }
}
