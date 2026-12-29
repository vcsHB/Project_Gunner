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

    // 게스트: 답을 기다리는 명령(seq → 부를 것). 세션이 끊기면 버린다(ForgetPending) — 답 없음 = 실패로 본다.
    private static readonly System.Collections.Generic.Dictionary<int, System.Action<bool>> s_pending = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_seq = 0;
        s_lastWarn = null;
        s_lastWarnAt = 0f;
        s_pending.Clear();
    }

    /// <summary>
    /// 결과가 정해진 뒤에 할 일이 있는 명령. 혼자·호스트는 바로 <paramref name="done"/>(성공 여부), 게스트는 호스트 답이 올 때.
    /// 보내지 못했으면 false(done은 안 부름).
    /// </summary>
    public static bool Run(BaseCommand cmd, System.Action<bool> done, out string reason)
    {
        if (!IsRemote)
        {
            bool ok = Run(cmd, out reason);
            done?.Invoke(ok);
            return ok;
        }

        if (!Run(cmd, out reason)) return false;
        if (done != null) s_pending[cmd.seq] = done;
        return true;
    }

    /// <summary>세션이 끝났다 — 기다리던 답은 오지 않는다(<see cref="NetBaseTransport"/>).</summary>
    public static void ForgetPending() => s_pending.Clear();

    /// <summary>게스트면 결과를 아직 모른다 — 성공이라 해도 "보냈다"는 뜻.</summary>
    public static bool IsRemote => BaseAuthority.IsMirror;

    private static PlayerProfile LocalProfile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    /// <summary>건다. 게스트는 보냈으면 true. 실패면 false와 까닭(알리는 것은 부른 쪽).</summary>
    public static bool Run(BaseCommand cmd, out string reason)
    {
        reason = null;
        if (cmd == null || cmd.type == BaseCommandType.None) return false;
        cmd.site = BaseState.Current.ActiveSiteId;

        if (IsRemote)
        {
            cmd.seq = ++s_seq;
            if (NetBaseTransport.SendCommand(cmd)) return true;
            reason = Localization.Get("ui.net.notConnected", "호스트와 연결이 끊겼습니다");
            return false;
        }

        bool ok = Execute(cmd, LocalProfile, out reason);
        // 혼자일 때 주둔지 밖(씬 없음)은 예전처럼 조용히 — 까닭은 게스트에게만 의미가 있다.
        if (!ok && reason == NotInGarrison) reason = null;
        return ok;
    }

    /// <summary>
    /// 게스트가 자기 쪽에서 기지 창고(거울)에 넣은 것 — 적재함 내리기·남은 것 넣기·돌려받기. 거울은 다음 스냅샷이 덮으니 호스트로 옮긴다.
    /// 혼자·호스트면 아무것도 안 한다. <see cref="StorageRoute.Store"/>·<see cref="CostWallet"/>가 부른다.
    /// </summary>
    public static void MirrorStored(Inventory into, uint itemId, int count)
    {
        if (count <= 0 || !IsMirrorStorage(into)) return;
        BaseCommand cmd = new() { type = BaseCommandType.Deposit, data = (int)itemId, arg = count };
        // 호스트가 거절하면(그 터에 없음·가득) 비춘 창고에 넣은 것을 빼서 적재함으로 돌려받는다 — 아니면 물건이 사라진다.
        bool answered = false;
        if (!Run(cmd, ok => { answered = true; if (!ok) ReturnDeposit(into, itemId, count); }, out _) && !answered) ReturnDeposit(into, itemId, count);
    }

    private static void ReturnDeposit(Inventory from, uint itemId, int count)
    {
        from.Remove(itemId, count); // 다음 스냅샷이 덮지만 그 사이 두 번 보이지 않게
        Player mecha = PlayerPilot.LocalMecha;
        InventoryController controller = mecha != null ? mecha.GetCompo<InventoryController>() : null;
        int left = controller != null && controller.Inventory != null ? controller.Inventory.Add(itemId, count) : count;
        if (left <= 0) return;
        ItemDataSO data = ItemDatabaseSO.Instance != null ? ItemDatabaseSO.Instance.Get(itemId) : null;
        Debug.LogWarning($"[BaseCommands] 거절된 입고 {left}개를 돌려받을 적재함 자리가 없다 — 잃음");
        Toast.Warn(Localization.Format("ui.net.depositLost", "호스트 창고에 넣지 못하고 적재함도 가득해 {0} {1}개를 잃었습니다", data != null ? data.DisplayName : $"#{itemId}", left));
    }

    /// <summary>게스트가 자기 쪽에서 기지 창고(거울)에서 뺀 것 — 즉시 수리·모듈·지원 비용. 호스트 창고에서도 뺀다.</summary>
    public static void MirrorSpent(Inventory from, uint itemId, int count)
    {
        if (count <= 0 || !IsMirrorStorage(from)) return;
        Run(new BaseCommand { type = BaseCommandType.Pay, data = (int)itemId, arg = count, quiet = true }, out _);
    }

    private static bool IsMirrorStorage(Inventory inv)
        => IsRemote && inv != null && BaseState.Current != null && inv == BaseState.Current.Storage;

    // 작업·계획을 건 사람만 취소한다(RepairBay.Cancel과 같은 규칙). 0 = 기지 것, 건 사람이 자리에 없으면 누구나(혼자 이어 한 저장 등).
    // 게스트 창고 옮기기(Deposit·Pay)는 보낸 쪽 터 창고로 — 호스트가 다른 터에 있어도 꺼진 터 창고는 있다. 그 터가 없으면(잃었다) 거절.
    private static bool SiteWallet(BaseCommand cmd, PlayerProfile who, ref CostWallet wallet, out string reason)
    {
        reason = null;
        BaseState state = BaseState.Current;
        if (cmd.site == state.ActiveSiteId) return true;
        SiteState site = state.FindSite(cmd.site);
        if (site == null) { reason = NotInSite; return false; }
        wallet = new CostWallet(site.Storage, who?.Storage, who != null ? who.Id : 0);
        return true;
    }

    private static bool CanTouch(int ownerId, PlayerProfile who)
        => ownerId == 0 || (who != null && who.Id == ownerId) || PlayerDirectory.Find(ownerId) == null;

    private static string NotOwner => Localization.Get("ui.base.notOwner", "건 사람만 취소할 수 있습니다");

    /// <summary>호스트 답을 받았다(게스트).</summary>
    public static void HandleReply(BaseCommandReply reply)
    {
        if (reply == null) return;
        if (s_pending.TryGetValue(reply.seq, out System.Action<bool> done))
        {
            s_pending.Remove(reply.seq);
            done?.Invoke(reply.ok);
        }

        if (reply.ok || reply.quiet || string.IsNullOrEmpty(reply.reason)) return;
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
    private static string NotInSite => Localization.Get("ui.net.hostAwaySite", "호스트가 그 기지에 없습니다");
    private static string StorageFull => Localization.Get("ui.storage.full", "창고가 가득 찼습니다");

    /// <summary>호스트: 게스트가 보낸 터 번호를 믿어도 되나 — 호스트가 켠 터이거나 그 게스트가 실제로 선 곳(<see cref="NetWorldTransport.GuestRegionOf"/>).</summary>
    public static bool IsSiteAllowed(BaseCommand cmd, ulong sender)
    {
        if (cmd.site == BaseState.Current.ActiveSiteId) return true;
        return cmd.site == NetWorldTransport.GuestRegionOf(sender);
    }

    // 호스트가 켜지 않은 터 창고로 게스트 입고 — 넘치면 그 터 타워 출고함, 타워가 없으면 되돌리고 거절.
    private static bool DepositToSite(int siteId, uint itemId, int count, out string reason)
    {
        reason = null;
        SiteState site = BaseState.Current.FindSite(siteId);
        if (site == null) { reason = NotInSite; return false; }

        int left = site.Storage.Add(itemId, count);
        if (left <= 0) return true;

        BuildingRecord tower = null;
        for (int i = 0; i < site.Buildings.Count && tower == null; i++)
            if (site.Buildings[i].drones > 0) tower = site.Buildings[i];
        if (tower == null)
        {
            site.Storage.Remove(itemId, count - left);
            reason = StorageFull;
            return false;
        }

        if (!site.Outputs.TryGetValue(tower.id, out OutputBin bin))
        {
            bin = new OutputBin(tower.id, () => { }); // 꺼진 터 — 보는 창이 없다. 켤 때 그대로 읽힌다
            site.Outputs[tower.id] = bin;
        }
        bin.Add(new ItemStack(itemId, left));
        return true;
    }

    /// <summary>실행한다(혼자·호스트). <paramref name="who"/> = 비용을 내고 물건을 받는 사람.</summary>
    public static bool Execute(BaseCommand cmd, PlayerProfile who, out string reason)
    {
        reason = null;
        BaseState state = BaseState.Current;
        CostWallet wallet = StorageRoute.WalletOf(who);
        bool sameSite = cmd.site == state.ActiveSiteId; // 보낸 쪽과 호스트가 같은 터(C-8). 혼자·호스트 자신은 늘 같다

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
                if (!sameSite) { reason = NotInSite; return false; } // 비용이 켜진 터 창고에서 나간다
                return ProjectService.Begin(p, wallet, out reason);
            }
            case BaseCommandType.OutputTake:
            {
                if (!sameSite) { reason = NotInSite; return false; }
                OutputBin bin = state.FindOutput(cmd.building);
                if (bin == null) { reason = Unavailable; return false; }
                BuildingRecord binOwner = state.Find(cmd.building);
                if (binOwner != null && !CanTouch(binOwner.ownerId, who)) { reason = Localization.Get("ui.base.notYours", "다른 사람의 출고함입니다"); return false; }
                if (bin.IsEmpty) return true; // 빈 함 받기는 예전처럼 아무 일 없음
                if (bin.TakeInto(who, cmd.index)) return true;
                reason = Localization.Get("ui.storage.full", "창고가 가득 찼습니다");
                return false;
            }
            case BaseCommandType.Deposit:
            {
                // 게스트 쪽에서 이미 일어난 일을 옮기는 것 — 기지 물자만, 넘치면 그 터 센터타워 출고함.
                // 둘 곳이 없으면 넣은 것을 되돌리고 거절 — 게스트가 적재함으로 돌려받는다(MirrorStored).
                uint itemId = (uint)cmd.data;
                if (cmd.arg <= 0 || !StorageRoute.IsBaseStock(itemId)) { reason = Unavailable; return false; }
                if (!sameSite) return DepositToSite(cmd.site, itemId, cmd.arg, out reason);
                ItemStack lost = wallet.Refund(itemId, cmd.arg);
                if (lost.IsEmpty) return true;
                wallet.Shared.Remove(itemId, cmd.arg - lost.count);
                reason = StorageFull;
                return false;
            }
            case BaseCommandType.Pay:
            {
                uint itemId = (uint)cmd.data;
                if (cmd.arg <= 0 || !StorageRoute.IsBaseStock(itemId)) { reason = Unavailable; return false; }
                if (!SiteWallet(cmd, who, ref wallet, out reason)) return false;
                int shortfall = wallet.Shared.Remove(itemId, cmd.arg);
                if (shortfall > 0) Debug.LogWarning($"[BaseCommands] 게스트 지출 {shortfall}개가 호스트 창고에 없었다(스냅샷 사이에 먼저 쓰였다).");
                return true;
            }
            case BaseCommandType.ContractComplete:
            {
                // 게스트가 자기 판에서 끝냈다 — 상태·평판만. 보상은 성공 답을 받은 게스트가 스스로(기지 물자는 Deposit, 개인 것은 프로필).
                // 호스트가 확인할 수 있는 것 = 지금 받은 의뢰인가. 진행은 게스트 판에만 있어 믿는다(협동 전제). 둘이 같이 끝내면 먼저 온 쪽만.
                ContractDataSO c = ContractDatabaseSO.Find(cmd.data);
                if (c == null || state.Contracts == null || !state.Contracts.IsActive(c.Id))
                {
                    reason = Localization.Get("contract.alreadyClosed", "이미 끝났거나 받지 않은 의뢰라 보상을 받지 못했습니다");
                    return false;
                }
                ContractService.CompleteState(c);
                return true;
            }
            case BaseCommandType.WorkPause:
            {
                if (!sameSite) { reason = NotInSite; return false; } // 켜진 터의 공사만 멈춘다
                state.SetWorkPaused(cmd.arg != 0);
                return true;
            }
        }

        // 나머지는 건물이 서 있는 씬이 있어야 한다 — 보낸 쪽과 같은 터의.
        if (!sameSite) { reason = cmd.site == SiteState.GarrisonId ? NotInGarrison : NotInSite; return false; }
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
                if (record != null && !CanTouch(record.ownerId, who)) { reason = NotOwner; return false; }
                return Fail(builder.CancelPlan(record, wallet), ref reason);
            case BaseCommandType.Remove:
                if (record == null) { reason = Unavailable; return false; }
                if (record.level == 0 && !CanTouch(record.ownerId, who)) { reason = NotOwner; return false; }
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
                if (!CanTouch(job.ownerId, who)) { reason = NotOwner; return false; }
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
                if (job != null && !CanTouch(job.ownerId, who)) { reason = NotOwner; return false; }
                return Fail(job != null && fab.Cancel(job, wallet), ref reason);
            }
            case BaseCommandType.WorkshopStart:
            {
                Workshop shop = building.GetComponent<Workshop>();
                UpgradeSO upgrade = UpgradeSO.Find(cmd.data);
                if (shop == null || upgrade == null || who == null) { reason = Unavailable; return false; }
                // 칸 번호만 믿지 않는다 — 보낸 뒤 개인 창고가 바뀌었으면 다른 장비를 개량하게 된다.
                if (cmd.job != 0 && (cmd.index < 0 || cmd.index >= who.Storage.Capacity || who.Storage[cmd.index].itemId != (uint)cmd.job)) { reason = Unavailable; return false; }
                return shop.StartUpgrade(who.Storage, cmd.index, upgrade, wallet, out reason);
            }
            case BaseCommandType.WorkshopCancel:
            {
                Workshop shop = building.GetComponent<Workshop>();
                WorkshopState ws = shop != null ? shop.State : null;
                UpgradeJob job = ws != null && cmd.index >= 0 && cmd.index < ws.Jobs.Count ? ws.Jobs[cmd.index] : null;
                if (job == null || job.upgradeId != cmd.data) { reason = Unavailable; return false; }
                if (!CanTouch(job.ownerId, who)) { reason = NotOwner; return false; }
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
