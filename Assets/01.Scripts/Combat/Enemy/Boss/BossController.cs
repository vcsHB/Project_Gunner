using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보스 한 기 — 부위(<see cref="BossPart"/>)·페이즈·주저앉음·추가 무기·소환·싸움터(<see cref="BossArena"/>).
/// 이동·대상·주 무기는 보통 적처럼 <see cref="EnemyAIController"/>가 한다. 여기는 그 위에 얹는 것만.
///
/// <b>추가 무기</b> — <see cref="Agent"/>는 같은 타입 컴포넌트를 하나만 등록한다(계층에서 첫 <see cref="UnitWeapon"/> = 주 무기, AI가 쏜다).
/// 나머지 무기는 여기서 Initialize·Tick·Dispose 한다. 무기별로 열리는 페이즈와 달린 부위가 있다 — 부위가 부서지면 그 무기는 멈춘다.
///
/// <b>주저앉음</b> — 부위가 <see cref="_collapseEvery"/>개 부서질 때마다 <see cref="_collapseDuration"/>초 기절. 그동안 못 쏘고
/// 약점 히트박스(<see cref="_weakPoints"/>)가 켜진다. 평소 몸통 히트박스는 프리팹에서 피해 배율을 낮게 둔다(장갑).
/// 늘 드러난 약점(포격형 등 뒤 방열판)은 목록에 넣지 않고 프리팹에 켜 둔다.
///
/// <b>포격</b> — 같은 몸에 <see cref="BossBarrage"/>가 있으면 대상이 사거리 안일 때 페이즈 값으로 쏜다(AI 상태와 상관없음 — 곡사).
/// <b>증원</b> — <see cref="_phaseCalls"/>는 그 페이즈에 들어서는 순간 한 번 부른다. <see cref="_summon"/>(주기 소환)과 따로.
/// </summary>
public class BossController : MonoBehaviour, IAgentComponent
{
    [Serializable]
    public struct WeaponSlot
    {
        public UnitWeapon weapon;

        [Tooltip("이 페이즈(0부터)부터 쏜다.")]
        [Min(0)] public int fromPhase;

        [Tooltip("달린 부위. 부서지면 이 무기는 멈춘다. 비우면 몸통.")]
        public BossPart mount;
    }

    [Serializable]
    public struct PhaseCall
    {
        [Tooltip("이 페이즈(0부터)에 들어설 때 한 번.")]
        [Min(1)] public int phase;

        public UnitDataSO unit;
        [Min(1)] public int count;
    }

    [Header("부위")]
    [SerializeField] private BossPart[] _parts;

    [Tooltip("부위가 하나 부서질 때마다 이동속도에 더하는 비율(Percent).")]
    [SerializeField, Range(-0.5f, 0f)] private float _slowPerBrokenPart = -0.12f;

    [Header("주저앉음")]
    [Tooltip("부위가 이만큼 부서질 때마다 주저앉는다.")]
    [SerializeField, Min(1)] private int _collapseEvery = 2;

    [SerializeField, Min(0.1f)] private float _collapseDuration = 3f;

    [Tooltip("주저앉았을 때만 켜지는 약점(히트박스 달린 오브젝트).")]
    [SerializeField] private GameObject[] _weakPoints;

    [Tooltip("주저앉으면 이만큼 눌린다(몸 그림 y 배율).")]
    [SerializeField] private Transform _bodyVisual;
    [SerializeField, Range(0.5f, 1f)] private float _collapseSquash = 0.8f;

    [Tooltip("떠 있는 보스가 주저앉으면 고도를 이 배율로 내린다(EnemyMoveController.HoverTarget). 1이면 그대로.")]
    [SerializeField, Range(0f, 1f)] private float _collapseHover = 1f;

    [Tooltip("주저앉음 문구 키·기본 문구. 비우면 HUD 기본(주저앉음).")]
    [SerializeField] private string _collapseStatusKey;
    [SerializeField] private string _collapseStatusText;

    [Tooltip("켜면 주무기(첫 UnitWeapon)는 부위가 다 부서진 뒤에만 쏜다 — 포대를 잃고 꺼내는 대체 공격(선회자).")]
    [SerializeField] private bool _primaryAfterAllParts;

    [Header("페이즈")]
    [Tooltip("몸통 체력 비율 문턱(내림차순). 0.667·0.333이면 페이즈 셋.")]
    [SerializeField] private float[] _phaseThresholds = { 0.667f, 0.333f };

    [Tooltip("마지막 페이즈의 쉼 배율 — 1보다 작으면 자주 쏜다.")]
    [SerializeField, Range(0.3f, 1f)] private float _lastPhaseRestScale = 0.75f;

    [SerializeField] private WeaponSlot[] _weapons;

    [Header("소환 (이 페이즈부터)")]
    [SerializeField] private UnitDataSO _summon;
    [SerializeField, Min(0)] private int _summonFromPhase = 2;
    [SerializeField, Min(0.5f)] private float _summonInterval = 9f;
    [SerializeField, Min(1)] private int _summonCount = 2;
    [SerializeField, Min(1)] private int _summonMaxAlive = 4;

    [Header("증원 (페이즈 바뀔 때 한 번)")]
    [SerializeField] private PhaseCall[] _phaseCalls;

    [Tooltip("증원이 나오는 거리(유닛). 몸에서 벽 너머면 다른 각을 고른다.")]
    [SerializeField, Min(1f)] private float _phaseCallDistance = 4f;

    [Header("보상")]
    [Tooltip("이미 잡은 보스의 확정 칸(전용 보상) 확률. 처음 잡으면 늘 준다(BaseState.BossKills).")]
    [SerializeField, Range(0f, 1f)] private float _repeatRewardChance = 0.25f;

    [Tooltip("부위가 부서질 때 그 자리에 떨어질 수 있는 재료(바닥 아이템). 비우면 없음.")]
    [SerializeField] private ItemDataSO _partDrop;

    [SerializeField, Range(0f, 1f)] private float _partDropChance = 0.35f;

    [Header("싸움터")]
    [Tooltip("들어오면 입구가 닫힌다(이기거나 부서져야 나간다). 끄면 싸움터 없음.")]
    [SerializeField] private bool _closeEntrance = true;

    [Tooltip("싸움터 반경(유닛). 스폰 자리가 중심.")]
    [SerializeField, Min(4f)] private float _arenaRadius = 14f;

    /// <summary>페이즈가 바뀌었다(새 페이즈, 0부터).</summary>
    public event Action<int> OnPhaseChangedEvent;

    /// <summary>주저앉음 시작(true)·끝(false).</summary>
    public event Action<bool> OnCollapseChangedEvent;

    /// <summary>부위가 부서졌다(부위, 자리). 폭발은 <see cref="BossFeedback"/>.</summary>
    public event Action<BossPart, Vector2> OnPartBrokenEvent;

    /// <summary>보스가 하나라도 살아 있을 때 HUD가 고른다. 가장 최근에 깨어난 것.</summary>
    public static BossController Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
        OnBossKilledEvent = null;
    }

    private Agent _owner;
    private EnemyAIController _ai;
    private AgentConditionEffector _conditions;
    private UnitWeapon _primary;
    private BossArena _arena;
    private BossBarrage _barrage;
    private EnemyMoveController _move;
    private EnemyManager _enemies;

    private readonly List<UnitWeapon> _owned = new();
    private readonly List<Enemy> _summoned = new();

    private int _phase;
    private int _brokenCount;
    private int _brokenAtLastCollapse;
    private int _calledUpTo;
    private float _collapseEndsAt = -1f;
    private float _nextSummonAt;
    private Vector3 _bodyScale = Vector3.one;

    public int Phase => _phase;
    public int PhaseCount => (_phaseThresholds?.Length ?? 0) + 1;
    public bool IsCollapsed => _collapseEndsAt >= 0f;
    public IReadOnlyList<BossPart> Parts => _parts;
    public Health Health => _owner != null ? _owner.AgentHealth : null;
    public string DisplayName => _owner is Enemy e && e.Data != null ? e.Data.DisplayName : name;
    public IReadOnlyList<float> PhaseThresholds => _phaseThresholds;
    public int BrokenCount => _brokenCount;

    /// <summary>주저앉으면 켜지는 약점이 있는가(HUD 문구).</summary>
    public bool HasCollapseWeakPoints => _weakPoints != null && _weakPoints.Length > 0;

    /// <summary>프리팹이 정한 주저앉음 문구(키, 기본). 키가 비면 null — HUD 기본을 쓴다.</summary>
    public string CollapseStatusKey => string.IsNullOrEmpty(_collapseStatusKey) ? null : _collapseStatusKey;
    public string CollapseStatusText => _collapseStatusText;

    /// <summary>부위가 다 부서졌다(부위가 없으면 거짓).</summary>
    // 날개(WingFlight)는 빼고 센다 — 날개는 주저앉음·느려짐·기관총 열림과 따로, 추력으로 다룬다.
    public bool AllPartsBroken => _nonWingParts > 0 && _brokenNonWing >= _nonWingParts;

    private WingFlight _flight;

    private SpiderLegRig _legRig;
    private int _nonWingParts;
    private int _brokenNonWing;

    /// <summary>날개를 잃고 떨어지는 중 — 못 쏜다.</summary>
    public bool IsFalling => _flight != null && _flight.IsFalling;

    /// <summary>주무기가 지금 쏠 수 있는가(확인용).</summary>
    public bool PrimaryOpen => CanFirePrimary();

    /// <summary>페이즈 증원으로 부른 수(누적, 확인용).</summary>
    public int PhaseCalledCount { get; private set; }

    /// <summary>싸우는 중 — 싸움터가 닫혔거나(있으면) AI가 대상을 잡았다. 체력 바가 이때만 뜬다.</summary>
    public bool IsEngaged => _owner != null && !_owner.IsDead
        && ((_arena != null && _arena.IsClosed) || (_ai != null && _ai.HasTarget));

    /// <summary>AI가 이 기체를 잡았다(싸움터 닫힘 판정용 — 다른 대상이면 아니다).</summary>
    public bool IsTargeting(Agent agent) => agent != null && _ai != null && _ai.AimTarget != null && _ai.AimTarget.Owner == agent;

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        _ai = _owner.GetCompo<EnemyAIController>();
        _conditions = _owner.GetCompo<AgentConditionEffector>();
        _primary = _owner.GetCompo<UnitWeapon>();
        _barrage = _owner.GetCompo<BossBarrage>();
        _enemies = FindFirstObjectByType<EnemyManager>(); // 필드에 하나. 없으면(시험 씬) 직접 세움
        if (_bodyVisual != null) _bodyScale = _bodyVisual.localScale;

        if (_weapons != null)
            for (int i = 0; i < _weapons.Length; i++)
            {
                UnitWeapon w = _weapons[i].weapon;
                if (w == null || w == _primary || _owned.Contains(w)) continue;
                w.Initialize(_owner);
                w.AfterInitialize();
                w.FireGate = CanFire;
                _owned.Add(w);
            }

        if (_primary != null) _primary.FireGate = CanFirePrimary;
        _move = _owner.GetCompo<EnemyMoveController>();
        _flight = _owner.GetCompo<WingFlight>();
        _legRig = GetComponentInChildren<SpiderLegRig>(true);

        _nonWingParts = 0;
        if (_parts != null)
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i] == null) continue;
                _parts[i].OnBrokenEvent += HandlePartBroken;
                if (_flight == null || !_flight.IsWing(_parts[i])) _nonWingParts++;
            }

        SetWeakPoints(false);
        MakePartCollidersPassThrough();

        if (_owner.AgentHealth != null)
        {
            _owner.AgentHealth.OnHealthChangedEvent += HandleHealthChanged;
            _owner.AgentHealth.OnDeadEvent += HandleDead;
        }

        if (_closeEntrance)
        {
            _arena = new GameObject($"{name} Arena").AddComponent<BossArena>();
            _arena.Setup(this, transform.position, _arenaRadius);
        }

        _nextSummonAt = Time.time + _summonInterval;
        Current = this;
    }

    public void Dispose()
    {
        for (int i = 0; i < _owned.Count; i++) if (_owned[i] != null) _owned[i].Dispose();
        _owned.Clear();

        if (_parts != null)
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i] != null) _parts[i].OnBrokenEvent -= HandlePartBroken;

        if (_owner != null && _owner.AgentHealth != null)
        {
            _owner.AgentHealth.OnHealthChangedEvent -= HandleHealthChanged;
            _owner.AgentHealth.OnDeadEvent -= HandleDead;
        }

        if (_arena != null) Destroy(_arena.gameObject);
        if (Current == this) Current = null;
    }

    private void OnEnable()
    {
        if (_owner != null && !_owner.IsDead) Current = this;
    }

    private bool CanFire() => !IsCollapsed && !IsFalling;

    private bool CanFirePrimary() => !IsCollapsed && !IsFalling && (!_primaryAfterAllParts || AllPartsBroken);

    // 협동 비춤(NetEnemyView) — 무기·포격·소환·보상은 호스트에서만.
    private bool IsRemoteView => _owner is Enemy view && view.IsRemoteView;

    private void Update()
    {
        if (_owner == null || _owner.IsDead || IsRemoteView) return;
        float dt = Time.deltaTime;

        if (IsCollapsed && Time.time >= _collapseEndsAt) EndCollapse();

        TickWeapons(dt);
        TickBarrage();
        TickSummon();
    }

    private void TickWeapons(float dt)
    {
        if (_weapons == null) return;

        TargetBase target = _ai != null ? _ai.AimTarget : null;
        bool engaged = target != null && _ai.CurrentState == EnemyStateType.Attack && !IsCollapsed && !IsFalling;

        for (int i = 0; i < _weapons.Length; i++)
        {
            WeaponSlot slot = _weapons[i];
            if (slot.weapon == null || slot.weapon == _primary) continue;

            bool open = _phase >= slot.fromPhase && (slot.mount == null || !slot.mount.IsBroken);
            if (!open)
            {
                if (slot.weapon.Phase != UnitWeaponPhase.Idle) slot.weapon.Stop(true);
                continue;
            }

            bool aimed = engaged && slot.weapon.CanHit(target) && target.DistanceFrom(slot.weapon.Muzzle.position) <= slot.weapon.Range;
            slot.weapon.Tick(aimed, dt);
        }
    }

    private void TickBarrage()
    {
        if (_barrage == null) return;
        TargetBase target = _ai != null ? _ai.AimTarget : null;
        _barrage.Tick(target, _phase, target != null && !IsCollapsed && !IsFalling);
    }

    private void TickSummon()
    {
        if (_summon == null || _phase < _summonFromPhase || Time.time < _nextSummonAt || IsFalling) return;
        if (_ai == null || !_ai.HasTarget) return;

        _nextSummonAt = Time.time + _summonInterval;

        for (int i = _summoned.Count - 1; i >= 0; i--)
            if (_summoned[i] == null || _summoned[i].IsDead) _summoned.RemoveAt(i);

        int room = Mathf.Min(_summonCount, _summonMaxAlive - _summoned.Count);
        int threat = _owner is Enemy e ? e.Threat : RegionThreat.Min;
        for (int i = 0; i < room; i++)
        {
            // 자리라서 월드 시드(ScatterAround). 몸 둘레 3, 벽·구렁 피함.
            Vector2 at = _enemies != null ? _enemies.ScatterAround(transform.position, 3f, 3f) : (Vector2)transform.position;
            Enemy drone = SpawnCalled(_summon, at, threat);
            if (drone != null) _summoned.Add(drone);
        }
    }

    private void HandleHealthChanged(float current, float max)
    {
        if (max <= 0f || _phaseThresholds == null) return;
        // 죽는 한 방(SetHealth가 Die보다 먼저 알림) — 페이즈를 올리지 않는다. 안 그러면 죽으면서 남은 증원을 다 부른다.
        // OnPhaseChangedEvent 구독자 없음, HUD는 Phase를 읽기만 하고 죽으면 닫힌다.
        if (current <= 0f) return;

        float ratio = current / max;
        int phase = 0;
        for (int i = 0; i < _phaseThresholds.Length; i++)
            if (ratio <= _phaseThresholds[i]) phase = i + 1;

        RaisePhase(phase);
    }

    // 페이즈는 되돌아가지 않는다(회복이 있어도).
    private void RaisePhase(int phase)
    {
        if (phase <= _phase) return;
        _phase = phase;

        if (_phase >= PhaseCount - 1 && PhaseCount > 1)
        {
            if (_primary != null) _primary.RestScale = _lastPhaseRestScale;
            for (int i = 0; i < _owned.Count; i++) _owned[i].RestScale = _lastPhaseRestScale;
            if (_barrage != null) _barrage.RestScale = _lastPhaseRestScale;
        }

        CallReinforcements(_phase);

        _nextSummonAt = Mathf.Min(_nextSummonAt, Time.time + 1.5f);
        OnPhaseChangedEvent?.Invoke(_phase);
    }

    // 페이즈 증원 — 문턱 둘을 한 번에 넘으면 사이 페이즈 것도 부른다.
    private void CallReinforcements(int phase)
    {
        if (_phaseCalls == null) return;
        int threat = _owner is Enemy e ? e.Threat : RegionThreat.Min;
        Vector2 center = transform.position;

        for (int p = _calledUpTo + 1; p <= phase; p++)
            for (int i = 0; i < _phaseCalls.Length; i++)
            {
                PhaseCall call = _phaseCalls[i];
                if (call.phase != p || call.unit == null) continue;

                for (int k = 0; k < call.count; k++)
                {
                    Vector2 at = _enemies != null ? _enemies.ScatterAround(center, _phaseCallDistance * 0.6f, _phaseCallDistance) : center;
                    Enemy unit = SpawnCalled(call.unit, at, threat);
                    if (unit != null) PhaseCalledCount++;
                }
            }

        _calledUpTo = Mathf.Max(_calledUpTo, phase);
    }

    // 보스가 부른 적(소환·페이즈 증원) — EnemyManager로 세워 ClearAll(죽음·새 판)이 치운다. 증원 표시: 부위 잔해 부품·확정 칸 없음, 의뢰 처치 안 셈.
    private Enemy SpawnCalled(UnitDataSO unit, Vector2 at, int threat)
    {
        Enemy enemy = _enemies != null ? _enemies.SpawnAt(unit, at, threat) : Enemy.Create(unit, at, threat);
        if (enemy == null) return null;

        enemy.GrantsExclusiveReward = false;
        enemy.DropsPartSalvage = false;
        enemy.CountsForContracts = false;
        return enemy;
    }

    private void HandlePartBroken(BossPart part)
    {
        _brokenCount++;
        bool wing = _flight != null && _flight.IsWing(part);
        if (!wing) _brokenNonWing++;

        // 날개 느려짐은 WingFlight가 추력으로, 다리는 SpiderLegRig가 걸음으로(GaitScale).
        if (!wing && (_legRig == null || !_legRig.Owns(part)) && _owner.AgentStatus != null)
            _owner.AgentStatus.MoveSpeed.AddModifier(part, _slowPerBrokenPart, ModifierMode.Percent);

        Vector2 at = part.transform.position;
        if (!_quietBreak)
        {
            OnPartBrokenEvent?.Invoke(part, at);
            PartBreakFeedback.RaiseBroken(at, false);
        }

        // 비춤은 주저앉음을 호스트 소식(ApplyRemote)으로만 — 여기서 걸면 끝내는 Update가 안 돌아 영영 앉아 있다.
        if (IsRemoteView) return;
        DropPartReward(at);

        if (_brokenNonWing - _brokenAtLastCollapse >= _collapseEvery && !_owner.IsDead && !IsFalling)
        {
            _brokenAtLastCollapse = _brokenNonWing;
            BeginCollapse();
        }
    }

    private bool _quietBreak;

    /// <summary>
    /// 부위·약점 판정은 트리거로 — 몸 밖으로 뻗은 판정(거미 다리 상자 ≈3)이 기체를 밀어내 보이지 않는 벽이 되던 것(E-1).
    /// 캐스터는 트리거도 찾는다(<c>useTriggers</c>, 실드 원과 같음). 몸(그 밖의 콜라이더, 보통 <c>Base</c>)만 부딪힌다.
    /// 약점 = <see cref="_weakPoints"/> 아래이거나 피해 배율 &gt; 1인 히트박스(공성자 방열판).
    /// </summary>
    private void MakePartCollidersPassThrough()
    {
        Collider2D[] colliders = GetComponentsInChildren<Collider2D>(true);
        Collider2D solid = null;
        int solidCount = 0;

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D c = colliders[i];
            if (c.isTrigger) continue;
            if (IsPassThrough(c)) continue;
            solidCount++;
            if (solid == null) solid = c;
        }

        // 몸(딱딱한 콜라이더)이 하나도 안 남으면 겹쳐 지나간다 — 그때는 고치지 않고 알린다.
        if (solidCount == 0)
        {
            Debug.LogWarning($"[BossController] {name}: 부위·약점 말고 몸 콜라이더가 없어 트리거로 바꾸지 않는다.", this);
            return;
        }

        for (int i = 0; i < colliders.Length; i++)
            if (!colliders[i].isTrigger && IsPassThrough(colliders[i])) colliders[i].isTrigger = true;
    }

    // 부위(BossPart 아래)·약점(_weakPoints 아래, 또는 몸 밖 약점 히트박스 — 배율 > 1이고 몸 중심에서 떨어진 것).
    private bool IsPassThrough(Collider2D c)
    {
        if (c.GetComponentInParent<BossPart>(true) != null || UnderWeakPoint(c.transform)) return true;
        HitBox hitBox = c.GetComponent<HitBox>();
        return hitBox != null && hitBox.DamageMultiplier > 1f && c.transform != transform
            && ((Vector2)c.transform.localPosition).sqrMagnitude > 0.0001f;
    }

    private bool UnderWeakPoint(Transform t)
    {
        if (_weakPoints == null) return false;
        for (int i = 0; i < _weakPoints.Length; i++)
            if (_weakPoints[i] != null && t.IsChildOf(_weakPoints[i].transform)) return true;
        return false;
    }

    /// <summary>부위의 순번(<see cref="Parts"/>). 없으면 -1. 협동 맞음 연출이 부위를 실어 보낸다.</summary>
    public int IndexOfPart(BossPart part)
    {
        if (part == null || _parts == null) return -1;
        return System.Array.IndexOf(_parts, part);
    }

    /// <summary>순번의 부위. 범위 밖이면 null.</summary>
    public BossPart PartAt(int index)
        => _parts != null && index >= 0 && index < _parts.Length ? _parts[index] : null;

    /// <summary>늦은 합류 맞춤으로 부위를 부수는 중(연출 없음). 다리 잔해가 본다.</summary>
    public bool IsBreakingQuietly => _quietBreak;

    /// <summary>날개 추락 진행(0~100 정수, 협동 전송). 안 떨어지면 0.</summary>
    public int FallProgress100 => _move != null ? Mathf.RoundToInt(_move.Fall01 * 100f) : 0;

    /// <summary>부서진 부위 비트(<see cref="Parts"/> 순번). 협동 전송.</summary>
    public int BrokenMask
    {
        get
        {
            int mask = 0;
            if (_parts == null) return 0;
            for (int i = 0; i < _parts.Length && i < 31; i++)
                if (_parts[i] != null && _parts[i].IsBroken) mask |= 1 << i;
            return mask;
        }
    }

    /// <summary>
    /// 협동 비춤 — 호스트 보스의 페이즈·부서진 부위·주저앉음을 맞춘다. 판정은 호스트, 여기는 보이기만(보상·증원 없음).
    /// quiet — 늦게 들어와 맞추는 것이라 부서짐 연출을 내지 않는다.
    /// </summary>
    public void ApplyRemote(int phase, int brokenMask, bool collapsed, bool quiet, int fall100 = 0)
    {
        if (!IsRemoteView || _owner == null) return;

        if (_parts != null)
        {
            _quietBreak = quiet;
            try
            {
                for (int i = 0; i < _parts.Length && i < 31; i++)
                    if ((brokenMask & (1 << i)) != 0 && _parts[i] != null && !_parts[i].IsBroken)
                        _parts[i].TryAbsorb(float.MaxValue);
            }
            finally { _quietBreak = false; }
        }

        // 날개가 부서져 막 떨어지기 시작했으면 호스트가 떨어진 만큼 앞당긴다.
        if (fall100 > 0 && _move != null) _move.SyncFall01(fall100 / 100f);

        RaisePhase(Mathf.Clamp(phase, 0, PhaseCount - 1));

        if (_owner.IsDead) return;
        if (collapsed && !IsCollapsed) BeginCollapse();
        else if (!collapsed && IsCollapsed) EndCollapse();
    }

    private void BeginCollapse()
    {
        _collapseEndsAt = Time.time + _collapseDuration;
        _conditions?.AddCondition(ConditionType.Stun, 1, _collapseDuration, this);

        if (_primary != null) _primary.Stop(true);
        for (int i = 0; i < _owned.Count; i++) _owned[i].Stop(true);

        SetWeakPoints(true);
        if (_bodyVisual != null) _bodyVisual.localScale = new Vector3(_bodyScale.x, _bodyScale.y * _collapseSquash, _bodyScale.z);
        if (_move != null) _move.HoverTarget = _collapseHover;
        OnCollapseChangedEvent?.Invoke(true);
    }

    // dying — 처치로 끝날 땐 고도를 되돌리지 않는다(내려앉은 채 추락). 약점·몸 크기만 걷는다.
    private void EndCollapse(bool dying = false)
    {
        _collapseEndsAt = -1f;
        SetWeakPoints(false);
        if (_bodyVisual != null) _bodyVisual.localScale = _bodyScale;
        if (_move != null && !dying) _move.HoverTarget = 1f;
        OnCollapseChangedEvent?.Invoke(false);
    }

    // 부위 재료(직조자 자이로) — 확률은 늘 굴린다(굴림 횟수 고정). 부서진 자리 바닥에.
    private void DropPartReward(Vector2 at)
    {
        if (_partDrop == null) return;

        bool hit = GameRandom.World.Value < _partDropChance;
        if (hit && _partDrop.IsRegistered) WorldItemSpawner.Spawn(new ItemStack(_partDrop.Id, 1), at);
    }

    // 처치 기록 + 확정 칸. 잔해(WreckLoot)·바닥 전리품은 이 뒤(부서짐)에 굴린다.
    private void DecideReward()
    {
        if (_owner is not Enemy enemy || enemy.Data == null) return;

        // 확률은 늘 굴린다 — 처음이어도(굴림 횟수 고정).
        bool lucky = GameRandom.World.Value < _repeatRewardChance;
        // 기록은 대기만 — 탈출해 돌아와야 확정(PlayerPilot.LeaveScene → EndRunBossKills). 부서지면 다음에도 "처음".
        bool first = BaseState.Current.MarkBossKill(enemy.Data.Id, DisplayName);
        enemy.GrantsExclusiveReward = first || lucky;
        LastKillWasFirst = first;

        OnBossKilledEvent?.Invoke(DisplayName, first);
    }

    /// <summary>보스 처치 (이름, 처음인가). 알림은 UI가 구독한다(<see cref="HudBoss"/>).</summary>
    public static event Action<string, bool> OnBossKilledEvent;

    /// <summary>마지막 처치가 처음이었나(확인·연출용).</summary>
    public bool LastKillWasFirst { get; private set; }

    private void SetWeakPoints(bool on)
    {
        if (_weakPoints == null) return;
        for (int i = 0; i < _weakPoints.Length; i++)
            if (_weakPoints[i] != null) _weakPoints[i].SetActive(on);
    }

    private void HandleDead()
    {
        if (!IsRemoteView) DecideReward();

        if (IsCollapsed) EndCollapse(dying: true);
        for (int i = 0; i < _owned.Count; i++) _owned[i].Stop(true);
        if (_barrage != null) _barrage.Clear();
        if (_arena != null) _arena.Release();
        if (Current == this) Current = null;
    }
}
