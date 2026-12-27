using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대형 프로젝트 조회·시작 — 상태는 <see cref="BaseState.Projects"/>. 행성 지도 "게이트" 탭(<see cref="PlanetGateTab"/>)이 부른다.
///
/// | 효과 | 읽는 곳 |
/// |---|---|
/// | 위협 상한 | <see cref="RegionThreat.Of(RegionDataSO, long)"/> — <see cref="ThreatCapBonus"/> |
/// | 지역 밝힘 | <see cref="RegionDataSO.IsOpen"/> — <see cref="IsReachable"/> |
/// </summary>
public static class ProjectService
{
    public const string ResourcesFolder = "Project";
    public const int ForwardGateId = 1;

    private static List<ProjectDataSO> s_all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_all = null;

    public static IReadOnlyList<ProjectDataSO> All
    {
        get
        {
            if (s_all == null)
            {
                s_all = new List<ProjectDataSO>(Resources.LoadAll<ProjectDataSO>(ResourcesFolder));
                s_all.Sort((a, b) => a.Id.CompareTo(b.Id));
            }

            return s_all;
        }
    }

    public static ProjectDataSO Find(int id)
    {
        IReadOnlyList<ProjectDataSO> all = All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].Id == id) return all[i];
        return null;
    }

    public static ProjectState State => BaseState.Current != null ? BaseState.Current.Projects : null;

    /// <summary>끝난 단계를 반영한다. 새로 끝난 것이 있으면 알린다.</summary>
    public static void Settle()
    {
        if (BaseAuthority.IsMirror) return; // 호스트가 정한다
        ProjectState state = State;
        if (state == null) return;

        // 끝나기 전 단계를 적어 두고 비교 — 어떤 단계가 끝났는지 알린다.
        List<int> before = new();
        for (int i = 0; i < state.records.Count; i++) before.Add(state.records[i].stage);
        if (!state.Settle(WorldClock.NowMs)) return;

        for (int i = 0; i < state.records.Count && i < before.Count; i++)
        {
            if (state.records[i].stage == before[i]) continue;
            ProjectDataSO data = Find(state.records[i].projectId);
            if (data != null)
                Toast.Show(Localization.Format("project.done", "{0} — {1} 완료", data.DisplayName, data.StageName(state.records[i].stage - 1)));
        }
    }

    /// <summary>모든 지역의 위협 상한에 더하는 값.</summary>
    public static int ThreatCapBonus
    {
        get
        {
            ProjectState state = State;
            if (state == null) return 0;
            Settle();
            return state.SumEffect(All, ProjectEffectType.ThreatCap);
        }
    }

    /// <summary>게이트로 잠기지 않았거나 밝혔다. 맵 유무는 따로(<see cref="RegionDataSO.IsOpen"/>).</summary>
    public static bool IsReachable(int regionId)
    {
        if (!ProjectState.IsGated(All, regionId)) return true;
        ProjectState state = State;
        if (state == null) return false;
        Settle();
        return state.Reveals(All, regionId);
    }

    public static bool IsRevealed(int regionId)
    {
        ProjectState state = State;
        return state != null && ProjectState.IsGated(All, regionId) && state.Reveals(All, regionId);
    }

    /// <summary>못 짓는 까닭. 지을 수 있으면 null.</summary>
    public static string BlockReason(ProjectDataSO data, CostWallet wallet)
    {
        ProjectState state = State;
        if (data == null || state == null) return Localization.Get("project.none", "프로젝트가 없습니다");
        Settle();

        ProjectRecord r = state.Find(data.Id);
        int stage = r != null ? r.stage : 0;
        if (stage >= data.StageCount) return Localization.Get("project.complete", "모든 단계를 지었습니다");
        if (r != null && r.building) return Localization.Get("project.building", "짓는 중");
        if (wallet == null || !wallet.CanAfford(data.Stages[stage].cost)) return Localization.Get("project.short", "물자가 모자랍니다");
        return null;
    }

    /// <summary>다음 단계 공사를 건다. 실패면 까닭(알리는 것은 부른 쪽 — 게스트 조작이면 호스트가 아니라 게스트 화면에).</summary>
    public static bool Begin(ProjectDataSO data, CostWallet wallet, out string reason)
    {
        reason = BlockReason(data, wallet);
        if (reason != null) return false;

        int stage = State.StageOf(data.Id);
        ProjectStage s = data.Stages[stage];
        reason = Localization.Get("project.short", "물자가 모자랍니다");
        if (!wallet.TryPay(s.cost)) return false;
        reason = null;
        return State.Begin(data.Id, data.StageCount, s.seconds, WorldClock.NowMs);
    }
}
