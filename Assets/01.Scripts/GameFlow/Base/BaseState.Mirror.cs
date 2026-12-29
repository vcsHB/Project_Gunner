using System.Collections.Generic;
using UnityEngine;

// 협동 — 호스트 기지를 게스트가 비춰 보기. 형식은 저장과 같은 BaseSnapshot(개인 것 없이).
// 호스트: CaptureSyncJson → 게스트: BeginMirror(처음, 씬 다시 열기) → ApplyMirror(그 뒤, 제자리 — 창·뷰가 든 객체를 바꾸지 않는다).
// 바뀐 것은 부분별 호스트 JSON(s_mirrorParts)으로 가린다 — 같으면 손대지 않고 이벤트도 안 쏜다.
public sealed partial class BaseState
{
    // 호스트 개체 번호 → 이 레지스트리 번호, 그리고 마지막에 입힌 그 개체의 JSON(바뀌면 다시 만든다 — InstanceSnapshot.ApplyTo는 모듈을 덧붙여서 두 번 못 입힌다).
    private static readonly Dictionary<uint, uint> s_mirrorIds = new();
    private static readonly Dictionary<uint, string> s_mirrorInstanceJson = new();
    private static readonly Dictionary<string, string> s_mirrorParts = new();
    private static int s_mirrorSite; // 터 부분(건물·창고…)을 마지막에 입힌 터 — 바뀌면 그 부분 글자 비교를 버린다

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMirrorStatics() => ClearMirrorMaps(release: false);

    /// <summary>비춘 개체 번호표를 버리고 그 개체를 레지스트리에서 놓는다 — 새 판·자기 기지 다시 읽기·시험.</summary>
    public static void ClearMirror() => ClearMirrorMaps(release: true);

    private static void ClearMirrorMaps(bool release)
    {
        if (release)
            foreach (uint local in s_mirrorIds.Values) ItemInstanceRegistry.Release(local);
        s_mirrorIds.Clear();
        s_mirrorInstanceJson.Clear();
        s_mirrorParts.Clear();
        s_mirrorSite = SiteState.GarrisonId;
    }

    /// <summary>
    /// 호스트: 게스트에게 보낼 기지 한 벌(JSON, 개인 것 없음). 시각 칸(savedMs·lastSeenMs)은 0 — 지난번 것과 글자로 비교한다.
    /// 주둔지(평평한 필드) + 호스트가 지금 켠 확보 지역 터 하나만(C-8) — 그 터에 같이 선 게스트가 비춘다. 다른 터는 안 보낸다.
    /// </summary>
    public string CaptureSyncJson()
    {
        BaseSnapshot s = Capture(null, null, garrisonOnly: true);
        s.savedMs = 0;
        s.lastSeenMs = 0;
        return JsonUtility.ToJson(s);
    }

    /// <summary>
    /// 게스트: 호스트 기지로 갈아 끼운다(처음 한 번). 타이머는 걸지 않는다(<see cref="BaseAuthority.IsMirror"/>) — 끝은 호스트가 정하고 다음 스냅샷이 알린다.
    /// 지금 기지의 개체는 부르는 쪽이 레지스트리째 비웠다. 씬은 부르는 쪽이 다시 연다.
    /// </summary>
    public static void BeginMirror(BaseSnapshot s)
    {
        if (s == null) return;

        s_current?.Dispose();
        s_pendingPersonal = null;
        ClearMirrorMaps(release: false);

        s_current = new BaseState(s.seed);
        s_current.Storage.IsReadOnly = true;
        s_current.ApplyMirror(s);
    }

    /// <summary>게스트: 호스트 스냅샷을 제자리에 입힌다 — 건물 기록·창고·대기열 객체는 그대로 두고 내용만. 바뀐 부분만 이벤트.</summary>
    public void ApplyMirror(BaseSnapshot s)
    {
        if (s == null) return;

        // 호스트가 게스트가 선 터에 없다 — 그 터는 마지막 모습 그대로 얼려 두니 그 개체 번호도 놓지 않는다.
        HashSet<uint> frozen = null;
        if (!ActiveSite.IsGarrison && FindSiteSnapshot(s, ActiveSiteId) == null)
        {
            frozen = new HashSet<uint>();
            CaptureSite(ActiveSite).CollectIds(frozen);
        }
        SyncMirrorInstances(s.instances, frozen);

        _nextBuildingId = s.nextBuildingId;
        _nextOrder = s.nextOrder;
        LastSeenMs = WorldClock.NowMs;
        Research.PausedMs = s.researchPausedMs;

        if (s.regions != null) Overwrite("regions", s.regions, Regions);
        if (s.contracts != null) Overwrite("contracts", s.contracts, Contracts);
        if (s.projects != null) Overwrite("projects", s.projects, Projects);

        BossKills.Clear();
        if (s.bossKills != null) BossKills.AddRange(s.bossKills);
        MirrorResearch(s);

        // 터 — 호스트가 보낸 확보 지역 터는 빈 자리로라도 둔다(FieldSiteHost가 켤지 본다). 안 보낸 터는 지운다(켜진 것 빼고).
        MirrorSiteList(s);

        // 켜진 터의 것만 입힌다. 호스트가 그 터에 없으면(보낸 것에 없음) 마지막 모습 그대로.
        SiteSnapshot site = ActiveSite.IsGarrison ? s.Flat() : FindSiteSnapshot(s, ActiveSiteId);
        if (site == null) return;
        if (s_mirrorSite != ActiveSiteId)
        {
            s_mirrorSite = ActiveSiteId;
            s_mirrorParts.Clear(); // 다른 터의 글자와 비교하지 않게(전역 부분도 한 번 더 입힐 뿐)
        }

        BaseSnapshot v = new();
        v.SetFlat(site);
        _droneOverride = v.droneOverride;
        ActiveSite.WorkPausedMs = v.workPausedMs;
        if (v.raid != null) Overwrite("raid", v.raid, Raid);
        if (v.outpost != null) Overwrite("outpost", v.outpost, Outpost);

        MirrorBuildings(v.buildings);
        MirrorNodes(v);
        MirrorStorage(v.storage);
        MirrorOutputs(v.outputs);
        MirrorFabricators(v.fabricators);
        MirrorWorkshops(v.workshops);
        MirrorRepairs(v.repairs);

        Miners.Clear();
        foreach (MinerState m in v.miners) Miners[m.buildingId] = m;
        BeltLines.Clear();
        foreach (BeltLine line in v.belts)
        {
            foreach (BeltCargo c in line.cargo) c.stack = MirrorStack(c.stack);
            BeltLines.Add(line);
        }
        TowerExtracts.Clear();
        TowerExtracts.AddRange(v.extracts);
        Drones.Clear();
        Drones.AddRange(v.drones);
    }

    private static SiteSnapshot FindSiteSnapshot(BaseSnapshot s, int regionId)
    {
        if (s.sites == null) return null;
        for (int i = 0; i < s.sites.Count; i++)
            if (s.sites[i] != null && s.sites[i].regionId == regionId) return s.sites[i];
        return null;
    }

    private void MirrorSiteList(BaseSnapshot s)
    {
        HashSet<int> sent = new();
        if (s.sites != null)
            foreach (SiteSnapshot site in s.sites)
            {
                if (site == null || site.regionId == SiteState.GarrisonId) continue;
                sent.Add(site.regionId);
                AddSite(site.regionId).Storage.IsReadOnly = true; // 비춘 창고 — 넣고 빼기는 Deposit·Pay로
            }

        List<int> keys = new(_sites.Keys);
        foreach (int key in keys)
            if (key != SiteState.GarrisonId && key != ActiveSiteId && !sent.Contains(key)) _sites.Remove(key); // RemoveSite 아님 — 개체는 SyncMirrorInstances가 놓는다
    }

    /// <summary>비춤 끝 — 모든 터 창고를 다시 쓸 수 있게(<see cref="NetBaseTransport"/> EndMirror).</summary>
    public void SetStorageReadOnly(bool readOnly)
    {
        foreach (SiteState site in _sites.Values) site.Storage.IsReadOnly = readOnly;
    }

    // 부분 JSON이 지난번과 다르면 true(그리고 적는다).
    private static bool PartChanged(string key, string json)
    {
        if (s_mirrorParts.TryGetValue(key, out string last) && last == json) return false;
        s_mirrorParts[key] = json;
        return true;
    }

    private static void Overwrite<T>(string key, T from, T into) where T : class
    {
        string json = JsonUtility.ToJson(from);
        if (PartChanged(key, json)) JsonUtility.FromJsonOverwrite(json, into);
    }

    private static ItemStack MirrorStack(ItemStack stack)
    {
        if (stack.instanceId == 0) return stack;
        if (s_mirrorIds.TryGetValue(stack.instanceId, out uint local)) { stack.instanceId = local; return stack; }
        return ItemStack.Empty; // 못 만든 개체(지워진 데이터) — 남의 번호를 그대로 두면 여기 개체를 가리킨다
    }

    private static void SyncMirrorInstances(List<InstanceSnapshot> instances, HashSet<uint> keepLocal)
    {
        HashSet<uint> seen = new();
        foreach (InstanceSnapshot inst in instances)
        {
            seen.Add(inst.id);
            string json = JsonUtility.ToJson(inst);
            if (s_mirrorIds.ContainsKey(inst.id) && s_mirrorInstanceJson.TryGetValue(inst.id, out string last) && last == json) continue;

            if (s_mirrorIds.TryGetValue(inst.id, out uint old)) ItemInstanceRegistry.Release(old);
            s_mirrorIds.Remove(inst.id);
            s_mirrorInstanceJson.Remove(inst.id);

            if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(inst.itemId, out ItemDataSO data)) continue;
            ItemInstance created = ItemInstanceRegistry.Create(data);
            if (created == null) continue;
            inst.ApplyTo(created);
            s_mirrorIds[inst.id] = created.InstanceId;
            s_mirrorInstanceJson[inst.id] = json;

            // 개체가 새로 만들어졌다 — 그걸 든 부분은 번호가 바뀌었으니 다시 입힌다
            s_mirrorParts.Clear();
        }

        List<uint> gone = null;
        foreach (uint id in s_mirrorIds.Keys)
            if (!seen.Contains(id) && (keepLocal == null || !keepLocal.Contains(s_mirrorIds[id]))) (gone ??= new List<uint>()).Add(id);
        if (gone == null) return;
        foreach (uint id in gone)
        {
            ItemInstanceRegistry.Release(s_mirrorIds[id]);
            s_mirrorIds.Remove(id);
            s_mirrorInstanceJson.Remove(id);
        }
    }

    private void MirrorBuildings(List<BuildingRecord> records)
    {
        Dictionary<int, BuildingRecord> mine = new();
        foreach (BuildingRecord r in Buildings) mine[r.id] = r;

        List<BuildingRecord> changed = new();
        List<BuildingRecord> order = new(records.Count);
        HashSet<int> seen = new();
        foreach (BuildingRecord from in records)
        {
            from.repairPaid ??= new List<ItemStack>();
            for (int i = from.repairPaid.Count - 1; i >= 0; i--)
            {
                // 호스트 개체 번호를 그대로 두면 여기 레지스트리의 남의 개체를 가리킨다
                ItemStack mapped = MirrorStack(from.repairPaid[i]);
                if (mapped.IsEmpty) from.repairPaid.RemoveAt(i);
                else from.repairPaid[i] = mapped;
            }
            seen.Add(from.id);
            string json = JsonUtility.ToJson(from);
            bool differs = PartChanged("b:" + from.id, json);

            if (mine.TryGetValue(from.id, out BuildingRecord into))
            {
                if (differs) { JsonUtility.FromJsonOverwrite(json, into); changed.Add(into); }
                order.Add(into);
            }
            else
            {
                order.Add(from);
                changed.Add(from);
            }
        }

        List<BuildingRecord> removed = new();
        foreach (BuildingRecord r in Buildings)
            if (!seen.Contains(r.id)) { removed.Add(r); s_mirrorParts.Remove("b:" + r.id); }

        Buildings.Clear();
        Buildings.AddRange(order);

        foreach (BuildingRecord r in removed) OnBuildingRemovedEvent?.Invoke(r);
        foreach (BuildingRecord r in changed) OnBuildingChangedEvent?.Invoke(r);
    }

    private void MirrorNodes(BaseSnapshot s)
    {
        Dictionary<int, int> next = new();
        for (int i = 0; i < s.nodeKeys.Count && i < s.nodeValues.Count; i++) next[s.nodeKeys[i]] = s.nodeValues[i];

        List<int> keys = new(Nodes.Keys);
        foreach (int key in keys)
            if (!next.ContainsKey(key)) Nodes.Remove(key); // 호스트 것엔 없다(새 판) — 블록은 씬을 다시 열 때 선다

        foreach (KeyValuePair<int, int> kv in next)
        {
            if (Nodes.TryGetValue(kv.Key, out int have) && have == kv.Value) continue;
            Nodes[kv.Key] = kv.Value;
            OnNodeChangedEvent?.Invoke(kv.Key, kv.Value);
        }
    }

    private void MirrorStorage(List<SlotSnapshot> slots)
    {
        ItemStack[] next = new ItemStack[Storage.Capacity];
        foreach (SlotSnapshot slot in slots)
            if (slot.index >= 0 && slot.index < next.Length) next[slot.index] = MirrorStack(slot.stack);

        for (int i = 0; i < next.Length; i++)
        {
            ItemStack have = Storage[i];
            ItemStack want = next[i];
            if (have.IsEmpty && want.IsEmpty) continue;
            if (have.itemId == want.itemId && have.count == want.count && have.instanceId == want.instanceId) continue;
            Storage.SetAt(i, want);
        }
    }

    private void MirrorOutputs(List<OutputSnapshot> outputs)
    {
        HashSet<int> seen = new();
        foreach (OutputSnapshot o in outputs)
        {
            seen.Add(o.buildingId);
            OutputBin bin = GetOutput(o.buildingId);
            if (!PartChanged("o:" + o.buildingId, JsonUtility.ToJson(o))) continue;

            bin.Items.Clear();
            foreach (ItemStack item in o.items)
            {
                ItemStack mapped = MirrorStack(item);
                if (!mapped.IsEmpty) bin.Items.Add(mapped);
            }
            OnOutputChangedEvent?.Invoke(o.buildingId);
        }

        foreach (int id in new List<int>(Outputs.Keys))
        {
            if (seen.Contains(id) || Outputs[id].IsEmpty) continue;
            Outputs[id].Items.Clear();
            s_mirrorParts.Remove("o:" + id);
            OnOutputChangedEvent?.Invoke(id);
        }
    }

    private void MirrorFabricators(List<FabricatorSnapshot> fabricators)
    {
        HashSet<int> seen = new();
        foreach (FabricatorSnapshot f in fabricators)
        {
            seen.Add(f.buildingId);
            FabricatorState fab = GetFabricator(f.buildingId);
            fab.Slots = SlotsOf(Find(f.buildingId));
            if (!PartChanged("f:" + f.buildingId, JsonUtility.ToJson(f))) continue;

            fab.Queue.Clear();
            foreach (FabricationJob j in f.queue)
            {
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = MirrorStack(j.paid[k]);
                fab.Queue.Add(j);
            }
            fab.NextOrder = f.nextOrder;
            fab.RestoreRepeat(f.repeatRecipeId, f.repeatOwnerId, f.repeatStalled);
            OnFabricationChangedEvent?.Invoke(f.buildingId);
        }

        foreach (int id in new List<int>(Fabricators.Keys))
        {
            if (seen.Contains(id) || Fabricators[id].Queue.Count == 0) continue;
            Fabricators[id].Queue.Clear();
            s_mirrorParts.Remove("f:" + id);
            OnFabricationChangedEvent?.Invoke(id);
        }
    }

    private void MirrorWorkshops(List<WorkshopSnapshot> workshops)
    {
        HashSet<int> seen = new();
        foreach (WorkshopSnapshot w in workshops)
        {
            seen.Add(w.buildingId);
            WorkshopState shop = GetWorkshop(w.buildingId);
            shop.Slots = SlotsOf(Find(w.buildingId));
            if (!PartChanged("w:" + w.buildingId, JsonUtility.ToJson(w))) continue;

            shop.Jobs.Clear();
            foreach (UpgradeJob j in w.jobs)
            {
                j.weapon = MirrorStack(j.weapon);
                for (int k = 0; k < j.paid.Count; k++) j.paid[k] = MirrorStack(j.paid[k]);
                shop.Jobs.Add(j);
            }
            OnWorkshopChangedEvent?.Invoke(w.buildingId);
        }

        foreach (int id in new List<int>(Workshops.Keys))
        {
            if (seen.Contains(id) || Workshops[id].Jobs.Count == 0) continue;
            Workshops[id].Jobs.Clear();
            s_mirrorParts.Remove("w:" + id);
            OnWorkshopChangedEvent?.Invoke(id);
        }
    }

    private void MirrorResearch(BaseSnapshot s)
    {
        string levels = string.Join(",", s.researchKeys) + "|" + string.Join(",", s.researchValues);
        if (PartChanged("research.levels", levels))
        {
            Research.Levels.Clear();
            for (int i = 0; i < s.researchKeys.Count && i < s.researchValues.Count; i++) Research.SetLevel(s.researchKeys[i], s.researchValues[i], notify: false);
            Research.NotifyLevels();
        }

        ResearchJobsWire wire = new() { jobs = s.research };
        if (!PartChanged("research.jobs", JsonUtility.ToJson(wire))) return;

        Research.Jobs.Clear();
        foreach (ResearchJob j in s.research)
        {
            for (int k = 0; k < j.paid.Count; k++) j.paid[k] = MirrorStack(j.paid[k]);
            Research.Jobs.Add(j);
        }
        Research.NotifyJobs();
    }

    [System.Serializable]
    private sealed class ResearchJobsWire
    {
        public List<ResearchJob> jobs;
    }

    // 수리는 기체가 각자 것이라 게스트 쪽에서는 보기만 — 시작·끝 이벤트로 수리대 뷰가 따라간다.
    private void MirrorRepairs(List<RepairJob> repairs)
    {
        HashSet<int> seen = new();
        foreach (RepairJob r in repairs)
        {
            seen.Add(r.buildingId);
            if (!PartChanged("r:" + r.buildingId, JsonUtility.ToJson(r))) continue;

            r.coreInstanceId = MirrorId(r.coreInstanceId);
            for (int k = 0; k < r.instanceIds.Count; k++) r.instanceIds[k] = MirrorId(r.instanceIds[k]);
            for (int k = 0; k < r.paid.Count; k++) r.paid[k] = MirrorStack(r.paid[k]);
            Repairs[r.buildingId] = r;
            OnRepairStartedEvent?.Invoke(r);
        }

        foreach (int id in new List<int>(Repairs.Keys))
        {
            if (seen.Contains(id)) continue;
            RepairJob gone = Repairs[id];
            Repairs.Remove(id);
            s_mirrorParts.Remove("r:" + id);
            OnRepairEndedEvent?.Invoke(gone, false);
        }
    }

    private static uint MirrorId(uint hostId) => hostId != 0 && s_mirrorIds.TryGetValue(hostId, out uint local) ? local : 0;
}
