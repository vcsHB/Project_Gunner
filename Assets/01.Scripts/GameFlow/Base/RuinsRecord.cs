using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 잃은 확보 지역의 폐허 — 습격에 거점 핵심이 부서진 순간의 건물 자리와 창고 절반(상자). 지역 기록(<see cref="RegionState.ruins"/>)이라 터가 없어도 남는다.
/// 필드에서는 벽(<see cref="FieldRuins"/>), 재확보하면 고칠 건물(<see cref="BuildingRecord.ruin"/>)로 돌아오고 지운다.
/// </summary>
[Serializable]
public sealed class RuinsRecord
{
    public int regionId;

    /// <summary>잃은 시각(UTC 밀리초, <see cref="WorldClock"/>). 표시용.</summary>
    public long lostMs;

    /// <summary>다 지은 건물(핵심 빼고). 벨트는 건물이 아니라 없다.</summary>
    public List<RuinPiece> pieces = new();

    /// <summary>상자에 남은 것(창고의 절반). 다 꺼내면 빈 목록.</summary>
    public List<ItemStack> crate = new();

    /// <summary>상자 자리(핵심이 있던 칸).</summary>
    public Vector2Int crateCell;
}

[Serializable]
public sealed class RuinPiece
{
    public int dataId;
    /// <summary>왼쪽 아래 칸.</summary>
    public Vector2Int cell;
    public int size = 1;
    public int dir;
    public int level = 1;
}

public sealed partial class BaseState
{
    /// <summary>
    /// 켜진 터(확보 지역)를 폐허로 적는다 — 다 지은 건물(핵심 <paramref name="coreDataId"/> 빼고) + 창고 <paramref name="cratePermille"/>‰를 상자로.
    /// 터 자체는 부르는 쪽이 버린다(<see cref="SiteState.Pending"/>). 적은 기록을 준다.
    /// </summary>
    public RuinsRecord RecordRuins(int coreDataId, int cratePermille, Vector2Int crateCell)
    {
        RuinsRecord record = new() { regionId = ActiveSiteId, lostMs = WorldClock.NowMs, crateCell = crateCell };
        for (int i = 0; i < Buildings.Count; i++)
        {
            BuildingRecord b = Buildings[i];
            if (!b.IsBuilt || b.dataId == coreDataId) continue;
            record.pieces.Add(new RuinPiece { dataId = b.dataId, cell = b.cell, size = Math.Max(1, b.size), dir = b.dir, level = b.level });
        }

        LoseStorage(cratePermille, record.crate);
        Regions.SetRuins(record);
        return record;
    }
}
