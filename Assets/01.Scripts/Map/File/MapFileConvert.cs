using System.Collections.Generic;
using UnityEngine;

/// <summary>맵 파일의 안정 Id ↔ 에셋. 기본은 <see cref="MapRefs"/>(전역 표), 시험은 가짜로.</summary>
public interface IMapRefResolver
{
    UnitDataSO Unit(uint id);
    MaterialDataSO Ore(uint id);
    SquadDataSO Squad(string key);
    FieldCrate Crate(string key);
    string KeyOf(SquadDataSO squad);
    string KeyOf(FieldCrate crate);

    /// <summary>바닥 표에 이 Id가 있다(기본 0 포함).</summary>
    bool HasFloor(byte id);

    bool TryFloorByKey(string key, out byte id);
    string FloorKey(byte id);
}

/// <summary>전역 표로 찾기 — 아이템(<see cref="ItemDatabaseSO"/>)·바닥(<see cref="FloorDatabaseSO"/>)·소대·상자(<see cref="MapRefCatalogSO"/>).</summary>
public class MapRefs : IMapRefResolver
{
    public static readonly MapRefs Default = new();

    public UnitDataSO Unit(uint id) => Item(id) as UnitDataSO;
    public MaterialDataSO Ore(uint id) => Item(id) as MaterialDataSO;

    public SquadDataSO Squad(string key) => MapRefCatalogSO.Instance != null ? MapRefCatalogSO.Instance.FindSquad(key) : null;
    public FieldCrate Crate(string key) => MapRefCatalogSO.Instance != null ? MapRefCatalogSO.Instance.FindCrate(key) : null;
    public string KeyOf(SquadDataSO squad) => MapRefCatalogSO.Instance != null ? MapRefCatalogSO.Instance.KeyOf(squad) : null;
    public string KeyOf(FieldCrate crate) => MapRefCatalogSO.Instance != null ? MapRefCatalogSO.Instance.KeyOf(crate) : null;

    public bool HasFloor(byte id)
    {
        FloorDatabaseSO db = FloorDatabaseSO.Instance;
        if (db == null) return id == 0;
        FloorDefSO def = db.Find(id);
        return def != null && def.Id == id;
    }

    public bool TryFloorByKey(string key, out byte id)
    {
        FloorDefSO def = FloorDatabaseSO.Instance != null ? FloorDatabaseSO.Instance.FindByKey(key) : null;
        id = def != null ? def.Id : (byte)0;
        return def != null;
    }

    public string FloorKey(byte id)
    {
        FloorDatabaseSO db = FloorDatabaseSO.Instance;
        FloorDefSO def = db != null ? db.Find(id) : null;
        return def != null && def.Id == id ? def.Key : null;
    }

    private static ItemDataSO Item(uint id)
    {
        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        return id != 0 && db != null && db.TryGet(id, out ItemDataSO item) ? item : null;
    }
}

/// <summary>
/// 맵 파일 데이터 ↔ 실행용 <see cref="MapDataSO"/>. 게임은 SO만 읽는다(<see cref="FieldMap.Load"/> 그대로) — 파일이 주인, SO는 그릇.
/// 모르는 Id(지운 유닛·다른 판 바닥 등)는 빼거나 기본으로 바꾸고 경고.
/// </summary>
public static class MapFileConvert
{
    /// <summary>파일 데이터 → 새 SO(CreateInstance — 다 쓰면 부른 쪽이 Destroy).</summary>
    public static MapDataSO ToMap(MapFileData data, IMapRefResolver refs = null, List<string> warnings = null)
    {
        refs ??= MapRefs.Default;
        int cells = data.CellCount;

        byte[] floor = null;
        if (data.Floor != null && data.Floor.Length == cells && cells > 0)
        {
            // Id마다 한 번 — 파일의 키가 이 판 표에 있으면 그 Id, 없으면 Id 그대로(표에 있을 때), 아니면 기본 0.
            var remap = new int[256];
            for (int i = 0; i < 256; i++) remap[i] = -1;
            floor = new byte[cells];
            for (int i = 0; i < cells; i++)
            {
                byte id = data.Floor[i];
                if (remap[id] < 0) remap[id] = ResolveFloor(id, data, refs, warnings);
                floor[i] = (byte)remap[id];
            }
        }

        var enemies = new List<MapDataSO.EnemySpot>();
        foreach (MapFileData.EnemySpot e in data.Enemies)
        {
            var spot = new MapDataSO.EnemySpot { cell = e.Cell, count = MapFile.ClampEnemyCount(e.Count), boss = e.Boss };
            if (!string.IsNullOrEmpty(e.Squad))
            {
                spot.squad = refs.Squad(e.Squad);
                if (spot.squad == null) { Warn(warnings, $"모르는 소대 '{e.Squad}' {e.Cell} — 뺌"); continue; }
            }
            else
            {
                spot.unit = refs.Unit(e.Unit);
                if (spot.unit == null) { Warn(warnings, $"모르는 유닛 Id {e.Unit} {e.Cell} — 뺌"); continue; }
            }
            enemies.Add(spot);
        }

        var ores = new List<MapDataSO.OreSpot>();
        foreach (MapFileData.OreSpot o in data.Ores)
        {
            MaterialDataSO ore = refs.Ore(o.Ore);
            if (ore == null) { Warn(warnings, $"모르는 광석 Id {o.Ore} {o.Cell} — 뺌"); continue; }
            ores.Add(new MapDataSO.OreSpot { cell = o.Cell, ore = ore });
        }

        var crates = new List<MapDataSO.CrateSpot>();
        foreach (MapFileData.CrateSpot c in data.Crates)
        {
            FieldCrate crate = refs.Crate(c.Crate);
            if (crate == null) { Warn(warnings, $"모르는 상자 '{c.Crate}' {c.Cell} — 뺌"); continue; }
            crates.Add(new MapDataSO.CrateSpot { cell = c.Cell, crate = crate });
        }

        var map = ScriptableObject.CreateInstance<MapDataSO>();
        map.name = string.IsNullOrEmpty(data.Name) ? "Map_File" : data.Name;
        map.Write(data.Name, data.Width, data.Height, data.Origin, (byte[])data.Terrain.Clone(),
            new List<Vector2Int>(data.Spawns), new List<Vector2Int>(data.Extractions), enemies, ores,
            new List<Vector2Int>(data.Strongholds), new List<Vector2Int>(data.Interacts), crates, floor);
        map.SetSquadPatrol(data.SquadPatrolShape, data.SquadPatrolRadius);
        return map;
    }

    /// <summary>SO → 파일 데이터(옮기기·내보내기). 표에 없는 것(Id 없는 유닛·카탈로그에 없는 소대·상자)은 빼고 경고.</summary>
    public static MapFileData FromMap(MapDataSO map, IMapRefResolver refs = null, List<string> warnings = null)
    {
        refs ??= MapRefs.Default;
        var data = new MapFileData
        {
            Name = map.DisplayName ?? string.Empty,
            Width = map.Width,
            Height = map.Height,
            Origin = map.Origin,
            SquadPatrolShape = map.SquadPatrolShape,
            SquadPatrolRadius = map.SquadPatrolRadius,
            Terrain = (byte[])map.Terrain.Clone(),
            Floor = map.HasFloor ? (byte[])map.Floor.Clone() : System.Array.Empty<byte>(),
        };

        if (map.HasFloor)
        {
            var used = new bool[256];
            for (int i = 0; i < data.Floor.Length; i++) used[data.Floor[i]] = true;
            for (int id = 0; id < 256; id++)
            {
                if (!used[id]) continue;
                string key = refs.FloorKey((byte)id);
                if (!string.IsNullOrEmpty(key)) data.FloorKeys[(byte)id] = key;
                else Warn(warnings, $"바닥 Id {id}가 표에 없다 — 키 없이 Id만 씀");
            }
        }

        data.Spawns.AddRange(map.Spawns);
        data.Extractions.AddRange(map.Extractions);
        data.Strongholds.AddRange(map.Strongholds);
        data.Interacts.AddRange(map.Interacts);

        foreach (MapDataSO.EnemySpot e in map.Enemies)
        {
            var spot = new MapFileData.EnemySpot { Cell = e.cell, Count = MapFile.ClampEnemyCount(e.count), Boss = e.boss, Squad = string.Empty };
            if (e.squad != null)
            {
                spot.Squad = refs.KeyOf(e.squad);
                if (string.IsNullOrEmpty(spot.Squad)) { Warn(warnings, $"소대 {e.squad.name}가 카탈로그에 없다 {e.cell} — 뺌"); continue; }
            }
            else if (e.unit != null && e.unit.IsRegistered) spot.Unit = e.unit.Id;
            else { Warn(warnings, $"유닛 없음·Id 없음 {e.cell} — 뺌"); continue; }
            data.Enemies.Add(spot);
        }

        foreach (MapDataSO.OreSpot o in map.Ores)
        {
            if (o.ore == null || !o.ore.IsRegistered) { Warn(warnings, $"광석 없음·Id 없음 {o.cell} — 뺌"); continue; }
            data.Ores.Add(new MapFileData.OreSpot { Cell = o.cell, Ore = o.ore.Id });
        }

        foreach (MapDataSO.CrateSpot c in map.Crates)
        {
            string key = refs.KeyOf(c.crate);
            if (string.IsNullOrEmpty(key)) { Warn(warnings, $"상자 {(c.crate != null ? c.crate.name : "없음")}가 카탈로그에 없다 {c.cell} — 뺌"); continue; }
            data.Crates.Add(new MapFileData.CrateSpot { Cell = c.cell, Crate = key });
        }

        return data;
    }

    /// <summary>파일 바닥 Id → 이 판 바닥 Id. 키로 먼저, 없으면 Id가 표에 있으면 그대로, 아니면 0 + 경고. 실행 변환과 맵 문서가 같이 쓴다.</summary>
    internal static int ResolveFloor(byte id, MapFileData data, IMapRefResolver refs, List<string> warnings)
    {
        if (data.FloorKeys.TryGetValue(id, out string key))
        {
            if (refs.TryFloorByKey(key, out byte byKey)) return byKey;
            Warn(warnings, $"모르는 바닥 키 '{key}'(Id {id}) — 기본 바닥으로");
            return 0;
        }

        if (refs.HasFloor(id)) return id;
        Warn(warnings, $"모르는 바닥 Id {id} — 기본 바닥으로");
        return 0;
    }

    private static void Warn(List<string> warnings, string message) => warnings?.Add(message);
}
