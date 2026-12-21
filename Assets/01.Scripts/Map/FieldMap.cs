using System;
using UnityEngine;

/// <summary>
/// 필드의 땅. 맵 데이터로 격자(<see cref="MapGrid.Current"/>)를 깔고 그림·탈출 지점을 놓고, 기체를 출격 자리에 세운다. 필드 씬에 하나.
/// 다른 것들(적 자리·광석·미니맵)은 <see cref="OnLoadedEvent"/>를 듣는다 — 판이 다시 시작되면 처음 상태로 다시 부른다.
/// 실행 순서가 앞이다 — 기체와 <see cref="RunController"/>가 자리를 읽기 전에 옮겨 둔다.
/// </summary>
[DefaultExecutionOrder(-200)]
public class FieldMap : MonoBehaviour
{
    [SerializeField] private MapDataSO _map;
    [SerializeField] private MapChunkView _view;
    [SerializeField] private ExtractionZone _extractionPrefab;
    [SerializeField] private RunController _run;

    [Tooltip("설치 블록의 내구도.")]
    [SerializeField, Min(1)] private int _blockHealth = 150;

    public static FieldMap Current { get; private set; }

    /// <summary>맵이 다시 깔렸다(새 판·맵 교체). 처음 것은 각자 Start에서 <see cref="Current"/>를 본다.</summary>
    public event Action OnLoadedEvent;

    public MapDataSO Data => _map;
    public MapGrid Grid { get; private set; }
    public MapBlocks Blocks { get; private set; }
    public MapTileSetSO TileSet => _view != null ? _view.TileSet : null;

    public Vector2 SpawnPosition => _map != null && _map.Spawns.Count > 0 && Grid != null
        ? Grid.CellCenter(_map.Spawns[0])
        : (Vector2)transform.position;

    private Transform _zones;
    private MapBlockView _blockView;

    private void Awake()
    {
        Current = this;
        if (_map == null || !_map.IsValid)
        {
            Debug.LogError("[FieldMap] 맵 데이터가 비었습니다. Tools/Map/Bake로 구우세요.", this);
            return;
        }

        Lay();
        PlaceMecha(FindAnyObjectByType<Player>());
    }

    private void Start()
    {
        if (_run != null) _run.OnRunStartedEvent += HandleRunStarted;
    }

    private void OnDestroy()
    {
        if (_run != null) _run.OnRunStartedEvent -= HandleRunStarted;
        if (Current != this) return;

        Current = null;
        MapGrid.SetCurrent(null);
        MapBlocks.SetCurrent(null);
    }

    private void HandleRunStarted()
    {
        if (_map == null || !_map.IsValid) return;

        Lay();
        OnLoadedEvent?.Invoke();
    }

    /// <summary>다른 맵으로 갈아 끼운다(시험 맵 치트). 기체를 새 출격 자리로 옮긴다.</summary>
    public void Load(MapDataSO map)
    {
        if (map == null || !map.IsValid) return;

        _map = map;
        Lay();
        Teleport(SpawnPosition);
        OnLoadedEvent?.Invoke();
    }

    /// <summary>탄 기체를 옮긴다(맵 교체·치트).</summary>
    public void Teleport(Vector2 position)
    {
        Move(PlayerPilot.LocalMecha, position);

        CameraFollowEffector follow = FindAnyObjectByType<CameraFollowEffector>();
        if (follow != null) follow.SnapToTarget();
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
