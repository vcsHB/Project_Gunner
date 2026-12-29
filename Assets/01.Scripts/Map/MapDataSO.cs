using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 실행용 맵. 게임은 이것만 읽는다. 주인은 맵 파일(<see cref="MapFile"/>) — <see cref="MapFileConvert.ToMap"/>이 런타임에 만든다.
/// 한 칸 = 1유닛. 칸 좌표는 0부터(왼쪽 아래), 월드 = 원점 + 칸. 지형은 행 우선 바이트(<see cref="TerrainType"/>).
/// 게임 중에 고치지 않는다 — 판마다 <see cref="MapGrid"/>가 복사해 쓴다. 에셋으로 두지 않는다(런타임 그릇 — <see cref="SortieMap"/>).
/// </summary>
public class MapDataSO : ScriptableObject
{
    [Serializable]
    public struct EnemySpot
    {
        public Vector2Int cell;
        public UnitDataSO unit;
        [Min(1)] public int count;

        [Tooltip("소대 자리면 편성(unit·count 대신). 맵 파일의 소대 표시.")]
        public SquadDataSO squad;

        [Tooltip("보스 자리 — 위협과 상관없이 하나. 맵 파일의 보스 표시.")]
        public bool boss;

        /// <summary>이 위협에서 나오는 기체 수. 보스는 하나, 소대는 편성 표, 그 밖엔 위협 배율.</summary>
        public int CountAt(int threat) => boss ? (unit != null ? 1 : 0) : squad != null ? squad.CountAt(threat) : unit != null ? RegionThreat.EnemyCount(count, threat) : 0;
    }

    /// <summary>필드 상자 자리. 굴림은 판마다(<see cref="FieldCrate.Roll"/>) — 여기는 자리와 어떤 상자인지만.</summary>
    [Serializable]
    public struct CrateSpot
    {
        public Vector2Int cell;
        public FieldCrate crate;
    }

    [Serializable]
    public struct OreSpot
    {
        public Vector2Int cell;
        public MaterialDataSO ore;
    }

    [SerializeField] private string _displayName;
    [SerializeField] private int _width;
    [SerializeField] private int _height;
    [SerializeField] private Vector2Int _origin;
    [SerializeField, HideInInspector] private byte[] _terrain = Array.Empty<byte>();

    // 바닥 종류 Id(FloorDefSO, 그림만). 길이가 칸 수와 다르면(옛 맵) 전부 0으로 읽는다 — FloorAt.
    [SerializeField, HideInInspector] private byte[] _floor = Array.Empty<byte>();

    // 벽 모양 Id(WallDefSO, 그림만). 길이가 칸 수와 다르면(벽 층 없음) 판정별 기본 — WallAt.
    [SerializeField, HideInInspector] private byte[] _wall = Array.Empty<byte>();
    [SerializeField] private List<Vector2Int> _spawns = new();
    [SerializeField] private List<Vector2Int> _extractions = new();
    [SerializeField] private List<EnemySpot> _enemies = new();
    [SerializeField] private List<OreSpot> _ores = new();

    [Tooltip("의뢰 목표 — 적 거점(가까운 적 자리를 다 없애면 파괴)·통신 지점.")]
    [SerializeField] private List<Vector2Int> _strongholds = new();
    [SerializeField] private List<Vector2Int> _interacts = new();
    [SerializeField] private List<Vector2Int> _coreSites = new();

    [Tooltip("필드 상자(맵 파일의 상자 표시).")]
    [SerializeField] private List<CrateSpot> _crates = new();

    [Header("소대 순찰")]
    [Tooltip("소대 자리 둘레에 자동으로 만드는 순찰 고리 모양. 맵 파일 속성.")]
    [SerializeField] private PatrolShapeType _squadPatrolShape = PatrolShapeType.Ring;

    [Tooltip("순찰 고리 반경(칸). 0이면 고리 없이 편성의 순찰 반경 안을 아무 데나.")]
    [SerializeField, Min(0)] private int _squadPatrolRadius = 12;

    public string DisplayName => _displayName;
    public int Width => _width;
    public int Height => _height;
    public Vector2Int Origin => _origin;
    public byte[] Terrain => _terrain;

    /// <summary>바닥 종류 Id(<see cref="FloorDefSO.Id"/>) 행 우선. 길이가 칸 수와 다를 수 있다 — <see cref="HasFloor"/>를 먼저.</summary>
    public byte[] Floor => _floor;

    /// <summary>바닥 층이 칸 수만큼 있다. 없으면 <see cref="FloorAt"/>이 전부 0.</summary>
    public bool HasFloor => _floor != null && _floor.Length == _width * _height && _floor.Length > 0;

    /// <summary>칸 (x, y)의 바닥 Id. 맵 밖·바닥 층 없음 = 0(기본).</summary>
    public byte FloorAt(int x, int y)
        => HasFloor && x >= 0 && y >= 0 && x < _width && y < _height ? _floor[y * _width + x] : (byte)0;

    /// <summary>벽 모양 Id(<see cref="WallDefSO.Id"/>) 행 우선. 길이가 칸 수와 다를 수 있다 — <see cref="HasWall"/>를 먼저.</summary>
    public byte[] Wall => _wall;

    /// <summary>벽 층이 칸 수만큼 있다. 없으면 <see cref="WallAt"/>이 판정별 기본.</summary>
    public bool HasWall => _wall != null && _wall.Length == _width * _height && _wall.Length > 0;

    /// <summary>칸 (x, y)의 벽 모양 Id. 벽 층 없음 = 판정 기본(<see cref="WallDatabaseSO.DefaultIdFor"/>), 벽 아닌 칸·맵 밖 = 0.</summary>
    public byte WallAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= _width || y >= _height || !IsValid) return 0;
        int i = y * _width + x;
        TerrainType t = (TerrainType)_terrain[i];
        if (!WallDatabaseSO.IsStyled(t)) return 0;
        return HasWall ? _wall[i] : WallDatabaseSO.DefaultIdFor(t);
    }
    public IReadOnlyList<Vector2Int> Spawns => _spawns;
    public IReadOnlyList<Vector2Int> Extractions => _extractions;
    public IReadOnlyList<EnemySpot> Enemies => _enemies;
    public IReadOnlyList<OreSpot> Ores => _ores;
    public IReadOnlyList<Vector2Int> Strongholds => _strongholds;
    public IReadOnlyList<Vector2Int> Interacts => _interacts;
    public IReadOnlyList<Vector2Int> CoreSites => _coreSites;

    /// <summary>거점 핵심 자리 — 첫 <see cref="CoreSites"/>, 없으면 첫 거점. 둘 다 없으면 false.</summary>
    public bool TryGetCoreSite(out Vector2Int cell)
    {
        if (_coreSites != null && _coreSites.Count > 0) { cell = _coreSites[0]; return true; }
        if (_strongholds != null && _strongholds.Count > 0) { cell = _strongholds[0]; return true; }
        cell = Vector2Int.zero;
        return false;
    }
    public IReadOnlyList<CrateSpot> Crates => _crates;
    public PatrolShapeType SquadPatrolShape => _squadPatrolShape;
    public int SquadPatrolRadius => _squadPatrolRadius;

    public bool IsValid => _width > 0 && _height > 0 && _terrain != null && _terrain.Length == _width * _height;

    [NonSerialized] private int _layoutHash;

    /// <summary>
    /// 지형 배치 해시(FNV-1a, 크기 + 칸, 0 아님) — 지역 탐사 기록이 같은 땅인지 본다(<see cref="RegionRecord.Matches"/>).
    /// 처음 물을 때 한 번 센다, <see cref="Write"/>가 비운다.
    /// </summary>
    public int LayoutHash
    {
        get
        {
            if (_layoutHash != 0) return _layoutHash;

            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)_width) * 16777619u;
                h = (h ^ (uint)_height) * 16777619u;
                if (_terrain != null)
                    for (int i = 0; i < _terrain.Length; i++) h = (h ^ _terrain[i]) * 16777619u;
                _layoutHash = h == 0 ? 1 : (int)h;
            }
            return _layoutHash;
        }
    }

    /// <summary>맵 파일 변환·랜덤 시험 맵이 채운다. floor = null이면 크기가 같을 때 기존 바닥 층을 남기고, 크기가 바뀌면 비운다(전부 0).
    /// wall도 같다(남긴 Id가 새 지형과 안 맞으면 읽는 쪽이 판정 기본으로 — <see cref="WallDatabaseSO.ResolveId"/>).</summary>
    public void Write(string displayName, int width, int height, Vector2Int origin, byte[] terrain,
        List<Vector2Int> spawns, List<Vector2Int> extractions, List<EnemySpot> enemies, List<OreSpot> ores,
        List<Vector2Int> strongholds = null, List<Vector2Int> interacts = null, List<CrateSpot> crates = null,
        byte[] floor = null, byte[] wall = null)
    {
        bool keepFloor = floor == null && _floor != null && _floor.Length > 0 && width == _width && height == _height;
        bool keepWall = wall == null && _wall != null && _wall.Length > 0 && width == _width && height == _height;
        _displayName = displayName;
        _width = width;
        _height = height;
        _origin = origin;
        _terrain = terrain;
        _spawns = spawns;
        _extractions = extractions;
        _enemies = enemies;
        _ores = ores;
        _strongholds = strongholds ?? new List<Vector2Int>();
        _interacts = interacts ?? new List<Vector2Int>();
        _crates = crates ?? new List<CrateSpot>();
        _floor = floor ?? (keepFloor ? _floor : Array.Empty<byte>());
        _wall = wall ?? (keepWall ? _wall : Array.Empty<byte>());
        _layoutHash = 0;
    }

    /// <summary>월드 원점만 옮긴다 — 주둔지(<see cref="GarrisonMap"/>)가 스폰 칸을 씬 자리에 맞출 때. 칸·표식은 그대로.</summary>
    public void SetOrigin(Vector2Int origin)
    {
        _origin = origin;
        _layoutHash = 0;
    }

    /// <summary>맵 파일에서 만든 SO가 채운다(<see cref="MapFileConvert.ToMap"/>).</summary>
    public void SetCoreSites(List<Vector2Int> cells) => _coreSites = cells ?? new List<Vector2Int>();

    public void SetSquadPatrol(PatrolShapeType shape, int radius)
    {
        _squadPatrolShape = shape;
        _squadPatrolRadius = Mathf.Max(0, radius);
    }
}
