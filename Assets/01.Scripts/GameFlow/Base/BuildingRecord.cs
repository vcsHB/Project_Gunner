using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>건물에 걸린 공사. 건설 드론이 한다(<see cref="BaseState"/>).</summary>
public enum BuildJobType
{
    None = 0,
    Build = 1,      // 계획한 자리에 처음 짓기 (레벨 0 → 1)
    Upgrade = 2,    // 다음 레벨
    Demolish = 3,   // 헐기 — 끝나면 기록이 사라진다
    Repair = 4,     // 고치기 — 습격 뒤 저절로 걸린다(BaseBuilder). 끝나면 내구도 가득
}

/// <summary>
/// 지은(또는 지으려고 계획한) 건물 하나의 기록 — 값과 시각만. 저장 단위이고, 멀티에서 호스트가 보낼 단위다.
/// 모양·기능은 데이터(<see cref="BuildingDataSO"/>, <see cref="dataId"/>로 찾는다)에, 씬의 오브젝트는 <see cref="Building"/>.
///
/// 공사는 셋 중 하나 — 계획만 됨(드론 기다림) / 드론이 하는 중(시작·끝 시각 있음) / 없음.
/// </summary>
[Serializable]
public sealed class BuildingRecord
{
    /// <summary>이 기지 안에서의 번호. 격자의 칸 주인 값으로도 쓴다(<see cref="BuildGrid"/>).</summary>
    public int id;

    /// <summary><see cref="BuildingDataSO.Id"/>.</summary>
    public int dataId;

    /// <summary>
    /// 주인(<see cref="PlayerProfile.Id"/>). 0 = 기지 것(함께 쓴다). 플레이어마다 하나인 건물만 주인이 있다. 지금은 없다 — 센터타워도 기지 것.
    /// </summary>
    public int ownerId;

    /// <summary>차지한 영역의 왼쪽 아래 칸.</summary>
    public Vector2Int cell;

    /// <summary>방향(돌릴 수 있는 건물 — 벨트). 0 = 위(+Y), 1 = 오른쪽, 2 = 아래, 3 = 왼쪽. 격자 축 기준.</summary>
    public int dir;

    /// <summary>한 변 칸 수(<see cref="BuildingDataSO.Size"/>). 드론 비행 거리를 상태만으로 재려고 적어 둔다.</summary>
    public int size = 1;

    /// <summary>다 지은 레벨. 0 = 아직 처음 짓기 전(계획·공사 중).</summary>
    public int level;

    /// <summary>
    /// 내구도(정수). 최대는 지은 레벨의 값(<see cref="BuildingDataSO.Level.maxHealth"/>)을 기록에 적어 둔다
    /// 기지 상태가 데이터 없이도 레벨업을 끝낼 수 있게. 레벨이 오르면 최대가 는 만큼 같이 는다. 깎는 쪽은 습격.
    /// </summary>
    public int health;
    public int maxHealth;

    /// <summary>부서진 시각(UTC 밀리초). 0 = 멀쩡. 고치면 그 사이만큼 시간 작업을 민다(<see cref="BaseState"/>).</summary>
    public long brokenMs;

    /// <summary>고치기에 낸 재료(기지 창고). 습격이 시작되거나 헐면 돌려준다.</summary>
    public List<ItemStack> repairPaid = new();

    /// <summary>포탑의 처치 수(표시용).</summary>
    public int kills;

    /// <summary>폐허에서 되살린 건물(재확보, <see cref="RuinsRecord"/>) — 처음 고치기는 건설비의 1/4(<see cref="BaseBuilder.RepairCostOf"/>). 다 고치면 false.</summary>
    public bool ruin;

    /// <summary>이 건물이 주는 건설 드론 수(<see cref="BuildingDataSO.Level.drones"/>, 지금 레벨). 기지 드론 수 = 합.</summary>
    public int drones;

    public BuildJobType job;

    /// <summary>공사가 끝나면 될 최대 내구도(짓기·업그레이드). 계획할 때 데이터에서 적는다. 0이면 그대로.</summary>
    public int jobMaxHealth;

    /// <summary>공사가 끝나면 될 드론 수(짓기·업그레이드). 계획할 때 데이터에서 적는다.</summary>
    public int jobDrones;

    /// <summary>공사에 드는 실제 시간(밀리초). 계획할 때 정한다.</summary>
    public long jobMs;

    /// <summary>드론이 떠난 시각(UTC 밀리초). 기다리는 중이면 0.</summary>
    public long jobDepartMs;

    /// <summary>드론이 <b>도착해</b> 공사를 시작·끝낼 시각(UTC 밀리초, <see cref="WorldClock"/>). 기다리는 중이면 0. 떠난 뒤 도착 전 = 날아가는 중.</summary>
    public long jobStartMs;
    public long jobEndMs;

    /// <summary>계획한 시각(UTC 밀리초). 드론은 이보다 먼저 시작하지 않는다.</summary>
    public long jobPlannedMs;

    /// <summary>계획된 순서. 드론은 작은 것부터 맡는다.</summary>
    public long jobOrder;

    public bool HasJob => job != BuildJobType.None;
    public bool IsWorking => HasJob && jobEndMs > 0;
    public bool IsWaiting => HasJob && jobEndMs <= 0;

    /// <summary>드론이 맡았지만 아직 날아오는 중.</summary>
    // Progress·IsDroneFlying·JobRemainingSeconds는 정적 BaseState.WorkNowMs(켜진 터 기준) — 다른 터 기록엔 맞지 않는다(지금 그 경로 없음).
    public bool IsDroneFlying => IsWorking && BaseState.WorkNowMs < jobStartMs;

    /// <summary>가운데(반 칸 단위 정수). 칸 (x, y)·크기 s → (2x + s, 2y + s).</summary>
    public Vector2Int CenterHalf => new(cell.x * 2 + size, cell.y * 2 + size);

    /// <summary>한 번은 다 지었다. 부서져 있어도 true — 자리·레벨·몸의 기준.</summary>
    public bool IsBuilt => level > 0;

    /// <summary>내구도가 0 — 자리에 남지만 기능이 꺼진다.</summary>
    public bool IsBroken => level > 0 && maxHealth > 0 && health <= 0;

    public bool IsDamaged => level > 0 && health < maxHealth;

    /// <summary>기능이 도는가 — 다 지었고 부서지지 않았다.</summary>
    public bool IsOperational => level > 0 && !IsBroken;

    /// <summary>공사 진행률(0~1). 작업 일시정지 중엔 멈춘 시각 기준(<see cref="BaseState.WorkNowMs"/>).</summary>
    public float Progress => !IsWorking ? 0f : jobEndMs <= jobStartMs ? 1f
        : Mathf.Clamp01((float)((double)(BaseState.WorkNowMs - jobStartMs) / (jobEndMs - jobStartMs)));

    /// <summary>공사 시각 <paramref name="endMs"/>까지 남은 초(표시용, 일시정지 중엔 멈춘다).</summary>
    public static double JobRemainingSeconds(long endMs) => Math.Max(0L, endMs - BaseState.WorkNowMs) * 0.001;

    /// <summary>방향의 칸 걸음.</summary>
    public static Vector2Int DirStep(int dir) => (dir & 3) switch
    {
        0 => Vector2Int.up,
        1 => Vector2Int.right,
        2 => Vector2Int.down,
        _ => Vector2Int.left,
    };

    /// <summary>한 칸 걸음의 방향. 걸음이 축 방향이 아니면 -1.</summary>
    public static int StepDir(Vector2Int step)
    {
        if (step == Vector2Int.up) return 0;
        if (step == Vector2Int.right) return 1;
        if (step == Vector2Int.down) return 2;
        if (step == Vector2Int.left) return 3;
        return -1;
    }
}

/// <summary>
/// 건설 드론 하나 — 값과 시각만. 위치는 반 칸 단위 정수(<see cref="BuildingRecord.CenterHalf"/>).
/// 맡으면 from = 지금 자리, (x, y) = 목적지. 공사가 끝나면 그 자리에 남는다. 날아가다 취소되면 from으로 되돌린다.
/// </summary>
[System.Serializable]
public sealed class DroneState
{
    public int x, y;
    public long freeMs;

    /// <summary>맡은 건물 번호. 0 = 쉰다.</summary>
    public int jobId;

    public int fromX, fromY;
    public long departMs, arriveMs;

    public bool IsBusy => jobId != 0;
}
