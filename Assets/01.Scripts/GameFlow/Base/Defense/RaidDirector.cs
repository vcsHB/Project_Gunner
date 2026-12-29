using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum RaidPhase
{
    None,       // 기지가 작거나 센터타워가 부서져 시계가 서 있다
    Counting,
    Warning,
    Active,
}

/// <summary>
/// 습격 — 시계·예고·파도·끝. 주둔지 씬에 하나, 필드 씬은 확보 지역 기지(<see cref="FieldSiteHost"/>) 안에 하나. 적에게 대상과 길을 준다(<see cref="IEnemyDirector"/>).
/// 상태는 켜진 터의 것(<see cref="BaseState.Raid"/> = <see cref="SiteState.Raid"/>). 확보 지역: 타워 = 거점 핵심, 들어오는 자리 = 옛 거점 표식 쪽(<see cref="FieldAnchor"/>), 방어 중 터(<see cref="SiteState.Pending"/>)는 시계 정지.
///
/// 시계는 <b>주둔지에 있는 동안만</b> 흐르고 기지 상태에 남는다(<see cref="RaidState"/>). F1로 감은 만큼도 흐르되 예고는 건너뛰지 않는다.
/// 진행 중에는 저장하지 않는다(<see cref="SaveSystem"/>) — 시작할 때 "예고 직전" 시계로 한 번 저장해 두어, 끄면 그 습격은 없던 일이 된다.
/// </summary>
[DefaultExecutionOrder(160)]
public class RaidDirector : MonoBehaviour, IEnemyDirector
{
    public static RaidDirector Current { get; private set; }

    /// <summary>습격 중인가 — 저장·출격·드론 고치기가 막힌다.</summary>
    public static bool IsUnderAttack => Current != null && Current.Phase == RaidPhase.Active;

    [SerializeField] private RaidTableSO _table;

    [Tooltip("적을 하나씩 내보내는 간격(초).")]
    [SerializeField, Min(0.05f)] private float _spawnInterval = 0.5f;

    private readonly List<Enemy> _alive = new();
    private readonly List<Vector2Int> _spawnCells = new();
    private RaidFlowField _flow;
    private bool _flowDirty = true;
    private long _nextFlowMs; // 길 다시 짜기 간격(습격 시계) — 부서짐이 몰려도 FlowRebuildMs에 한 번
    private const long FlowRebuildMs = 250;
    // 길 지도를 한 프레임에 넓히는 칸 수 — 큰 맵(주둔지 512칸, 걸어 닿는 땅 ~13만 칸)을 여러 프레임에 나눠 깐다. 까는 동안은 이전 지도.
    private const int FlowStepBudget = 8000;
    private bool _awaitFlow; // 습격 시작 — 첫 지도가 다 깔리면 들어올 자리를 찾고 첫 파도
    // 건물마다 길에 걸리는 모양(지어짐·부서짐·자리·크기) — 계획·취소·드론 배정 같은 바뀜은 길을 다시 짜지 않는다.
    private readonly Dictionary<int, long> _footprints = new();

    private double _carryMs;
    private long _lastSkip;
    private bool _warned;

    private IRandomSource _random;
    private int _scoreAtStart;
    private int _toSpawn;
    // 파도 타이머 = 습격 시계(_raidMs, 정수 ms)의 끝 시각. 습격 시계는 프레임 시간(TakeMs — timeScale·maximumDeltaTime 적용)으로만 흐른다:
    // 멈춤 = 0, 히트스톱 = 느리게, 얼어붙은 프레임 = 한 틱 상한, 감기(F1)·앱 내려감 = 안 흐름. 전의 deltaTime 누적과 같은 박자.
    // 저장하지 않는다(진행 중엔 저장 안 함).
    private long _raidMs;
    private long _nextSpawnMs;
    private long _waveEndMs;   // 0 = 아직 다 안 나왔다(타임아웃은 마지막 적이 나온 뒤부터)
    private int _killed;
    private int _broken;
    private bool _towerFell;
    private bool _first;

    // 첫 습격 적 약하게 — modifier origin(박싱 금지). 적은 풀링하지 않아 떼지 않는다.
    private static readonly object s_firstRaidOrigin = new();

    public RaidPhase Phase { get; private set; } = RaidPhase.None;
    public int Wave { get; private set; }
    public int WaveCount { get; private set; }
    public int EnemiesLeft => _alive.Count + _toSpawn;

    /// <summary>적이 오는 쪽(안 → 밖). 예고부터 정해져 있다.</summary>
    public Vector2Int Side => InField ? FieldSide(State.Raid.count) : SideOf(State.Raid.count);

    /// <summary>필드 확보 지역의 습격(C-5)이다 — 격자 = 맵, 들어오는 자리 = 옛 거점 쪽.</summary>
    private static bool InField => !SceneFlow.IsInGarrison;

    public long RemainingMs => _table != null ? Math.Max(0L, _table.IntervalMs - State.Raid.clockMs) : 0L;

    /// <summary>습격 사이 간격 — 다른 터의 남은 시간 계산(행성 지도).</summary>
    public long IntervalMs => _table != null ? _table.IntervalMs : 0L;
    public bool ShowsSide => Phase == RaidPhase.Warning || Phase == RaidPhase.Active;

    /// <summary>지금(예고·진행) 정해진 첫 습격이다.</summary>
    public bool IsFirstRaid => Phase == RaidPhase.Active ? _first : State.Raid.IsFirstRaid;

    /// <summary>
    /// 우리 건물이 받는 피해 배율 — 정해진 첫 습격이 진행 중일 때만 표 값(<see cref="RaidTableSO.FirstRaidStructureScale"/>), 아니면 1.
    /// 따로 적어 두지 않고 상태에서 매번 구한다 — 습격이 어떻게 끝나든(이김·짐·치트·씬 떠남) 저절로 1로 돌아간다.
    /// </summary>
    public float StructureDamageScale => Phase == RaidPhase.Active && _first && _table != null ? _table.FirstRaidStructureScale : 1f;

    /// <summary><see cref="StructureDamageScale"/> — 감독이 없으면(필드) 1.</summary>
    public static float CurrentStructureDamageScale => Current != null ? Current.StructureDamageScale : 1f;

    private static BaseState State => BaseState.Current;

    private void Awake()
    {
        Current = this;
        _lastSkip = WorldClock.SkippedMs;
    }

    private void Start()
    {
        BaseState.OnBuildingChangedEvent += HandleBuildingChanged;
        BaseState.OnBuildingRemovedEvent += HandleBuildingRemoved;
        BaseState.OnBuildingBrokenEvent += HandleBuildingBroken;
        if (_table == null) Debug.LogError("[RaidDirector] 습격 표가 없습니다.", this);
    }

    private void OnDestroy()
    {
        BaseState.OnBuildingChangedEvent -= HandleBuildingChanged;
        BaseState.OnBuildingRemovedEvent -= HandleBuildingRemoved;
        BaseState.OnBuildingBrokenEvent -= HandleBuildingBroken;
        if (Current == this) Current = null;
    }

    private static long FootprintOf(BuildingRecord r)
        => unchecked(((long)r.cell.x << 40) ^ ((long)r.cell.y << 20) ^ ((long)r.size << 4) ^ (r.IsBuilt ? 1L : 0L) ^ (r.IsBroken ? 2L : 0L));

    private void HandleBuildingChanged(BuildingRecord record)
    {
        if (record == null) return;
        long now = FootprintOf(record);
        if (_footprints.TryGetValue(record.id, out long was) && was == now) return;
        _footprints[record.id] = now;
        _flowDirty = true;
    }

    private void HandleBuildingRemoved(BuildingRecord record)
    {
        if (record != null) _footprints.Remove(record.id);
        _flowDirty = true;
    }

    private void HandleBuildingBroken(BuildingRecord record)
    {
        _flowDirty = true;
        if (Phase != RaidPhase.Active) return;

        _broken++;
        if (record == State.FindTower()) _towerFell = true; // 피해를 돌리는 중이다 — 끝내는 건 다음 Update에서
    }

    private void Update()
    {
        if (_table == null || SceneFlow.IsLoading || BaseAuthority.IsMirror) return; // 습격은 호스트 것 — 협동 습격은 아직
        if (State.ActiveSite.Pending) // 확보 방어 중(CaptureQuest) — 습격 시계는 확보가 끝난 뒤부터
        {
            Phase = RaidPhase.None;
            _lastSkip = WorldClock.SkippedMs;
            TakeMs();
            return;
        }

        long skipped = WorldClock.SkippedMs - _lastSkip;
        _lastSkip = WorldClock.SkippedMs;
        long frameMs = TakeMs();
        long ms = Math.Max(0L, skipped) + frameMs;

        if (OutpostSite.Current != null) OutpostSite.Current.Advance(ms);

        if (Phase == RaidPhase.Active) TickRaid(frameMs);
        else TickClock(ms);
    }

    // 상태에 남는 시계는 정수 — 소수 몫은 여기 남긴다.
    private long TakeMs()
    {
        _carryMs += Time.deltaTime * 1000.0;
        long whole = (long)_carryMs;
        _carryMs -= whole;
        return whole;
    }

    #region 시계

    /// <summary>기지 규모 점수 = 센터타워 레벨 × 3 + Σ 나머지 건물 레벨(벨트·방벽 제외). 시작 구성이 문턱 바로 아래가 되게 센터타워는 두 번 세지 않는다.</summary>
    public static int Score
    {
        get
        {
            BaseBuilder builder = BaseBuilder.Current;
            if (builder == null) return 0;

            BuildingRecord tower = State.FindTower();
            int sum = tower != null ? tower.level * 3 : 0;
            for (int i = 0; i < State.Buildings.Count; i++)
            {
                BuildingRecord r = State.Buildings[i];
                BuildingDataSO data = builder.FindData(r.dataId);
                if (r == tower || data == null || data.IsWalkable || data.IsWall) continue;
                sum += r.level;
            }

            return sum;
        }
    }

    private void TickClock(long ms)
    {
        RaidState raid = State.Raid;

        // 새 게임 안내 — 첫 습격을 부르기 전엔 평소 시계가 서 있다. 안내가 끝나거나 꺼지면 그때 푼다(이어 하던 사람·안내 끈 사람 = 평소 시계).
        if (raid.held && !raid.scripted)
        {
            // TODO(멀티): 공유 상태(시계 세움)를 로컬 플레이어의 안내가 푼다 — 협동이면 호스트 쪽에서 정할 것(호스트 안내 기준 or 첫 습격 치를 때까지 유지).
            if (TutorialDirector.ReleasesRaidHold) raid.held = false;
            else
            {
                Phase = RaidPhase.None;
                return;
            }
        }

        // 첫 습격은 규모 점수와 무관 — 갓 시작한 기지에도 온다.
        BuildingRecord tower = State.FindTower();
        if (tower == null || tower.IsBroken || (!raid.IsFirstRaid && Score < _table.MinScore))
        {
            Phase = RaidPhase.None;
            return;
        }

        // 확보 지역 습격 중에 떠났다 — 도착하자마자 이어서(예고 없이). 건물 내구도는 떠날 때 그대로.
        if (raid.unfinished && InField)
        {
            Begin();
            if (Phase == RaidPhase.Active) Toast.Warn(Localization.Get("ui.raid.resume", "떠나 있던 사이에도 습격은 끝나지 않았습니다"));
            return;
        }

        long warnAt = _table.IntervalMs - _table.WarningMs;
        long before = raid.clockMs;
        raid.clockMs += ms;

        // 많이 감아도 예고부터 — 준비할 틈 없이 시작하지 않게.
        if (before < warnAt && raid.clockMs > warnAt) raid.clockMs = warnAt;

        if (raid.clockMs < warnAt)
        {
            Phase = RaidPhase.Counting;
            _warned = false;
            return;
        }

        Phase = RaidPhase.Warning;
        if (!_warned)
        {
            _warned = true;
            Toast.Warn(Localization.Format("ui.raid.warning", "습격 예고 — {0}초 뒤 {1}에서", Mathf.CeilToInt(RemainingMs * 0.001f), SideName(Side)));
        }

        if (raid.clockMs >= _table.IntervalMs) Begin();
    }

    /// <summary>
    /// 정해진 첫 습격을 부른다(안내 단계 — <see cref="TutorialStepSO.StartsFirstRaid"/>). 시계를 예고 직전에 두면 평소처럼 예고 → 습격.
    /// 아직 안 치렀으면 늘 건다 — 안내를 껐다 켜서 시계 세움이 풀렸어도, 9-6 전 저장으로 이 단계에 와도 다시 세운다. 치른 뒤(<see cref="RaidState.firstRaidDone"/>)엔 안 부른다. 몇 번 불러도 같다.
    /// </summary>
    public void CallFirstRaid()
    {
        RaidState raid = State.Raid;
        if (_table == null || raid.firstRaidDone || Phase == RaidPhase.Active) return;
        if (raid.held && raid.scripted) return; // 이미 걸림(예고 중)

        raid.held = true;
        raid.scripted = true;
        raid.clockMs = _table.IntervalMs - _table.WarningMs;
        _warned = false;
        Debug.Log("[RaidDirector] 정해진 첫 습격 — 예고 시작");
    }

    /// <summary>[치트] 예고 직전으로 감는다.</summary>
    public void WindToWarning()
    {
        if (Phase == RaidPhase.Active || _table == null) return;
        State.Raid.clockMs = _table.IntervalMs - _table.WarningMs;
        _warned = false;
    }

    private static readonly Vector2Int[] Sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

    // HUD·지도가 매 프레임 묻는다 — 시드마다 System.Random을 새로 만들지 않게 마지막 값만 기억(시드가 키라 판이 바뀌어도 맞다).
    private static int s_sideSeed;
    private static Vector2Int s_side;
    private static bool s_sideCached;

    private static Vector2Int SideOf(int count)
    {
        int seed = SeedOf(count);
        if (s_sideCached && seed == s_sideSeed) return s_side;

        s_sideSeed = seed;
        s_side = Sides[new SeededRandomSource(seed).Range(0, Sides.Length)];
        s_sideCached = true;
        return s_side;
    }

    // 터 시드 — 확보 지역마다 다른 방향·구성(주둔지 = 기지 시드 그대로라 전과 같다).
    private static int SeedOf(int count) => unchecked(State.SiteSeed(State.ActiveSiteId) * 486187739 + count * 16777619);

    // 필드: 옛 거점 표식 중 핵심에서 먼 것 하나(시드) — 없으면 null(주둔지처럼 변 하나).
    private const int MinAnchorCells = 20;
    private const int FallbackAnchorCells = 40;
    private const int MinSpawnCells = 15;

    private static int s_anchorSeed;
    private static int s_anchorTower;
    private static MapDataSO s_anchorMap;
    private static Vector2Int? s_anchor;
    private static bool s_anchorCached;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_sideCached = false;
        s_anchorCached = false;
        s_anchor = null;
        s_anchorMap = null;
    }

    private static Vector2Int TowerCenter(BuildingRecord tower) => tower.cell + new Vector2Int(tower.size / 2, tower.size / 2);

    /// <summary>필드 습격이 들어오는 옛 거점 칸(맵 칸 = 격자 칸). 핵심에서 <see cref="MinAnchorCells"/> 넘게 떨어진 거점 중 시드로 하나.</summary>
    public static Vector2Int? FieldAnchor(int count)
    {
        BuildingRecord tower = State.FindTower();
        MapDataSO map = FieldMap.Current != null ? FieldMap.Current.Data : null;
        if (tower == null || map == null) return null;

        int seed = SeedOf(count);
        if (s_anchorCached && seed == s_anchorSeed && tower.id == s_anchorTower && map == s_anchorMap) return s_anchor;

        Vector2Int center = TowerCenter(tower);
        List<Vector2Int> far = new();
        IReadOnlyList<Vector2Int> strongholds = map.Strongholds;
        for (int i = 0; i < strongholds.Count; i++)
            if ((strongholds[i] - center).sqrMagnitude >= MinAnchorCells * MinAnchorCells) far.Add(strongholds[i]);

        s_anchorSeed = seed;
        s_anchorTower = tower.id;
        s_anchorMap = map;
        s_anchor = far.Count > 0 ? far[new SeededRandomSource(seed ^ 0x2c1b3c6d).Range(0, far.Count)] : (Vector2Int?)null;
        s_anchorCached = true;
        return s_anchor;
    }

    private static Vector2Int FieldSide(int count)
    {
        Vector2Int? anchor = FieldAnchor(count);
        BuildingRecord tower = State.FindTower();
        if (anchor == null || tower == null) return SideOf(count);

        Vector2Int d = anchor.Value - TowerCenter(tower);
        return Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? new Vector2Int(d.x >= 0 ? 1 : -1, 0) : new Vector2Int(0, d.y >= 0 ? 1 : -1);
    }

    public static string SideName(Vector2Int side)
        => side == Vector2Int.up ? Localization.Get("ui.raid.north", "북쪽")
        : side == Vector2Int.down ? Localization.Get("ui.raid.south", "남쪽")
        : side == Vector2Int.right ? Localization.Get("ui.raid.east", "동쪽")
        : Localization.Get("ui.raid.west", "서쪽");

    #endregion

    #region 습격

    /// <summary>지금 시작한다. 시계가 다 되면 저절로, 치트로도.</summary>
    public void Begin()
    {
        BuildingRecord tower = State.FindTower();
        if (Phase == RaidPhase.Active || _table == null || tower == null || tower.IsBroken || BaseGrid.Current == null) return;

        // 끄면 여기로 돌아온다 — 고치던 것도 재료를 돌려받은 채로. 확보 지역은 떠나도 안 끝난 습격으로 남는다(다음 도착에 바로).
        State.Raid.clockMs = _table.IntervalMs - _table.WarningMs;
        State.Raid.unfinished = InField;
        for (int i = 0; i < State.Buildings.Count; i++) State.CancelBuildingRepair(State.Buildings[i]);
        SaveSystem.SaveGarrison();

        Phase = RaidPhase.Active;
        _first = State.Raid.IsFirstRaid;
        _random = new SeededRandomSource(SeedOf(State.Raid.count) ^ 0x5bd1e995);

        // 첫 습격 = 표의 첫 습격 적(드론) — 파도·수도 표의 첫 습격 줄.
        _scoreAtStart = _first ? 0 : Mathf.Max(1, Score);
        WaveCount = _first ? _table.FirstRaidWaves : _table.WavesFor(_scoreAtStart);
        Wave = 0;
        _killed = 0;
        _broken = 0;
        _towerFell = false;
        _alive.Clear();

        // 길은 여러 프레임에 나눠 깐다 — 다 깔리면 들어올 자리·첫 파도(TickRaid).
        StartFlowRebuild();
        _awaitFlow = true;
        Toast.Warn(Localization.Format("ui.raid.begin", "습격 — {0}에서 옵니다", SideName(Side)));
    }

    private void NextWave()
    {
        Wave++;
        _toSpawn = _first ? _table.FirstRaidCount(Wave) : _table.CountFor(_scoreAtStart);
        _nextSpawnMs = _raidMs; // 첫 적은 바로
        _waveEndMs = 0;

        if (_toSpawn == 0) // 낼 적이 없는 파도 — 타임아웃을 바로 건다
            _waveEndMs = _nextSpawnMs + WorldClock.SecondsToMs(Wave >= WaveCount ? _table.LastWaveTimeout : _table.WaveTimeout);
    }

    private void TickRaid(long frameMs)
    {
        _raidMs += frameMs;

        bool building = _flow != null && _flow.IsBuilding;
        if (_flowDirty && _raidMs >= _nextFlowMs && !building) StartFlowRebuild();
        if (_flow != null && _flow.IsBuilding) _flow.Advance(FlowStepBudget);

        if (_awaitFlow)
        {
            if (_flow == null || !_flow.IsReady)
            {
                // 격자·빌더가 아직 없어 깔기를 못 시작했다 — 다음 프레임에 다시.
                if (_flow == null || !_flow.IsBuilding) StartFlowRebuild();
                return;
            }
            if (_flow.IsBuilding) return;
            _awaitFlow = false;
            FindSpawnCells();
            NextWave();
        }

        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            if (_alive[i] != null && !_alive[i].IsDead) continue;
            _alive.RemoveAt(i);
            _killed++;
        }

        if (_towerFell)
        {
            Finish(won: false);
            return;
        }

        if (GameTime.IsPaused) return;

        long now = _raidMs;
        bool last = Wave >= WaveCount;

        if (_toSpawn > 0)
        {
            if (now < _nextSpawnMs) return;

            _nextSpawnMs = now + WorldClock.SecondsToMs(_spawnInterval);
            _toSpawn--;
            SpawnOne();

            // 다 나온 순간부터 타임아웃을 잰다.
            if (_toSpawn == 0)
                _waveEndMs = now + WorldClock.SecondsToMs(last ? _table.LastWaveTimeout : _table.WaveTimeout);
            return;
        }

        if (_alive.Count == 0)
        {
            if (last) Finish(won: true);
            else NextWave();
        }
        else if (_waveEndMs > 0 && now >= _waveEndMs)
        {
            if (last) Finish(won: true);
            else NextWave();
        }
    }

    private void SpawnOne()
    {
        UnitDataSO unit = _first ? _table.PickFirstRaid(_random) : _table.Pick(_scoreAtStart, _random);
        if (unit == null || _spawnCells.Count == 0) return;

        Vector2Int cell = _spawnCells[_random.Range(0, _spawnCells.Count)];
        Enemy enemy = Enemy.Create(unit, BaseGrid.Current.Grid.FootprintCenter(cell, 1));
        if (enemy == null) return;

        EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
        if (ai != null) ai.SetDirector(this);
        if (_first) Weaken(enemy);
        DefenseTurret.TrackKills(enemy);
        _alive.Add(enemy);
    }

    private void Weaken(Enemy enemy)
    {
        if (enemy.AgentStatus == null) return;
        if (_table.FirstRaidHealthBonus != 0f) enemy.AgentStatus.Health.AddModifier(s_firstRaidOrigin, _table.FirstRaidHealthBonus, ModifierMode.Percent);
        if (_table.FirstRaidDamageBonus != 0f) enemy.AgentStatus.Damage.AddModifier(s_firstRaidOrigin, _table.FirstRaidDamageBonus, ModifierMode.Percent);
        if (enemy.AgentHealth != null) enemy.AgentHealth.ResetHealth();
    }

    /// <summary>[치트] 이긴 것으로 끝낸다.</summary>
    public void EndNow()
    {
        if (Phase == RaidPhase.Active) Finish(won: true);
    }

    private void Finish(bool won)
    {
        // 남은 적은 물러난다.
        for (int i = 0; i < _alive.Count; i++)
            if (_alive[i] != null && !_alive[i].IsDead) Destroy(_alive[i].gameObject);

        _alive.Clear();
        _toSpawn = 0;
        _awaitFlow = false;
        State.Raid.clockMs = 0;
        State.Raid.unfinished = false;
        State.Raid.count++;
        Phase = RaidPhase.None;
        _warned = false;

        // 첫 습격이 끝나면(이기든 지든) 평소 시계가 돈다 — 안내 단계는 이걸 보고 넘어간다(TutorialCondFirstRaidDone).
        if (_first)
        {
            State.Raid.held = false;
            State.Raid.scripted = false;
            State.Raid.firstRaidDone = true;
            _first = false;
        }

        if (won)
        {
            Toast.Show(Localization.Format("ui.raid.won", "방어 성공 — 처치 {0} · 부서진 건물 {1}", _killed, _broken));
        }
        else if (InField)
        {
            LoseSite();
            return;
        }
        else
        {
            List<ItemStack> lost = new();
            State.LoseStorage(_table.LossPermille, lost);
            for (int i = 0; i < lost.Count; i++)
                if (lost[i].HasInstance) ItemInstanceRegistry.Release(lost[i].instanceId); // 잃은 개체는 어디에도 없다
            Toast.Warn(Localization.Format("ui.raid.lost", "센터타워가 부서졌습니다 — 잃은 자원: {0}", Summary(lost)));
        }

        SaveSystem.SaveGarrison();
    }

    /// <summary>확보 지역 상실에서 상자로 남는 창고 몫(‰). 나머지는 터와 함께 없어진다.</summary>
    public const int SiteCratePermille = 500;

    // 확보 지역 핵심이 부서졌다(C-6) — 즉시 상실. 건물은 폐허 기록, 창고 절반은 핵심 아래 상자. 터는 이 판이 끝나면 버린다(Pending) — 지금부터 적 지역 규칙.
    private void LoseSite()
    {
        BuildingRecord core = State.FindTower();
        Vector2Int crateCell = Vector2Int.zero;
        if (core != null && FieldSiteHost.Current != null && FieldSiteHost.Current.TryArrival(out Vector2 below) && MapGrid.Current != null)
            crateCell = MapGrid.Current.WorldToCell(below);
        else if (core != null) crateCell = core.cell;

        RuinsRecord ruins = State.RecordRuins(CaptureQuest.CoreDataId, SiteCratePermille, crateCell);
        State.ActiveSite.Pending = true;
        if (FieldRuins.Current != null) FieldRuins.Current.SpawnCrate(ruins);

        string region = FieldMap.Current != null && FieldMap.Current.Region != null ? FieldMap.Current.Region.DisplayName : string.Empty;
        Toast.Warn(Localization.Format("ui.raid.siteLost", "거점 핵심이 부서졌습니다 — {0} 상실. 창고 절반은 핵심 아래 상자에: {1}", region, Summary(new List<ItemStack>(ruins.crate))));
        SaveSystem.SaveSiteLost();
    }

    private static string Summary(List<ItemStack> lost)
    {
        if (lost.Count == 0) return Localization.Get("ui.raid.lostNothing", "없음");

        lost.Sort((a, b) => b.count.CompareTo(a.count));
        StringBuilder sb = new();
        for (int i = 0; i < lost.Count && i < 4; i++)
        {
            ItemDataSO item = lost[i].Resolve();
            if (i > 0) sb.Append(", ");
            sb.Append(item != null ? item.DisplayName : $"#{lost[i].itemId}").Append(' ').Append(lost[i].count);
        }

        if (lost.Count > 4) sb.Append(' ').Append(Localization.Get("ui.tasks.andMore", "외")).Append(' ').Append(lost.Count - 4);
        return sb.ToString();
    }

    // 그 변의 바깥 줄에서, 가운데를 하나 뽑아 그 둘레 — 한 무리로 들어온다. 막힌 변이면 다음 변.
    // 필드: 옛 거점(없으면 그 방향 40칸) 둘레에서 핵심에 닿는 빈 칸 — 핵심 15칸 안은 뺀다. 못 찾으면 변 규칙.
    private void FindSpawnCells()
    {
        BuildGrid grid = BaseGrid.Current.Grid;
        // 주둔지 고정 맵(U-7)도 필드 규칙 먼저 — 변 규칙이면 열린 가장자리(센터타워에서 ~250칸)에서 들어온다.
        if ((InField || BaseGrid.Current.FromFieldMap) && FindFieldSpawnCells(grid)) return;

        int start = Array.IndexOf(Sides, Side);

        for (int turn = 0; turn < Sides.Length; turn++)
        {
            Vector2Int side = Sides[(start + turn) % Sides.Length];
            bool horizontal = side.x == 0;
            int length = horizontal ? grid.Width : grid.Height;
            int center = _random.Range(length / 4, length * 3 / 4);

            _spawnCells.Clear();
            for (int reach = 3; reach <= length && _spawnCells.Count == 0; reach *= 2)
            for (int along = Mathf.Max(0, center - reach); along <= Mathf.Min(length - 1, center + reach); along++)
            for (int depth = 0; depth < 2; depth++)
            {
                Vector2Int cell = horizontal
                    ? new Vector2Int(along, side.y > 0 ? grid.Height - 1 - depth : depth)
                    : new Vector2Int(side.x > 0 ? grid.Width - 1 - depth : depth, along);
                if (_flow.IsFree(cell) && _flow.IsReachable(cell)) _spawnCells.Add(cell);
            }

            if (_spawnCells.Count > 0) return;
        }

        Debug.LogWarning("[RaidDirector] 적이 들어올 자리가 없다.", this);
    }

    private bool FindFieldSpawnCells(BuildGrid grid)
    {
        BuildingRecord tower = State.FindTower();
        if (tower == null) return false;

        Vector2Int center = TowerCenter(tower);
        Vector2Int? found = FieldAnchor(State.Raid.count);
        Vector2Int anchor = found ?? center + Side * FallbackAnchorCells;
        anchor = new Vector2Int(Mathf.Clamp(anchor.x, 0, grid.Width - 1), Mathf.Clamp(anchor.y, 0, grid.Height - 1));

        int limit = Mathf.Max(grid.Width, grid.Height);
        _spawnCells.Clear();
        for (int reach = 3; reach <= limit * 2 && _spawnCells.Count == 0; reach *= 2)
        for (int y = Mathf.Max(0, anchor.y - reach); y <= Mathf.Min(grid.Height - 1, anchor.y + reach); y++)
        for (int x = Mathf.Max(0, anchor.x - reach); x <= Mathf.Min(grid.Width - 1, anchor.x + reach); x++)
        {
            Vector2Int cell = new(x, y);
            if ((cell - center).sqrMagnitude < MinSpawnCells * MinSpawnCells) continue;
            if (_flow.IsFree(cell) && _flow.IsReachable(cell)) _spawnCells.Add(cell);
        }

        return _spawnCells.Count > 0;
    }

    #endregion

    #region 길·대상

    public RaidFlowField Flow => _flow;

    /// <summary>길을 한 번에 다시 깐다(치트·측정). 습격 중에는 <see cref="StartFlowRebuild"/>로 나눠 깐다.</summary>
    public void RebuildFlow()
    {
        StartFlowRebuild();
        _flow?.Advance(int.MaxValue);
    }

    // 지금 상태로 칸 값을 찍고 깔기 시작 — 넓히기는 TickRaid가 프레임마다 FlowStepBudget씩.
    private void StartFlowRebuild()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null || BaseGrid.Current == null) return;

        _flow ??= new RaidFlowField(BaseGrid.Current.Grid);
        _flow.Begin(State, builder.FindData, State.FindTower(), OutpostSite.Current != null ? OutpostSite.Current.BlockedCells : default);
        _flowDirty = false;
        _nextFlowMs = _raidMs + FlowRebuildMs;
        _footprints.Clear();
        for (int i = 0; i < State.Buildings.Count; i++) _footprints[State.Buildings[i].id] = FootprintOf(State.Buildings[i]);
    }

    public TargetBase PickTarget(EnemyAIController ai)
    {
        Vector2 from = ai.transform.position;

        // 나는 것은 곧장 — 가장 가까운 것 아무거나.
        if (ai.Move.Locomotion == EnemyLocomotion.Fly) return Nearest(ai, from, float.MaxValue, turretsOnly: false);

        TargetBase threat = Nearest(ai, from, ai.AttackRange, turretsOnly: true);
        if (threat != null) return threat;

        BuildingRecord tower = State.FindTower();
        if (tower == null || _flow == null) return null;

        int id = _flow.FirstBuildingAlong(from, Mathf.CeilToInt(ai.AttackRange) + 2, tower.id);
        Building building = id != 0 ? BaseBuilder.Current.FindSpawned(id) : null;
        TargetBase target = building != null && building.Body != null ? building.Body.Target : null;
        return target != null && target.IsTargetable && ai.CanHit(target) && target.DistanceFrom(from) <= ai.AttackRange ? target : null;
    }

    public Vector2 MarchDirection(EnemyAIController ai)
    {
        if (ai.Move.Locomotion == EnemyLocomotion.Fly) return ai.DirectionToTarget;
        return _flow != null ? _flow.DirectionFrom(ai.transform.position) : Vector2.zero;
    }

    /// <summary>가장 가까운 우리 것 — 탄 기체 + 건물(<paramref name="turretsOnly"/>면 포탑만). 세워 둔 기체는 노리지 않는다.</summary>
    public static TargetBase Nearest(EnemyAIController ai, Vector2 from, float range, bool turretsOnly)
    {
        TargetBase best = null;
        float bestDistance = range;

        IReadOnlyList<BuildingBody> bodies = BuildingBody.All;
        for (int i = 0; i < bodies.Count; i++)
            if (!turretsOnly || bodies[i].IsTurret) Consider(bodies[i].Target);

        for (int i = 0; i < PlayerPilot.All.Count; i++)
            if (PlayerPilot.All[i].Mecha != null) Consider(PlayerPilot.All[i].Mecha.GetCompo<TargetBase>());

        // 협동 호스트: 게스트 기체(비춤)도 노린다 — 맞으면 비춤이 주인에게 넘긴다(NetMechaView).
        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = 0; i < views.Count; i++)
            if (views[i] != null && views[i].Mecha != null) Consider(views[i].Mecha.GetCompo<TargetBase>());

        return best;

        void Consider(TargetBase target)
        {
            if (target == null || !target.IsTargetable || !ai.CanHit(target)) return;

            float d = target.DistanceFrom(from);
            if (d > bestDistance) return;

            bestDistance = d;
            best = target;
        }
    }

    #endregion
}
