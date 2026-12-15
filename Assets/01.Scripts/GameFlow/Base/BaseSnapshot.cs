using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// [개발] 주둔지 스냅샷(2026-12-16) — 기지 상태 전부 + 로컬 플레이어의 개인 창고·격납고 + 거기 든 아이템 개체(내구도).
/// JSON 파일 하나(<see cref="PathOf"/>). 버전 호환 없음 — 코드가 바뀌면 깨질 수 있다. M7 정식 저장의 바탕.
///
/// 불러오면 <b>저장한 순간 그대로</b> 이어진다 — 모든 시각을 (지금 − 저장 시각)만큼 민다(그 사이 흐른 실제 시간은 없던 것).
/// 개체는 새 번호로 다시 만들고 스택의 번호를 바꿔 끼운다. 무기의 모듈·개량은 담지 않는다(내구도만).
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

    public List<BuildingRecord> buildings = new();
    public List<int> nodeKeys = new();
    public List<int> nodeValues = new();
    public List<SlotSnapshot> storage = new();
    public List<FabricatorSnapshot> fabricators = new();
    public List<OutputSnapshot> outputs = new();
    public List<MinerState> miners = new();
    public List<RepairJob> repairs = new();
    public List<BeltLine> belts = new();
    public List<CoreExtractState> extracts = new();
    public List<DroneState> drones = new();

    public List<SlotSnapshot> personal = new();
    public List<MechaSnapshot> hangar = new();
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
}
