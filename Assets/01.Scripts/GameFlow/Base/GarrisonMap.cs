using UnityEngine;

/// <summary>
/// 주둔지의 땅 — 고정 맵 파일(<see cref="_mapFile"/>, StreamingAssets/Maps)을 깔아 <see cref="MapGrid.Current"/>(판정)·<see cref="MapChunkView"/>(그림)를 연다. 주둔지 씬에 하나.
/// 필드 <see cref="FieldMap"/>과 달리 판·지역·탈출구·상자·적이 없다 — 땅과 광석 자리(<see cref="ResourceFieldGenerator"/>)만.
/// 맵 첫 스폰 칸의 <b>왼쪽 아래 모서리</b>가 이 오브젝트 자리(내림 정수 — 칸 경계에 맞게)에 오게 원점을 옮긴다. 오브젝트 (0,0) → 스폰 칸 = 월드 (0,0)~(1,1) — 씬 배치(센터타워·조립기·출격구)는 스폰 둘레 기준.
/// 기지 격자는 <see cref="BaseGrid"/>(필드 맵 모드)가 이 맵 크기로 만든다. 그래서 실행 순서가 맨 앞이다(BaseBuilder Awake가 격자를 연다).
/// 맵을 못 읽으면 깔지 않는다 — BaseGrid가 옛 크기 격자로 돈다.
/// </summary>
[DefaultExecutionOrder(-200)]
public class GarrisonMap : MonoBehaviour
{
    [Tooltip("내장 맵 파일 이름(확장자 없이).")]
    [SerializeField] private string _mapFile = "BaseCamp_0";
    [SerializeField] private MapChunkView _view;

    public static GarrisonMap Current { get; private set; }

    public MapDataSO Data { get; private set; }
    public MapGrid Grid { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    private void Awake()
    {
        Current = this;
        // 내장 캐시(SortieMap.BuiltIn)를 쓰지 않는다 — 주둔지 로딩(PreloadRegions)이 캐시를 버린다.
        Data = SortieMap.LoadChecked(MapLibrary.BuiltInPath(_mapFile), out string error);
        if (Data == null)
        {
            Debug.LogError($"[GarrisonMap] 주둔지 맵 {_mapFile} — {error}", this);
            return;
        }

        Data.name = _mapFile;
        if (Data.Spawns.Count > 0)
        {
            Vector2Int anchor = Vector2Int.FloorToInt(transform.position); // 스폰 칸 왼쪽 아래 모서리
            Data.SetOrigin(anchor - Data.Spawns[0]);
        }

        Grid = new MapGrid(Data);
        MapGrid.SetCurrent(Grid);
        if (_view != null) _view.Bind(Grid);
    }

    private void OnDestroy()
    {
        if (Current != this) return;

        Current = null;
        if (Grid != null && MapGrid.Current == Grid) MapGrid.SetCurrent(null);
        SortieMap.Discard(Data);
        Data = null;
        Grid = null;
    }
}
