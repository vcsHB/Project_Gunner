using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// [개발] 주둔지 스냅샷 — 기지 상태 전부 + 로컬 플레이어의 개인 창고·격납고 + 거기 든 아이템 개체(내구도·무기 모듈·개량·탄종).
/// JSON 파일 하나(<see cref="PathOf"/>). 버전 호환 없음 — 코드가 바뀌면 깨질 수 있다. 정식 저장의 바탕.
///
/// 불러오면 <b>저장한 순간 그대로</b> 이어진다 — 모든 시각을 (지금 − 저장 시각)만큼 민다(그 사이 흐른 실제 시간은 없던 것).
/// 개체는 새 번호로 다시 만들고 스택의 번호를 바꿔 끼운다. 모듈 = 아이템 Id, 개량 = <see cref="UpgradeSO.Id"/> → 단계.
/// 담고 푸는 코드는 <see cref="BaseState"/>(BaseState.Snapshot.cs).
/// </summary>
[Serializable]
public sealed class BaseSnapshot
{
    public long savedMs;
    public int seed;
    public int nextBuildingId;
    public long nextOrder;
    public int droneOverride = -1;
    public long lastSeenMs;
    public long researchPausedMs;
    public RaidState raid = new();
    public OutpostState outpost = new();
    public RegionState regions = new();
    public ContractState contracts = new();
    public ProjectState projects = new();

    public List<BuildingRecord> buildings = new();
    public List<int> nodeKeys = new();
    public List<int> nodeValues = new();
    public List<SlotSnapshot> storage = new();
    public List<FabricatorSnapshot> fabricators = new();
    public List<WorkshopSnapshot> workshops = new();
    public List<int> researchKeys = new();
    public List<int> researchValues = new();
    public List<ResearchJob> research = new();
    public List<OutputSnapshot> outputs = new();
    public List<MinerState> miners = new();
    public List<RepairJob> repairs = new();
    public List<BeltLine> belts = new();
    public List<TowerExtractState> extracts = new();
    public List<DroneState> drones = new();

    public List<SlotSnapshot> personal = new();
    public List<MechaSnapshot> hangar = new();

    /// <summary>담아 둔 출격 지원(<see cref="SupportType"/>). 없던 저장 = 빈 목록.</summary>
    public List<int> supportPicks = new();

    /// <summary>한 번 이상 잡은 보스 유닛 Id(<see cref="BaseState.BossKills"/>). 없던 저장 = 빈 목록(덧붙인 필드, Version 유지).</summary>
    public List<uint> bossKills = new();

    /// <summary>로컬 플레이어의 안내 진행. 없던 저장 = 끝남(<see cref="TutorialSnapshot.finished"/> 기본 true, 덧붙인 필드 — Version 유지).</summary>
    public TutorialSnapshot tutorial = new();
    public List<InstanceSnapshot> instances = new();

    /// <summary>
    /// 확보한 지역의 터(주둔지 빼고). 평평한 터 필드(<c>buildings</c>·<c>storage</c>…) = 주둔지(터 0).
    /// 없던 저장 = 빈 목록(덧붙인 필드, Version 유지).
    /// </summary>
    public List<SiteSnapshot> sites = new();

    /// <summary>저장할 때 켜져 있던 터(<see cref="BaseState.ActiveSiteId"/>). 없던 저장 = 0(주둔지).</summary>
    public int activeSite;

    /// <summary>주둔지 공사를 멈춘 시각(<see cref="SiteState.WorkPausedMs"/>). 0 = 돈다. 없던 저장 = 0(덧붙인 필드, Version 유지).</summary>
    public long workPausedMs;

    /// <summary>평평한 터 필드를 터 하나로 본다(같은 목록을 가리킨다 — 복사 아님). regionId 0.</summary>
    public SiteSnapshot Flat() => new()
    {
        regionId = SiteState.GarrisonId,
        droneOverride = droneOverride,
        raid = raid,
        outpost = outpost,
        buildings = buildings,
        nodeKeys = nodeKeys,
        nodeValues = nodeValues,
        storage = storage,
        fabricators = fabricators,
        workshops = workshops,
        outputs = outputs,
        miners = miners,
        repairs = repairs,
        belts = belts,
        extracts = extracts,
        drones = drones,
        workPausedMs = workPausedMs,
    };

    /// <summary>터 하나를 평평한 필드에 넣는다(주둔지). 블럭 차이는 주둔지에 없어 버린다.</summary>
    public void SetFlat(SiteSnapshot site)
    {
        droneOverride = site.droneOverride;
        raid = site.raid;
        outpost = site.outpost;
        buildings = site.buildings;
        nodeKeys = site.nodeKeys;
        nodeValues = site.nodeValues;
        storage = site.storage;
        fabricators = site.fabricators;
        workshops = site.workshops;
        outputs = site.outputs;
        miners = site.miners;
        repairs = site.repairs;
        belts = site.belts;
        extracts = site.extracts;
        drones = site.drones;
        workPausedMs = site.workPausedMs;
    }

    /// <summary>주둔지 + 확보 지역 터 전부.</summary>
    public IEnumerable<SiteSnapshot> AllSites()
    {
        yield return Flat();
        if (sites == null) yield break;
        foreach (SiteSnapshot site in sites)
            if (site != null && site.regionId != SiteState.GarrisonId) yield return site;
    }

    public static string PathOf(int slot) => Path.Combine(Application.persistentDataPath, "DevSaves", $"slot{slot}.json");

    public static bool Exists(int slot) => File.Exists(PathOf(slot));

    public void Write(int slot)
    {
        string path = PathOf(slot);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonUtility.ToJson(this));
    }

    public static BaseSnapshot Read(int slot)
    {
        string path = PathOf(slot);
        return File.Exists(path) ? JsonUtility.FromJson<BaseSnapshot>(File.ReadAllText(path)) : null;
    }

    #region 개인 프로필 나누기·합치기

    /// <summary>기지 칸들(개인 것 빼고)이 가리키는 개체 번호.</summary>
    public void CollectBaseIds(ICollection<uint> into)
    {
        foreach (SiteSnapshot site in AllSites()) site.CollectIds(into);
        regions?.CollectIds(into); // 폐허 상자
    }

    /// <summary>개인 프로필 부분을 떼어 본다(깊은 복사 — 고쳐도 이 스냅샷은 그대로). 개체는 개인 칸이 가리키는 것만.</summary>
    public ProfileSnapshot TakeProfile()
    {
        ProfileSnapshot p = new()
        {
            personal = personal ?? new List<SlotSnapshot>(),
            hangar = hangar ?? new List<MechaSnapshot>(),
            supportPicks = supportPicks ?? new List<int>(),
            tutorial = tutorial ?? new TutorialSnapshot(),
        };

        HashSet<uint> ids = new();
        p.CollectIds(ids);
        foreach (InstanceSnapshot inst in instances)
            if (ids.Contains(inst.id)) p.instances.Add(inst);

        return p.Clone();
    }

    /// <summary>수리 시설에 걸린 기체들의 코어 개체 번호.</summary>
    public void CollectRepairCores(ICollection<uint> into)
    {
        foreach (SiteSnapshot site in AllSites())
            foreach (RepairJob r in site.repairs)
                if (r.coreInstanceId != 0) into.Add(r.coreInstanceId);
    }

    /// <summary>
    /// 개인 프로필 부분을 <paramref name="profile"/>로 갈아 끼운다. 기지 것은 그대로.
    /// - 이 파일의 수리 시설에 든 기체는 집에 남는다 — 옛 것을 그대로 두고, 들어온 것에 같은 기체가 있으면 뺀다(수리 작업 번호가 끊기지 않게)
    /// - 옛 개인 것만 가리키던 개체는 지운다
    /// - 들어온 번호가 남는 번호(기지 칸·남는 기체 — 개체가 없는 번호도)와 겹치면 비는 번호로 — 다른 레지스트리(호스트)에서 담은 프로필을 게스트 자기 파일에 넣을 때
    /// </summary>
    public void PutProfile(ProfileSnapshot profile)
    {
        ProfileSnapshot p = (profile ?? new ProfileSnapshot()).Clone();

        HashSet<uint> cores = new();
        CollectRepairCores(cores);
        List<MechaSnapshot> home = new();
        if (hangar != null)
            foreach (MechaSnapshot m in hangar)
                if (ProfileSnapshot.Holds(m, cores)) home.Add(m);
        p.RemoveMechasHolding(cores);

        HashSet<uint> keep = new();
        CollectBaseIds(keep);
        ProfileSnapshot homeIds = new() { hangar = home };
        homeIds.CollectIds(keep);
        instances.RemoveAll(inst => !keep.Contains(inst.id));

        HashSet<uint> taken = new(keep);
        uint max = 0;
        foreach (uint id in keep) if (id > max) max = id;
        foreach (InstanceSnapshot inst in instances)
        {
            taken.Add(inst.id);
            if (inst.id > max) max = inst.id;
        }
        // 개체가 빠진 칸 번호도 — 남는 개체를 가리키게 되면 안 된다
        HashSet<uint> incoming = new();
        p.CollectIds(incoming);
        foreach (InstanceSnapshot inst in p.instances) incoming.Add(inst.id);
        foreach (uint id in incoming)
            if (id > max) max = id; // 옮긴 번호가 새 프로필의 다른 번호와도 안 겹치게

        Dictionary<uint, uint> moved = new();
        foreach (uint id in incoming)
            if (taken.Contains(id)) moved[id] = ++max;
        if (moved.Count > 0)
            p.RemapIds(id => moved.TryGetValue(id, out uint n) ? n : id);

        personal = p.personal;
        hangar = p.hangar;
        hangar.AddRange(home);
        supportPicks = p.supportPicks;
        tutorial = p.tutorial ?? new TutorialSnapshot();
        instances.AddRange(p.instances);
    }

    #endregion
}

/// <summary>터 하나(<see cref="SiteState"/>)의 저장 모양. 주둔지는 <see cref="BaseSnapshot"/>의 평평한 필드, 확보 지역은 <see cref="BaseSnapshot.sites"/>.</summary>
[Serializable]
public sealed class SiteSnapshot
{
    public int regionId;
    public int droneOverride = -1;
    public RaidState raid = new();
    public OutpostState outpost = new();

    public List<BuildingRecord> buildings = new();
    public List<int> nodeKeys = new();
    public List<int> nodeValues = new();
    public List<SlotSnapshot> storage = new();
    public List<FabricatorSnapshot> fabricators = new();
    public List<WorkshopSnapshot> workshops = new();
    public List<OutputSnapshot> outputs = new();
    public List<MinerState> miners = new();
    public List<RepairJob> repairs = new();
    public List<BeltLine> belts = new();
    public List<TowerExtractState> extracts = new();
    public List<DroneState> drones = new();

    /// <summary>지형 변경(<see cref="MapBlockDiff"/> 정수 줄).</summary>
    public List<int> blocks = new();

    /// <summary>공사를 멈춘 시각(<see cref="SiteState.WorkPausedMs"/>). 0 = 돈다. 없던 저장 = 0.</summary>
    public long workPausedMs;

    /// <summary>이 터의 칸들이 가리키는 개체 번호.</summary>
    public void CollectIds(ICollection<uint> into)
    {
        void Add(ItemStack stack) { if (stack.instanceId != 0) into.Add(stack.instanceId); }

        foreach (SlotSnapshot slot in storage) Add(slot.stack);
        foreach (OutputSnapshot o in outputs) foreach (ItemStack st in o.items) Add(st);
        foreach (FabricatorSnapshot f in fabricators) foreach (FabricationJob j in f.queue) foreach (ItemStack st in j.paid) Add(st);
        foreach (BeltLine line in belts) foreach (BeltCargo c in line.cargo) Add(c.stack);
        foreach (WorkshopSnapshot w in workshops) foreach (UpgradeJob j in w.jobs) Add(j.weapon);
        foreach (RepairJob r in repairs)
        {
            if (r.coreInstanceId != 0) into.Add(r.coreInstanceId);
            foreach (uint id in r.instanceIds) into.Add(id);
        }
    }
}

[Serializable]
public sealed class SlotSnapshot
{
    public int index;
    public ItemStack stack;
}

[Serializable]
public sealed class FabricatorSnapshot
{
    public int buildingId;
    public List<FabricationJob> queue = new();
    public long nextOrder;
    public int repeatRecipeId;
    public int repeatOwnerId;
    public bool repeatStalled;
}

[Serializable]
public sealed class WorkshopSnapshot
{
    public int buildingId;
    public List<UpgradeJob> jobs = new();
}

[Serializable]
public sealed class OutputSnapshot
{
    public int buildingId;
    public List<ItemStack> items = new();
}

[Serializable]
public sealed class MechaSnapshot
{
    public List<int> slots = new();
    public List<ItemStack> equipped = new();
    public List<ItemStack> cargo = new();
    public List<ItemStack> safe = new();
    public Vector2 position;
}

[Serializable]
public sealed class InstanceSnapshot
{
    public uint id;
    public uint itemId;
    public int durability;

    // 모듈 칸이 있는 개체(무기·코어·추진체).
    public List<uint> modules = new();

    // 무기만.
    public List<int> upgradeIds = new();
    public List<int> upgradeLevels = new();
    public uint loadedAmmoId;

    // 프로토타입 모듈만.
    public int remainingSorties;

    public static InstanceSnapshot Of(uint id, ItemInstance inst)
    {
        InstanceSnapshot s = new() { id = id, itemId = inst.ItemId, durability = inst.Durability };
        if (inst is PrototypeItemInstance proto) s.remainingSorties = proto.RemainingSorties;
        if (inst is ModdableItemInstance moddable)
            foreach (KeyValuePair<ModuleSlotType, ModuleDataSO> kv in moddable.Modules)
                if (kv.Value != null) s.modules.Add(kv.Value.Id);
        if (inst is not WeaponItemInstance weapon) return s;

        foreach (KeyValuePair<UpgradeSO, int> kv in weapon.Upgrades)
            if (kv.Key != null) { s.upgradeIds.Add(kv.Key.Id); s.upgradeLevels.Add(kv.Value); }
        s.loadedAmmoId = weapon.LoadedAmmoId;
        return s;
    }

    /// <summary>다시 만든 개체에 모듈·개량·탄종을 입힌다.</summary>
    public void ApplyTo(ItemInstance inst)
    {
        inst.SetDurability(durability);
        if (inst is PrototypeItemInstance proto) proto.RemainingSorties = remainingSorties;
        if (inst is ModdableItemInstance moddable)
            for (int i = 0; i < modules.Count; i++)
                if (ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.Get(modules[i]) is ModuleDataSO module) moddable.AttachModule(module);
        if (inst is not WeaponItemInstance weapon) return;

        for (int i = 0; i < upgradeIds.Count && i < upgradeLevels.Count; i++)
        {
            UpgradeSO upgrade = UpgradeSO.Find(upgradeIds[i]);
            if (upgrade != null) weapon.SetUpgradeLevel(upgrade, upgradeLevels[i]);
        }
        weapon.SetLoadedAmmo(loadedAmmoId);
    }
}
