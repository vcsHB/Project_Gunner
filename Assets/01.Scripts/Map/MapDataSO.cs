using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 구운 맵. 게임은 이것만 읽는다 — 타일맵(<see cref="MapAuthoring"/>)은 에디터에서만 쓴다.
/// 한 칸 = 1유닛. 칸 좌표는 0부터(왼쪽 아래), 월드 = 원점 + 칸. 지형은 행 우선 바이트(<see cref="TerrainType"/>).
/// 게임 중에 고치지 않는다 — 판마다 <see cref="MapGrid"/>가 복사해 쓴다.
/// </summary>
[CreateAssetMenu(fileName = "Map_", menuName = "SO/Map/Map Data")]
public class MapDataSO : ScriptableObject
{
    [Serializable]
    public struct EnemySpot
    {
        public Vector2Int cell;
        public UnitDataSO unit;
        [Min(1)] public int count;

        [Tooltip("소대 자리면 편성(unit·count 대신). SquadTile이 굽는다.")]
        public SquadDataSO squad;

        [Tooltip("보스 자리 — 위협과 상관없이 하나. BossTile이 굽는다.")]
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
    [SerializeField] private List<Vector2Int> _spawns = new();
    [SerializeField] private List<Vector2Int> _extractions = new();
    [SerializeField] private List<EnemySpot> _enemies = new();
    [SerializeField] private List<OreSpot> _ores = new();

    [Tooltip("의뢰 목표 — 적 거점(가까운 적 자리를 다 없애면 파괴)·통신 지점.")]
    [SerializeField] private List<Vector2Int> _strongholds = new();
    [SerializeField] private List<Vector2Int> _interacts = new();

    [Tooltip("필드 상자(CrateTile이 굽는다).")]
    [SerializeField] private List<CrateSpot> _crates = new();

    [Header("소대 순찰")]
    [Tooltip("소대 자리 둘레에 자동으로 만드는 순찰 고리 모양. 굽기가 덮어쓰지 않는다.")]
    [SerializeField] private PatrolShapeType _squadPatrolShape = PatrolShapeType.Ring;

    [Tooltip("순찰 고리 반경(칸). 0이면 고리 없이 편성의 순찰 반경 안을 아무 데나.")]
    [SerializeField, Min(0)] private int _squadPatrolRadius = 12;

    public string DisplayName => _displayName;
    public int Width => _width;
    public int Height => _height;
    public Vector2Int Origin => _origin;
    public byte[] Terrain => _terrain;
    public IReadOnlyList<Vector2Int> Spawns => _spawns;
    public IReadOnlyList<Vector2Int> Extractions => _extractions;
    public IReadOnlyList<EnemySpot> Enemies => _enemies;
    public IReadOnlyList<OreSpot> Ores => _ores;
    public IReadOnlyList<Vector2Int> Strongholds => _strongholds;
    public IReadOnlyList<Vector2Int> Interacts => _interacts;
    public IReadOnlyList<CrateSpot> Crates => _crates;
    public PatrolShapeType SquadPatrolShape => _squadPatrolShape;
    public int SquadPatrolRadius => _squadPatrolRadius;

    public bool IsValid => _width > 0 && _height > 0 && _terrain != null && _terrain.Length == _width * _height;

    /// <summary>굽기·랜덤 시험 맵이 채운다.</summary>
    public void Write(string displayName, int width, int height, Vector2Int origin, byte[] terrain,
        List<Vector2Int> spawns, List<Vector2Int> extractions, List<EnemySpot> enemies, List<OreSpot> ores,
        List<Vector2Int> strongholds = null, List<Vector2Int> interacts = null, List<CrateSpot> crates = null)
    {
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
    }
}
