using System;
using System.Collections.Generic;

// 스냅샷 담기·풀기. 형식은 BaseSnapshot. 개발 스냅샷(치트)과 정식 저장(SaveSystem)이 같이 쓴다.
public sealed partial class BaseState
{
    /// <summary>지금 기지 + <paramref name="profile"/>의 개인 창고·격납고를 담는다. <paramref name="parked"/> = 씬에 세워 둔 기체(아직 격납고에 안 적힌 것).</summary>
    public BaseSnapshot Capture(PlayerProfile profile, List<MechaRecord> parked = null)
    {
        BaseSnapshot s = new()
        {
            savedMs = WorldClock.NowMs,
            seed = Seed,
            nextBuildingId = _nextBuildingId,
            nextOrder = _nextOrder,
            droneOverride = _droneOverride,
            lastSeenMs = LastSeenMs,
            researchPausedMs = Research.PausedMs,
            raid = Raid,
            outpost = Outpost,
            regions = Regions,
            contracts = Contracts,
            projects = Projects,
        };

        s.buildings.AddRange(Buildings);
        s.bossKills.AddRange(BossKills);
        foreach (KeyValuePair<int, int> kv in Nodes) { s.nodeKeys.Add(kv.Key); s.nodeValues.Add(kv.Value); }
        AddSlots(Storage, s.storage);

        foreach (FabricatorState fab in Fabricators.Values)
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

        foreach (WorkshopState shop in Workshops.Values)
        {
            WorkshopSnapshot w = new() { buildingId = shop.BuildingId };
            w.jobs.AddRange(shop.Jobs);
            s.workshops.Add(w);
        }

        foreach (OutputBin bin in Outputs.Values)
        {
            OutputSnapshot o = new() { buildingId = bin.BuildingId };
            o.items.AddRange(bin.Items);
            s.outputs.Add(o);
        }

        foreach (KeyValuePair<int, int> kv in Research.Levels) { s.researchKeys.Add(kv.Key); s.researchValues.Add(kv.Value); }
        s.research.AddRange(Research.Jobs);

        s.miners.AddRange(Miners.Values);
        s.repairs.AddRange(Repairs.Values);
        s.belts.AddRange(BeltLines);
        s.extracts.AddRange(TowerExtracts);
        s.drones.AddRange(Drones);

        if (profile != null)
        {
            AddSlots(profile.Storage, s.personal);
            for (int i = 0; i < profile.Hangar.Count; i++) s.hangar.Add(profile.Hangar[i].ToSnapshot());
            s.supportPicks.AddRange(profile.SupportPicks);
            s.tutorial = profile.Tutorial.ToSnapshot();
        }

        if (parked != null)
            for (int i = 0; i < parked.Count; i++) s.hangar.Add(parked[i].ToSnapshot());

        // 든 개체 — 내구도 + 무기의 모듈·개량.
        HashSet<uint> ids = new();
        void Add(ItemStack stack) { if (stack.instanceId != 0) ids.Add(stack.instanceId); }
        foreach (SlotSnapshot slot in s.storage) Add(slot.stack);
        foreach (SlotSnapshot slot in s.personal) Add(slot.stack);
        foreach (OutputSnapshot o in s.outputs) foreach (ItemStack st in o.items) Add(st);
        foreach (FabricatorSnapshot f in s.fabricators) foreach (FabricationJob j in f.queue) foreach (ItemStack st in j.paid) Add(st);
        foreach (BeltLine line in s.belts) foreach (BeltCargo c in line.cargo) Add(c.stack);
        foreach (WorkshopSnapshot w in s.workshops) foreach (UpgradeJob j in w.jobs) Add(j.weapon);
        foreach (MechaSnapshot m in s.hangar)
        {
            foreach (ItemStack st in m.equipped) Add(st);
            foreach (ItemStack st in m.cargo) Add(st);
            foreach (ItemStack st in m.safe) Add(st);
        }
        foreach (RepairJob r in s.repairs)
        {
            if (r.coreInstanceId != 0) ids.Add(r.coreInstanceId);
            foreach (uint id in r.instanceIds) ids.Add(id);
        }

        foreach (uint id in ids)
            if (ItemInstanceRegistry.TryGet(id, out ItemInstance inst))
                s.instances.Add(InstanceSnapshot.Of(id, inst));

        return s;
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

        s_current?.CancelAllTimers();
        s_pendingPersonal = null;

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

        ItemStack Remap(ItemStack stack)
        {
            // 지워진 아이템(예: Heavy270 탄약, 2026-12-18)은 버린다 — 빈 데이터로 칸을 차지하면 UI가 null을 만난다.
            if (!stack.IsEmpty && ItemDatabaseSO.Instance != null && !ItemDatabaseSO.Instance.TryGet(stack.itemId, out _)) return ItemStack.Empty;
            if (stack.instanceId != 0 && map.TryGetValue(stack.instanceId, out uint id)) stack.instanceId = id;
            return stack;
        }

        uint RemapId(uint id) => id != 0 && map.TryGetValue(id, out uint n) ? n : id;

        BaseState st = new(s.seed)
        {
            _nextBuildingId = s.nextBuildingId,
            _nextOrder = s.nextOrder,
            _droneOverride = s.droneOverride,
            LastSeenMs = Shift(s.lastSeenMs),
            Raid = s.raid ?? new RaidState(),
            Outpost = s.outpost ?? new OutpostState(),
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

        foreach (BuildingRecord r in s.buildings)
        {
            r.jobDepartMs = Shift(r.jobDepartMs);
            r.jobStartMs = Shift(r.jobStartMs);
            r.jobEndMs = Shift(r.jobEndMs);
            r.jobPlannedMs = Shift(r.jobPlannedMs);
            r.brokenMs = Shift(r.brokenMs);
            r.repairPaid ??= new List<ItemStack>();
            st.Buildings.Add(r);
        }

        for (int i = 0; i < s.nodeKeys.Count && i < s.nodeValues.Count; i++) st.Nodes[s.nodeKeys[i]] = s.nodeValues[i];
        foreach (SlotSnapshot slot in s.storage) st.Storage.SetAt(slot.index, Remap(slot.stack));

        foreach (OutputSnapshot o in s.outputs)
        {
            OutputBin bin = st.GetOutput(o.buildingId);
            foreach (ItemStack item in o.items) bin.Items.Add(Remap(item));
        }

        foreach (FabricatorSnapshot f in s.fabricators)
        {
            FabricatorState fab = st.GetFabricator(f.buildingId);
            foreach (FabricationJob j in f.queue)
            {
                j.plannedMs = Shift(j.plannedMs);
                j.startMs = Shift(j.startMs);
                j.endMs = Shift(j.endMs);
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = Remap(j.paid[k]);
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
                j.startMs = Shift(j.startMs);
                j.endMs = Shift(j.endMs);
                j.weapon = Remap(j.weapon);
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = Remap(j.paid[k]);
                shop.Jobs.Add(j);
            }
        }

        for (int i = 0; i < s.researchKeys.Count && i < s.researchValues.Count; i++) st.Research.SetLevel(s.researchKeys[i], s.researchValues[i], notify: false);
        foreach (ResearchJob j in s.research)
        {
            j.startMs = Shift(j.startMs);
            j.endMs = Shift(j.endMs);
            for (int k = 0; k < j.paid.Count; k++) j.paid[k] = Remap(j.paid[k]);
            st.Research.Jobs.Add(j);
        }

        foreach (MinerState m in s.miners) { m.lastMs = Shift(m.lastMs); st.Miners[m.buildingId] = m; }

        foreach (RepairJob r in s.repairs)
        {
            r.startMs = Shift(r.startMs);
            r.endMs = Shift(r.endMs);
            r.coreInstanceId = RemapId(r.coreInstanceId);
            for (int k = 0; k < r.instanceIds.Count; k++) r.instanceIds[k] = RemapId(r.instanceIds[k]);
            for (int k = 0; k < r.paid.Count; k++) r.paid[k] = Remap(r.paid[k]);
            st.Repairs[r.buildingId] = r;
        }

        foreach (BeltLine line in s.belts)
        {
            line.nextPullMs = Shift(line.nextPullMs);
            foreach (BeltCargo c in line.cargo)
            {
                c.departMs = Shift(c.departMs);
                c.arriveMs = Shift(c.arriveMs);
                c.stack = Remap(c.stack);
            }
            st.BeltLines.Add(line);
        }

        foreach (TowerExtractState e in s.extracts) { e.lastMs = Shift(e.lastMs); st.TowerExtracts.Add(e); }

        foreach (DroneState d in s.drones)
        {
            d.freeMs = Shift(d.freeMs);
            d.departMs = Shift(d.departMs);
            d.arriveMs = Shift(d.arriveMs);
            st.Drones.Add(d);
        }

        s_current = st;
        st.ResumeTimers();
        st.Research.NotifyLevels();

        void Personal(PlayerProfile p)
        {
            p.Storage.Clear();
            foreach (SlotSnapshot slot in s.personal) p.Storage.SetAt(slot.index, Remap(slot.stack));

            p.Hangar.Clear();
            foreach (MechaSnapshot m in s.hangar) p.Hangar.Add(MechaRecord.FromSnapshot(m, Remap));
            p.Sortie = null;

            p.SupportPicks.Clear();
            if (s.supportPicks != null)
                for (int i = 0; i < s.supportPicks.Count && p.SupportPicks.Count < SupportService.Slots; i++)
                    if (s.supportPicks[i] != (int)SupportType.None) p.SupportPicks.Add(s.supportPicks[i]);
            p.SupportLoaded.Clear();
            p.Tutorial.Restore(s.tutorial);
        }

        if (profile != null) Personal(profile);
        else s_pendingPersonal = Personal;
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
        s_current?.CancelAllTimers();
        s_current = null;
        s_pendingPersonal = null;
    }

    /// <summary>걸어 둔 타이머(공사·수리·제작)를 전부 거둔다 — 갈아 끼우기 전에.</summary>
    private void CancelAllTimers()
    {
        foreach (TimerHandle h in _timers.Values) WorldClock.Cancel(h);
        _timers.Clear();
        foreach (TimerHandle h in _repairTimers.Values) WorldClock.Cancel(h);
        _repairTimers.Clear();
        foreach (FabricatorState fab in Fabricators.Values) fab.CancelAllTimers();
        foreach (WorkshopState shop in Workshops.Values) shop.CancelAllTimers();
        Research.CancelAllTimers();
    }
}
