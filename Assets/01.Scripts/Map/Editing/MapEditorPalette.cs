using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 에디터 팔레트 — 층마다 칠할 값 목록. 전부 데이터에서 만든다(새 바닥·유닛·재료·소대·상자 = 에셋만 더하면 뜬다).
///
/// | 층 | 항목 |
/// |---|---|
/// | 바닥 | <see cref="FloorDatabaseSO"/> 기본 + 목록(Id 겹치면 앞 것) |
/// | 벽 | <see cref="TerrainType"/> 중 칠할 수 있는 것(Block 빼고) |
/// | 광석 | 아이템 표의 <see cref="MaterialDataSO"/> 전부 |
/// | 표시 | 출격·탈출·거점·상호작용 · 적(<see cref="UnitDataSO"/>마다) · 소대·상자(<see cref="MapRefCatalogSO"/>) |
///
/// 적 수·보스는 항목이 아니라 화면 값(<see cref="MapEditorController.EnemyCount"/>·<see cref="MapEditorController.Boss"/>)으로 붙인다.
/// </summary>
public static class MapEditorPalette
{
    public struct Entry
    {
        public string Name;
        public string Sub;
        public Sprite Icon;
        public Color Swatch;
        public MapPaint Paint;
    }

    public static void Build(MapLayerType layer, List<Entry> into)
    {
        into.Clear();
        switch (layer)
        {
            case MapLayerType.Floor: AddFloors(into); break;
            case MapLayerType.Terrain: AddTerrains(into); break;
            case MapLayerType.Ore: AddOres(into); break;
            case MapLayerType.Marker: AddMarkers(into); break;
        }
    }

    /// <summary>칠 값이 이 항목인가 — 스포이트 뒤 팔레트 줄 고르기. 적 수·보스는 안 본다.</summary>
    public static bool Matches(in Entry entry, in MapPaint paint)
    {
        if (entry.Paint.Layer != paint.Layer) return false;
        switch (paint.Layer)
        {
            case MapLayerType.Floor: return entry.Paint.Value == paint.Value;
            case MapLayerType.Terrain: return entry.Paint.Value == paint.Value && entry.Paint.Wall == paint.Wall;
            case MapLayerType.Ore: return entry.Paint.Ore == paint.Ore;
            default:
                MapMarker a = entry.Paint.Marker, b = paint.Marker;
                return a.Kind == b.Kind && a.Unit == b.Unit
                       && (a.Squad ?? string.Empty) == (b.Squad ?? string.Empty)
                       && (a.Crate ?? string.Empty) == (b.Crate ?? string.Empty);
        }
    }

    private static void AddFloors(List<Entry> into)
    {
        FloorDatabaseSO db = FloorDatabaseSO.Instance;
        if (db == null) return;
        var seen = new HashSet<byte>();
        AddFloor(into, seen, db.Default);
        for (int i = 0; i < db.Floors.Count; i++) AddFloor(into, seen, db.Floors[i]);
    }

    private static void AddFloor(List<Entry> into, HashSet<byte> seen, FloorDefSO floor)
    {
        if (floor == null || !seen.Add(floor.Id)) return;
        Sprite icon = floor.Sprites != null && floor.Sprites.Length > 0 ? floor.Sprites[0] : null;
        string name = string.IsNullOrEmpty(floor.DisplayName) ? floor.name : floor.DisplayName;
        into.Add(new Entry { Name = name, Sub = floor.Key, Icon = icon, Swatch = floor.MapColor, Paint = MapPaint.Floor(floor.Id) });
    }

    private static readonly (TerrainType Type, string Name, string Sub, Color Swatch)[] Terrains =
    {
        (TerrainType.Floor, "바닥", "걸을 수 있음", new Color(0.42f, 0.42f, 0.4f)),
        (TerrainType.OuterWall, "외벽", "안 부서짐", new Color(0.18f, 0.19f, 0.22f)),
        (TerrainType.WeakWall, "약한 벽", "드릴로 부숨", new Color(0.45f, 0.33f, 0.22f)),
        (TerrainType.Chasm, "구렁", "착지 불가", new Color(0.05f, 0.06f, 0.1f)),
        (TerrainType.Empty, "빈칸", "막힘·안 그림", new Color(0f, 0f, 0f)),
    };

    /// <summary>지형 이름(팔레트·상태 줄 같은 키).</summary>
    public static string TerrainName(TerrainType type)
    {
        for (int i = 0; i < Terrains.Length; i++)
            if (Terrains[i].Type == type) return Localization.Get("ui.mapEditor.terrain." + type, Terrains[i].Name);
        return type.ToString();
    }

    /// <summary>표시 종류 이름 — 적·상자는 팔레트 부제 키("적"·"상자")를 쓴다.</summary>
    public static string MarkerKindName(MapMarkerType kind) => kind switch
    {
        MapMarkerType.Spawn => Localization.Get("ui.mapEditor.marker.Spawn", "출격"),
        MapMarkerType.Extraction => Localization.Get("ui.mapEditor.marker.Extraction", "탈출"),
        MapMarkerType.Stronghold => Localization.Get("ui.mapEditor.marker.Stronghold", "거점"),
        MapMarkerType.Interact => Localization.Get("ui.mapEditor.marker.Interact", "상호작용"),
        MapMarkerType.CoreSite => Localization.Get("ui.mapEditor.marker.CoreSite", "핵심 자리"),
        MapMarkerType.Enemy => Localization.Get("ui.mapEditor.marker.Enemy.sub", "적"),
        MapMarkerType.Crate => Localization.Get("ui.mapEditor.marker.Crate.sub", "상자"),
        _ => kind.ToString(),
    };

    private static void AddTerrains(List<Entry> into)
    {
        for (int i = 0; i < Terrains.Length; i++)
        {
            MapPaint paint = MapPaint.Terrain(Terrains[i].Type);
            if (!MapDocument.CanPaint(paint)) continue;
            if (Terrains[i].Type == TerrainType.Empty) continue; // 빈칸은 팔레트에 안 둔다(사용자 2026-12-27) — 이름(상태 줄)만. 스포이트로 집으면 칠할 수는 있음
            string key = "ui.mapEditor.terrain." + Terrains[i].Type;
            into.Add(new Entry { Name = Localization.Get(key, Terrains[i].Name), Sub = Localization.Get(key + ".sub", Terrains[i].Sub), Swatch = Terrains[i].Swatch, Paint = paint });
            if (Terrains[i].Type == TerrainType.WeakWall) AddWalls(into); // 기본 벽 둘 뒤에 표의 벽 모양
        }
    }

    /// <summary>벽 모양 표(<see cref="WallDatabaseSO"/>)의 기본 아닌 것 — 칠하면 그 판정 + 그 모양. 기본 둘(Id 0·1)은 위 외벽·약한 벽 줄.</summary>
    private static void AddWalls(List<Entry> into)
    {
        WallDatabaseSO db = WallDatabaseSO.Instance;
        if (db == null) return;
        var seen = new HashSet<byte> { WallDatabaseSO.DefaultOuterId, WallDatabaseSO.DefaultWeakId };
        for (int i = 0; i < db.Walls.Count; i++)
        {
            WallDefSO wall = db.Walls[i];
            if (wall == null || !seen.Add(wall.Id)) continue;
            Sprite icon = wall.Sprites != null && wall.Sprites.Length > 0 ? wall.Sprites[0] : null;
            string name = string.IsNullOrEmpty(wall.DisplayName) ? wall.name : wall.DisplayName;
            into.Add(new Entry { Name = name, Sub = TerrainName(wall.Terrain), Icon = icon, Swatch = wall.MapColor, Paint = MapPaint.Terrain(wall.Terrain, wall.Id) });
        }
    }

    private static void AddOres(List<Entry> into)
    {
        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        if (db == null) return;
        for (int i = 0; i < db.All.Count; i++)
            if (db.All[i] is MaterialDataSO material && material.IsRegistered)
                into.Add(new Entry { Name = material.DisplayName, Sub = "#" + material.Id, Icon = material.IconSprite, Swatch = MapEditorMarkers.OreColor(material.Id), Paint = MapPaint.OreOf(material.Id) });
    }

    private static void AddMarkers(List<Entry> into)
    {
        AddMarker(into, Localization.Get("ui.mapEditor.marker.Spawn", "출격"), Localization.Get("ui.mapEditor.marker.Spawn.sub", "기체가 내리는 자리"), MapMarker.Of(MapMarkerType.Spawn));
        AddMarker(into, Localization.Get("ui.mapEditor.marker.Extraction", "탈출"), Localization.Get("ui.mapEditor.marker.Extraction.sub", "귀환 지점"), MapMarker.Of(MapMarkerType.Extraction));
        AddMarker(into, Localization.Get("ui.mapEditor.marker.Stronghold", "거점"), Localization.Get("ui.mapEditor.marker.Stronghold.sub", "적 거점"), MapMarker.Of(MapMarkerType.Stronghold));
        AddMarker(into, Localization.Get("ui.mapEditor.marker.Interact", "상호작용"), Localization.Get("ui.mapEditor.marker.Interact.sub", "조사·장치"), MapMarker.Of(MapMarkerType.Interact));
        AddMarker(into, Localization.Get("ui.mapEditor.marker.CoreSite", "핵심 자리"), Localization.Get("ui.mapEditor.marker.CoreSite.sub", "확보 때 거점 핵심"), MapMarker.Of(MapMarkerType.CoreSite));

        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        if (db != null)
            for (int i = 0; i < db.All.Count; i++)
                if (db.All[i] is UnitDataSO unit && unit.IsRegistered)
                    into.Add(new Entry { Name = unit.DisplayName, Sub = Localization.Get("ui.mapEditor.marker.Enemy.sub", "적"), Icon = unit.IconSprite, Swatch = SwatchOf(MapMarker.Enemy(unit.Id)), Paint = MapPaint.MarkerOf(MapMarker.Enemy(unit.Id)) });

        MapRefCatalogSO catalog = MapRefCatalogSO.Instance;
        if (catalog == null) return;
        for (int i = 0; i < catalog.Squads.Count; i++)
            if (!string.IsNullOrEmpty(catalog.Squads[i].key))
                AddMarker(into, catalog.Squads[i].key, Localization.Get("ui.mapEditor.marker.Squad.sub", "소대"), MapMarker.SquadOf(catalog.Squads[i].key));
        for (int i = 0; i < catalog.Crates.Count; i++)
            if (!string.IsNullOrEmpty(catalog.Crates[i].key))
                AddMarker(into, catalog.Crates[i].key, Localization.Get("ui.mapEditor.marker.Crate.sub", "상자"), MapMarker.CrateOf(catalog.Crates[i].key));
    }

    private static void AddMarker(List<Entry> into, string name, string sub, MapMarker marker) =>
        into.Add(new Entry { Name = name, Sub = sub, Swatch = SwatchOf(marker), Paint = MapPaint.MarkerOf(marker) });

    /// <summary>칸 위 임시 도형·미니맵 점과 같은 색.</summary>
    private static Color SwatchOf(MapMarker marker)
    {
        MapEditorMarkers.ShapeOf(marker, out _, out _, out Color color);
        return color;
    }
}
