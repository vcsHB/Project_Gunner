using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 필드 씬의 확보 지역 기지 — 이 지역 터(<see cref="SiteState"/>)가 있으면 켜고 기지 오브젝트(<see cref="_base"/>: 격자·건설·드론·배치)를 연다.
/// 순서: <see cref="FieldMap"/>(-200, 맵 깔기) → 여기(-150, 터 켜기 + 기지 켜기) → 블록 생성기 Start(맵 광석 + 칸) → <see cref="BaseBuilder"/> Start(건물).
/// 판 도중 확보(치트, 뒤에 C-3 점령)는 <see cref="Enable"/>.
/// 씬을 떠날 때 주둔지 터로 돌리는 건 <see cref="SceneFlow"/>(로드 직전).
/// 블럭 차이(<see cref="SiteState.Blocks"/>) — 켤 때 <c>.gmap</c> 위에 입히고(<see cref="ApplyBlocks"/>), 떠날 때·저장 때 다시 적는다(<see cref="CaptureBlocks"/>).
/// </summary>
[DefaultExecutionOrder(-150)]
public class FieldSiteHost : MonoBehaviour
{
    [Tooltip("확보한 지역에서만 켜는 기지 — BaseGrid(필드 맵 모드)·BaseBuilder·BuildPlacementController. 씬에서는 꺼 둔다.")]
    [SerializeField] private GameObject _base;

    public static FieldSiteHost Current { get; private set; }

    /// <summary>꺼져 있어도 찾는다 — 터를 켜기 전에 카탈로그를 볼 때(확보 퀘스트 비용).</summary>
    public BaseBuilder Builder => _base != null ? _base.GetComponentInChildren<BaseBuilder>(true) : null;

    /// <summary>기지가 켜졌다(씬 시작 또는 판 도중 확보).</summary>
    public static event Action OnEnabledEvent;

    public bool IsEnabled => _base != null && _base.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnEnabledEvent = null;
    }

    private void Awake()
    {
        Current = this;
        if (_base != null && _base.activeSelf) _base.SetActive(false);
        FieldRuins ruins = gameObject.AddComponent<FieldRuins>();

        int regionId = RegionId;
        if (regionId == SiteState.GarrisonId) return;
        if (BaseAuthority.IsMirror)
        {
            // 게스트(C-8) — 호스트가 이 터에 있어 스냅샷에 보냈으면 비춰 켠다. 블럭은 필드 동기화(D-7c)가, 터 상태는 비춤이.
            NetBaseTransport.OnMirrorAppliedEvent += HandleMirrorApplied;
            TryOpenMirror();
            return;
        }
        if (!BaseState.Current.HasSite(regionId))
        {
            ruins.Apply(); // 잃은 지역 — 폐허 벽·상자(C-6)
            return;
        }

        BaseState.Current.SetActiveSite(regionId);
        ApplyBlocks(); // 격자가 벽을 읽기 전에(BaseGrid는 켜질 때 맵을 묶는다)
        Open();
    }

    private void Start()
    {
        if (FieldMap.Current == null) return;
        FieldMap.Current.OnLayingEvent += HandleMapLaying;
        FieldMap.Current.OnLoadedEvent += HandleMapLoaded;
        if (IsEnabled) StartCoroutine(ArriveNextFrame());
    }

    // 확보 지역에 출격해 들어왔다(C-7) — 핵심 옆에 서고 적재함을 이 터 창고에 내린다. 기체·핵심 기록이 다 선 다음 프레임.
    private IEnumerator ArriveNextFrame()
    {
        yield return null;
        if (!IsEnabled || RegionId != BaseState.Current.ActiveSiteId) yield break;

        if (TryArrival(out Vector2 at)) FieldMap.Current.Teleport(at);

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || PlayerPilot.Local == null) yield break;
        long before = TotalCount(BaseState.Current.Storage);
        StorageRoute.UnloadCargo(mecha, PlayerPilot.Local.Profile);
        if (TotalCount(BaseState.Current.Storage) != before) // 칸 수로 보면 이미 있던 칸에 쌓인 것을 놓친다
            Toast.Show(Localization.Format("ui.site.unloaded", "적재함을 {0} 창고에 내렸습니다", FieldMap.Current.Region.DisplayName));
    }

    private static long TotalCount(Inventory inv)
    {
        long sum = 0;
        for (int i = 0; i < inv.Capacity; i++) sum += inv[i].IsEmpty ? 0 : inv[i].count;
        return sum;
    }

    private const int ArrivalSearchRings = 12;

    /// <summary>
    /// 이 터에 들어온 기체가 설 자리 — 타워(거점 핵심) 둘레를 한 겹씩 넓히며 걸을 수 있고(맵 땅) 아무것도 안 선(건물·격자 벽) 칸. 아래쪽 가운데에 가까운 것부터.
    /// 타워가 없거나 <see cref="ArrivalSearchRings"/>겹 안에 없으면 false.
    /// </summary>
    public bool TryArrival(out Vector2 position)
    {
        position = Vector2.zero;
        BuildingRecord tower = BaseState.Current.FindTower();
        BuildingDataSO data = tower != null && Builder != null ? Builder.FindData(tower.dataId) : null;
        MapGrid grid = FieldMap.Current != null ? FieldMap.Current.Grid : null;
        BuildGrid build = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        if (data == null || grid == null) return false;

        int size = Mathf.Max(1, data.Size);
        Vector2Int min = tower.cell;
        Vector2Int max = tower.cell + new Vector2Int(size - 1, size - 1);
        Vector2Int prefer = new(tower.cell.x + size / 2, tower.cell.y - 2); // 전처럼 아래 한 칸 띄운 자리

        for (int r = 1; r <= ArrivalSearchRings; r++)
        {
            bool found = false;
            Vector2Int best = Vector2Int.zero;
            int bestDist = int.MaxValue;
            for (int y = min.y - r; y <= max.y + r; y++)
            for (int x = min.x - r; x <= max.x + r; x++)
            {
                if (x != min.x - r && x != max.x + r && y != min.y - r && y != max.y + r) continue; // 이 겹의 테두리만
                Vector2Int cell = new(x, y);
                if (!IsStandable(grid, build, cell)) continue;
                int d = (cell - prefer).sqrMagnitude;
                if (d >= bestDist) continue;
                bestDist = d;
                best = cell;
                found = true;
            }

            if (!found) continue;
            position = grid.CellCenter(best);
            return true;
        }

        return false;
    }

    private static bool IsStandable(MapGrid grid, BuildGrid build, Vector2Int cell)
    {
        if (cell.x < 0 || cell.y < 0 || cell.x >= grid.Width || cell.y >= grid.Height) return false;
        TerrainType t = grid.Get(cell);
        if (t.IsWall() || t == TerrainType.Chasm) return false;
        if (build == null) return true;
        if (!build.IsInside(cell) || build.IsWallCell(cell)) return false;
        int owner = build[cell];
        return owner == BuildGrid.Empty || owner == BuildGrid.Reserved;
    }

    private void OnDestroy()
    {
        NetBaseTransport.OnMirrorAppliedEvent -= HandleMirrorApplied;
        if (FieldMap.Current != null)
        {
            FieldMap.Current.OnLayingEvent -= HandleMapLaying;
            FieldMap.Current.OnLoadedEvent -= HandleMapLoaded;
        }
        if (Current == this) Current = null;
    }

    // 다시 깔기 직전 — 지금까지 바뀐 블럭을 적는다(안 적으면 들어온 뒤 바꾼 것이 사라진다).
    private void HandleMapLaying() => CaptureBlocks();

    // 맵을 다시 깔았다(새 판·맵 교체 치트) — 마지막으로 적은 블럭 차이를 다시 입힌다.
    private void HandleMapLoaded()
    {
        if (IsEnabled && !BaseAuthority.IsMirror && RegionId == BaseState.Current.ActiveSiteId) ApplyBlocks();
    }

    /// <summary>터의 블럭 차이를 지금 맵에 입힌다. 쓴 칸 수.</summary>
    public int ApplyBlocks()
    {
        FieldMap map = FieldMap.Current;
        SiteState site = BaseState.Current.ActiveSite;
        if (map == null || map.Blocks == null || site == null || site.RegionId == SiteState.GarrisonId || site.Blocks.Count == 0) return 0;
        return MapBlockDiff.Apply(map.Blocks, null, site.Blocks, full: false, IsKnownItem);
    }

    /// <summary>지금 맵의 블럭 차이(처음 <c>.gmap</c>과 다른 칸 + 설치 블록)를 터에 적는다 — 씬을 떠나기 직전·저장 직전.</summary>
    public void CaptureBlocks()
    {
        if (!IsEnabled || BaseAuthority.IsMirror) return; // 게스트 블럭은 호스트 것
        FieldMap map = FieldMap.Current;
        SiteState site = BaseState.Current.ActiveSite;
        if (map == null || map.Blocks == null || map.Data == null || site == null || site.RegionId != RegionId) return;
        MapBlockDiff.CaptureFull(map.Blocks, map.Data.Terrain, site.Blocks);
    }

    private static bool IsKnownItem(uint id) => ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(id, out ItemDataSO _);

    /// <summary>지금 맵의 지역 Id. 지역이 없으면(대체 맵·시험 출격) 주둔지 Id.</summary>
    public static int RegionId
    {
        get
        {
            FieldMap map = FieldMap.Current;
            return map != null && map.Region != null ? map.Region.Id : SiteState.GarrisonId;
        }
    }

    /// <summary>
    /// 판 도중 확보 — 터를 만들고 켜고, 블록을 기지 쪽으로 넘긴다. 이미 켜져 있으면 true.
    /// <paramref name="pending"/> = 확보 퀘스트 방어 중(<see cref="SiteState.Pending"/>) — 지을 수는 있지만 아직 기지가 아니다.
    /// </summary>
    public bool Enable(bool pending = false)
    {
        if (IsEnabled) return true;

        int regionId = RegionId;
        if (regionId == SiteState.GarrisonId || BaseAuthority.IsMirror || _base == null) return false;

        bool fresh = !BaseState.Current.HasSite(regionId);
        SiteState site = BaseState.Current.AddSite(regionId);
        if (fresh) site.Pending = pending;
        BaseState.Current.SetActiveSite(regionId);
        Open();

        // 이미 놓인 맵 광석 — 칸을 잡고 남은 양을 터에 적는다(Start는 이미 지났다).
        if (ResourceFieldGenerator.Field != null) ResourceFieldGenerator.Field.BindSite();
        return true;
    }

    /// <summary>
    /// <see cref="Enable"/>을 되돌린다 — 확보 퀘스트 핵심을 못 세웠을 때. 끄고 주둔지로 돌리고, 퀘스트 중(Pending) 터면 버린다. 이미 기지인 터는 남긴다.
    /// </summary>
    public void Abort()
    {
        if (!IsEnabled) return;

        int regionId = RegionId;
        _base.SetActive(false);
        BaseState.Current.SetActiveSite(SiteState.GarrisonId);
        SiteState site = BaseState.Current.FindSite(regionId);
        if (site != null && site.Pending) BaseState.Current.RemoveSite(regionId);
    }

    // 게스트: 스냅샷이 왔다 — 아직 안 켰으면 켤지, 켰는데 그 지역을 잃었으면 끈다.
    private void HandleMirrorApplied()
    {
        if (!IsEnabled) { TryOpenMirror(); return; } // 도착 자리·적재함 내리기는 씬을 열 때만(Start)

        int regionId = RegionId;
        if (BaseState.Current.Regions.FindRuins(regionId) == null || BaseState.Current.HasSite(regionId)) return; // 호스트가 자리를 비웠을 뿐이면 마지막 모습 그대로
        _base.SetActive(false);
        BaseState.Current.SetActiveSite(SiteState.GarrisonId);
        NetBaseTransport.ReapplyLast();
    }

    /// <summary>게스트: 호스트가 이 지역 터를 보냈으면 그 터를 켜고 마지막 스냅샷을 입힌 뒤 기지를 연다.</summary>
    private bool TryOpenMirror()
    {
        int regionId = RegionId;
        if (IsEnabled || _base == null || regionId == SiteState.GarrisonId || !BaseAuthority.IsMirror) return false;
        if (!NetWorldTransport.IsJoined || !BaseState.Current.HasSite(regionId)) return false;

        BaseState.Current.SetActiveSite(regionId);
        NetBaseTransport.ReapplyLast();
        Open();
        return true;
    }

    private void Open()
    {
        if (_base == null) return;

        _base.SetActive(true);
        OnEnabledEvent?.Invoke();
    }
}
