using System;
using UnityEngine;

/// <summary>건물에 걸린 공사. 건설 드론이 한다(<see cref="BaseState"/>).</summary>
public enum BuildJobType
{
    None = 0,
    Build = 1,      // 계획한 자리에 처음 짓기 (레벨 0 → 1)
    Upgrade = 2,    // 다음 레벨
    Demolish = 3,   // 헐기 — 끝나면 기록이 사라진다
}

/// <summary>
/// 지은(또는 지으려고 계획한) 건물 하나의 기록 — 값과 시각만. 저장 단위(M7)이고, 멀티에서 호스트가 보낼 단위다.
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

    /// <summary>차지한 영역의 왼쪽 아래 칸.</summary>
    public Vector2Int cell;

    /// <summary>다 지은 레벨. 0 = 아직 처음 짓기 전(계획·공사 중).</summary>
    public int level;

    public BuildJobType job;

    /// <summary>공사에 드는 실제 초. 계획할 때 정한다.</summary>
    public double jobSeconds;

    /// <summary>드론이 시작·끝낼 시각(UTC 초, <see cref="WorldClock"/>). 기다리는 중이면 0.</summary>
    public double jobStartUtc;
    public double jobEndUtc;

    /// <summary>계획한 시각. 드론은 이보다 먼저 시작하지 않는다.</summary>
    public double jobPlannedUtc;

    /// <summary>계획된 순서. 드론은 작은 것부터 맡는다.</summary>
    public long jobOrder;

    public bool HasJob => job != BuildJobType.None;
    public bool IsWorking => HasJob && jobEndUtc > 0;
    public bool IsWaiting => HasJob && jobEndUtc <= 0;
    public bool IsOperational => level > 0;

    public float Progress => IsWorking ? WorldClock.Progress(jobStartUtc, jobEndUtc) : 0f;
}
