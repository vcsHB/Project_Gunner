using System;
using UnityEngine;

/// <summary>
/// 필드의 땅. 맵 데이터로 격자(<see cref="MapGrid.Current"/>)를 깔고 그림·탈출 지점·상자(<see cref="FieldCrate"/>)를 놓고, 기체를 출격 자리에 세운다. 필드 씬에 하나.
/// 다른 것들(적 자리·광석·미니맵)은 <see cref="OnLoadedEvent"/>를 듣는다 — 판이 다시 시작되면 처음 상태로 다시 부른다.
/// 실행 순서가 앞이다 — 기체와 <see cref="RunController"/>가 자리를 읽기 전에 옮겨 둔다.
/// </summary>
[DefaultExecutionOrder(-200)]
public class FieldMap : MonoBehaviour
{
    [Tooltip("지역이 없을 때(필드 씬을 바로 연 시험) 깔 내장 맵 파일 이름.")]
    [SerializeField] private string _fallbackMapFile = "OuterRuins";
    [SerializeField] private MapChunkView _view;
    [SerializeField] private ExtractionZone _extractionPrefab;
    [SerializeField] private RunController _run;

    [Tooltip("설치 블록의 내구도.")]
    [SerializeField, Min(1)] private int _blockHealth = 150;

    public static FieldMap Current { get; private set; }

    /// <summary>맵이 다시 깔렸다(새 판·맵 교체). 처음 것은 각자 Start에서 <see cref="Current"/>를 본다.</summary>
    public event Action OnLoadedEvent;

    /// <summary>맵을 다시 깔기 직전(아직 옛 맵·옛 블록) — 확보 지역이 블럭 차이를 적어 둔다(<see cref="FieldSiteHost"/>).</summary>
    public event Action OnLayingEvent;

    public MapDataSO Data => _map;

    /// <summary>이 판의 지역. 지역 목록에 없는 맵(씬에 박힌 맵·시험 맵)이면 null.</summary>
    public RegionDataSO Region { get; private set; }

    /// <summary>이 판의 위협 등급 — 출격 때 굳는다(<see cref="RegionThreat"/>). 지역이 없으면 1.</summary>
    public int Threat { get; private set; } = RegionThreat.Min;
    public MapGrid Grid { get; private set; }
    public MapBlocks Blocks { get; private set; }
    public MapTileSetSO TileSet => _view != null ? _view.TileSet : null;

    public Vector2 SpawnPosition => _map != null && _map.Spawns.Count > 0 && Grid != null
        ? Grid.CellCenter(_map.Spawns[0])
        : (Vector2)transform.position;

    private Transform _zones;
    private Transform _crates;
    private MapBlockView _blockView;
    private MapDataSO _map;

    // 고른 파일·시험 출격 맵(SortieMap) — 이 판이 끝나면 지운다. 내장 맵(캐시)은 지우지 않는다.
    private MapDataSO _owned;
    private bool _failed;

    private void Awake()
    {
        Current = this;
        PickRegion();
        PickChosen();
        if (_map == null) _map = SortieMap.BuiltIn(_fallbackMapFile);
        if (_map == null || !_map.IsValid)
        {
            Debug.LogError("[FieldMap] 맵 데이터가 비었습니다 — 지역의 맵 파일을 확인하세요.", this);
            // 깔지 않는다 — Grid·MapGrid.Current null. 같은 프레임 Start/Update(적 자리·광석·하이브 경계·미니맵)는 다 Grid null이면 건너뛴다.
            _failed = true;
            MapGrid.SetCurrent(null);
            MapBlocks.SetCurrent(null);
            return;
        }

        Lay();
        PlaceMecha(FindAnyObjectByType<Player>());
    }

    private void Start()
    {
        if (_run != null) _run.OnRunStartedEvent += HandleRunStarted;

        // 깔 맵이 없다(대체 맵까지 실패) — 빈 필드에 갇히지 않게 바로 돌아간다. Awake에선 씬 로딩 중이라(IsLoading) 못 넘어간다.
        if (_failed)
        {
            Toast.Warn(Localization.Get("ui.map.fieldFail", "맵을 깔지 못해 돌아갑니다"));
            SceneFlow.ReturnToGarrison(true);
        }
    }

    private void OnDestroy()
    {
        if (_run != null) _run.OnRunStartedEvent -= HandleRunStarted;
        SortieMap.Discard(_owned);
        _owned = null;
        SquadPatrolRoute.ReleaseScratch();
        if (Current != this) return;

        Current = null;
        MapGrid.SetCurrent(null);
        MapBlocks.SetCurrent(null);
    }

    private void HandleRunStarted()
    {
        if (_map == null || !_map.IsValid) return;

        OnLayingEvent?.Invoke();
        Lay();
        OnLoadedEvent?.Invoke();
    }

    /// <summary>다른 맵으로 갈아 끼운다(시험 맵 치트). 기체를 새 출격 자리로 옮긴다.</summary>
    public void Load(MapDataSO map)
    {
        if (map == null || !map.IsValid) return;

        OnLayingEvent?.Invoke();
        if (_owned != null && _owned != map)
        {
            SortieMap.Discard(_owned);
            _owned = null;
        }

        _map = map;
        Region = null;
        Threat = RegionThreat.Min;
        Lay();
        Teleport(SpawnPosition);
        OnLoadedEvent?.Invoke();
    }

    /// <summary>탄 기체를 옮긴다(맵 교체·치트).</summary>
    public void Teleport(Vector2 position)
    {
        Player mecha = PlayerPilot.LocalMecha;
        Move(mecha, position);
        mecha?.NotifyTeleported(); // 카메라가 듣고 바로 옮긴다
    }

    // 목적지 = 기지의 고른 지역(BaseState.SelectedRegion). 지역 맵이 없으면 대체 맵(_fallbackMapFile) 그대로.
    // 협동 게스트가 호스트 판에 합류했으면 호스트 판의 지역·위협(NetWorldTransport.JoinedRegion).
    private void PickRegion()
    {
        RegionDataSO joined = NetWorldTransport.JoinedRegion;
        if (joined != null && joined.HasMap)
        {
            Region = joined;
            _map = joined.Map;
            Threat = NetWorldTransport.JoinedThreat;
            return;
        }

        RegionDataSO region = BaseState.Current.SelectedRegion;
        if (region == null || !region.IsOpen) return;

        Region = region;
        _map = region.Map;
        Threat = RegionThreat.Of(region, WorldClock.NowMs);
    }

    // 다음 출격만 고른 파일·시험 출격 맵 — 땅만 바꾼다. 지역 기록(탐사·의뢰)이 다른 땅에 섞이지 않게 지역은 비우고 위협만 남긴다.
    private void PickChosen()
    {
        MapDataSO chosen = SortieMap.TakePending();
        if (chosen == null) return;

        _owned = chosen;
        _map = chosen;
        Region = null;
        if (SortieMap.IsTest) Threat = RegionThreat.Min;
    }

    private void Lay()
    {
        Grid = new MapGrid(_map);
        MapGrid.SetCurrent(Grid);
        if (_view != null) _view.Bind(Grid);

        Blocks = new MapBlocks(Grid, _blockHealth);
        MapBlocks.SetCurrent(Blocks);
        if (_blockView == null) _blockView = gameObject.AddComponent<MapBlockView>();
        _blockView.Bind(Blocks);

        PlaceExtractions();
        PlaceCrates();
    }

    // 판마다 새로 놓고 새로 굴린다 — 지난 판의 상자는 LootContainer.ClearAll이 이미 치웠다(맵 교체면 여기서).
    private void PlaceCrates()
    {
        if (_crates != null) Destroy(_crates.gameObject);
        if (NetWorldTransport.IsJoined) { _crates = null; return; } // 합류 게스트 — 상자는 호스트 것의 거울
        _crates = new GameObject("Crates").transform;
        _crates.SetParent(transform, false);

        for (int i = 0; i < _map.Crates.Count; i++)
        {
            MapDataSO.CrateSpot spot = _map.Crates[i];
            if (spot.crate == null) continue;

            FieldCrate crate = Instantiate(spot.crate, Grid.CellCenter(spot.cell), Quaternion.identity, _crates);
            crate.name = $"Crate_{i}";
            crate.Roll(Threat);
        }
    }

    private void PlaceExtractions()
    {
        if (_zones != null) Destroy(_zones.gameObject);
        _zones = new GameObject("Extractions").transform;
        _zones.SetParent(transform, false);
        if (_extractionPrefab == null) return;

        for (int i = 0; i < _map.Extractions.Count; i++)
        {
            ExtractionZone zone = Instantiate(_extractionPrefab, Grid.CellCenter(_map.Extractions[i]), Quaternion.identity, _zones);
            zone.name = $"Extraction_{i}";
            zone.Index = i;
        }
    }

    private void PlaceMecha(Player mecha) => Move(mecha, SpawnPosition);

    private static void Move(Player mecha, Vector2 position)
    {
        if (mecha == null) return;

        mecha.transform.position = position;
        if (mecha.TryGetComponent(out Rigidbody2D body)) body.position = position;
    }
}
