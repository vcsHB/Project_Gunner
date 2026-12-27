using UnityEngine;

/// <summary>
/// 기지 조작의 한 입구 — UI·입력은 여기로만 건다(<see cref="BaseCommand"/>).
/// 혼자·호스트 = 바로 실행. 게스트(<see cref="BaseAuthority.IsMirror"/>) = 호스트로 보내고, 결과는 다음 스냅샷이 보여 준다(실패면 답이 토스트).
/// 호스트는 보낸 게스트의 프로필(<see cref="ProfileService.FindRemote"/>)로 실행한다 — 지갑 = 기지 창고 + 그 사람 개인 창고.
/// </summary>
public static class BaseCommands
{
    private const float RepeatWarnSeconds = 1f;

    private static int s_seq;
    private static string s_lastWarn;
    private static float s_lastWarnAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_seq = 0;
        s_lastWarn = null;
        s_lastWarnAt = 0f;
    }

    /// <summary>게스트면 결과를 아직 모른다 — 성공이라 해도 "보냈다"는 뜻.</summary>
    public static bool IsRemote => BaseAuthority.IsMirror;

    private static PlayerProfile LocalProfile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    /// <summary>건다. 게스트는 보냈으면 true. 실패면 false와 까닭(알리는 것은 부른 쪽).</summary>
    public static bool Run(BaseCommand cmd, out string reason)
    {
        reason = null;
        if (cmd == null || cmd.type == BaseCommandType.None) return false;

        if (IsRemote)
        {
            cmd.seq = ++s_seq;
            if (NetBaseTransport.SendCommand(cmd)) return true;
            reason = Localization.Get("ui.net.notConnected", "호스트와 연결이 끊겼습니다");
            return false;
        }

        return Execute(cmd, LocalProfile, out reason);
    }

    /// <summary>호스트 답을 받았다(게스트).</summary>
    public static void HandleReply(BaseCommandReply reply)
    {
        if (reply == null || reply.ok || reply.quiet || string.IsNullOrEmpty(reply.reason)) return;
        Warn(reply.reason);
    }

    // 끌어 깔기처럼 연달아 같은 까닭이 오면 한 번만.
    private static void Warn(string reason)
    {
        float now = Time.unscaledTime;
        if (reason == s_lastWarn && now - s_lastWarnAt < RepeatWarnSeconds) return;
        s_lastWarn = reason;
        s_lastWarnAt = now;
        Toast.Warn(reason);
    }

    #region 만들기

    public static BaseCommand Build(BuildingDataSO data, Vector2Int cell, int dir) => new() { type = BaseCommandType.Build, data = data != null ? data.Id : 0, x = cell.x, y = cell.y, arg = dir };
    public static BaseCommand On(BaseCommandType type, BuildingRecord record) => new() { type = type, building = record != null ? record.id : 0 };
    public static BaseCommand Rotate(BuildingRecord record, int dir) => new() { type = BaseCommandType.Rotate, building = record != null ? record.id : 0, arg = dir & 3 };
    public static BaseCommand RotateAt(Vector2Int cell, int dir) => new() { type = BaseCommandType.Rotate, x = cell.x, y = cell.y, arg = dir & 3, quiet = true };
    public static BaseCommand At(BaseCommandType type, Component facility, int data = 0, int index = -1, long job = 0) => new() { type = type, building = BuildingIdOf(facility), data = data, index = index, job = job };
    public static BaseCommand Take(int buildingId, int index = -1) => new() { type = BaseCommandType.OutputTake, building = buildingId, index = index };
    public static BaseCommand Take(Component facility, int index = -1) => Take(BuildingIdOf(facility), index);
    public static BaseCommand Global(BaseCommandType type, int data) => new() { type = type, data = data };

    private static int BuildingIdOf(Component c)
    {
        Building b = c != null ? c.GetComponent<Building>() : null;
        return b != null && b.Record != null ? b.Record.id : 0;
    }

    #endregion

    #region 실행

    private static string Unavailable => Localization.Get("ui.base.commandUnavailable", "지금은 할 수 없습니다");
    private static string NotInGarrison => Localization.Get("ui.net.hostAway", "호스트가 주둔지에 없습니다");

    /// <summary>실행한다(혼자·호스트). <paramref name="who"/> = 비용을 내고 물건을 받는 사람.</summary>
    public static bool Execute(BaseCommand cmd, PlayerProfile who, out string reason)
    {
        reason = null;
        BaseState state = BaseState.Current;
        CostWallet wallet = StorageRoute.WalletOf(who);

        switch (cmd.type)
        {
            case BaseCommandType.ContractAccept:
            {
                ContractDataSO c = ContractDatabaseSO.Find(cmd.data);
                if (c == null) { reason = Unavailable; return false; }
                reason = ContractService.AcceptBlockReason(c);
                if (!string.IsNullOrEmpty(reason)) return false;
                reason = null;
                return Fail(ContractService.Accept(c), ref reason);
            }
            case BaseCommandType.ContractAbandon:
            {
                ContractDataSO c = ContractDatabaseSO.Find(cmd.data);
                return Fail(c != null && ContractService.Abandon(c), ref reason);
            }
            case BaseCommandType.ProjectBegin:
            {
                ProjectDataSO p = ProjectService.Find(cmd.data);
                if (p == null) { reason = Unavailable; return false; }
                return ProjectService.Begin(p, wallet, out reason);
            }
            case BaseCommandType.OutputTake:
            {
                OutputBin bin = state.FindOutput(cmd.building);
                if (bin == null || bin.IsEmpty) { reason = Unavailable; return false; }
                if (bin.TakeInto(who, cmd.index)) return true;
                reason = Localization.Get("ui.storage.full", "창고가 가득 찼습니다");
                return false;
            }
        }

        // 나머지는 건물이 서 있는 씬이 있어야 한다.
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) { reason = NotInGarrison; return false; }
        BuildingRecord record = cmd.building != 0 ? state.Find(cmd.building) : null;

        switch (cmd.type)
        {
            case BaseCommandType.Build:
            {
                BuildingDataSO data = builder.FindData(cmd.data);
                if (data == null) { reason = Unavailable; return false; }
                return builder.PlanBuild(data, cmd.Cell, wallet, out reason, cmd.arg) != null;
            }
            case BaseCommandType.Upgrade:
                return builder.PlanUpgrade(record, wallet, out reason) || Default(ref reason);
            case BaseCommandType.Demolish:
                return builder.PlanDemolish(record, out reason) || Default(ref reason);
            case BaseCommandType.CancelPlan:
                return Fail(builder.CancelPlan(record, wallet), ref reason);
            case BaseCommandType.Remove:
                if (record == null) { reason = Unavailable; return false; }
                if (record.level == 0) return Fail(builder.CancelPlan(record, wallet), ref reason);
                return builder.PlanDemolish(record, out reason) || Default(ref reason);
            case BaseCommandType.Rotate:
            {
                BuildingRecord target = record ?? (cmd.building == 0 ? builder.RecordAt(cmd.Cell) : null);
                if (builder.SetDirection(target, cmd.arg)) return true;
                reason = Localization.Get("ui.base.notRotatable", "돌릴 수 없는 건물입니다");
                return false;
            }
        }

        Building building = builder.FindSpawned(cmd.building);
        if (building == null) { reason = Unavailable; return false; }

        switch (cmd.type)
        {
            case BaseCommandType.ResearchStart:
            {
                ResearchLab lab = building.GetComponent<ResearchLab>();
                TechNodeSO node = TechNodeSO.Find(cmd.data);
                if (lab == null || node == null) { reason = Unavailable; return false; }
                return lab.StartResearch(node, wallet, out reason);
            }
            case BaseCommandType.ResearchCancel:
            {
                ResearchLab lab = building.GetComponent<ResearchLab>();
                ResearchState research = ResearchLab.State;
                ResearchJob job = cmd.index >= 0 && cmd.index < research.Jobs.Count ? research.Jobs[cmd.index] : null;
                if (lab == null || job == null || job.nodeId != cmd.data) { reason = Unavailable; return false; }
                return Fail(lab.Cancel(job, wallet), ref reason);
            }
            case BaseCommandType.FabEnqueue:
            case BaseCommandType.FabRepeat:
            {
                Fabricator fab = building.GetComponent<Fabricator>();
                RecipeSO recipe = fab != null ? fab.FindRecipe(cmd.data) : null;
                if (recipe == null) { reason = Unavailable; return false; }
                if (cmd.type == BaseCommandType.FabEnqueue) return fab.Enqueue(recipe, wallet, out reason);
                fab.ToggleRepeat(recipe, wallet);
                return true;
            }
            case BaseCommandType.FabCancel:
            {
                Fabricator fab = building.GetComponent<Fabricator>();
                FabricationJob job = fab != null && fab.State != null ? fab.State.Queue.Find(j => j.order == cmd.job) : null;
                return Fail(job != null && fab.Cancel(job, wallet), ref reason);
            }
            case BaseCommandType.WorkshopStart:
            {
                Workshop shop = building.GetComponent<Workshop>();
                UpgradeSO upgrade = UpgradeSO.Find(cmd.data);
                if (shop == null || upgrade == null || who == null) { reason = Unavailable; return false; }
                return shop.StartUpgrade(who.Storage, cmd.index, upgrade, wallet, out reason);
            }
            case BaseCommandType.WorkshopCancel:
            {
                Workshop shop = building.GetComponent<Workshop>();
                WorkshopState ws = shop != null ? shop.State : null;
                UpgradeJob job = ws != null && cmd.index >= 0 && cmd.index < ws.Jobs.Count ? ws.Jobs[cmd.index] : null;
                if (job == null || job.upgradeId != cmd.data) { reason = Unavailable; return false; }
                return Fail(shop.Cancel(job, wallet), ref reason);
            }
        }

        reason = Unavailable;
        return false;
    }

    // 까닭 없이 실패를 돌려주는 API — 기본 까닭을 붙인다.
    private static bool Fail(bool ok, ref string reason)
    {
        if (!ok && reason == null) reason = Unavailable;
        return ok;
    }

    private static bool Default(ref string reason)
    {
        reason ??= Unavailable;
        return false;
    }

    #endregion
}
