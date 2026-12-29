using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 필드의 폐허(C-6) — 잃은 확보 지역(<see cref="RuinsRecord"/>)에 들어오면 건물 자리를 약한 벽(<see cref="TerrainType.WeakWall"/>)으로 세우고 핵심 자리 아래 상자를 놓는다.
/// 벽 역할만 — 기체·적·탄·시야를 막고 드릴로 깬다. 적·출격·탈출·상자·광석 자리 둘레(<see cref="KeepClear"/>)는 비운다(끼임).
/// 재확보(<see cref="CaptureQuest.Recapture"/>): 핵심을 놓기 직전 벽을 걷고(<see cref="ClearWalls"/>) 핵심 뒤 부서진 건물로 되살린다(<see cref="RestoreBuildings"/>).
/// <see cref="FieldSiteHost"/>가 붙인다. 맵을 다시 깔면(새 판) 다시 세운다. 협동 게스트는 호스트 격자를 받는다(C-8).
/// </summary>
public class FieldRuins : MonoBehaviour
{
    public const int KeepClear = 3;

    public static FieldRuins Current { get; private set; }

    private readonly List<Vector2Int> _walls = new();
    private LootContainer _crate;
    private RuinsRecord _record;

    /// <summary>이 판에 세운 벽 칸 수(확인용).</summary>
    public int WallCount => _walls.Count;

    public LootContainer Crate => _crate;

    /// <summary>이 맵 지역의 폐허 기록. 없으면 null.</summary>
    public static RuinsRecord RecordHere
    {
        get
        {
            int regionId = FieldSiteHost.RegionId;
            return regionId == SiteState.GarrisonId || BaseState.Current == null ? null : BaseState.Current.Regions.FindRuins(regionId);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    private void Awake() => Current = this;

    private void Start()
    {
        if (FieldMap.Current != null) FieldMap.Current.OnLoadedEvent += HandleMapLoaded;
    }

    private void OnDestroy()
    {
        if (FieldMap.Current != null) FieldMap.Current.OnLoadedEvent -= HandleMapLoaded;
        if (Current == this) Current = null;
    }

    // 다시 깔았다 — 땅은 .gmap 그대로라 세운 벽은 없다. 상자는 새 판이면 ClearAll이 치웠다(맵 교체면 남아 있어 지우고 다시).
    private void HandleMapLoaded()
    {
        _walls.Clear();
        if (FieldSiteHost.Current != null && FieldSiteHost.Current.IsEnabled) return;
        Apply();
    }

    /// <summary>폐허가 있으면 벽과 상자를 놓는다. 세운 벽 칸 수.</summary>
    public int Apply()
    {
        RuinsRecord record = RecordHere;
        FieldMap map = FieldMap.Current;
        if (record == null || map == null || map.Grid == null || map.Data == null || BaseAuthority.IsMirror || NetWorldTransport.IsJoined) return 0;

        MapGrid grid = map.Grid;
        HashSet<Vector2Int> keep = KeepClearCells(map.Data, grid);
        for (int p = 0; p < record.pieces.Count; p++)
        {
            RuinPiece piece = record.pieces[p];
            if (piece == null) continue;
            for (int y = 0; y < piece.size; y++)
            for (int x = 0; x < piece.size; x++)
            {
                Vector2Int cell = piece.cell + new Vector2Int(x, y);
                if (keep.Contains(cell) || grid.Get(cell) != TerrainType.Floor) continue;
                grid.Set(cell, TerrainType.WeakWall);
                _walls.Add(cell);
            }
        }

        SpawnCrate(record);
        return _walls.Count;
    }

    private static HashSet<Vector2Int> KeepClearCells(MapDataSO data, MapGrid grid)
    {
        HashSet<Vector2Int> keep = new();
        System.Action<Vector2Int> around = c =>
        {
            for (int dy = -KeepClear; dy <= KeepClear; dy++)
            for (int dx = -KeepClear; dx <= KeepClear; dx++)
                keep.Add(c + new Vector2Int(dx, dy));
        };

        for (int i = 0; i < data.Enemies.Count; i++) around(data.Enemies[i].cell);
        for (int i = 0; i < data.Spawns.Count; i++) around(data.Spawns[i]);
        for (int i = 0; i < data.Extractions.Count; i++) around(data.Extractions[i]);
        for (int i = 0; i < data.Crates.Count; i++) around(data.Crates[i].cell);
        for (int i = 0; i < data.Ores.Count; i++) keep.Add(data.Ores[i].cell);
        for (int i = 0; i < data.Interacts.Count; i++) around(data.Interacts[i]);

        // 폐허 상자 자리
        RuinsRecord record = RecordHere;
        if (record != null) around(record.crateCell);
        return keep;
    }

    /// <summary>이 폐허가 세운 벽 칸이다(걷으면 바닥).</summary>
    public bool IsRuinWall(Vector2Int cell) => _walls.Contains(cell);

    /// <summary>세운 벽을 걷는다(재확보로 핵심을 놓기 직전 — 격자가 벽을 읽기 전에).</summary>
    public void ClearWalls()
    {
        MapGrid grid = FieldMap.Current != null ? FieldMap.Current.Grid : null;
        if (grid != null)
            for (int i = 0; i < _walls.Count; i++)
                if (grid.Get(_walls[i]) == TerrainType.WeakWall) grid.Set(_walls[i], TerrainType.Floor);
        _walls.Clear();
    }

    /// <summary>폐허를 켜진 터의 부서진 건물로 되살린다(<see cref="BaseBuilder.RestoreRuin"/>). 되살린 수.</summary>
    public static int RestoreBuildings(BaseBuilder builder)
    {
        RuinsRecord record = RecordHere;
        if (record == null || builder == null) return 0;

        int restored = 0;
        for (int i = 0; i < record.pieces.Count; i++)
            if (builder.RestoreRuin(record.pieces[i])) restored++;
        return restored;
    }

    /// <summary>
    /// 재확보 끝 — 상자에 남은 것을 터 창고로 옮긴다. 다 옮기면 상자를 치우고 true(기록은 부르는 쪽이 지운다).
    /// 창고가 차서 남으면 상자와 기록(남은 것만)을 그대로 두고 false.
    /// </summary>
    public bool AbsorbCrate(Inventory storage)
    {
        if (_crate == null) return _record == null || _record.crate.Count == 0;

        Inventory inv = _crate.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            ItemStack stack = inv[i];
            if (stack.IsEmpty) continue;
            if (stack.HasInstance)
            {
                if (storage.AddStack(stack)) inv.RemoveAt(i, stack.count);
                continue;
            }
            int left = storage.Add(stack.itemId, stack.count);
            if (left < stack.count) inv.RemoveAt(i, stack.count - left);
        }

        if (inv.UsedSlots > 0) return false; // 남은 것 = 기록에도 남는다(HandleCrateChanged)

        Destroy(_crate.gameObject);
        _crate = null;
        _record = null;
        return true;
    }

    /// <summary>폐허 상자를 놓는다(핵심 자리). 빈 기록이면 없다. 꺼낸 만큼 기록도 준다.</summary>
    public void SpawnCrate(RuinsRecord record)
    {
        if (_crate != null) Destroy(_crate.gameObject);
        _crate = null;
        _record = record;

        FieldMap map = FieldMap.Current;
        if (record == null || record.crate.Count == 0 || map == null || map.Grid == null) return;

        Vector2 at = map.Grid.CellCenter(record.crateCell);
        FieldCrate prefab = null;
        for (int i = 0; i < map.Data.Crates.Count && prefab == null; i++) prefab = map.Data.Crates[i].crate;

        if (prefab != null)
        {
            FieldCrate crate = Instantiate(prefab, at, Quaternion.identity, transform);
            _crate = crate.Container;
        }
        else
        {
            GameObject go = new("RuinsCrate");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            _crate = go.AddComponent<LootContainer>();
        }

        _crate.name = "RuinsCrate";

        // 창고 절반이라 상자 칸(12)을 넘을 수 있다 — 필요한 칸만큼 늘린다.
        int slots = 0;
        for (int i = 0; i < record.crate.Count; i++)
        {
            ItemDataSO item = record.crate[i].Resolve();
            int max = item != null ? Mathf.Max(1, item.MaxStackCount) : 1;
            slots += (record.crate[i].count + max - 1) / max;
        }
        if (slots > _crate.Inventory.Capacity) _crate.Inventory.Resize(slots);

        _crate.Fill(record.crate);
        _crate.Inventory.OnSlotChangedEvent += HandleCrateChanged;
    }

    private void HandleCrateChanged(int _)
    {
        if (_crate == null || _record == null) return;

        _record.crate.Clear();
        Inventory inv = _crate.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
            if (!inv[i].IsEmpty) _record.crate.Add(inv[i]);
    }
}
