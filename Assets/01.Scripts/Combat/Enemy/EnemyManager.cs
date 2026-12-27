using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적을 찍어낸다. <b>스폰만 한다</b> — 어떤 적이 무엇을 하는지는 적 자신이 안다.
///
/// 맵이 있으면(<see cref="FieldMap"/>) 때맞춰 찍지 않는다 — 맵에 찍은 자리를 <see cref="FieldEnemySpawner"/>가 부른다.
/// 맵이 없는 시험 씬에서만 플레이어 주위의 <b>고리</b>에 계속 놓는다.
///
/// <b>풀링하지 않는다.</b> <see cref="Agent"/>와 <see cref="PoolableMono"/>가 둘 다
/// MonoBehaviour 직계라 <see cref="Enemy"/>가 양쪽을 상속할 수 없다. 스폰이 잦아지는
/// 시점에 다시 본다. (docs/MILESTONE.md)
/// </summary>
public class EnemyManager : MonoBehaviour
{
    [Tooltip("찍어낼 적 종류. 매번 이 중 하나를 고른다. 비어 있으면 아무것도 안 나온다.")]
    [SerializeField] private List<UnitDataSO> _units = new();

    [Header("스폰")]
    [Tooltip("동시에 살아있을 수 있는 최대 수.")]
    [SerializeField, Min(0)] private int _maxAlive = 6;

    [Tooltip("스폰 간격(초).")]
    [SerializeField, Min(0.1f)] private float _interval = 3f;

    [Tooltip("시작하고 이만큼 지난 뒤부터 나온다. 들어가자마자 맞지 않게 한다.")]
    [SerializeField, Min(0f)] private float _startDelay = 2f;

    [Header("위치")]
    [Tooltip("플레이어로부터 최소 거리. 눈앞에 튀어나오지 않게 한다.")]
    [SerializeField, Min(1f)] private float _minDistance = 14f;

    [Tooltip("플레이어로부터 최대 거리.")]
    [SerializeField, Min(1f)] private float _maxDistance = 22f;

    [Tooltip("끄면 스폰을 멈춘다. 디버깅용.")]
    [SerializeField] private bool _spawnEnabled = true;

    private readonly List<Enemy> _alive = new();

    // 무리를 편대로 묶을 때만 잠깐 쓴다.
    private readonly List<EnemyAIController> _squadBuffer = new();

    private float _timer;

    /// <summary>지금 살아있는 적 수. 웨이브·클리어 판정이 읽는다.</summary>
    public int AliveCount
    {
        get
        {
            Prune();

            return _alive.Count;
        }
    }

    private void Start()
    {
        _timer = _startDelay;

        // 필드 맵이 있으면 스폰은 FieldEnemySpawner 몫 — 맵을 못 깔아 돌아가는 판(기체 먼저 떠남)에서도 경고하지 않는다.
        if (FieldMap.Current == null && PlayerPilot.LocalMecha == null)
            Debug.LogWarning("[EnemyManager] 탄 기체가 없습니다. 스폰 기준이 원점이 됩니다.", this);
    }

    // 갈아탈 수 있으므로 매번 본다.
    private Transform PlayerTransform
    {
        get
        {
            Player mecha = PlayerPilot.LocalMecha;
            return mecha != null ? mecha.transform : null;
        }
    }

    private void Update()
    {
        if (!_spawnEnabled || FieldMap.Current != null) return;

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;

        _timer = _interval;

        // 가득 찼으면 이번 차례를 거른다. 타이머는 돌려둔다 — 하나 죽으면 바로 채워진다.
        if (AliveCount >= _maxAlive) return;

        Spawn();
    }

    [Tooltip("무리가 퍼지는 반경(유닛).")]
    [SerializeField, Min(0f)] private float _groupSpread = 1.5f;

    /// <summary>
    /// 한 종류를 골라 찍어낸다. 데이터의 무리 크기(<see cref="UnitDataSO.GroupMin"/>~Max)만큼 한 자리 근처에 모아 낸다.
    /// 무리는 최대 수를 넘을 수 있다 — 반쯤 잘린 무리는 무리가 아니다. 밖에서도 부를 수 있다(디버그 버튼, 웨이브 스크립트).
    /// 프리팹이 편대를 쓰면(<see cref="EnemyAIController.UsesFormation"/>) 무리를 <see cref="EnemySquad"/>로 묶는다.
    /// </summary>
    public Enemy Spawn()
    {
        UnitDataSO data = PickUnit();
        if (data == null) return null;

        return SpawnGroup(data, PickPosition(), GameRandom.World.Range(data.GroupMin, data.GroupMax + 1));
    }

    /// <summary>이 자리에 무리를. 벽·구렁에 걸린 자리는 다시 굴린다. <paramref name="into"/>가 있으면 찍은 적을 담는다. 첫 적을 준다.</summary>
    public Enemy SpawnGroup(UnitDataSO data, Vector2 center, int count, List<Enemy> into = null, int threat = RegionThreat.Min)
    {
        Enemy first = null;
        _squadBuffer.Clear();

        for (int i = 0; i < count; i++)
        {
            Enemy enemy = SpawnAt(data, count > 1 ? ScatterAround(center) : center, threat);
            if (enemy == null) continue;
            into?.Add(enemy);
            if (first == null) first = enemy;

            EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
            if (ai != null && ai.UsesFormation) _squadBuffer.Add(ai);
        }

        if (_squadBuffer.Count > 0) new EnemySquad(_squadBuffer, center);
        _squadBuffer.Clear();

        return first;
    }

    /// <summary>
    /// 소대 하나(위협 5면 둘)를 이 자리에. 대장(엘리트) + 호위로 <see cref="EnemySquad"/>를 묶고, 위협 2부터 드론 편대가 따로 붙는다.
    /// 규모는 편성 표(<see cref="SquadDataSO"/>) — 위협 배율로 늘리지 않는다. 찍은 적을 <paramref name="into"/>에 담는다.
    /// </summary>
    /// <param name="map">순찰 고리 모양·반경을 읽는 맵. null이면 고리 없음(집 반경 안 아무 데나).</param>
    /// <param name="seedCell">고리 회전을 정하는 칸 — 맵의 소대 자리.</param>
    public void SpawnSquad(SquadDataSO squad, Vector2 center, List<Enemy> into, int threat, MapDataSO map = null, Vector2Int seedCell = default)
    {
        if (squad == null || squad.Leader == null) return;

        int copies = squad.CopiesAt(threat);
        for (int copy = 0; copy < copies; copy++)
        {
            // 둘째 소대는 옆에 — 같은 자리에 겹쳐 서지 않게.
            Vector2 home = copy == 0 ? center : center + new Vector2(squad.FormationSpacing * 3f, 0f);
            _squadBuffer.Clear();

            Enemy leader = SpawnAt(squad.Leader, home, squad.LeaderThreat(threat));
            if (leader == null) continue;
            SoftenFirstThreat(leader, threat);
            into?.Add(leader);
            EnemyAIController leaderAi = leader.GetCompo<EnemyAIController>();
            if (leaderAi != null) _squadBuffer.Add(leaderAi);

            int escorts = squad.EscortsAt(threat);
            for (int i = 0; i < escorts; i++)
            {
                Enemy escort = SpawnAt(squad.Escort, ScatterAround(home), threat);
                if (escort == null) continue;
                SoftenFirstThreat(escort, threat);
                into?.Add(escort);
                EnemyAIController ai = escort.GetCompo<EnemyAIController>();
                if (ai != null) _squadBuffer.Add(ai);
            }

            if (leaderAi != null)
            {
                var unit = new EnemySquad(_squadBuffer, home, squad);
                if (map != null && map.SquadPatrolRadius > 0)
                {
                    bool flying = leaderAi.Move.Locomotion != EnemyLocomotion.Walk;
                    unit.SetRoute(SquadPatrolRoute.Build(home, seedCell, map.SquadPatrolShape, map.SquadPatrolRadius, leaderAi.Move.WallRadius, flying));
                }
            }
            _squadBuffer.Clear();

            int drones = squad.DronesAt(threat);
            if (drones > 0) SpawnGroup(squad.Drones, ScatterAround(home + new Vector2(0f, squad.DroneOffset)), drones, into, threat);
        }
    }

    private static readonly object s_firstThreatOrigin = new();

    // 위협 1 소대는 피해를 덜 준다(RegionThreat.FirstThreatSquadDamage) — 첫 출격 보급 기체가 1분은 버티게(2-6).
    // 소대만 — 습격·전초기지·보스 증원도 위협 1(Min)로 세우므로 RegionThreat.DamageBonus를 건드리지 않는다. Instantiate라 되돌릴 것 없음.
    private static void SoftenFirstThreat(Enemy enemy, int threat)
    {
        if (threat > RegionThreat.Min || enemy.AgentStatus == null) return;
        enemy.AgentStatus.Damage.AddModifier(s_firstThreatOrigin, RegionThreat.FirstThreatSquadDamage, ModifierMode.Percent);
    }

    private Vector2 ScatterAround(Vector2 center) => ScatterAround(center, 0f, _groupSpread);

    /// <summary>둘레 고리(<paramref name="minRadius"/>~<paramref name="maxRadius"/>)에서 벽·구렁이 아니고 <paramref name="center"/>에서 막히지 않은 자리. 8번 다 실패하면 <paramref name="center"/>(부르는 쪽이 서 있는 바닥).</summary>
    public Vector2 ScatterAround(Vector2 center, float minRadius, float maxRadius)
    {
        const int Tries = 8;
        MapGrid grid = MapGrid.Current;

        for (int i = 0; i < Tries; i++)
        {
            float angle = GameRandom.World.Range(0f, Mathf.PI * 2f);
            float radius = Mathf.Lerp(minRadius, maxRadius, Mathf.Sqrt(GameRandom.World.Value));
            Vector2 at = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

            if (grid == null || (!grid.OverlapsWall(at, 0.9f) && grid.At(at) != TerrainType.Chasm && !MapGrid.IsBlocked(center, at)))
                return at;
        }

        return center;
    }

    /// <summary>이 종류 하나를 이 자리에. 테스트·배치용.</summary>
    public Enemy SpawnAt(UnitDataSO data, Vector2 position, int threat = RegionThreat.Min)
    {
        if (NetWorldTransport.MirrorsWorld) return null; // 협동 게스트 — 적은 호스트 것만(NetEnemyView)

        Enemy enemy = Enemy.Create(data, position, threat);
        if (enemy == null) return null;

        _alive.Add(enemy);

        return enemy;
    }

    /// <summary>
    /// <see cref="GameRandom.World"/>를 쓴다. 스폰은 월드를 만드는 판정이라
    /// 전투 판정(치명타·산탄)과 소스를 섞으면 호출 순서가 깨져 재현이 안 된다.
    /// </summary>
    private UnitDataSO PickUnit()
    {
        if (_units.Count == 0) return null;

        // 비어 있는 칸이 섞여 있어도 터지지 않게 한 번 더 본다.
        for (int attempt = 0; attempt < _units.Count; attempt++)
        {
            UnitDataSO picked = _units[GameRandom.World.Range(0, _units.Count)];
            if (picked != null) return picked;
        }

        return null;
    }

    private Vector2 PickPosition()
    {
        Transform player = PlayerTransform;
        Vector2 center = player != null ? (Vector2)player.position : Vector2.zero;

        float angle = GameRandom.World.Range(0f, Mathf.PI * 2f);
        float distance = GameRandom.World.Range(_minDistance, Mathf.Max(_minDistance, _maxDistance));

        return center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
    }

    /// <summary>
    /// 죽은 적을 목록에서 뺀다. <see cref="Enemy"/>는 죽으면 Destroy되므로
    /// 유니티 null이 된다 — 일반 null 비교로는 안 걸리고, 여기서는 == null이 맞다.
    /// </summary>
    /// <summary>새 판. 살아 있는 적을 전부 없애고 시작 지연부터 다시 센다.</summary>
    public void ClearAll()
    {
        for (int i = 0; i < _alive.Count; i++)
        {
            if (_alive[i] != null)
                Destroy(_alive[i].gameObject);
        }

        _alive.Clear();
        _timer = _startDelay;
    }

    private void Prune()
    {
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            if (_alive[i] == null)
                _alive.RemoveAt(i);
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_maxDistance < _minDistance)
            _maxDistance = _minDistance;
    }

    private void OnDrawGizmosSelected()
    {
        Transform player = PlayerTransform;
        Vector3 center = player != null ? player.position : transform.position;

        Gizmos.color = new Color(0.4f, 1f, 0.6f, 0.5f);
        Gizmos.DrawWireSphere(center, _minDistance);
        Gizmos.DrawWireSphere(center, _maxDistance);
    }
#endif
}
