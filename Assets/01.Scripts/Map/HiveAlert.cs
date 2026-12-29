using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 하이브 경계 = 판의 시계(R-3). 필드 씬에 하나(Managers 아래).
/// 판 시계 = 이 컴포넌트가 센 필드 시간(<see cref="ElapsedMs"/>, <c>Time.deltaTime</c> 누적 — 멈춤·훈련·죽는 중엔 안 감). <c>DateTime</c>을 쓰지 않는다.
///
/// | 단계 | 도달 | 위협 + | 물결 한 번 | 간격 | 살아 있는 증원 상한 |
/// |---|---|---|---|---|---|
/// | 0 | 0:00 | 0 | 4 (첫 물결 0:40) | 45s | 8 |
/// | 1 | 2:45 | 0 | 6 | 40s | 14 |
/// | 2 | 5:30 | 1 | 9 | 35s | 20 |
/// | 3 | 8:15 | 1 | 14 | 30s | 26 |
/// | 4 | 11:00 = 제한 시간 | 2 | 20 | 25s | 30 |
///
/// 물결은 몰이 적(<see cref="_swarmUnits"/>) 위주 — <see cref="_swarmShare"/>만큼.
/// 위협 + 는 <b>새로 나오는 적</b>(맵 자리·증원)에만 — 체급·적 수·부위 잔해/엘리트 부품 등급이 따라 오른다(<see cref="Enemy.Threat"/>). 상한 = 지역 상한(+전진 게이트).
///
/// <b>탈출구</b> — 단계마다 <see cref="ClosedExitsAt"/>개가 닫힌다(마지막 하나는 제한 시간에). 닫는 순서 = 판 시드(<see cref="ExitCloseOrder"/>) — 협동에서도 같은 순서.
/// 닫히기 30초 전 통신 줄. 보스를 잡으면 <see cref="_exitKey"/>(비상 신호기)가 떨어지고, 들고 닫힌 탈출구에 서면 그 탈출구가 다시 열린다(내 화면만 — 탈출은 각자).
/// <b>제한 시간</b>(<see cref="TimeLimitMs"/>)이 지나면 남은 탈출구 전부 닫힘 + 맵의 모든 적이 가장 가까운 기체를 쫓는다(디렉터 = 이것).
/// <b>보스 투하</b> — <see cref="BossDropMs"/>에 맵 넓이(<see cref="BossCountFor"/>)만큼. <see cref="BossWarnMs"/> 전에 자리를 정해 예고·빨간 화살표(<see cref="FieldGuide"/>).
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
    public const long TimeLimitMs = StepMs * MaxStep; // 11:00
    public const long FirstWaveMs = 40_000;
    public const long BossDropMs = 240_000; // 4:00
    public const long BossWarnMs = 20_000;
    public const long ExitWarnMs = 30_000;
    public const int MaxBosses = 3;

    private static readonly int[] s_threatBump = { 0, 0, 1, 1, 2 };
    private static readonly int[] s_waveSize = { 4, 6, 9, 14, 20 };
    private static readonly int[] s_waveIntervalMs = { 45_000, 40_000, 35_000, 30_000, 25_000 };
    private static readonly int[] s_liveCap = { 8, 14, 20, 26, 30 };

    // 투하 자리 조건 — 못 찾으면 1초마다 한 단계씩 느슨하게(0 = 기본). 기체 거리는 모든 기체에서.
    private static readonly float[] s_bossMinDistance = { 35f, 22f, 12f, 6f };
    private static readonly float[] s_bossSpacing = { 40f, 25f, 15f, 8f };
    private static readonly float[] s_bossClearRadius = { 3f, 2f, 1.5f, 1f };
    private static readonly int[] s_bossPlanTries = { 120, 200, 300, 400 };
    private const long BossPlanRetryMs = 1_000;
    private const float GuideInterval = 0.5f;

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

    [Tooltip("몰이 적 — 물결의 대부분. 비우면 _units만.")]
    [SerializeField] private List<UnitDataSO> _swarmUnits = new();

    [Tooltip("물결에서 몰이 적 비율(나머지는 _units).")]
    [SerializeField, Range(0f, 1f)] private float _swarmShare = 0.75f;

    [Tooltip("투하할 보스(무작위 하나씩).")]
    [SerializeField] private List<UnitDataSO> _bossUnits = new();

    [Tooltip("보스가 떨구는 비상 신호기 — 들고 닫힌 탈출구에 서면 다시 연다.")]
    [SerializeField] private ItemDataSO _exitKey;

    public static HiveAlert Current { get; private set; }

    /// <summary>단계가 올랐다(인자 = 새 단계). HUD 깜빡임·통신 줄.</summary>
    public static event Action<int> OnStepRaisedEvent;

    /// <summary>통신 줄로 띄울 한 줄(탈출구 닫힘·보스 예고·제한 시간). <see cref="HudComms"/>가 구독.</summary>
    public static event Action<string> OnNoticeEvent;

    /// <summary>보스를 떨궜다(호스트·혼자). 드롭·기지 연결 고리.</summary>
    public static event Action<Enemy> OnBossDroppedEvent;

    /// <summary>제한 시간이 끝났다 — 탈출구 전부 닫힘, 모든 적 추적.</summary>
    public static event Action OnTimeUpEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnStepRaisedEvent = null;
        OnNoticeEvent = null;
        OnBossDroppedEvent = null;
        OnTimeUpEvent = null;
    }

    // 보스 투하 자리 하나. FieldGuide 주인으로도 쓴다.
    private sealed class BossDrop
    {
        public Vector2 at;
        public Vector2Int cell;
        public Enemy enemy;
        public bool dropped;
    }

    private readonly List<BossDrop> _drops = new();
    private bool _bossPlanned;
    private bool _bossDropped;
    private long _bossDropAtMs;
    private long _nextBossPlanMs;
    private int _bossRelax;
    private bool _bossSeen;      // 이 판에 살아 있는 보스를 본 적(투하·고정·비춤)
    private int _lastExit = -1;  // 최후 수단으로 열어 둔 탈출구 Index
    private FieldMap _hookedMap;
    private bool _hooked;
    private bool _timeUp;
    private int _warnedClosed;
    private readonly HashSet<int> _reopened = new();
    private int[] _exitOrder;
    private int _exitOrderSeed;
    private readonly HashSet<object> _guideOwners = new();
    private readonly HashSet<object> _guideNow = new();
    private static readonly object[] s_guestSpotKeys = { new(), new(), new() };
    private float _nextGuide;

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

    /// <summary>지금 시계가 멈췄는가 — 훈련(안내 9~15)·기체 없음·죽는 중·확보 지역(<see cref="SceneFlow.IsInCapturedRegion"/>).</summary>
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

    /// <summary>제한 시간이 지났다.</summary>
    public bool IsTimeUp => _timeUp;

    /// <summary>제한 시간까지(ms).</summary>
    public long RemainingMs => Math.Max(0L, TimeLimitMs - ElapsedMs);

    /// <summary>열린 탈출구 / 전체(확인·HUD).</summary>
    public int OpenExits
    {
        get
        {
            int n = 0;
            for (int i = 0; i < ExtractionZone.All.Count; i++) if (ExtractionZone.All[i] != null && ExtractionZone.All[i].IsOpen) n++;
            return n;
        }
    }

    public int TotalExits => ExtractionZone.All.Count;

    /// <summary>떨군 보스 수(확인용).</summary>
    public int BossesDropped
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _drops.Count; i++) if (_drops[i].dropped) n++;
            return n;
        }
    }

    /// <summary>예고만 하고 아직 안 떨군 자리 수(확인용).</summary>
    public int BossesPending
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _drops.Count; i++) if (!_drops[i].dropped) n++;
            return n;
        }
    }

    /// <summary>예고 중인 투하 칸을 (x, y) 짝으로 — 게스트에 보낸다.</summary>
    public void CopyPendingBossCells(List<int> into)
    {
        for (int i = 0; i < _drops.Count; i++)
        {
            if (_drops[i].dropped) continue;
            into.Add(_drops[i].cell.x);
            into.Add(_drops[i].cell.y);
        }
    }

    // 협동 게스트(호스트 판 비춤)는 시계를 호스트에서 받고 증원·보스·추적을 하지 않는다.
    private static bool Mirrors => NetWorldTransport.MirrorsWorld;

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

    /// <summary>이 단계에 닫혀 있는 탈출구 수 — 고르게 나눠 마지막 하나는 제한 시간(최고 단계)에. 2개면 0·0·1·1·2.</summary>
    public static int ClosedExitsAt(int step, int exitCount)
    {
        if (exitCount <= 0) return 0;
        return Mathf.Clamp(Mathf.Clamp(step, 0, MaxStep) * exitCount / MaxStep, 0, exitCount);
    }

    /// <summary>이 단계에 이 탈출구(<paramref name="index"/>)가 열려 있나 — 닫는 순서 앞 N개가 닫히고, 다시 연 것은 열림.</summary>
    public static bool IsExitOpen(int step, int index, int[] order, ICollection<int> reopened)
    {
        if (reopened != null && reopened.Contains(index)) return true;
        if (order == null) return true;
        int closed = ClosedExitsAt(step, order.Length);
        for (int k = 0; k < closed; k++) if (order[k] == index) return false;
        return true;
    }

    /// <summary>맵 넓이(칸²)에 따른 투하 보스 수. 30000칸마다 하나 더, 1~<see cref="MaxBosses"/>.</summary>
    public static int BossCountFor(int width, int height)
    {
        long area = (long)Math.Max(0, width) * Math.Max(0, height);
        return (int)Math.Min(MaxBosses, 1 + area / 30_000);
    }

    /// <summary>탈출구 닫는 순서(순번 배열) — 시드만으로 정해진다(협동 게스트도 같은 순서).</summary>
    public static int[] ExitCloseOrder(int seed, int count)
    {
        int[] order = new int[Math.Max(0, count)];
        for (int i = 0; i < order.Length; i++) order[i] = i;

        uint x = (uint)seed * 2654435761u + 0x9E3779B9u;
        for (int i = order.Length - 1; i > 0; i--)
        {
            x ^= x << 13; x ^= x >> 17; x ^= x << 5; // xorshift32
            int j = (int)(x % (uint)(i + 1));
            int t = order[i]; order[i] = order[j]; order[j] = t;
        }

        return order;
    }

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

    private void Awake()
    {
        Current = this;
        if (_bossUnits.Count == 0) Debug.LogError("[HiveAlert] _bossUnits 비었음 — 보스 투하 없음, 제한 시간 뒤 탈출구는 최후 수단 하나만", this);
        if (_exitKey == null) Debug.LogError("[HiveAlert] _exitKey 비었음 — 보스를 잡아도 신호기 없음", this);
    }

    private void OnEnable()
    {
        if (_map == null) _map = FieldMap.Current;
        Hook(true);
    }

    private void OnDisable() => Hook(false);

    // 구독은 짝으로. 맵은 OnEnable 때 없을 수 있어 Start에서 한 번 더(_hookedMap으로 이중 구독 막음).
    private void Hook(bool on)
    {
        if (on == _hooked) return;
        _hooked = on;
        if (on)
        {
            _hookedMap = _map;
            if (_hookedMap != null) _hookedMap.OnLoadedEvent += ResetRun;
            if (_run != null) _run.OnRunStartedEvent += ResetRun;
            Enemy.OnAnyDeadEvent += HandleEnemyDead;
        }
        else
        {
            if (_hookedMap != null) _hookedMap.OnLoadedEvent -= ResetRun;
            _hookedMap = null;
            if (_run != null) _run.OnRunStartedEvent -= ResetRun;
            Enemy.OnAnyDeadEvent -= HandleEnemyDead;
        }
    }

    private void Start()
    {
        if (_map == null) _map = FieldMap.Current;
        if (_hooked && _hookedMap == null && _map != null)
        {
            _hookedMap = _map;
            _map.OnLoadedEvent += ResetRun;
        }

        ResetRun();
    }

    private void OnDestroy()
    {
        ClearGuide();
        _reinforcements.Clear();
        _farSince.Clear();
        _drops.Clear();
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

        for (int i = 0; i < _drops.Count; i++)
            if (_drops[i].enemy != null) Destroy(_drops[i].enemy.gameObject);
        _drops.Clear();
        _bossPlanned = false;
        _bossDropped = false;
        _bossDropAtMs = 0;
        _nextBossPlanMs = 0;
        _bossRelax = 0;
        _bossSeen = false;
        _lastExit = -1;
        _timeUp = false;
        _warnedClosed = 0;
        _reopened.Clear();
        _exitOrder = null;
        ClearGuide();

        for (int i = 0; i < ExtractionZone.All.Count; i++)
            if (ExtractionZone.All[i] != null) ExtractionZone.All[i].SetOpen(true);
    }

    private void Update()
    {
        if (NetWorldTransport.IsJoined) TickFromHost();
        else
        {
            Suppressed = IsSuppressed();
            if (!Suppressed)
            {
                _carryMs += Time.deltaTime * 1000f;
                int whole = (int)_carryMs;
                _carryMs -= whole;
                Advance(whole);
            }
        }

        ApplyExits();
        TryReopenWithKey();

        if (Time.unscaledTime >= _nextGuide)
        {
            _nextGuide = Time.unscaledTime + GuideInterval;
            RefreshGuide();
            TickLastExit();
        }
    }

    // 협동 게스트 — 호스트 시계(ms)를 따라간다. 증원·보스는 호스트 것이 비춰 온다.
    // 호스트보다 앞서 있으면(먼저 셌거나 호스트가 판을 다시 시작) 호스트 값으로 내리고 단계·제한 시간을 다시 맞춘다.
    private void TickFromHost()
    {
        long target = NetWorldTransport.HostHiveMs;
        Suppressed = target < 0 || NetWorldTransport.HostCaptured;
        if (target < 0) return;

        if (target > ElapsedMs) Advance(target - ElapsedMs);
        else if (target < ElapsedMs) RewindTo(target);
    }

    private void RewindTo(long ms)
    {
        ElapsedMs = ms;
        Step = StepAt(ms);
        _timeUp = Step >= MaxStep;
        _warnedClosed = ClosedExitsAt(StepAt(ms + ExitWarnMs), ExtractionZone.All.Count);
        if (!_timeUp && _lastExit >= 0) { _reopened.Remove(_lastExit); _lastExit = -1; }
    }

    /// <summary>시계를 민다(검증·치트에서도 부른다). 단계가 오르면 바로 증원 한 번, 그 뒤로 간격마다.</summary>
    public void Advance(long deltaMs)
    {
        if (deltaMs <= 0) return;
        if (_nextWaveMs == 0) _nextWaveMs = FirstWaveMs; // 0단계 첫 물결
        ElapsedMs += deltaMs;

        TickExitWarning(deltaMs);
        TickBossDrop();

        int step = StepAt(ElapsedMs);
        if (step > Step)
        {
            ThreatBeforeStep = Threat;
            Step = step;
            SpawnWave();
            _nextWaveMs = ElapsedMs + WaveIntervalMs(Step);
            OnStepRaisedEvent?.Invoke(Step);
            ApplyExits();
            if (Step >= MaxStep && !_timeUp) BeginTimeUp();
            return;
        }

        if (ElapsedMs >= _nextWaveMs)
        {
            SpawnWave();
            _nextWaveMs = ElapsedMs + WaveIntervalMs(Step);
        }

        if (ElapsedMs >= _nextStuckCheckMs)
        {
            _nextStuckCheckMs = ElapsedMs + StuckCheckMs;
            DespawnStuck();
            if (_timeUp) HuntAll();
        }
    }

    #region 탈출구·제한 시간

    // 닫힘 = 시드 순서의 앞 N개(다시 연 것 빼고). 매 프레임 — 탈출구는 몇 개뿐이고 SetOpen은 바뀔 때만 일한다.
    private void ApplyExits()
    {
        IReadOnlyList<ExtractionZone> zones = ExtractionZone.All;
        int count = zones.Count;
        if (count == 0) return;

        int seed = RunSession.CurrentSeed;
        if (_exitOrder == null || _exitOrder.Length != count || _exitOrderSeed != seed)
        {
            _exitOrder = ExitCloseOrder(seed, count);
            _exitOrderSeed = seed;
        }

        // 한 번에 여럿 닫혀도(시계 점프) 통신 줄은 한 번, 남은 수는 다 닫은 뒤로.
        // 확보 지역 = 다 연다(판 도중 확보로 이미 닫힌 것도).
        bool captured = NetWorldTransport.IsJoined ? NetWorldTransport.HostCaptured : SceneFlow.IsInCapturedRegion; // 게스트는 호스트 값
        int newlyClosed = 0;
        for (int i = 0; i < count; i++)
        {
            ExtractionZone zone = zones[i];
            if (zone == null) continue;
            bool open = captured || IsExitOpen(Step, zone.Index, _exitOrder, _reopened);
            if (zone.IsOpen && !open) newlyClosed++;
            zone.SetOpen(open);
        }

        if (newlyClosed > 0)
            Notice(newlyClosed == 1
                ? Localization.Format("ui.hive.exitClosed", "[기지] 탈출구 하나가 닫혔다 — 남은 탈출구 {0}", OpenExits)
                : Localization.Format("ui.hive.exitsClosed", "[기지] 탈출구 {0}개가 닫혔다 — 남은 탈출구 {1}", newlyClosed, OpenExits));
    }

    // 다음 닫힘 30초 전 한 번. 30초보다 큰 점프(치트·게스트 따라잡기)면 경고 없이 넘긴다 — 이미 지났거나 곧 닫힘 줄이 뜬다.
    private void TickExitWarning(long deltaMs)
    {
        int count = ExtractionZone.All.Count;
        int soon = ClosedExitsAt(StepAt(ElapsedMs + ExitWarnMs), count);
        if (soon <= ClosedExitsAt(Step, count) || soon <= _warnedClosed) return;
        _warnedClosed = soon;
        if (deltaMs > ExitWarnMs) return;
        Notice(soon >= count
            ? Localization.Get("ui.hive.timeWarn", "[기지] 30초 뒤 제한 시간 — 마지막 탈출구가 닫힌다")
            : Localization.Get("ui.hive.exitWarn", "[기지] 30초 뒤 탈출구 하나가 닫힌다"));
    }

    private void BeginTimeUp()
    {
        _timeUp = true;
        Notice(Localization.Get("ui.hive.timeUp", "[기지] 제한 시간 끝 — 하이브 전체가 몰려온다. 보스를 잡아 신호기로 탈출구를 열어라"));
        HuntAll();
        OnTimeUpEvent?.Invoke();
    }

    // 맵의 모든 적(보스 빼고)이 가장 가까운 기체를 쫓는다(디렉터 없는 적만 — 1초마다, 새로 깬 자리도).
    private void HuntAll()
    {
        if (Mirrors) return;
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
        {
            Enemy enemy = all[i];
            if (enemy == null || enemy.IsDead || enemy.IsRemoteView) continue;
            if (enemy.GetCompo<BossController>() != null) continue; // 보스는 제 싸움터에
            EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
            if (ai != null && ai.Director == null) ai.SetDirector(this);
        }
    }

    // 신호기를 들고 닫힌 탈출구 안에 서면 그 탈출구를 다시 연다(로컬 — 탈출은 각자).
    private void TryReopenWithKey()
    {
        if (_exitKey == null) return;
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || mecha.IsDead) return;

        IReadOnlyList<ExtractionZone> zones = ExtractionZone.All;
        for (int i = 0; i < zones.Count; i++)
        {
            ExtractionZone zone = zones[i];
            if (zone == null || zone.IsOpen || !zone.IsInside) continue;
            if (!TakeKey(mecha)) return;

            _reopened.Add(zone.Index);
            zone.SetOpen(true);
            Notice(Localization.Get("ui.hive.exitReopened", "[기지] 신호기 확인 — 탈출구를 다시 열었다"));
            return;
        }
    }

    private bool TakeKey(Player mecha)
    {
        InventoryController inv = mecha.GetCompo<InventoryController>();
        if (inv == null) return false;
        // Remove는 못 뺀 개수를 돌려준다 — 0이면 뺐다.
        if (inv.Inventory != null && inv.Inventory.Remove(_exitKey.Id, 1) == 0) return true;
        return inv.SafeSlot != null && inv.SafeSlot.Remove(_exitKey.Id, 1) == 0;
    }

    private static void Notice(string line) => OnNoticeEvent?.Invoke(line);

    // 최후 수단 — 제한 시간이 지나고 탈출구가 다 닫혔는데, 이 판에 보스를 한 번도 못 봤고 신호기도 어디에도 없으면
    // 내 기체에서 가장 가까운 탈출구 하나를 열어 둔다(갇힘 방지). 0.5초마다.
    private void TickLastExit()
    {
        if (!_timeUp || _lastExit >= 0 || _bossSeen || OpenExits > 0) return;
        if (_exitKey != null && BeaconExists()) return;

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null) return;

        ExtractionZone best = null;
        float bestSqr = float.MaxValue;
        IReadOnlyList<ExtractionZone> zones = ExtractionZone.All;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] == null) continue;
            float d = ((Vector2)zones[i].transform.position - (Vector2)mecha.transform.position).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = zones[i]; }
        }

        if (best == null) return;
        _lastExit = best.Index;
        _reopened.Add(best.Index);
        best.SetOpen(true);
        Debug.LogWarning("[HiveAlert] 보스 없음·신호기 없음 — 최후 수단으로 탈출구 " + best.Index + " 열어 둠", this);
        Notice(Localization.Get("ui.hive.lastExit", "[기지] 비상 통로 확보 — 가장 가까운 탈출구 하나를 열어 뒀다"));
    }

    // 신호기가 바닥이나 누군가의 적재함(안전 칸 포함)에 있나.
    private bool BeaconExists()
    {
        uint id = _exitKey.Id;
        IReadOnlyList<WorldItem> items = WorldItem.Active;
        for (int i = 0; i < items.Count; i++)
            if (items[i] != null && items[i].Stack.itemId == id) return true;

        for (int i = 0; i < PlayerPilot.All.Count; i++)
        {
            Player mecha = PlayerPilot.All[i] != null ? PlayerPilot.All[i].Mecha : null;
            InventoryController inv = mecha != null ? mecha.GetCompo<InventoryController>() : null;
            if (inv == null) continue;
            if (inv.Inventory != null && inv.Inventory.CountOf(id) > 0) return true;
            if (inv.SafeSlot != null && inv.SafeSlot.CountOf(id) > 0) return true;
        }

        return false;
    }

    #endregion

    #region 보스 투하

    private void TickBossDrop()
    {
        if (Mirrors || _bossUnits.Count == 0 || _enemies == null) return;

        // 자리를 못 찾으면 1초마다 다시, 매번 조건을 한 단계 느슨하게. 늦게 정해져도 예고는 늘 20초.
        if (!_bossPlanned && ElapsedMs >= BossDropMs - BossWarnMs && ElapsedMs >= _nextBossPlanMs)
        {
            PlanBossDrops(_bossRelax);
            if (_drops.Count > 0)
            {
                _bossPlanned = true;
                _bossDropAtMs = Math.Max(BossDropMs, ElapsedMs + BossWarnMs);
                Notice(Localization.Format("ui.hive.bossWarn", "[기지] 보스 투하 예고 — {0}초 뒤, 빨간 화살표", (int)(BossWarnMs / 1000)));
            }
            else
            {
                _nextBossPlanMs = ElapsedMs + BossPlanRetryMs;
                if (_bossRelax < s_bossMinDistance.Length - 1) _bossRelax++;
            }
        }

        if (_bossPlanned && !_bossDropped && ElapsedMs >= _bossDropAtMs)
        {
            _bossDropped = true;
            DropBosses();
        }
    }

    private void PlanBossDrops(int relax)
    {
        _drops.Clear();
        if (_map == null || _map.Grid == null) return;
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null) return;

        relax = Mathf.Clamp(relax, 0, s_bossMinDistance.Length - 1);
        float minDistance = s_bossMinDistance[relax];
        float spacing = s_bossSpacing[relax];
        float clear = s_bossClearRadius[relax];

        MapGrid grid = _map.Grid;
        int want = BossCountFor(grid.Width, grid.Height);
        bool[] reach = ReachFrom(grid, grid.WorldToCell(mecha.transform.position));

        for (int tries = 0; tries < s_bossPlanTries[relax] && _drops.Count < want; tries++)
        {
            Vector2Int cell = new(GameRandom.World.Range(0, grid.Width), GameRandom.World.Range(0, grid.Height));
            if (grid.Get(cell) != TerrainType.Floor) continue;
            if (reach != null && !reach[cell.y * grid.Width + cell.x]) continue;

            Vector2 at = grid.CellCenter(cell);
            if (NearAnyMecha(at, minDistance)) continue;
            if (grid.OverlapsWall(at, clear) || NoLandingZone.Contains(at) || InExtraction(at)) continue;

            bool crowded = false;
            for (int i = 0; i < _drops.Count; i++)
                if ((_drops[i].at - at).sqrMagnitude < spacing * spacing) { crowded = true; break; }
            if (crowded) continue;

            _drops.Add(new BossDrop { at = at, cell = cell });
        }
    }

    // 모든 기체(협동 손님 포함) 중 하나라도 이 거리 안에 있나.
    private static bool NearAnyMecha(Vector2 at, float distance)
    {
        float sqr = distance * distance;
        for (int i = 0; i < PlayerPilot.All.Count; i++)
        {
            Player mecha = PlayerPilot.All[i] != null ? PlayerPilot.All[i].Mecha : null;
            if (mecha == null || mecha.IsDead) continue;
            if (((Vector2)mecha.transform.position - at).sqrMagnitude < sqr) return true;
        }

        return false;
    }

    private void DropBosses()
    {
        int threat = Threat;
        for (int i = 0; i < _drops.Count; i++)
        {
            BossDrop drop = _drops[i];
            drop.dropped = true;
            UnitDataSO unit = _bossUnits[GameRandom.World.Range(0, _bossUnits.Count)];
            if (unit == null) continue;

            Enemy boss = _enemies.SpawnAt(unit, drop.at, threat);
            if (boss == null) continue;
            boss.CountsForContracts = false; // 처치율 분모 밖
            drop.enemy = boss;
            Notice(Localization.Format("ui.hive.bossDropped", "[기지] 보스 투하 — {0}", unit.DisplayName));
            OnBossDroppedEvent?.Invoke(boss);
        }
    }

    // 보스(투하·고정 다)를 잡으면 비상 신호기. 호스트·혼자만(비춤은 이 이벤트를 안 낸다) — 바닥 물건이라 게스트에게도 비춰 간다.
    private void HandleEnemyDead(Enemy enemy)
    {
        if (enemy == null || _exitKey == null || _map == null || _map.Grid == null) return;
        if (enemy.GetCompo<BossController>() == null) return;

        WorldItemSpawner.Spawn(new ItemStack(_exitKey.Id, 1), enemy.transform.position);
        Notice(Localization.Get("ui.hive.keyDropped", "[기지] 보스 격파 — 비상 신호기 회수. 닫힌 탈출구에 들고 서면 열린다"));
    }

    // 빨간 화살표: 예고 자리(호스트 = 내 계획, 게스트 = 받은 칸) + 살아 있는 보스 전부.
    private void RefreshGuide()
    {
        _guideNow.Clear();
        if (_map != null && _map.Grid != null)
        {
            if (Mirrors)
            {
                IReadOnlyList<int> spots = NetWorldTransport.HostBossSpots;
                if (spots != null)
                    for (int i = 0; i + 1 < spots.Count && i / 2 < s_guestSpotKeys.Length; i += 2)
                        SetGuide(s_guestSpotKeys[i / 2], _map.Grid.CellCenter(new Vector2Int(spots[i], spots[i + 1])));
            }
            else
                for (int i = 0; i < _drops.Count; i++)
                    if (!_drops[i].dropped) SetGuide(_drops[i], _drops[i].at);

            IReadOnlyList<Enemy> all = Enemy.All;
            for (int i = 0; i < all.Count; i++)
            {
                Enemy enemy = all[i];
                if (enemy == null || enemy.IsDead || enemy.GetCompo<BossController>() == null) continue;
                _bossSeen = true;
                SetGuide(enemy, enemy.transform.position);
            }
        }

        foreach (object owner in _guideOwners)
            if (!_guideNow.Contains(owner)) FieldGuide.Clear(owner);
        _guideOwners.Clear();
        foreach (object owner in _guideNow) _guideOwners.Add(owner);
    }

    private void SetGuide(object owner, Vector2 at)
    {
        _guideNow.Add(owner);
        FieldGuide.Set(owner, at, GuideTargetType.Boss);
    }

    private void ClearGuide()
    {
        foreach (object owner in _guideOwners) FieldGuide.Clear(owner);
        _guideOwners.Clear();
        _guideNow.Clear();
    }

    #endregion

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
        if (SceneFlow.IsInCapturedRegion) return true; // 확보 지역 — 제한 시간·탈출구 닫힘·보스 투하 없음
        if (CaptureQuest.HoldsClock) return true; // 거점 핵심을 놓고 방어 중 — 시계가 멈춘다(SPEC 질문 3)

        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || mecha.IsDead) return true;

        TutorialFieldSession training = TutorialFieldSession.Current;
        return training != null && training.IsTraining;
    }

    #region 증원

    private void SpawnWave()
    {
        if (Mirrors || _enemies == null || _units.Count == 0) return;

        int room = LiveCap - LiveReinforcements;
        int count = Mathf.Min(WaveSize(Step), room);
        if (count <= 0) return;

        // 지금은 로컬 기체 둘레. 협동에서는 기체마다 돌아가며(호스트).
        Player target = PlayerPilot.LocalMecha;
        if (target == null || target.IsDead || !TryPickOrigin(target.transform.position, out Vector2 origin)) return;

        int threat = Threat;
        for (int i = 0; i < count; i++)
        {
            bool swarm = _swarmUnits.Count > 0 && GameRandom.World.Range(0f, 1f) < _swarmShare;
            List<UnitDataSO> pool = swarm ? _swarmUnits : _units;
            UnitDataSO unit = pool[GameRandom.World.Range(0, pool.Count)];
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

    /// <summary>
    /// 확보 방어 물결 — <paramref name="around"/> 둘레 고리에서 <paramref name="count"/>마리, 대상은 <paramref name="director"/>가 고른다.
    /// 증원으로 센다(처치율·보상 표 밖). 상한(LiveCap)은 보지 않는다 — 방어 물결 크기는 부르는 쪽이 정한다. 낳은 수.
    /// </summary>
    public int SpawnAround(Vector2 around, int count, int threat, IEnemyDirector director, List<Enemy> into = null)
    {
        if (Mirrors || _enemies == null || _units.Count == 0 || count <= 0) return 0;
        if (!TryPickOrigin(around, out Vector2 origin)) return 0;

        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            bool swarm = _swarmUnits.Count > 0 && GameRandom.World.Range(0f, 1f) < _swarmShare;
            List<UnitDataSO> pool = swarm ? _swarmUnits : _units;
            UnitDataSO unit = pool[GameRandom.World.Range(0, pool.Count)];
            if (unit == null) continue;

            Enemy enemy = _enemies.SpawnAt(unit, Scatter(origin), threat);
            if (enemy == null) continue;

            enemy.GrantsExclusiveReward = false;
            enemy.DropsPartSalvage = false;

            EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
            if (ai != null) ai.SetDirector(director ?? this);
            _reinforcements.Add(enemy);
            into?.Add(enemy);
            SpawnedTotal++;
            spawned++;
        }

        return spawned;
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
