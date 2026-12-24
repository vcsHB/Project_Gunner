using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 하이브 경계 — 필드에 오래 있을수록 오른다(결정 5, 단계 10-4). 필드 씬에 하나(Managers 아래).
/// 판 시계 = 이 컴포넌트가 센 필드 시간(<see cref="ElapsedMs"/>, <c>Time.deltaTime</c> 누적 — 멈춤·훈련·죽는 중엔 안 감). <c>DateTime</c>을 쓰지 않는다.
///
/// | 단계 | 도달 | 위협 + | 증원 한 번 | 간격 | 살아 있는 증원 상한 |
/// |---|---|---|---|---|---|
/// | 0 | 0:00 | 0 | - | - | 0 |
/// | 1 | 2:45 | 0 | 2 | 60s | 4 |
/// | 2 | 5:30 | 1 | 3 | 45s | 6 |
/// | 3 | 8:15 | 1 | 4 | 35s | 9 |
/// | 4 | 11:00 | 2 | 5 | 25s | 12 |
///
/// 위협 + 는 <b>새로 나오는 적</b>(맵 자리·증원)에만 — 체급·적 수·부위 잔해/엘리트 부품 등급이 따라 오른다(<see cref="Enemy.Threat"/>). 상한 = 지역 상한(+전진 게이트).
/// 제한 시간·강제 종료 없음 — 탈출은 늘 열려 있다.
///
/// 상태는 판 단위 — 새 판(<see cref="RunController.OnRunStartedEvent"/>)·맵 교체에서 0, 씬이 내려가면(탈출·파괴) 사라진다. 저장 안 함.
/// 증원은 <see cref="IEnemyDirector"/>로 가장 가까운 기체를 쫓는다. 난수는 <see cref="GameRandom.World"/>.
/// 증원 자리 = 기체 칸에서 걸어 닿는 바닥(<see cref="MapGrid.FloodWalkable"/>), 탈출 원·착지 불가 지역 밖. 60칸 밖에 60초 머문 증원은 치운다(끼임).
/// 증원 전리품 = 유닛의 기본 표만 — 부위 잔해 특수 부품·확정 칸 없음(<see cref="Enemy.DropsPartSalvage"/>, 오래 버티기가 농사가 되지 않게). 위협 + 는 늦게 깨는 맵 자리에만 득.
/// TODO(협동): 경계는 월드 하나에 하나(플레이어별 아님). 시계·증원 찍기는 호스트가 갖고 단계·시계만 동기화한다.
/// </summary>
public class HiveAlert : MonoBehaviour, IEnemyDirector
{
    public const int MaxStep = 4;
    public const long StepMs = 165_000; // 2분 45초

    private static readonly int[] s_threatBump = { 0, 0, 1, 1, 2 };
    private static readonly int[] s_waveSize = { 0, 2, 3, 4, 5 };
    private static readonly int[] s_waveIntervalMs = { 0, 60_000, 45_000, 35_000, 25_000 };
    private static readonly int[] s_liveCap = { 0, 4, 6, 9, 12 };

    private const float StuckDistance = 60f;
    private const long StuckMs = 60_000;
    private const long StuckCheckMs = 1_000;
    private const float ExtractionMargin = 4f;

    [SerializeField] private FieldMap _map;
    [SerializeField] private EnemyManager _enemies;
    [SerializeField] private RunController _run;

    [Tooltip("증원으로 나올 적. 매번 GameRandom.World로 하나씩 고른다(같은 것을 여러 번 넣으면 더 자주).")]
    [SerializeField] private List<UnitDataSO> _units = new();

    [Tooltip("기체에서 이만큼 떨어진 바닥에 나온다(유닛). 깨우는 거리(32)보다 멀게 — 눈앞에서 생기지 않게.")]
    [SerializeField] private Vector2 _spawnDistance = new(38f, 52f);

    [SerializeField, Min(0f)] private float _spawnSpread = 2f;

    public static HiveAlert Current { get; private set; }

    /// <summary>단계가 올랐다(인자 = 새 단계). HUD 깜빡임·통신 줄.</summary>
    public static event Action<int> OnStepRaisedEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnStepRaisedEvent = null;
    }

    private readonly List<Enemy> _reinforcements = new();
    private readonly Dictionary<Enemy, long> _farSince = new();
    private static readonly List<Enemy> s_deadKeys = new();
    private float _carryMs;
    private long _nextWaveMs;
    private long _nextStuckCheckMs;

    // 기체 칸에서 걸어 닿는 칸 — 기체 칸·격자 판이 바뀔 때만 다시 채운다.
    private bool[] _reach;
    private Vector2Int _reachFrom = new(int.MinValue, int.MinValue);
    private int _reachVersion = -1;
    private MapGrid _reachGrid;

    /// <summary>끼여서 치운 증원 수(확인용).</summary>
    public int DespawnedStuck { get; private set; }

    /// <summary>이 판의 필드 시간(ms).</summary>
    public long ElapsedMs { get; private set; }
    public int Step { get; private set; }

    /// <summary>마지막으로 단계가 오르기 직전의 <see cref="Threat"/> — 통신 줄이 실제로 위협이 올랐는지 본다(상한에 걸리면 안 오른다).</summary>
    public int ThreatBeforeStep { get; private set; }

    /// <summary>지금 시계가 멈췄는가 — 훈련(안내 9~15)·기체 없음·죽는 중.</summary>
    public bool Suppressed { get; private set; }

    /// <summary>이 판에 찍은 증원 합계(확인용).</summary>
    public int SpawnedTotal { get; private set; }

    public int LiveReinforcements
    {
        get
        {
            Prune();
            return _reinforcements.Count;
        }
    }

    public int LiveCap => s_liveCap[Step];

    /// <summary>다음 단계까지(ms). 최고 단계면 0.</summary>
    public long NextStepInMs => Step >= MaxStep ? 0 : (Step + 1) * StepMs - ElapsedMs;

    /// <summary>이번 단계 안에서의 진행(0~1). 최고 단계면 1.</summary>
    public float StepProgress => Step >= MaxStep ? 1f : Mathf.Clamp01((ElapsedMs - Step * StepMs) / (float)StepMs);

    /// <summary>새로 나오는 적의 위협 — 맵 위협 + 단계 보너스, 지역 상한까지.</summary>
    public int Threat => _map != null ? EffectiveThreat(_map.Threat, Step, ThreatCap(_map)) : RegionThreat.Min;

    public bool IsReinforcement(Enemy enemy) => enemy != null && _reinforcements.Contains(enemy);

    #region 표 (정적 — 테스트)

    public static int StepAt(long elapsedMs) => (int)Math.Min(MaxStep, Math.Max(0L, elapsedMs) / StepMs);

    public static int ThreatBump(int step) => s_threatBump[Mathf.Clamp(step, 0, MaxStep)];

    public static int WaveSize(int step) => s_waveSize[Mathf.Clamp(step, 0, MaxStep)];

    public static int WaveIntervalMs(int step) => s_waveIntervalMs[Mathf.Clamp(step, 0, MaxStep)];

    public static int LiveCapAt(int step) => s_liveCap[Mathf.Clamp(step, 0, MaxStep)];

    /// <summary>맵 위협 + 단계 보너스. 상한이 맵 위협보다 낮아도 맵 위협 아래로는 안 내린다.</summary>
    public static int EffectiveThreat(int baseThreat, int step, int cap)
        => Mathf.Clamp(baseThreat + ThreatBump(step), RegionThreat.Min, Mathf.Clamp(Mathf.Max(baseThreat, cap), RegionThreat.Min, RegionThreat.Max));

    /// <summary>지역 상한(+전진 게이트). 지역이 없는 맵(시험 맵)은 <see cref="RegionThreat.RegionMax"/>.</summary>
    public static int ThreatCap(FieldMap map)
        => map != null && map.Region != null ? map.Region.MaxThreat + ProjectService.ThreatCapBonus : RegionThreat.RegionMax;

    /// <summary>새로 나오는 적의 위협 — 경계가 없으면 맵 위협 그대로.</summary>
    public static int ThreatFor(FieldMap map)
    {
        if (map == null) return RegionThreat.Min;
        return Current != null && Current._map == map ? Current.Threat : map.Threat;
    }

    #endregion

    private void Awake() => Current = this;

    private void Start()
    {
        if (_map == null) _map = FieldMap.Current;
        if (_map != null) _map.OnLoadedEvent += ResetRun;
        if (_run != null) _run.OnRunStartedEvent += ResetRun;
        ResetRun();
    }

    private void OnDestroy()
    {
        if (_map != null) _map.OnLoadedEvent -= ResetRun;
        if (_run != null) _run.OnRunStartedEvent -= ResetRun;
        _reinforcements.Clear();
        _farSince.Clear();
        if (Current == this) Current = null;
    }

    /// <summary>판 처음으로 — 시계·단계·증원. 살아 있는 증원은 없앤다(맵 교체는 <see cref="EnemyManager.ClearAll"/>이 안 불린다).</summary>
    public void ResetRun()
    {
        ElapsedMs = 0;
        _carryMs = 0f;
        Step = 0;
        _nextWaveMs = 0;
        _nextStuckCheckMs = 0;
        SpawnedTotal = 0;
        DespawnedStuck = 0;
        ThreatBeforeStep = Threat;

        for (int i = 0; i < _reinforcements.Count; i++)
            if (_reinforcements[i] != null) Destroy(_reinforcements[i].gameObject);
        _reinforcements.Clear();
        _farSince.Clear();
        _reachGrid = null;
    }

    private void Update()
    {
        Suppressed = IsSuppressed();
        if (Suppressed) return;

        _carryMs += Time.deltaTime * 1000f;
        int whole = (int)_carryMs;
        _carryMs -= whole;
        Advance(whole);
    }

    /// <summary>시계를 민다(검증·치트에서도 부른다). 단계가 오르면 바로 증원 한 번, 그 뒤로 간격마다.</summary>
    public void Advance(long deltaMs)
    {
        if (deltaMs <= 0) return;
        ElapsedMs += deltaMs;

        int step = StepAt(ElapsedMs);
        if (step > Step)
        {
            ThreatBeforeStep = Threat;
            Step = step;
            SpawnWave();
            _nextWaveMs = ElapsedMs + WaveIntervalMs(Step);
            OnStepRaisedEvent?.Invoke(Step);
            return;
        }

        if (Step > 0 && ElapsedMs >= _nextWaveMs)
        {
            SpawnWave();
            _nextWaveMs = ElapsedMs + WaveIntervalMs(Step);
        }

        if (ElapsedMs >= _nextStuckCheckMs)
        {
            _nextStuckCheckMs = ElapsedMs + StuckCheckMs;
            DespawnStuck();
        }
    }

    // 기체에서 60칸 밖에 60초 머문 증원 — 길이 막혔거나 놓쳤다. 상한 자리를 비워 준다.
    private void DespawnStuck()
    {
        for (int i = _reinforcements.Count - 1; i >= 0; i--)
        {
            Enemy enemy = _reinforcements[i];
            if (enemy == null || enemy.IsDead) { _farSince.Remove(enemy); _reinforcements.RemoveAt(i); continue; }

            Player near = NearestMecha(enemy.transform.position);
            bool far = near == null || ((Vector2)near.transform.position - (Vector2)enemy.transform.position).sqrMagnitude > StuckDistance * StuckDistance;
            if (!far) { _farSince.Remove(enemy); continue; }

            if (!_farSince.TryGetValue(enemy, out long since)) { _farSince[enemy] = ElapsedMs; continue; }
            if (ElapsedMs - since < StuckMs) continue;

            _farSince.Remove(enemy);
            _reinforcements.RemoveAt(i);
            Destroy(enemy.gameObject);
            DespawnedStuck++;
        }
    }

    private bool IsSuppressed()
    {
        if (_map == null || _map.Grid == null) return true;
        if (_run != null && _run.IsWaitingRespawn) return true;

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || mecha.IsDead) return true;

        TutorialFieldSession training = TutorialFieldSession.Current;
        return training != null && training.IsTraining;
    }

    #region 증원

    private void SpawnWave()
    {
        if (_enemies == null || _units.Count == 0) return;

        int room = LiveCap - LiveReinforcements;
        int count = Mathf.Min(WaveSize(Step), room);
        if (count <= 0) return;

        // 지금은 로컬 기체 둘레. 협동에서는 기체마다 돌아가며(호스트).
        Player target = PlayerPilot.LocalMecha;
        if (target == null || target.IsDead || !TryPickOrigin(target.transform.position, out Vector2 origin)) return;

        int threat = Threat;
        for (int i = 0; i < count; i++)
        {
            UnitDataSO unit = _units[GameRandom.World.Range(0, _units.Count)];
            if (unit == null) continue;

            Enemy enemy = _enemies.SpawnAt(unit, Scatter(origin), threat);
            if (enemy == null) continue;

            enemy.GrantsExclusiveReward = false; // 기본 전리품 표만
            enemy.DropsPartSalvage = false;

            EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
            if (ai != null) ai.SetDirector(this);
            _reinforcements.Add(enemy);
            SpawnedTotal++;
        }
    }

    // 기체 둘레 고리에서 바닥 칸 하나. 벽·구렁·맵 밖·걸어 못 닿는 칸·탈출 원·착지 불가 지역은 다시 굴린다.
    private bool TryPickOrigin(Vector2 around, out Vector2 origin)
    {
        const int Tries = 24;
        MapGrid grid = _map.Grid;
        bool[] reach = ReachFrom(grid, grid.WorldToCell(around));

        for (int i = 0; i < Tries; i++)
        {
            float angle = GameRandom.World.Range(0f, Mathf.PI * 2f);
            float distance = GameRandom.World.Range(_spawnDistance.x, Mathf.Max(_spawnDistance.x, _spawnDistance.y));
            Vector2 at = around + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            Vector2Int cell = grid.WorldToCell(at);

            if (!grid.Contains(cell) || grid.Get(cell) != TerrainType.Floor || grid.OverlapsWall(at, 1f)) continue;
            if (reach != null && !reach[cell.y * grid.Width + cell.x]) continue;
            if (NoLandingZone.Contains(at) || InExtraction(at)) continue;

            origin = grid.CellCenter(cell);
            return true;
        }

        origin = around;
        return false;
    }

    /// <summary>이 칸이 지금 기체 칸에서 걸어 닿나(확인용). 기체 칸이 막혀 있으면(구렁 위 활공) 거르지 않는다.</summary>
    public bool IsReachable(Vector2 world)
    {
        if (_map == null || _map.Grid == null) return false;
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null) return false;

        MapGrid grid = _map.Grid;
        bool[] reach = ReachFrom(grid, grid.WorldToCell(mecha.transform.position));
        Vector2Int cell = grid.WorldToCell(world);
        return grid.Contains(cell) && (reach == null || reach[cell.y * grid.Width + cell.x]);
    }

    // null = 기체 칸이 걸을 수 없는 칸이라 거르지 않음.
    private bool[] ReachFrom(MapGrid grid, Vector2Int from)
    {
        if (_reachGrid != grid || _reachFrom != from || _reachVersion != grid.Version)
        {
            _reach = grid.FloodWalkable(from, _reach);
            _reachGrid = grid;
            _reachFrom = from;
            _reachVersion = grid.Version;
        }

        return grid.Contains(from) && _reach[from.y * grid.Width + from.x] ? _reach : null;
    }

    private static bool InExtraction(Vector2 at)
    {
        IReadOnlyList<ExtractionZone> zones = ExtractionZone.All;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] == null) continue;
            float r = zones[i].Radius + ExtractionMargin;
            if (((Vector2)zones[i].transform.position - at).sqrMagnitude < r * r) return true;
        }

        return false;
    }

    private Vector2 Scatter(Vector2 center)
    {
        MapGrid grid = _map.Grid;
        for (int i = 0; i < 6; i++)
        {
            float angle = GameRandom.World.Range(0f, Mathf.PI * 2f);
            Vector2 at = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * GameRandom.World.Range(0f, _spawnSpread);
            if (grid.At(at) != TerrainType.Floor || grid.OverlapsWall(at, 0.9f) || MapGrid.IsBlocked(center, at)) continue;
            if (NoLandingZone.Contains(at) || InExtraction(at)) continue;
            return at;
        }

        return center;
    }

    private void Prune()
    {
        for (int i = _reinforcements.Count - 1; i >= 0; i--)
            if (_reinforcements[i] == null || _reinforcements[i].IsDead) _reinforcements.RemoveAt(i);

        if (_farSince.Count == 0) return;
        s_deadKeys.Clear();
        foreach (Enemy key in _farSince.Keys)
            if (key == null || key.IsDead) s_deadKeys.Add(key);
        for (int i = 0; i < s_deadKeys.Count; i++) _farSince.Remove(s_deadKeys[i]);
        s_deadKeys.Clear();
    }

    // 가장 가까운 살아 있는 탄 기체(멀티 — 조종권 전부).
    private static Player NearestMecha(Vector2 from)
    {
        Player best = null;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < PlayerPilot.All.Count; i++)
        {
            Player mecha = PlayerPilot.All[i].Mecha;
            if (mecha == null || mecha.IsDead) continue;
            float sqr = ((Vector2)mecha.transform.position - from).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = mecha; }
        }

        return best;
    }

    #endregion

    #region IEnemyDirector — 증원은 가장 가까운 기체를 쫓는다

    public TargetBase PickTarget(EnemyAIController ai)
    {
        Player mecha = NearestMecha(ai.transform.position);
        return mecha != null ? mecha.GetCompo<TargetBase>() : null;
    }

    public Vector2 MarchDirection(EnemyAIController ai)
    {
        // 길 지도(FieldPaths)가 걷기·비행을 나눠 벽을 돌아간다.
        return ai.HasTarget ? ai.PathDirection : Vector2.zero;
    }

    #endregion
}
