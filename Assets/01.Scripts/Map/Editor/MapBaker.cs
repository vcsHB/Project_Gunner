using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 타일맵 → <see cref="MapDataSO"/>. 오류가 있으면 쓰지 않는다(전에 구운 것이 남는다).
/// <c>Tools/Map/Bake</c> = 열린 프리팹, 없으면 고른 것, 없으면 <c>03.Prefabs/Map</c>의 전부.
/// </summary>
public static class MapBaker
{
    private const string Folder = "Assets/03.Prefabs/Map";

    [MenuItem("Tools/Map/Bake")]
    public static void BakeMenu()
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.prefabContentsRoot.TryGetComponent(out MapAuthoring opened)) { Bake(opened); return; }

        if (Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInParent<MapAuthoring>() is { } selected) { Bake(selected); return; }

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
        {
            MapAuthoring map = AssetDatabase.LoadAssetAtPath<MapAuthoring>(AssetDatabase.GUIDToAssetPath(guid));
            if (map != null) Bake(map);
        }
    }

    public static bool Bake(MapAuthoring source)
    {
        if (source.Output == null || source.Terrain == null)
        {
            Debug.LogError($"[Map] {source.name}: 지형 층이나 출력 에셋이 비어 있다", source);
            return false;
        }

        MapDataSO baked = ScriptableObject.CreateInstance<MapDataSO>();
        try
        {
            Collect(source, baked);

            List<string> errors = new(), warnings = new();
            MapValidator.Validate(baked, errors, warnings);

            for (int i = 0; i < warnings.Count; i++) Debug.LogWarning($"[Map] {source.name}: {warnings[i]}", source.Output);

            if (errors.Count > 0)
            {
                StringBuilder text = new($"[Map] {source.name}: 굽지 않았다\n");
                foreach (string e in errors) text.Append("- ").AppendLine(e);
                Debug.LogError(text.ToString(), source);
                return false;
            }

            string name = source.Output.name;
            EditorUtility.CopySerialized(baked, source.Output);
            source.Output.name = name;
            EditorUtility.SetDirty(source.Output);
            AssetDatabase.SaveAssetIfDirty(source.Output);

            Debug.Log($"[Map] {source.name}: {baked.Width}×{baked.Height}, 출격 {baked.Spawns.Count}, 탈출 {baked.Extractions.Count}, 적 자리 {baked.Enemies.Count}, 광석 {baked.Ores.Count}, 상자 {baked.Crates.Count}", source.Output);
            return true;
        }
        finally
        {
            Object.DestroyImmediate(baked);
        }
    }

    private static void Collect(MapAuthoring source, MapDataSO target)
    {
        Tilemap terrain = source.Terrain;
        terrain.CompressBounds();
        BoundsInt bounds = terrain.cellBounds;
        int w = bounds.size.x, h = bounds.size.y;
        byte[] cells = new byte[w * h];

        foreach (Vector3Int p in bounds.allPositionsWithin)
            if (terrain.GetTile(p) is TerrainTile tile)
                cells[(p.y - bounds.yMin) * w + p.x - bounds.xMin] = (byte)tile.terrain;

        Vector2Int origin = new(bounds.xMin, bounds.yMin);
        List<Vector2Int> spawns = new(), extractions = new(), strongholds = new(), interacts = new();
        List<MapDataSO.EnemySpot> enemies = new();
        List<MapDataSO.OreSpot> ores = new();
        List<MapDataSO.CrateSpot> crates = new();

        if (source.Resources != null)
            foreach (Vector3Int p in source.Resources.cellBounds.allPositionsWithin)
                if (source.Resources.GetTile(p) is ResourceTile ore)
                    ores.Add(new MapDataSO.OreSpot { cell = (Vector2Int)p - origin, ore = ore.ore });

        if (source.Markers != null)
            foreach (Vector3Int p in source.Markers.cellBounds.allPositionsWithin)
            {
                Vector2Int cell = (Vector2Int)p - origin;
                switch (source.Markers.GetTile(p))
                {
                    case CrateTile crate:
                        if (crate.crate == null) Debug.LogWarning($"[MapBaker] {source.name} {p}: 상자 타일 '{crate.name}'에 상자 프리팹이 없다 — 빠진다", crate);
                        crates.Add(new MapDataSO.CrateSpot { cell = cell, crate = crate.crate });
                        break;
                    // 그냥 MarkerTile에 Crate를 고르면 프리팹이 없어 아무것도 안 놓인다 — CrateTile을 써야 한다.
                    case MarkerTile { marker: MarkerTile.MarkerType.Crate } plain:
                        Debug.LogWarning($"[MapBaker] {source.name} {p}: '{plain.name}'은 상자 표시만 있고 CrateTile이 아니다 — 무시", plain);
                        break;
                    case BossTile boss: enemies.Add(new MapDataSO.EnemySpot { cell = cell, unit = boss.boss, count = 1, boss = true }); break;
                    case MarkerTile { marker: MarkerTile.MarkerType.Spawn }: spawns.Add(cell); break;
                    case MarkerTile { marker: MarkerTile.MarkerType.Extraction }: extractions.Add(cell); break;
                    case MarkerTile { marker: MarkerTile.MarkerType.Stronghold }: strongholds.Add(cell); break;
                    case MarkerTile { marker: MarkerTile.MarkerType.Interact }: interacts.Add(cell); break;
                    case EnemyTile enemy: enemies.Add(new MapDataSO.EnemySpot { cell = cell, unit = enemy.unit, count = enemy.count }); break;
                    case SquadTile squad: enemies.Add(new MapDataSO.EnemySpot { cell = cell, squad = squad.squad, count = 1 }); break;
                }
            }

        // 타일맵에는 바닥 층이 없다 — 이미 있는 바닥(같은 크기)을 넘겨 굽기가 지우지 않게.
        MapDataSO old = source.Output;
        byte[] floor = old != null && old.HasFloor && old.Width == w && old.Height == h ? (byte[])old.Floor.Clone() : null;
        target.Write(source.DisplayName, w, h, origin, cells, spawns, extractions, enemies, ores, strongholds, interacts, crates, floor);
    }
}

[CustomEditor(typeof(MapAuthoring))]
public class MapAuthoringEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        if (GUILayout.Button("굽기", GUILayout.Height(28f))) MapBaker.Bake((MapAuthoring)target);
    }
}
