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
    public int droneOverride;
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
