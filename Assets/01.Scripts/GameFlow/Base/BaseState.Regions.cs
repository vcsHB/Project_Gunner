using System;
using System.Collections.Generic;

/// <summary>
/// 지역 탐사 기록 — 칸마다 밝혔는가(비트). 필드 미니맵(<see cref="HudFieldMinimap"/>)이 밝히는 그대로 여기 적는다 → 판이 끝나도 남고, 행성 지도의 미리보기·탐사도가 된다.
/// 기지 것(<see cref="BaseState.Regions"/>) — 협동에서는 주둔지 주인 기준으로 함께 쌓는다.
/// 맵 땅이 바뀌면(크기·지형 해시 <see cref="RegionRecord.mapHash"/>) 그 지역 기록은 처음부터.
/// </summary>
[Serializable]
public sealed class RegionState
{
    /// <summary>출격 지도에서 고른 지역. 0 = 처음 열린 지역.</summary>
    public int selectedId;

    public List<RegionRecord> records = new();

    /// <summary>잃은 확보 지역의 폐허(<see cref="RuinsRecord"/>). 지역마다 하나. 없던 저장 = 빈 목록(덧붙인 필드, Version 유지).</summary>
    public List<RuinsRecord> ruins = new();

    public RuinsRecord FindRuins(int regionId)
    {
        if (ruins == null) return null;
        for (int i = 0; i < ruins.Count; i++)
            if (ruins[i] != null && ruins[i].regionId == regionId) return ruins[i];
        return null;
    }

    /// <summary>그 지역 폐허를 새로 적는다. 있던 것의 상자에 남은 것은 새 상자로 옮긴다(개체 번호 그대로).</summary>
    public void SetRuins(RuinsRecord record)
    {
        ruins ??= new List<RuinsRecord>();
        RuinsRecord old = FindRuins(record.regionId);
        if (old != null && old != record && old.crate != null)
        {
            record.crate.AddRange(old.crate);
            old.crate.Clear();
        }
        RemoveRuins(record.regionId);
        ruins.Add(record);
    }

    /// <summary>그 지역 폐허를 지운다. 상자에 남은 개체는 레지스트리에서 놓는다.</summary>
    public bool RemoveRuins(int regionId)
    {
        if (ruins == null) return false;
        for (int i = 0; i < ruins.Count; i++)
        {
            RuinsRecord r = ruins[i];
            if (r == null || r.regionId != regionId || r.crate == null) continue;
            for (int k = 0; k < r.crate.Count; k++)
                if (r.crate[k].HasInstance) ItemInstanceRegistry.Release(r.crate[k].instanceId);
            r.crate.Clear();
        }
        return ruins.RemoveAll(r => r == null || r.regionId == regionId) > 0;
    }

    /// <summary>폐허 상자들이 가리키는 개체 번호(저장·비춤에 함께 싣는다).</summary>
    public void CollectIds(ICollection<uint> into)
    {
        if (ruins == null) return;
        for (int i = 0; i < ruins.Count; i++)
        {
            if (ruins[i]?.crate == null) continue;
            for (int k = 0; k < ruins[i].crate.Count; k++)
                if (ruins[i].crate[k].HasInstance) into.Add(ruins[i].crate[k].instanceId);
        }
    }

    public RegionRecord Find(int regionId)
    {
        for (int i = 0; i < records.Count; i++)
            if (records[i].regionId == regionId) return records[i];
        return null;
    }

    /// <summary>그 맵에 맞는 기록. 없거나 땅이 다르면(<see cref="RegionRecord.Matches"/>) 새로.</summary>
    public RegionRecord Prepare(int regionId, MapDataSO map)
    {
        RegionRecord record = Find(regionId);
        int cells = map.Width * map.Height;
        if (record != null && record.Matches(map) && record.seen.Count == (cells + 31) / 32)
        {
            record.mapHash = map.LayoutHash; // 해시 없던 옛 기록(0)은 크기가 맞으면 이어 쓴다
            return record;
        }

        if (record == null)
        {
            record = new RegionRecord { regionId = regionId };
            records.Add(record);
        }

        record.width = map.Width;
        record.height = map.Height;
        record.mapHash = map.LayoutHash;
        record.seen.Clear();
        for (int i = 0; i < (cells + 31) / 32; i++) record.seen.Add(0);
        record.seenCount = 0;
        record.totalCount = 0;

        byte[] terrain = map.Terrain;
        for (int i = 0; i < terrain.Length; i++)
            if (terrain[i] != (byte)TerrainType.Empty) record.totalCount++;

        return record;
    }

    /// <summary>탐사도(천분율). 기록이 없으면 0.</summary>
    public int ExplorePermille(int regionId)
    {
        RegionRecord record = Find(regionId);
        return record == null || record.totalCount <= 0 ? 0 : (int)((long)record.seenCount * 1000 / record.totalCount);
    }
}

[Serializable]
public sealed class RegionRecord
{
    public int regionId;
    public int width;
    public int height;

    /// <summary>기록할 때 맵의 <see cref="MapDataSO.LayoutHash"/>. 0 = 해시 전 옛 기록(크기만 본다).</summary>
    public int mapHash;

    /// <summary>이 기록이 그 맵의 것인가 — 크기와 지형 해시(옛 기록 0은 크기만).</summary>
    public bool Matches(MapDataSO map) =>
        map != null && width == map.Width && height == map.Height && (mapHash == 0 || mapHash == map.LayoutHash);

    /// <summary>칸 i의 비트 = seen[i / 32]의 (i % 32)번째.</summary>
    public List<int> seen = new();

    /// <summary>밝힌 칸 중 빈 칸(<see cref="TerrainType.Empty"/>)이 아닌 수 — 탐사도의 분자.</summary>
    public int seenCount;

    /// <summary>빈 칸이 아닌 칸 수 — 분모.</summary>
    public int totalCount;

    public bool IsSeen(int index) => InRange(index) && (seen[index >> 5] & (1 << (index & 31))) != 0;

    // 크기를 모르는 기록(width = 0)은 비트 수까지만 본다.
    private bool InRange(int index) => index >= 0 && (index >> 5) < seen.Count && (width <= 0 || index < width * height);

    /// <summary>밝힌다. 새로 밝혔으면 true. <paramref name="counts"/> = 탐사도에 셈(빈 칸이 아님).</summary>
    public bool Mark(int index, bool counts)
    {
        if (!InRange(index) || IsSeen(index)) return false;

        seen[index >> 5] |= 1 << (index & 31);
        if (counts) seenCount++;
        return true;
    }
}

public sealed partial class BaseState
{
    public RegionState Regions { get; private set; } = new();

    /// <summary>지금 목적지. 고른 것이 없거나 잠겼으면 처음 열린 지역.</summary>
    public RegionDataSO SelectedRegion
    {
        get
        {
            RegionDataSO picked = RegionDatabaseSO.Find(Regions.selectedId);
            return picked != null && picked.IsOpen ? picked : RegionDatabaseSO.FirstOpen();
        }
    }
}
