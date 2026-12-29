using System;
using System.Collections.Generic;

/// <summary>습격 시계 — 저장 단위. 진행 중인 습격은 담지 않는다(끄면 없던 일, <see cref="RaidDirector"/>).</summary>
[Serializable]
public sealed class RaidState
{
    /// <summary>지난 습격 뒤로 주둔지에서 흐른 밀리초.</summary>
    public long clockMs;

    /// <summary>끝난 습격 수. 방향·구성의 시드에 섞는다.</summary>
    public int count;

    // 9-6 덧붙임 — 없던 저장 = false(평소 시계).

    /// <summary>새 게임 안내 — 평소 시계를 세운다. 정해진 첫 습격이 끝나면(이기든 지든) 풀린다. 안내가 끝나거나 꺼지면 바로 풀린다.</summary>
    public bool held;

    /// <summary>정해진 첫 습격을 불렀다(예고 중·진행 중). <see cref="held"/>와 같이 풀린다.</summary>
    public bool scripted;

    /// <summary>정해진 첫 습격을 치렀다(이기든 지든). 안내 19단계가 이걸 본다(<see cref="TutorialCondFirstRaidDone"/>). 한 번 서면 다시 안 부른다.</summary>
    public bool firstRaidDone;

    /// <summary>확보 지역 습격 중에 떠났다(탈출·파괴·끄기) — 다음에 그 지역에 오면 예고 없이 바로 다시 시작한다. 건물 내구도는 떠날 때 그대로. 없던 저장 = false.</summary>
    public bool unfinished;

    /// <summary>지금 시계가 정해진 첫 습격 것이다.</summary>
    public bool IsFirstRaid => held && scripted;
}

/// <summary>적 전초기지 — 저장 단위. 자리는 처음 한 번 정하고 적어 둔다.</summary>
[Serializable]
public sealed class OutpostState
{
    public bool placed;
    public UnityEngine.Vector2Int cell;

    /// <summary>1부터. 다시 설 때마다 오른다.</summary>
    public int stage = 1;

    public bool destroyed;

    /// <summary>본체의 남은 내구도. 0 이하 = 아직 안 세웠다(세울 때 가득).</summary>
    public int health;

    /// <summary>부서진 뒤 주둔지에서 흐른 밀리초.</summary>
    public long clockMs;
}

// 부서짐·고치기·창고 손실. 부서진 동안 시간 작업은 멈추고, 고치면 멈춘 만큼 끝 시각을 민다 — 꺼진 동안도 같은 식.
public sealed partial class BaseState
{
    /// <summary>내구도가 바뀌었다(맞음·고침). 맞을 때마다 와서 <see cref="OnBuildingChangedEvent"/>와 나눴다.</summary>
    public static event Action<BuildingRecord> OnBuildingHealthChangedEvent;

    /// <summary>내구도가 0이 됐다.</summary>
    public static event Action<BuildingRecord> OnBuildingBrokenEvent;

    /// <summary>연구소의 데이터 번호 — 상태는 데이터를 모른다. 기지 씬이 알려 준다(<see cref="BaseBuilder"/>).</summary>
    public static int LabDataId { get; set; }

    public RaidState Raid { get => ActiveSite.Raid; private set => ActiveSite.Raid = value; }
    public OutpostState Outpost { get => ActiveSite.Outpost; private set => ActiveSite.Outpost = value; }

    /// <summary>센터타워 = 드론을 주는 건물. 없으면 null.</summary>
    public BuildingRecord FindTower()
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].drones > 0) return Buildings[i];

        return null;
    }

    public bool IsBroken(int buildingId)
    {
        BuildingRecord record = Find(buildingId);
        return record != null && record.IsBroken;
    }

    private static int SlotsOf(BuildingRecord record) => record != null && record.IsOperational ? record.level : 0;

    /// <summary>맞은 뒤의 내구도를 적는다. 0이 되면 부서진다.</summary>
    public void SetBuildingHealth(BuildingRecord record, int health)
    {
        if (record == null || !record.IsBuilt || record.IsBroken) return;

        health = Math.Clamp(health, 0, record.maxHealth);
        if (health == record.health) return;

        // 부서지기 전까지의 몫은 거둔다.
        if (health == 0)
        {
            SettleMiner(record.id);
            SettleBelts();
            if (record == FindTower()) SettleTowerExtract();
        }

        record.health = health;
        OnBuildingHealthChangedEvent?.Invoke(record);
        if (health > 0) return;

        PauseWork(record);
        OnBuildingChangedEvent?.Invoke(record);
        OnBuildingBrokenEvent?.Invoke(record);
    }

    private void PauseWork(BuildingRecord record)
    {
        record.brokenMs = WorldClock.NowMs;

        if (Fabricators.TryGetValue(record.id, out FabricatorState fab)) fab.Pause();
        if (Workshops.TryGetValue(record.id, out WorkshopState shop)) shop.Pause();
        CancelRepairTimer(record.id);

        if (record.dataId == LabDataId && HighestLevelAnySite(LabDataId) == 0) Research.Pause(record.brokenMs); // 연구는 전역 — 터 전부의 연구소를 본다
    }

    private void CompleteBuildingRepair(BuildingRecord record, long atMs)
    {
        bool wasBroken = record.IsBroken;
        record.health = record.maxHealth;
        record.repairPaid.Clear();
        record.ruin = false;

        if (wasBroken) ResumeWork(record, atMs);

        OnBuildingHealthChangedEvent?.Invoke(record);
        OnBuildingChangedEvent?.Invoke(record);
    }

    private void ResumeWork(BuildingRecord record, long atMs)
    {
        long shift = record.brokenMs > 0 ? Math.Max(0L, atMs - record.brokenMs) : 0L;
        record.brokenMs = 0;

        if (Miners.TryGetValue(record.id, out MinerState miner)) miner.lastMs = Math.Max(miner.lastMs, atMs);
        if (record == FindTower())
            for (int i = 0; i < TowerExtracts.Count; i++) TowerExtracts[i].lastMs = Math.Max(TowerExtracts[i].lastMs, atMs);

        if (Fabricators.TryGetValue(record.id, out FabricatorState fab)) fab.Resume(record.level, shift);
        if (Workshops.TryGetValue(record.id, out WorkshopState shop)) shop.Resume(record.level, shift);

        if (Repairs.TryGetValue(record.id, out RepairJob repair))
        {
            repair.startMs += shift;
            repair.endMs += shift;
            ArmRepair(repair);
        }

        if (record.dataId == LabDataId && HighestLevelAnySite(LabDataId) > 0) Research.Resume(atMs);
    }

    /// <summary>걸어 둔 고치기를 거두고 낸 재료를 기지 창고로 돌려준다.</summary>
    public void CancelBuildingRepair(BuildingRecord record)
    {
        if (record == null || record.job != BuildJobType.Repair) return;

        for (int i = 0; i < record.repairPaid.Count; i++)
            if (!record.repairPaid[i].IsEmpty) Storage.Add(record.repairPaid[i].itemId, record.repairPaid[i].count);

        record.repairPaid.Clear();
        CancelPlan(record);
    }

    /// <summary>[치트] 깎인 건물을 전부 지금 고친다(재료 없이).</summary>
    public void RepairAllNow()
    {
        for (int i = 0; i < Buildings.Count; i++)
        {
            CancelBuildingRepair(Buildings[i]);
            if (Buildings[i].IsDamaged) CompleteBuildingRepair(Buildings[i], WorldClock.NowMs);
        }
    }

    /// <summary>
    /// 기지 창고에서 <paramref name="permille"/>‰를 잃는다 → <paramref name="lost"/>.
    /// 일반 아이템은 아이템별 합계에서 내림(칸마다 내리면 낱개 칸이 안 줄었다). 개체 칸(낱개)은 칸을 번갈아 — 첫 칸부터 누적 ‰가 1000을 넘을 때마다 하나(500‰ = 첫째·셋째…).
    /// 개체는 번호 그대로 따로 한 줄씩 옮긴다 — 버릴 거면 부르는 쪽이 놓는다(<see cref="ItemInstanceRegistry.Release"/>).
    /// </summary>
    public void LoseStorage(int permille, List<ItemStack> lost)
    {
        if (permille <= 0) return;

        Dictionary<uint, int> totals = new();
        List<uint> order = new();
        int acc = 1000 - Math.Min(permille, 1000); // 첫 개체 칸이 먼저 넘어가게
        for (int i = 0; i < Storage.Capacity; i++)
        {
            ItemStack stack = Storage[i];
            if (stack.IsEmpty) continue;
            if (stack.HasInstance)
            {
                acc += permille;
                if (acc < 1000) continue;
                acc -= 1000;
                Storage.RemoveAt(i, stack.count);
                lost.Add(stack);
                continue;
            }
            if (!totals.ContainsKey(stack.itemId)) { totals[stack.itemId] = 0; order.Add(stack.itemId); }
            totals[stack.itemId] += stack.count;
        }

        for (int k = 0; k < order.Count; k++)
        {
            uint itemId = order[k];
            int take = (int)((long)totals[itemId] * permille / 1000);
            if (take <= 0) continue;
            take -= Storage.Remove(itemId, take);
            if (take <= 0) continue;

            int at = lost.FindIndex(s => s.itemId == itemId && !s.HasInstance);
            if (at < 0) lost.Add(new ItemStack(itemId, take));
            else lost[at] = new ItemStack(itemId, lost[at].count + take);
        }
    }
}
