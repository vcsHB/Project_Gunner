using System.Text;
using UnityEngine;

/// <summary>기지 치트 — 공사·드론·자원. 전부 정식 경로(<see cref="BaseBuilder"/>·<see cref="BaseState"/>)를 부른다.</summary>
internal static class BaseCheats
{
    private const string Category = "기지";
    private const string ItemCategory = "아이템";

    [CheatInfo(Category)]
    private static string Info()
    {
        BaseState state = BaseState.Current;
        StringBuilder sb = new();

        sb.Append("드론 ").Append(state.WorkingCount).Append(" / ").Append(state.DroneCount)
          .Append("   기다리는 공사 ").Append(state.WaitingCount)
          .Append("   건물 ").Append(state.Buildings.Count);

        foreach (FabricatorState fab in state.Fabricators.Values)
            sb.Append("\n제작소#").Append(fab.BuildingId).Append(" 대기열 ").Append(fab.Queue.Count).Append(" (하는 중 ").Append(fab.WorkingCount).Append('/').Append(fab.Slots).Append(")  출고함 ").Append(fab.Output.Count);

        foreach (RepairJob job in state.Repairs.Values)
            sb.Append($"\n수리#{job.buildingId} 코어 {job.coreInstanceId} 파츠 {job.instanceIds.Count} — {job.Progress * 100f:0}% · {TimeCheats.Format(WorldClock.RemainingSeconds(job.endMs))} 남음");

        foreach (MinerState miner in state.Miners.Values)
        {
            BuildingRecord r = state.Find(miner.buildingId);
            long period = r != null ? miner.PeriodFor(r.level) : 0;
            OutputBin bin = state.FindOutput(miner.buildingId);
            sb.Append($"\n채굴기#{miner.buildingId} 블록 {miner.targets.Count} · ")
              .Append(miner.exhausted ? "멈춤(다 캠)" : period > 0 ? $"{period / 1000.0:0.#}초에 하나" : "짓는 중")
              .Append(" · 출고함 ").Append(bin != null ? bin.Count : 0);
        }

        foreach (BeltLine line in state.BeltLines)
            sb.Append("\n벨트 #").Append(line.sourceId).Append(" → #").Append(line.sinkId).Append(' ').Append(line.tileIds.Count).Append("칸 · 실린 것 ").Append(line.cargo.Count);

        BaseBuilder builder = BaseBuilder.Current;
        foreach (BuildingRecord r in state.Buildings)
        {
            if (!r.HasJob) continue;

            BuildingDataSO data = builder != null ? builder.FindData(r.dataId) : null;
            string name = data != null ? data.DisplayName : $"#{r.dataId}";
            string when = r.IsWorking ? $"{r.Progress * 100f:0}% · {TimeCheats.Format(WorldClock.RemainingSeconds(r.jobEndMs))} 남음" : "기다림";

            sb.Append("\n· ").Append(name).Append(" Lv").Append(r.level).Append(' ').Append(r.job).Append(" — ").Append(when);
        }

        return sb.ToString();
    }

    [Cheat(Category, "공사 전부 끝내기", Order = 0)]
    private static void FinishAll() => BaseState.Current.FinishAll();

    [Cheat(Category, "제작 전부 끝내기", Order = 2, Tooltip = "모든 제작소의 대기열을 지금 끝내 출고함으로")]
    private static void FinishFabrication()
    {
        foreach (FabricatorState fab in BaseState.Current.Fabricators.Values)
            fab.FinishAll();
        foreach (WorkshopState shop in BaseState.Current.Workshops.Values)
            shop.FinishAll();
        BaseState.Current.Research.FinishAll();
    }

    [Cheat(Category, "연구 전부 열기", Order = 6, Tooltip = "모든 노드를 최대 단계로(비용 없이)")]
    private static void UnlockAllResearch()
    {
        ResearchState research = BaseState.Current.Research;
        foreach (TechNodeSO node in TechNodeSO.All) research.SetLevel(node.Id, node.MaxLevel, notify: false);
        research.NotifyLevels();
    }

    [Cheat(Category, "연구 초기화", Order = 7, Tooltip = "연 단계와 진행 중 연구를 전부 지운다(환불 없음)")]
    private static void ResetResearch() => BaseState.Current.Research.Clear();

    [Cheat(Category, "수리 전부 끝내기", Order = 3)]
    private static void FinishRepairs() => BaseState.Current.FinishRepairsNow();

    [Cheat(Category, "센터타워에 넣기", Order = 4, Tooltip = "등록된 재료 전부를 센터타워에 count개씩 — 벨트 대신. 창고가 차면 센터타워 출고함에 쌓인다")]
    private static void DepositToCore(int count = 50)
    {
        BaseState state = BaseState.Current;
        CenterTower found = CenterTower.Current;
        BuildingRecord core = found != null && found.Building != null ? found.Building.Record : null;

        if (core == null) { Debug.LogWarning("[Cheat] 센터타워가 없다(주둔지에서만)."); return; }

        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
            if (item is MaterialDataSO) state.Deposit(core, new ItemStack(item.Id, count));
    }

    [Cheat(Category, "채굴기 거두기", Order = 5, Tooltip = "모든 자동 채굴기를 지금 시각까지 거둔다 — 시간 감기 뒤 씬 밖(필드)에서 확인할 때")]
    private static void SettleMiners()
    {
        BaseState.Current.SettleAllMiners();
        BaseState.Current.SettleBelts();
    }

    [Cheat(Category, "스냅샷 저장", Order = 2, Tooltip = "기지 + 개인 창고·격납고를 슬롯(1~3)에. persistentDataPath/DevSaves")]
    private static void SaveSnapshot(int slot = 1)
    {
        if (!SceneFlow.IsInGarrison) { Debug.LogWarning("[Cheat] 주둔지에서만."); return; }

        BaseState.Current.SettleAllMiners();
        BaseState.Current.SettleBelts();
        PlayerPilot pilot = PlayerPilot.Local;

        // 씬에 서 있는 기체(탄 것 포함)는 떠날 때에야 격납고에 적힌다 — 여기서 같이 담는다.
        System.Collections.Generic.List<MechaRecord> parked = new();
        foreach (Player mecha in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsDead && !mecha.IsRemoteView) parked.Add(MechaRecord.Capture(mecha));

        BaseState.Current.Capture(pilot != null ? pilot.Profile : null, parked).Write(slot);
        Toast.Show($"스냅샷 {slot} 저장");
        Debug.Log($"[Cheat] 스냅샷 저장: {BaseSnapshot.PathOf(slot)}");
    }

    [Cheat(Category, "스냅샷 불러오기", Order = 3, Tooltip = "저장한 순간 그대로 이어진다(그 사이 시간은 흐르지 않은 것). 주둔지를 다시 연다")]
    private static void LoadSnapshot(int slot = 1)
    {
        if (!SceneFlow.IsInGarrison) { Debug.LogWarning("[Cheat] 주둔지에서만."); return; }

        BaseSnapshot snapshot = BaseSnapshot.Read(slot);
        if (snapshot == null) { Toast.Warn($"스냅샷 {slot} 없음"); return; }

        PlayerPilot pilot = PlayerPilot.Local;
        SceneFlow.ReloadGarrison(() => BaseState.Restore(snapshot, pilot != null ? pilot.Profile : null));
    }

    [Cheat(Category, "드론 수", Order = 1, Tooltip = "덮어쓴다. -1 = 센터타워 레벨대로")]
    private static void SetDrones(int count = -1) => BaseState.Current.SetDroneCount(count);

    [Cheat(Category, "기체 앞에 짓기 계획", Order = 10, Tooltip = "카탈로그 순번의 건물을 기체 앞 빈 자리에 계획한다. free면 비용 없이")]
    private static void PlanNearMecha(int catalogIndex = 0, bool free = true)
    {
        BaseBuilder builder = BaseBuilder.Current;
        Player mecha = PlayerPilot.LocalMecha;
        if (builder == null || builder.Grid == null || mecha == null) { Debug.LogWarning("[Cheat] 기지 씬·기체가 필요하다."); return; }
        if (catalogIndex < 0 || catalogIndex >= builder.Catalog.Count) { Debug.LogWarning("[Cheat] 카탈로그 순번이 없다."); return; }

        BuildingDataSO data = builder.Catalog[catalogIndex];
        Vector2 origin = (Vector2)mecha.transform.position + (Vector2)mecha.transform.up * (data.Size + 1.5f);

        // 앞에서부터 둘레로 넓혀 가며 빈 자리를 찾는다.
        for (int ring = 0; ring < 12; ring++)
        for (int dx = -ring; dx <= ring; dx++)
        for (int dy = -ring; dy <= ring; dy++)
        {
            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;

            Vector2Int cell = builder.Grid.FootprintAt(origin, data.Size) + new Vector2Int(dx, dy);
            if (!builder.CanPlace(data, cell, out _)) continue;

            CostWallet payer = free ? CostWallet.Single(FreePayer(data)) : StorageRoute.LocalWallet;

            BuildingRecord record = builder.PlanBuild(data, cell, payer, out string reason);
            if (record == null) Debug.LogWarning($"[Cheat] 계획 실패: {reason}");
            return;
        }

        Debug.LogWarning("[Cheat] 빈 자리를 못 찾았다.");
    }

    [Cheat(Category, "지역 확보(디버그)", Order = 20, Tooltip = "필드 — 이 지역에 터를 만들고 기지를 켠다. 드론 집으로 기체 옆에 센터타워를 세운다(점령 C-3 전 시험용)")]
    private static void CaptureRegion()
    {
        FieldSiteHost host = FieldSiteHost.Current;
        Player mecha = PlayerPilot.LocalMecha;
        if (host == null || mecha == null) { Debug.LogWarning("[Cheat] 필드 씬·기체가 필요하다."); return; }
        if (!host.Enable()) { Debug.LogWarning("[Cheat] 확보할 지역이 없다(대체 맵·비춤)."); return; }

        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null || BaseState.Current.FindTower() != null) return;

        BuildingDataSO tower = builder.FindData(CenterTowerDataId);
        Vector2 at = (Vector2)mecha.transform.position + (Vector2)mecha.transform.up * 4f;
        string reason = "센터타워 데이터 없음";
        if (tower == null || !builder.AddBuilt(tower, at, 1, out reason)) Debug.LogWarning($"[Cheat] 센터타워를 못 세웠다: {reason}");
        else Toast.Show($"지역 확보 — {FieldMap.Current.Region.DisplayName}");
    }

    private const int CenterTowerDataId = 5; // Building_CenterTower

    [Cheat(Category, "공사 없는 건물 전부 업그레이드 계획", Order = 11)]
    private static void PlanUpgradeAll(bool free = true)
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        foreach (BuildingRecord r in BaseState.Current.Buildings.ToArray())
        {
            BuildingDataSO data = builder.FindData(r.dataId);
            BuildingDataSO.Level next = data != null ? data.GetLevel(r.level + 1) : null;
            CostWallet payer = free ? CostWallet.Single(FreePayer(next)) : StorageRoute.LocalWallet;
            builder.PlanUpgrade(r, payer, out _);
        }
    }

    [Cheat(Category, "전부 헐기 계획", Order = 12)]
    private static void PlanDemolishAll()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        foreach (BuildingRecord r in BaseState.Current.Buildings.ToArray())
            builder.PlanDemolish(r, out _);
    }

    [Cheat(Category, "기다리는 계획 전부 취소", Order = 13)]
    private static void CancelWaiting()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        foreach (BuildingRecord r in BaseState.Current.Buildings.ToArray())
            if (r.IsWaiting) builder.CancelPlan(r, StorageRoute.LocalWallet);
    }

    [Cheat(ItemCategory, "기지 창고에 모든 재료", Order = 0, Tooltip = "등록된 재료(MaterialDataSO) 전부를 기지 창고(공용)에 count개씩")]
    private static void GiveMaterials(int count = 50)
    {
        Inventory storage = BaseState.Current.Storage;
        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
            if (item is MaterialDataSO) storage.Add(item.Id, count);
    }

    [Cheat(ItemCategory, "개인 창고에 모든 특수 부품", Order = 1, Tooltip = "특수 부품(SalvageDataSO) 9종 전부를 내 개인 창고에 count개씩")]
    private static void GiveSalvage(int count = 10)
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) { Debug.LogWarning("[Cheat] 조종권이 없습니다."); return; }

        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
            if (item is SalvageDataSO) pilot.Profile.Storage.Add(item.Id, count);
    }

    // 비용 없이 — 비용만큼 든 임시 창고를 건넨다. 정식 경로(확인·지불)를 그대로 탄다.
    private static Inventory FreePayer(BuildingDataSO data) => FreePayer(data != null ? data.GetLevel(1) : null);

    private static Inventory FreePayer(BuildingDataSO.Level level)
    {
        Inventory temp = new(32);
        if (level == null) return temp;

        foreach (ItemAmount c in level.cost)
            if (c.IsValid) temp.Add(c.item.Id, c.count);

        return temp;
    }
}
