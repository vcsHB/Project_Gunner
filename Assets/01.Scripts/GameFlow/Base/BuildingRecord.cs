using System;
using UnityEngine;

/// <summary>
/// 지은 건물 하나의 기록 — 값과 시각만. 저장 단위(M7)이고, 멀티에서 호스트가 보낼 단위다.
/// 모양·기능은 데이터(<see cref="BuildingDataSO"/>, <see cref="dataId"/>로 찾는다)에, 씬의 오브젝트는 <see cref="Building"/>.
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

    /// <summary>다 지은 레벨. 0 = 아직 처음 짓는 중.</summary>
    public int level;

    /// <summary>짓는 중이면 시작·끝(UTC 초, <see cref="WorldClock"/>). 아니면 0.</summary>
    public double pendingStartUtc;
    public double pendingEndUtc;

    public bool IsPending => pendingEndUtc > 0;
    public bool IsOperational => level > 0;

    public float Progress => IsPending ? WorldClock.Progress(pendingStartUtc, pendingEndUtc) : 1f;
}
