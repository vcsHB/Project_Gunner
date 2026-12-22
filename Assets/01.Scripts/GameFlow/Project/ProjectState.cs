using System;
using System.Collections.Generic;

/// <summary>대형 프로젝트 하나의 진행 — 끝낸 단계 수 + 짓는 중인 단계의 시각.</summary>
[Serializable]
public sealed class ProjectRecord
{
    public int projectId;

    /// <summary>끝낸 단계 수. 다음에 지을 단계 = 이 값(0부터).</summary>
    public int stage;

    public bool building;
    public long startMs;
    public long endMs;
}

/// <summary>
/// 대형 프로젝트 상태(기지 저장) — <see cref="BaseState.Projects"/>.
/// 끝남은 <b>게으르게</b> 판정한다(<see cref="Settle"/>, <see cref="WorldClock"/> 시각과 비교) — 타이머가 없어 씬·저장을 넘어도 그대로.
/// 시각은 정수 ms. 순수 계산이라 씬 없이 테스트한다.
/// </summary>
[Serializable]
public sealed class ProjectState
{
    public List<ProjectRecord> records = new();

    public ProjectRecord Find(int projectId)
    {
        for (int i = 0; i < records.Count; i++)
            if (records[i].projectId == projectId) return records[i];
        return null;
    }

    private ProjectRecord Ensure(int projectId)
    {
        ProjectRecord r = Find(projectId);
        if (r != null) return r;
        r = new ProjectRecord { projectId = projectId };
        records.Add(r);
        return r;
    }

    public int StageOf(int projectId) => Find(projectId)?.stage ?? 0;

    /// <summary>짓던 단계가 시각을 넘겼으면 끝낸다. 끝낸 단계가 있으면 true.</summary>
    public bool Settle(long nowMs)
    {
        bool any = false;
        for (int i = 0; i < records.Count; i++)
        {
            ProjectRecord r = records[i];
            if (!r.building || nowMs < r.endMs) continue;
            r.building = false;
            r.stage++;
            r.startMs = r.endMs = 0;
            any = true;
        }

        return any;
    }

    /// <summary>다음 단계를 짓기 시작한다(값은 부르는 쪽이 낸다). 이미 짓는 중이거나 다 지었으면 false.</summary>
    public bool Begin(int projectId, int stageCount, int seconds, long nowMs)
    {
        ProjectRecord r = Ensure(projectId);
        if (r.building || r.stage >= stageCount) return false;
        r.building = true;
        r.startMs = nowMs;
        r.endMs = nowMs + Math.Max(1, seconds) * 1000L;
        return true;
    }

    /// <summary>끝낸 단계의 효과를 모은다.</summary>
    public int SumEffect(IReadOnlyList<ProjectDataSO> all, ProjectEffectType type)
    {
        int sum = 0;
        for (int p = 0; p < all.Count; p++)
        {
            ProjectDataSO data = all[p];
            if (data == null) continue;
            int done = StageOf(data.Id);
            for (int s = 0; s < done && s < data.StageCount; s++)
                if (data.Stages[s].effect == type) sum += data.Stages[s].value;
        }

        return sum;
    }

    /// <summary>끝낸 단계 중에 이 지역을 밝히는 것이 있나(RevealRegion·FinalRegion).</summary>
    public bool Reveals(IReadOnlyList<ProjectDataSO> all, int regionId)
    {
        for (int p = 0; p < all.Count; p++)
        {
            ProjectDataSO data = all[p];
            if (data == null) continue;
            int done = StageOf(data.Id);
            for (int s = 0; s < done && s < data.StageCount; s++)
                if (IsReveal(data.Stages[s].effect) && data.Stages[s].value == regionId) return true;
        }

        return false;
    }

    /// <summary>어느 프로젝트가 이 지역을 밝히게 돼 있나 — 그런 지역은 밝히기 전까지 잠긴다.</summary>
    public static bool IsGated(IReadOnlyList<ProjectDataSO> all, int regionId)
    {
        for (int p = 0; p < all.Count; p++)
        {
            ProjectDataSO data = all[p];
            if (data == null) continue;
            for (int s = 0; s < data.StageCount; s++)
                if (IsReveal(data.Stages[s].effect) && data.Stages[s].value == regionId) return true;
        }

        return false;
    }

    public static bool IsReveal(ProjectEffectType type) => type == ProjectEffectType.RevealRegion || type == ProjectEffectType.FinalRegion;
}

public sealed partial class BaseState
{
    public ProjectState Projects { get; private set; } = new();
}
