using System;
using System.Collections.Generic;

// 스냅샷 담기·풀기. 형식은 BaseSnapshot. 개발 스냅샷(치트)과 정식 저장(SaveSystem)이 같이 쓴다.
public sealed partial class BaseState
{
    /// <summary>지금 기지 + <paramref name="profile"/>의 개인 창고·격납고를 담는다. <paramref name="parked"/> = 씬에 세워 둔 기체(아직 격납고에 안 적힌 것).</summary>
    public BaseSnapshot Capture(PlayerProfile profile, List<MechaRecord> parked = null) => Capture(profile, parked, garrisonOnly: false);

    /// <param name="garrisonOnly">비춤용(<see cref="CaptureSyncJson"/>) — 주둔지 + 지금 켠 확보 지역 터 하나만.</param>
    private BaseSnapshot Capture(PlayerProfile profile, List<MechaRecord> parked, bool garrisonOnly)
    {
        BaseSnapshot s = new()
        {
            savedMs = WorldClock.NowMs,
            seed = Seed,
            nextBuildingId = _nextBuildingId,
            nextOrder = _nextOrder,
            lastSeenMs = LastSeenMs,
            researchPausedMs = Research.PausedMs,
            regions = Regions,
            contracts = Contracts,
            projects = Projects,
            activeSite = ActiveSite.Pending ? SiteState.GarrisonId : ActiveSiteId,
        };

        // 주둔지 = 평평한 필드(옛 저장과 같은 자리), 확보 지역 = sites[](regionId 순 — 비춤이 글자로 비교한다).
        s.SetFlat(CaptureSite(Garrison));
        List<int> keys = new(_sites.Keys);
        keys.Sort();
        foreach (int key in keys)
            if (key != SiteState.GarrisonId && !_sites[key].Pending && (!garrisonOnly || _sites[key] == ActiveSite)) s.sites.Add(CaptureSite(_sites[key])); // 퀘스트 중인 터는 아직 기지가 아니다

        s.bossKills.AddRange(BossKills);

        foreach (KeyValuePair<int, int> kv in Research.Levels) { s.researchKeys.Add(kv.Key); s.researchValues.Add(kv.Value); }
        s.research.AddRange(Research.Jobs);

        // 든 개체 — 내구도 + 무기의 모듈·개량. 기지 칸 것 먼저, 개인 것은 프로필 한 벌로(같은 레지스트리라 번호가 안 겹친다).
        HashSet<uint> ids = new();
        s.CollectBaseIds(ids);
        foreach (uint id in ids)
            if (ItemInstanceRegistry.TryGet(id, out ItemInstance inst))
                s.instances.Add(InstanceSnapshot.Of(id, inst));

        if (profile != null || parked != null)
            AppendProfile(s, ProfileSnapshot.Capture(profile, parked));

        return s;
    }

    private static SiteSnapshot CaptureSite(SiteState site)
    {
        SiteSnapshot s = new()
        {
            regionId = site.RegionId,
            droneOverride = site.DroneOverride,
            workPausedMs = site.WorkPausedMs,
            raid = site.Raid,
            outpost = site.Outpost,
        };

        s.buildings.AddRange(site.Buildings);
        foreach (KeyValuePair<int, int> kv in site.Nodes) { s.nodeKeys.Add(kv.Key); s.nodeValues.Add(kv.Value); }
        AddSlots(site.Storage, s.storage);

        foreach (FabricatorState fab in site.Fabricators.Values)
        {
            FabricatorSnapshot f = new()
            {
                buildingId = fab.BuildingId,
                nextOrder = fab.NextOrder,
                repeatRecipeId = fab.RepeatRecipeId,
                repeatOwnerId = fab.RepeatOwnerId,
                repeatStalled = fab.RepeatStalled,
            };
            f.queue.AddRange(fab.Queue);
            s.fabricators.Add(f);
        }

        foreach (WorkshopState shop in site.Workshops.Values)
        {
            WorkshopSnapshot w = new() { buildingId = shop.BuildingId };
            w.jobs.AddRange(shop.Jobs);
            s.workshops.Add(w);
        }

        foreach (OutputBin bin in site.Outputs.Values)
        {
            OutputSnapshot o = new() { buildingId = bin.BuildingId };
            o.items.AddRange(bin.Items);
            s.outputs.Add(o);
        }

        s.miners.AddRange(site.Miners.Values);
        s.repairs.AddRange(site.Repairs.Values);
        s.belts.AddRange(site.BeltLines);
        s.extracts.AddRange(site.TowerExtracts);
        s.drones.AddRange(site.Drones);
        s.blocks.AddRange(site.Blocks);
        return s;
    }

    // 같은 레지스트리에서 담은 프로필을 붙인다 — 기지와 같이 가리키는 개체(수리 중인 기체 파츠)는 한 번만.
    private static void AppendProfile(BaseSnapshot s, ProfileSnapshot p)
    {
        s.personal = p.personal;
        s.hangar = p.hangar;
        s.supportPicks = p.supportPicks;
        s.tutorial = p.tutorial;

        HashSet<uint> have = new();
        foreach (InstanceSnapshot inst in s.instances) have.Add(inst.id);
        foreach (InstanceSnapshot inst in p.instances)
            if (have.Add(inst.id)) s.instances.Add(inst);
    }

    private static void AddSlots(Inventory inventory, List<SlotSnapshot> into)
    {
        for (int i = 0; i < inventory.Capacity; i++)
            if (!inventory[i].IsEmpty) into.Add(new SlotSnapshot { index = i, stack = inventory[i] });
    }

    /// <summary>
    /// 스냅샷으로 기지를 갈아 끼운다(+ <paramref name="profile"/>의 개인 창고·격납고).
    /// <paramref name="shiftTime"/> = 개발 스냅샷 — 시각을 (지금 − 저장 시각)만큼 민다(저장한 순간 그대로). 정식 저장(<see cref="SaveSystem"/>)은 밀지 않는다 — 꺼진 동안이 흐른 것.
    /// <paramref name="profile"/>이 null이면(켤 때 — 조종권이 아직 없다) 개인 것은 들고 있다가 <see cref="ApplyPendingPersonal"/>에서 넣는다.
    /// 이전 기지의 타이머는 거둔다. 씬은 부르는 쪽이 다시 연다(<see cref="SceneFlow.ReloadGarrison"/>).
    /// </summary>
    public static void Restore(BaseSnapshot s, PlayerProfile profile, bool shiftTime = true)
    {
        if (s == null) return;

        s_current?.Dispose();
        s_pendingPersonal = null;

        BaseState st = Rebuild(s, shiftTime, out Func<ItemStack, ItemStack> remap);

        s_current = st;
        st.ResumeTimers();
        st.Research.NotifyLevels();

        // 개인 것 — 기지와 같은 번호표로. 개체는 Rebuild에서 이미 다 만들었다.
        ProfileSnapshot personal = s.TakeProfile();
        void Personal(PlayerProfile p) => personal.ApplyTo(p, remap);

        if (profile != null) Personal(profile);
        else s_pendingPersonal = Personal;
    }

    /// <summary>
    /// 스냅샷으로 새 기지를 세운다 — 싱글턴·타이머는 건드리지 않는다(<see cref="Restore"/>가 건다, 테스트가 왕복에 쓴다).
    /// <paramref name="remap"/> = 개체 번호를 새 번호로(개인 것을 풀 때 같은 표).
    /// </summary>
    public static BaseState Rebuild(BaseSnapshot s, bool shiftTime, out Func<ItemStack, ItemStack> remap)
    {
        long delta = shiftTime ? WorldClock.NowMs - s.savedMs : 0L;
        long Shift(long t) => t > 0 ? t + delta : t;

        // 개체 — 새 번호로 다시 만든다.
        Dictionary<uint, uint> map = new();
        foreach (InstanceSnapshot inst in s.instances)
        {
            if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(inst.itemId, out ItemDataSO data)) continue;
            ItemInstance created = ItemInstanceRegistry.Create(data);
            if (created == null) continue;
            inst.ApplyTo(created);
            map[inst.id] = created.InstanceId;
        }

        // 지워진 아이템(예: Heavy270 탄약)은 버린다 — ProfileSnapshot.DropMissing.
        ItemStack Remap(ItemStack stack) => ProfileSnapshot.DropMissing(stack, map);

        uint RemapId(uint id) => id != 0 && map.TryGetValue(id, out uint n) ? n : id;

        BaseState st = new(s.seed)
        {
            _nextBuildingId = s.nextBuildingId,
            _nextOrder = s.nextOrder,
            LastSeenMs = Shift(s.lastSeenMs),
            Regions = s.regions ?? new RegionState(),
            Contracts = s.contracts ?? new ContractState(),
            Projects = s.projects ?? new ProjectState(),
        };
        st.Research.PausedMs = Shift(s.researchPausedMs);
        foreach (ProjectRecord pr in st.Projects.records)
        {
            pr.startMs = Shift(pr.startMs);
            pr.endMs = Shift(pr.endMs);
        }

        if (s.bossKills != null)
            for (int i = 0; i < s.bossKills.Count; i++) st.RecordBossKill(s.bossKills[i]);

        // 폐허 상자 — 지워진 아이템은 버린다.
        st.Regions.ruins ??= new List<RuinsRecord>();
        foreach (RuinsRecord ruins in st.Regions.ruins)
        {
            if (ruins == null) continue;
            ruins.pieces ??= new List<RuinPiece>();
            ruins.crate ??= new List<ItemStack>();
            for (int i = ruins.crate.Count - 1; i >= 0; i--)
            {
                ruins.crate[i] = Remap(ruins.crate[i]);
                if (ruins.crate[i].IsEmpty) ruins.crate.RemoveAt(i);
            }
        }

        // 터마다 — 그 터를 켜 둔 채 푼다(GetOutput 같은 것이 켜진 터를 본다). 타이머는 아직 없다.
        HashSet<int> seenSites = new();
        foreach (SiteSnapshot site in s.AllSites())
            if (site != null && seenSites.Add(site.regionId)) // 같은 regionId가 또 오면 앞의 것만
                RestoreSite(st, site, Shift, Remap, RemapId);

        for (int i = 0; i < s.researchKeys.Count && i < s.researchValues.Count; i++) st.Research.SetLevel(s.researchKeys[i], s.researchValues[i], notify: false);
        foreach (ResearchJob j in s.research)
        {
            j.startMs = Shift(j.startMs);
            j.endMs = Shift(j.endMs);
            for (int k = 0; k < j.paid.Count; k++) j.paid[k] = Remap(j.paid[k]);
            st.Research.Jobs.Add(j);
        }

        // activeSite는 기록일 뿐 — 늘 주둔지로 연다. 확보 지역은 필드에서 FieldSiteHost가 다시 켠다.
        st.ActiveSite = st.Garrison;
        remap = Remap;
        return st;
    }

    private static void RestoreSite(BaseState st, SiteSnapshot s, Func<long, long> shift, Func<ItemStack, ItemStack> remap, Func<uint, uint> remapId)
    {
        SiteState site = st.AddSite(s.regionId);
        st.ActiveSite = site;

        site.DroneOverride = s.droneOverride;
        site.WorkPausedMs = shift(s.workPausedMs);
        site.Raid = s.raid ?? new RaidState();
        site.Outpost = s.outpost ?? new OutpostState();

        foreach (BuildingRecord r in s.buildings)
        {
            r.jobDepartMs = shift(r.jobDepartMs);
            r.jobStartMs = shift(r.jobStartMs);
            r.jobEndMs = shift(r.jobEndMs);
            r.jobPlannedMs = shift(r.jobPlannedMs);
            r.brokenMs = shift(r.brokenMs);
            r.repairPaid ??= new List<ItemStack>();
            site.Buildings.Add(r);
        }

        for (int i = 0; i < s.nodeKeys.Count && i < s.nodeValues.Count; i++) site.Nodes[s.nodeKeys[i]] = s.nodeValues[i];
        foreach (SlotSnapshot slot in s.storage) site.Storage.SetAt(slot.index, remap(slot.stack));

        foreach (OutputSnapshot o in s.outputs)
        {
            OutputBin bin = st.GetOutput(o.buildingId);
            foreach (ItemStack item in o.items) bin.Items.Add(remap(item));
        }

        foreach (FabricatorSnapshot f in s.fabricators)
        {
            FabricatorState fab = st.GetFabricator(f.buildingId);
            foreach (FabricationJob j in f.queue)
            {
                j.plannedMs = shift(j.plannedMs);
                j.startMs = shift(j.startMs);
                j.endMs = shift(j.endMs);
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = remap(j.paid[k]);
                fab.Queue.Add(j);
            }

            fab.NextOrder = f.nextOrder;
            fab.RestoreRepeat(f.repeatRecipeId, f.repeatOwnerId, f.repeatStalled);
        }

        foreach (WorkshopSnapshot w in s.workshops)
        {
            WorkshopState shop = st.GetWorkshop(w.buildingId);
            foreach (UpgradeJob j in w.jobs)
            {
                j.startMs = shift(j.startMs);
                j.endMs = shift(j.endMs);
                j.weapon = remap(j.weapon);
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = remap(j.paid[k]);
                shop.Jobs.Add(j);
            }
        }

        foreach (MinerState m in s.miners) { m.lastMs = shift(m.lastMs); site.Miners[m.buildingId] = m; }

        foreach (RepairJob r in s.repairs)
        {
            r.startMs = shift(r.startMs);
            r.endMs = shift(r.endMs);
            r.coreInstanceId = remapId(r.coreInstanceId);
            for (int k = 0; k < r.instanceIds.Count; k++) r.instanceIds[k] = remapId(r.instanceIds[k]);
            for (int k = 0; k < r.paid.Count; k++) r.paid[k] = remap(r.paid[k]);
            site.Repairs[r.buildingId] = r;
        }

        foreach (BeltLine line in s.belts)
        {
            line.nextPullMs = shift(line.nextPullMs);
            foreach (BeltCargo c in line.cargo)
            {
                c.departMs = shift(c.departMs);
                c.arriveMs = shift(c.arriveMs);
                c.stack = remap(c.stack);
            }
            site.BeltLines.Add(line);
        }

        foreach (TowerExtractState e in s.extracts) { e.lastMs = shift(e.lastMs); site.TowerExtracts.Add(e); }

        foreach (DroneState d in s.drones)
        {
            d.freeMs = shift(d.freeMs);
            d.departMs = shift(d.departMs);
            d.arriveMs = shift(d.arriveMs);
            site.Drones.Add(d);
        }

        if (s.blocks != null) site.Blocks.AddRange(s.blocks);
    }

    // 켤 때 읽은 개인 것(창고·격납고) — 조종권이 생길 때 넣는다. 멀티에서는 플레이어 번호별로 나뉜다.
    private static Action<PlayerProfile> s_pendingPersonal;

    /// <summary>켤 때 읽어 둔 개인 창고·격납고를 넣는다. 로컬 조종권이 처음 생길 때(<see cref="PlayerPilot"/>) 한 번.</summary>
    public static void ApplyPendingPersonal(PlayerProfile profile)
    {
        if (s_pendingPersonal == null || profile == null) return;

        Action<PlayerProfile> apply = s_pendingPersonal;
        s_pendingPersonal = null;
        apply(profile);
    }

    /// <summary>새 게임 — 기지를 비운다(새 시드). 타이머를 거둔다. 개인 것·아이템 개체는 부르는 쪽(<see cref="SaveSystem.NewGame"/>).</summary>
    public static void ResetForNewGame()
    {
        s_current?.Dispose();
        s_current = null;
        s_pendingPersonal = null;
        ClearMirror();
        BaseAuthority.EndMirror(); // 비춘 기지를 버리면 비춤도 끝 — 세션 밖에서 남으면 혼자 하기가 계산을 안 돌린다
    }

    /// <summary>버리는 기지 — 타이머를 거두고 시계 구독을 푼다(갈아 끼우기 전에, 테스트가 세운 것도).</summary>
    public void Dispose()
    {
        CancelAllTimers();
        WorldClock.OnSuspendingEvent -= HandleSuspending;
    }

    /// <summary>걸어 둔 타이머(공사·수리·제작)를 전부 거둔다 — 갈아 끼우기 전에.</summary>
    private void CancelAllTimers()
    {
        CancelSiteTimers();
        Research.CancelAllTimers();
    }
}
