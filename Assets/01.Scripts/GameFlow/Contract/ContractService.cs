using System;
using System.Collections.Generic;

/// <summary>끝낸 의뢰 한 건 — 결과 화면용.</summary>
public sealed class ContractOutcome
{
    public ContractDataSO contract;
    public int giverDelta;
    public int rivalDelta;
}

/// <summary>
/// 의뢰의 바깥 일 — 지금 시각·기지 시드·열린 지역을 모아 <see cref="ContractState"/>에 넘기고, 끝낼 때 보상을 넣고 로그를 남긴다.
/// 보상은 맞는 창고로(<see cref="StorageRoute.Store"/>) — 주인은 로컬 조종권(협동이면 주둔지 주인 기준으로 바꿀 자리).
/// </summary>
public static class ContractService
{
    private static readonly List<ContractOutcome> s_runLog = new();
    private static readonly List<int> s_open = new();

    /// <summary>이번 판에 끝낸 의뢰. 판 시작에 비우고(<see cref="BeginRun"/>), 결과가 가져간다(<see cref="TakeRunLog"/>).</summary>
    public static IReadOnlyList<ContractOutcome> RunLog => s_runLog;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_runLog.Clear();

    public static ContractState State => BaseState.Current?.Contracts;
    public static IReadOnlyList<ContractDataSO> All => ContractDatabaseSO.Instance != null ? ContractDatabaseSO.Instance.Contracts : System.Array.Empty<ContractDataSO>();
    public static long Period => RegionThreat.PeriodOf(WorldClock.NowMs);
    private static int Seed => BaseState.Current != null ? BaseState.Current.Seed : 0;

    public static IReadOnlyList<int> OpenRegions()
    {
        s_open.Clear();
        RegionDatabaseSO db = RegionDatabaseSO.Instance;
        if (db == null) return s_open;
        for (int i = 0; i < db.Regions.Count; i++)
            if (db.Regions[i] != null && db.Regions[i].IsOpen) s_open.Add(db.Regions[i].Id);
        return s_open;
    }

    public static void Sync() => State?.Sync(All, Period, OpenRegions());

    public static void Offers(List<ContractDataSO> into)
    {
        if (State == null) { into.Clear(); return; }
        Sync();
        State.Offers(All, Period, Seed, into);
    }

    /// <summary>받으면 갈 지역 — 아직 안 받은 것은 이번 주기 굴림으로.</summary>
    public static int RegionOf(ContractDataSO c)
    {
        ActiveContract a = State?.Find(c.Id);
        return a != null ? a.regionId : ContractState.ResolveRegion(c, Seed, Period, OpenRegions());
    }

    public static string AcceptBlockReason(ContractDataSO c) => State == null ? "" : State.AcceptBlockReason(All, c);

    public static bool Accept(ContractDataSO c) => State != null && State.Accept(All, c, RegionOf(c));

    /// <summary>안내가 주는 의뢰 — 받았거나 끝냈으면 그대로. 칸이 다 찼으면 못 받는다(거절 사유는 안 띄움).</summary>
    public static bool AcceptById(int id)
    {
        ContractDataSO c = ContractDatabaseSO.Find(id);
        if (State == null || c == null || State.IsActive(id) || State.IsCompleted(id)) return false;
        if (!Accept(c)) return false;
        Toast.Show(Localization.Format("contract.accepted", "의뢰 받음 — {0}", c.DisplayName));
        return true;
    }

    public static bool Abandon(ContractDataSO c) => State != null && State.Abandon(c);

    public static void BeginRun()
    {
        s_runLog.Clear();
        Sync();
        if (State == null) return;
        for (int i = 0; i < State.active.Count; i++)
        {
            State.active[i].progress = 0;
            State.active[i].met = false;
        }
    }

    /// <summary>판 끝 — 탈출했으면 목표를 채워 둔 의뢰(탈출 필요)를 끝내고, 아니면 채운 것을 무른다.</summary>
    public static void EndRun(bool extracted)
    {
        if (State == null) return;
        for (int i = State.active.Count - 1; i >= 0; i--)
        {
            if (i >= State.active.Count) continue; // 분기 닫힘으로 줄었다
            ActiveContract a = State.active[i];
            ContractDataSO c = ContractDatabaseSO.Find(a.contractId);

            // 잡일 탐사는 판마다 0부터 — 판 밖(주둔지 의뢰 탭)에 지난 판 %가 남지 않게.
            if (!(a.met && extracted) && c != null && c.Kind == ContractKindType.Misc && c.Objective == ContractObjectiveType.Explore) a.progress = 0;
            if (!a.met) continue;

            if (extracted && c != null) Complete(c);
            else a.met = false;
        }
    }

    public static List<ContractOutcome> TakeRunLog()
    {
        List<ContractOutcome> taken = new(s_runLog);
        s_runLog.Clear();
        return taken;
    }

    /// <summary>호스트: 게스트가 끝낸 의뢰(<see cref="BaseCommandType.ContractComplete"/>) — 상태·평판만. 보상·로그·토스트 없음.</summary>
    public static void CompleteState(ContractDataSO c)
    {
        if (State == null || c == null) return;
        State.Complete(All, c);
    }

    /// <summary>
    /// 끝낸다 — 상태·평판 + 보상 지급 + 로그 + 토스트.
    /// 게스트: 호스트에 완료를 보내고(<see cref="BaseCommandType.ContractComplete"/>), 보상은 성공 답이 온 뒤에. 거절이면 사유 토스트(답이 띄움)뿐.
    /// 로그(결과 화면)는 바로 — 비춘 의뢰 상태는 다음 스냅샷이 맞춘다.
    /// </summary>
    public static void Complete(ContractDataSO c)
    {
        if (State == null || c == null) return;

        (int giver, int rival) = State.Complete(All, c);
        s_runLog.Add(new ContractOutcome { contract = c, giverDelta = giver, rivalDelta = rival });

        if (BaseAuthority.IsMirror)
        {
            bool sent = BaseCommands.Run(BaseCommands.Global(BaseCommandType.ContractComplete, c.Id), ok => { if (ok) PayRewards(c); }, out string reason);
            if (!sent && !string.IsNullOrEmpty(reason)) Toast.Warn(reason);
            return;
        }

        PayRewards(c);
    }

    private static void PayRewards(ContractDataSO c)
    {
        PlayerProfile owner = PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;
        for (int i = 0; i < c.Rewards.Count; i++)
        {
            ItemAmount reward = c.Rewards[i];
            if (!reward.IsValid) continue;
            ItemStack left = StorageRoute.Store(ItemInstanceRegistry.CreateStack(reward.item, reward.count), owner);
            if (!left.IsEmpty) Toast.Warn(Localization.Format("contract.reward.full", "창고가 가득 차 보상 {0}을(를) 받지 못했습니다", reward.item.DisplayName));
        }

        Toast.Show(Localization.Format("contract.done", "의뢰 완료 — {0}", c.DisplayName));
    }

    #region 표시

    public static string KindName(ContractKindType kind) => kind switch
    {
        ContractKindType.Main => Localization.Get("contract.kind.main", "메인"),
        ContractKindType.Branch => Localization.Get("contract.kind.branch", "세력"),
        _ => Localization.Get("contract.kind.misc", "잡무"),
    };

    /// <summary>목표 한 줄. <paramref name="active"/>가 있으면 진행을 붙인다.</summary>
    public static string ObjectiveText(ContractDataSO c, ActiveContract active = null, bool extractSuffix = true)
    {
        RegionDataSO region = RegionDatabaseSO.Find(active != null ? active.regionId : RegionOf(c));
        string where = region != null ? region.DisplayName : Localization.Get("contract.anywhere", "아무 지역");
        int amount = c.Amount;
        int points = c.Points.Count;
        int count = amount > 0 ? amount : points; // 거점·통신 지점 목표 수. 0이면 맵 표시 전부(수는 필드에서 안다)

        string goal = c.Objective switch
        {
            ContractObjectiveType.Explore => Localization.Format("contract.obj.explore", "{0} 탐사 {1}%", where, amount / 10),
            ContractObjectiveType.KillRatio => Localization.Format("contract.obj.kill", "{0} 적 {1}% 처치", where, amount / 10),
            ContractObjectiveType.DestroyStrongholds => count > 0
                ? Localization.Format("contract.obj.stronghold.n", "{0} 적 거점 {1}곳 파괴", where, count)
                : Localization.Format("contract.obj.stronghold", "{0} 적 거점 전부 파괴", where),
            ContractObjectiveType.Interact => count > 0
                ? Localization.Format("contract.obj.interact.n", "{0} 통신 지점 {1}곳 연결", where, count)
                : Localization.Format("contract.obj.interact", "{0} 통신 지점 연결", where),
            ContractObjectiveType.Salvage => Localization.Format("contract.obj.salvage", "{0} 상자·잔해 {1}개 뒤지기", where, Math.Max(1, amount)),
            ContractObjectiveType.Capture => Localization.Format("contract.obj.capture", "{0} 확보 — 거점 전부 파괴, 핵심 설치, {1}초 방어", where, (int)CaptureQuest.DefendSeconds),
            _ => where,
        };

        if (c.RequiresExtraction && extractSuffix) goal += Localization.Get("contract.obj.extract", " 후 탈출");
        if (active == null) return goal;

        string progress = c.Objective switch
        {
            ContractObjectiveType.Explore or ContractObjectiveType.KillRatio => $"{active.progress / 10}%",
            ContractObjectiveType.Capture => $"{active.progress}/{(int)CaptureQuest.DefendSeconds}s",
            _ => count > 0 ? $"{active.progress}/{count}" : active.progress.ToString(),
        };
        return active.met ? $"{goal} ({Localization.Get("contract.met", "탈출 대기")})" : $"{goal} — {progress}";
    }

    #endregion
}
