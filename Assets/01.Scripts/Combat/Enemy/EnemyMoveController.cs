using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적의 이동. <b>어디로 갈지는 정하지 않는다</b> — <see cref="EnemyAIController"/>가 방향만 넘긴다.
///
/// 플레이어 이동과 같은 방식이다(Rigidbody2D + 가속). 적만 다른 물리를 쓰면
/// 같은 지형·넉백·상태이상에 서로 다르게 반응해서, 한쪽에서만 나는 버그가 생긴다.
///
/// 속도는 <see cref="AgentStatus.MoveSpeed"/>를 읽는다. 둔화·가속이 modifier로 걸리면
/// 여기를 고치지 않고도 그대로 반영된다.
///
/// <b>다리(<see cref="EnemyLocomotion"/>)는 여기서 갈아 끼운다</b> — 걷기 / 비행 / 제자리.
/// 제자리여도 바라보기는 돈다. 터렛의 포탑이 그것이다: <see cref="_visualRoot"/>를 포탑 머리로 두고
/// <see cref="_turnSpeed"/>를 느리게 잡으면 "천천히 돌아서 피할 틈이 있는" 포탑이 된다.
///
/// <b>떠 있는 몸</b>(<see cref="_altitude"/> &gt; 0 — 드론·부표)은 고도를 가진다. 몸을 띄워 그리는 건 <see cref="UnitHoverFeedback"/>.
/// 떠 있다 죽으면 <b>추락한다</b>(<see cref="IDeathCrash"/>) — 그때 속도로 미끄러지며 고도를 잃고 땅에 닿을 때 부서진다. 플레이어 활공 추락과 같은 길.
///
/// <b>간격 유지</b>(<see cref="_separationRadius"/>) — 떼로 다니는 적(드론)이 한 점에 뭉치지 않게 서로 민다. 길찾기가 아니다.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireAgentComponent(typeof(AgentStatus))]
[RequireAgentComponent(typeof(AgentConditionEffector), optional: true)]
public class EnemyMoveController : MonoBehaviour, IAgentComponent, IDeathCrash
{
    public event Action OnCrashStartedEvent;
    public event Action OnCrashImpactEvent;

    private static readonly List<EnemyMoveController> s_all = new();

    [Tooltip("방향이 바뀔 때 속도가 따라붙는 속도. 클수록 즉각적이다.")]
    [SerializeField, Min(1f)] private float _acceleration = 25f;

    [Tooltip("다리. 걷기는 착지 불가 지역 가장자리에서 멈추고, 비행은 넘고, 제자리는 몸이 안 움직인다(바라보기는 돈다).")]
    [SerializeField] private EnemyLocomotion _locomotion = EnemyLocomotion.Walk;

    [Tooltip("걸을 때 착지 불가 지역 가장자리에서 이만큼 앞에서 멈춘다(유닛).")]
    [SerializeField, Min(0f)] private float _edgeMargin = 0.3f;

    [Tooltip("벽(MapGrid)에 닿는 몸 반지름.")]
    [SerializeField, Min(0.1f)] private float _wallRadius = 0.6f;

    [Header("바라보기")]
    [Tooltip("진행 방향으로 돌릴 오브젝트. 비우면 돌리지 않는다.")]
    [SerializeField] private Transform _visualRoot;

    [Tooltip("리소스가 그려진 정면. 보정은 여기 한 곳에서만 들어간다.")]
    [SerializeField] private FacingType _spriteFacing = FacingType.Up;

    [Tooltip("초당 회전 각도. 포탑이면 느리게 — 이 속도가 곧 피할 틈이다.")]
    [SerializeField, Min(1f)] private float _turnSpeed = 360f;

    [Header("고도 (드론·부표)")]
    [Tooltip("몸이 그림자 위로 떠 있는 높이(월드 유닛). 0이면 땅에 있다. 판정 분류(공중)는 TargetBase가 따로 정한다.")]
    [SerializeField, Min(0f)] private float _altitude;

    [Tooltip("떠 있다 죽으면 추락하는가. 끄면 그 자리에서 바로 부서진다(부표 — 맞으면 바로 터진다).")]
    [SerializeField] private bool _crashOnDeath = true;

    [SerializeField, Min(0.1f)] private float _crashFallDuration = 0.9f;
    [SerializeField, Min(0f)] private float _crashDeceleration = 4f;

    [Header("간격 유지")]
    [Tooltip("이 안의 다른 적을 밀어낸다(유닛). 0이면 끈다. 떼로 다니는 적만.")]
    [SerializeField, Min(0f)] private float _separationRadius;

    [Tooltip("미는 힘. 1이면 이동 입력과 같은 크기까지.")]
    [SerializeField, Min(0f)] private float _separationStrength = 1.2f;

    private Rigidbody2D _rigidbody;
    private Agent _owner;
    private AgentStatus _status;
    private AgentConditionEffector _conditions;

    private Vector2 _moveDirection;
    private float _speedScale = 1f;

    // 멈춰 있을 때 바라볼 쪽. 공격 자세에서 등을 돌리지 않게 한다.
    private Vector2 _lookDirection;

    // 켜져 있으면 움직이는 중에도 _lookDirection을 본다. 대상 주위를 돌며 쏘는 드론.
    private bool _lookWhileMoving;

    private bool _crashing;
    private float _altitude01 = 1f;
    private float _hover01 = 1f;
    private Action _onCrashImpact;

    // 날개 추락(BeginFall) — 몸 쪽(_visualRoot 기준) 쏠림 방향으로 미끄러지며 돈다. 고도는 가속해서 떨어진다.
    private bool _fallSpiral;
    private float _fallDuration;
    private float _fallElapsed;
    private float _fallSpin;
    private float _fallDriftSpeed;
    private Vector2 _fallDriftLocal;

    // 내려앉기·떠오르기 속도(배율/초). 1이면 1초에 평소 고도만큼.
    private const float HoverChangeRate = 1.2f;

    /// <summary>지금 향하고 있는 논리 각도(도). 0° = +X.</summary>
    public float FacingAngle { get; private set; }

    /// <summary>지금 향하고 있는 방향(단위 벡터). 포탑이 보는 쪽으로 쏘는 적이 쓴다.</summary>
    public Vector2 FacingDirection
    {
        get
        {
            float r = FacingAngle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
        }
    }

    public EnemyLocomotion Locomotion => _locomotion;

    public float WallRadius => _wallRadius;

    /// <summary>
    /// <paramref name="from"/>에서 걸어 <paramref name="to"/>에 설 수 있는가 — 벽, 걷는 몸이면 구렁·착지 불가 지역·건물까지. 갈 쪽을 고를 때 쓴다(실제 막기는 FixedUpdate).
    /// 구렁은 가는 쪽으로 <see cref="_edgeMargin"/> 더 앞까지 본다 — 실제 이동(<see cref="NoLandingZone.ClampWalk"/>)이 그만큼 앞에서 멈추므로.
    /// 옆·뒤는 보지 않는다(가장자리에 붙어 선 적도 가장자리에서 멀어지는 쪽은 고를 수 있게).
    /// </summary>
    public bool CanStepTo(Vector2 from, Vector2 to)
    {
        if (MapGrid.Current != null && MapGrid.Current.OverlapsWall(to, _wallRadius)) return false;
        if (_locomotion != EnemyLocomotion.Walk) return true;

        Vector2 dir = to - from;
        Vector2 ahead = dir.sqrMagnitude > 0.0001f ? to + dir.normalized * _edgeMargin : to;
        if (NoLandingZone.Contains(to) || NoLandingZone.Contains(ahead)) return false;
        return !BuildingBody.Overlaps(to, _wallRadius);
    }

    /// <summary>바라보기가 돌 수 있는가. 돌릴 오브젝트가 없으면 <see cref="FacingAngle"/>이 영영 0이다.</summary>
    public bool CanTurn => _visualRoot != null;

    public Vector2 Velocity => RemoteDriven ? _remoteVelocity : _rigidbody.linearVelocity;

    /// <summary>협동 비춤(<see cref="NetEnemyView"/>) — 위치는 비춤이 옮기고, 여기는 받은 방향·고도만 따른다. 스스로 안 움직인다.</summary>
    public bool RemoteDriven { get; private set; }

    private Vector2 _remoteVelocity;

    public void BecomeRemoteView()
    {
        RemoteDriven = true;
        _moveDirection = Vector2.zero;
        _rigidbody.bodyType = RigidbodyType2D.Kinematic;
        _rigidbody.linearVelocity = Vector2.zero;
        _rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        _remoteSampleTime = -1f;
    }

    /// <summary>
    /// 비춤 자세(호스트가 보낸 바라보기·고도 배율·속도). 방향은 받은 값 쪽으로 Update에서 따라간다(빠른 회전이 계단으로 안 보이게). snap이면 바로.
    /// 받은 각은 펼쳐서(감기 없이) 둔다 — 패킷 사이 180° 넘게 돌아도(추락 팽이) 이전 두 샘플의 각속도로 외삽한 쪽에 가장 가까운 바퀴를 골라 거꾸로 돌지 않는다.
    /// </summary>
    public void ApplyRemote(float facingAngle, float hoverTarget, Vector2 velocity, bool snap = false)
    {
        _remoteVelocity = velocity;
        HoverTarget = hoverTarget;

        float facing = NormalizeAngle(facingAngle);
        float now = Time.time;
        if (snap || _remoteSampleTime < 0f)
        {
            // 첫 표본도 지금 화면 각 기준으로 펼친다 — 정규화된 각을 그대로 쓰면 359°→1° 같은 경계에서 한 바퀴 돌아간다.
            _remoteCurrent = snap ? facing : FacingAngle;
            _remoteFacing = snap ? facing : _remoteCurrent + Mathf.DeltaAngle(_remoteCurrent, facing);
            _remoteOmega = 0f;
        }
        else
        {
            float dt = now - _remoteSampleTime;
            if (dt > RemoteOmegaMaxGap) _remoteOmega = 0f; // 오래 끊겼다 — 외삽 안 믿음
            float predicted = _remoteFacing + _remoteOmega * dt;
            float unwrapped = predicted + Mathf.DeltaAngle(predicted, facing);
            // 화면이 한 바퀴 넘게 뒤처지면(끊김·멈춤) 바퀴를 쫓지 않고 지금 각에서 가까운 쪽으로.
            if (Mathf.Abs(unwrapped - _remoteCurrent) > 360f)
            {
                unwrapped = _remoteCurrent + Mathf.DeltaAngle(_remoteCurrent, facing);
                _remoteOmega = 0f;
                dt = 0f;
            }
            if (dt > 0.0001f) _remoteOmega = Mathf.Clamp((unwrapped - _remoteFacing) / dt, -RemoteOmegaMax, RemoteOmegaMax);
            _remoteFacing = unwrapped;

            // 펼친 각이 커지지 않게 둘 다 같은 바퀴만큼 되감는다.
            float wraps = Mathf.Round(_remoteCurrent / 360f) * 360f;
            _remoteCurrent -= wraps;
            _remoteFacing -= wraps;
        }
        _remoteSampleTime = now;

        if (_visualRoot == null || !snap) return;
        FacingAngle = facing;
        _visualRoot.rotation = _spriteFacing.ToRotation(FacingAngle);
    }

    private float _remoteFacing;      // 펼친 목표 각
    private float _remoteCurrent;     // 펼친 지금 각
    private float _remoteOmega;       // 도/초 — 이전 두 샘플
    private float _remoteSampleTime = -1f;
    private const float RemoteFacingSharpness = 18f;
    private const float RemoteOmegaMax = 1440f;
    private const float RemoteOmegaMaxGap = 0.5f;

    private static float NormalizeAngle(float a) => Mathf.Repeat(a + 180f, 360f) - 180f;

    /// <summary>비춤: 호스트 추락이 몇 할 지났나(0~1)로 맞춘다 — 늦게 받거나 늦게 들어와도 같은 높이에서 닿게.</summary>
    public void SyncFall01(float fall01)
    {
        if (!_crashing || !_fallSpiral) return;
        _fallElapsed = Mathf.Max(_fallElapsed, Mathf.Clamp01(fall01) * _fallDuration);
    }

    /// <summary>지금 고도(월드 유닛). 추락하면 0으로 내려간다. 연출(<see cref="UnitHoverFeedback"/>)이 읽는다.</summary>
    public float Altitude => _altitude * _altitude01 * _hover01;

    /// <summary>고도 배율 목표(0~1). 보스가 내려앉을 때 낮춘다 — 판정 분류(공중)는 그대로. 천천히 따라간다.</summary>
    public float HoverTarget { get; set; } = 1f;

    public bool IsCrashing => _crashing;

    /// <summary>선회 속도 배율(0~1). 날개를 잃은 몸(<see cref="WingFlight"/>)이 낮춘다.</summary>
    public float TurnScale { get; set; } = 1f;

    /// <summary>걸음이 내는 추진(0~1). 다리를 잃은 몸(<see cref="SpiderLegRig"/>)이 디딘 다리 수에 따라 매 프레임 정한다 — 정해진 감속이 아니라 걸음의 결과.</summary>
    public float GaitScale { get; set; } = 1f;

    /// <summary>몸 쪽 좌표(<see cref="VisualRoot"/> 로컬)로 움직일 때 더해지는 쏠림 속도(유닛/초). 날개 하나 잃으면 그쪽으로.</summary>
    public Vector2 LocalDrift { get; set; }

    /// <summary>몸이 도는 기준(바라보는 쪽). 없으면 null.</summary>
    public Transform VisualRoot => _visualRoot;

    private bool IsStunned => _conditions != null && _conditions.HasCondition(ConditionType.Stun);

    /// <summary>죽었거나 기절했으면 못 움직인다. AI가 아니라 여기서 막는다 — 조건이 흩어지면 새는 경로가 생긴다.</summary>
    public bool CanMove => _owner != null && !_owner.IsDead && !IsStunned;

    public void Initialize(Agent owner)
    {
        _owner = owner;
        _rigidbody = GetComponent<Rigidbody2D>();

        // 탑다운이라 중력을 쓰지 않는다.
        _rigidbody.gravityScale = 0f;
        _rigidbody.freezeRotation = true;
    }

    public void AfterInitialize()
    {
        _status = _owner.GetCompo<AgentStatus>();
        _conditions = _owner.GetCompo<AgentConditionEffector>();

        // 처음 바라보는 쪽은 놓인 그대로. 0°에서 시작하면 스폰 직후 포탑이 한 바퀴 돌아 제자리를 찾는다.
        if (_visualRoot != null)
            FacingAngle = _visualRoot.eulerAngles.z - _spriteFacing.ToAngleOffset();
    }

    public void Dispose() { }

    private void OnEnable() => s_all.Add(this);
    private void OnDisable() => s_all.Remove(this);

    /// <summary>
    /// 이 방향으로 간다. 길이는 무시하고 방향만 본다. 가는 쪽을 바라본다.
    /// <paramref name="speedScale"/> — 이동 속도 배율(0~1). 순찰은 느리게, 대열 자리를 따라잡을 때는 빠르게.
    /// </summary>
    public void Move(Vector2 direction, float speedScale = 1f)
    {
        _moveDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.zero;
        _speedScale = Mathf.Clamp01(speedScale);
        _lookWhileMoving = false;
    }

    /// <summary>선다. 공격 중에도 몸은 계속 대상을 바라본다.</summary>
    /// <summary>
    /// 넉백 — 속도를 한 번 얹고 평소 가속(<see cref="_acceleration"/>)이 깎아 먹게 둔다. 그 감속으로 약 <paramref name="distance"/>만큼 밀린다.
    /// 벽·건물 막기는 FixedUpdate가 그대로 건다.
    /// </summary>
    public void Push(Vector2 direction, float distance)
    {
        if (_locomotion == EnemyLocomotion.Fixed || _crashing || _owner == null || _owner.IsDead) return;
        if (distance <= 0f) return;

        _rigidbody.linearVelocity += direction * Mathf.Sqrt(2f * _acceleration * distance);
    }

    public void Stop()
    {
        _moveDirection = Vector2.zero;
        _speedScale = 1f;
    }

    /// <summary>
    /// 이쪽을 보게 한다. 공격 자세에서 쓴다 — 멈췄다고 등을 돌린 채 때리면 어디서 맞는지 읽을 수 없다.
    /// <paramref name="whileMoving"/>를 켜면 움직이는 중에도 이쪽을 본다(대상 주위를 돌며 쏘기). <see cref="Move"/>가 끈다.
    /// </summary>
    public void LookAt(Vector2 direction, bool whileMoving = false)
    {
        if (direction.sqrMagnitude <= 0.0001f) return;

        _lookDirection = direction.normalized;
        _lookWhileMoving = whileMoving;
    }

    private void Update()
    {
        if (RemoteDriven && _visualRoot != null && _remoteSampleTime >= 0f && Mathf.Abs(_remoteFacing - _remoteCurrent) > 0.01f)
        {
            float k = 1f - Mathf.Exp(-RemoteFacingSharpness * Time.deltaTime);
            _remoteCurrent += (_remoteFacing - _remoteCurrent) * k;
            FacingAngle = NormalizeAngle(_remoteCurrent);
            _visualRoot.rotation = _spriteFacing.ToRotation(FacingAngle);
        }

        // 추락 중엔 고도 배율을 얼린다 — 착륙 중 처치되어 보스가 HoverTarget을 되돌려도 떠오르지 않고 그대로 떨어진다.
        if (!_crashing && _hover01 != HoverTarget) _hover01 = Mathf.MoveTowards(_hover01, Mathf.Clamp01(HoverTarget), Time.deltaTime * HoverChangeRate);
        if (!_crashing) return;

        _fallElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_fallElapsed / _fallDuration);
        // 날개 추락은 처음엔 버티다 점점 빨리(t²). 죽음 추락은 고르게.
        _altitude01 = 1f - (_fallSpiral ? t * t : t);
        if (t >= 1f) CrashImpact();
    }

    private void FixedUpdate()
    {
        float deltaTime = Time.fixedDeltaTime;

        if (RemoteDriven) return;

        if (_crashing)
        {
            Vector2 v = _rigidbody.linearVelocity;
            if (_fallSpiral)
            {
                // 돌면서 쏠림 방향도 같이 돈다 → 나선. 반지름 ≈ 속도 / 각속도. 떨어질수록 둘 다 커져 비틀거림이 심해진다.
                float f = Fall01;
                FacingAngle = Mathf.Repeat(FacingAngle + _fallSpin * (0.6f + 0.8f * f) * deltaTime + 180f, 360f) - 180f;
                if (_visualRoot != null) _visualRoot.rotation = _spriteFacing.ToRotation(FacingAngle);
                Vector2 want = LocalToWorld(_fallDriftLocal) * (_fallDriftSpeed * (0.5f + f));
                v = Vector2.MoveTowards(v, want, _acceleration * 0.25f * deltaTime);
            }
            else
            {
                float speed = Mathf.Max(0f, v.magnitude - _crashDeceleration * deltaTime);
                v = speed > 0.01f ? v.normalized * speed : Vector2.zero;
            }
            _rigidbody.linearVelocity = MapGrid.ClampVelocity(_rigidbody.position, v, deltaTime, _wallRadius);
            return;
        }

        bool moves = CanMove && _locomotion != EnemyLocomotion.Fixed;

        Vector2 desired = moves ? _moveDirection + Separation() * _separationStrength : Vector2.zero;
        if (desired.sqrMagnitude > 1f) desired.Normalize();

        Vector2 target = desired * CurrentSpeed * GaitScale * (_moveDirection.sqrMagnitude > 0f ? _speedScale : 1f);
        if (moves && LocalDrift.sqrMagnitude > 0f) target += LocalToWorld(LocalDrift);

        Vector2 velocity = _locomotion == EnemyLocomotion.Fixed
            ? Vector2.zero
            : Vector2.MoveTowards(_rigidbody.linearVelocity, target, _acceleration * deltaTime);

        if (_locomotion == EnemyLocomotion.Walk)
        {
            velocity = NoLandingZone.ClampWalk(_rigidbody.position, velocity, deltaTime, _edgeMargin);
            velocity = BuildingBody.ClampVelocity(_rigidbody.position, velocity, deltaTime, _wallRadius);
        }

        // 벽은 나는 몸도 막는다.
        if (_locomotion != EnemyLocomotion.Fixed)
            velocity = MapGrid.ClampVelocity(_rigidbody.position, velocity, deltaTime, _wallRadius);

        _rigidbody.linearVelocity = velocity;

        UpdateFacing(deltaTime);
    }

    private float CurrentSpeed => _status != null ? _status.MoveSpeed.TotalValue : 0f;

    /// <summary>전속(배율 1) 이동 속도. 대열을 따라가는 쪽이 대장의 속도와 견줄 때 쓴다.</summary>
    public float MaxSpeed => CurrentSpeed;

    /// <summary>가까운 동료에게서 멀어지는 방향(가까울수록 세다). 같은 다리끼리만 — 걷는 것과 나는 것은 서로 안 막는다.</summary>
    private Vector2 Separation()
    {
        if (_separationRadius <= 0f) return Vector2.zero;

        Vector2 me = _rigidbody.position;
        Vector2 push = Vector2.zero;

        for (int i = 0; i < s_all.Count; i++)
        {
            EnemyMoveController other = s_all[i];
            if (other == this || other._locomotion != _locomotion || other._owner == null || other._owner.IsDead) continue;

            Vector2 delta = me - other._rigidbody.position;
            float distance = delta.magnitude;
            if (distance >= _separationRadius) continue;

            // 겹쳐 있으면 방향이 없다. 순서로 갈라 준다(연출이 아닌 판정이라 Random을 쓰지 않는다).
            Vector2 away = distance > 0.001f ? delta / distance : (GetInstanceID() < other.GetInstanceID() ? Vector2.right : Vector2.left);
            push += away * (1f - distance / _separationRadius);
        }

        return push;
    }

    /// <summary>
    /// 바라보는 방향은 <b>가는 쪽</b>이 기본이고, 멈춰 있으면 마지막으로 지정된 쪽을 본다.
    /// 속도로만 판단하면 공격하려고 멈추는 순간 방향을 잃는다.
    /// </summary>
    private void UpdateFacing(float deltaTime)
    {
        if (_visualRoot == null) return;

        bool useLook = _lookWhileMoving || _moveDirection.sqrMagnitude <= 0.0001f;
        Vector2 direction = useLook ? _lookDirection : _moveDirection;
        if (direction.sqrMagnitude <= 0.0001f) return;

        float targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        FacingAngle = Mathf.MoveTowardsAngle(FacingAngle, targetAngle, _turnSpeed * Mathf.Max(0.05f, TurnScale) * deltaTime);

        // 리소스 방향 보정은 여기서만 들어간다. 파츠처럼 두 번 걸리면 180° 틀어진다.
        _visualRoot.rotation = _spriteFacing.ToRotation(FacingAngle);
    }

    #region 추락

    public bool TryBeginCrash(Action onImpact)
    {
        // 날개 추락 중에 죽었다(Kill·직접 피해) — 땅에 닿을 때 날개 쪽 다음에 부서지게 잇는다. 안 이으면 Wreck이 영영 안 불린다.
        if (_crashing) { _onCrashImpact += onImpact; return true; }
        // 띄운 고도(_altitude)로 본다 — 착륙(HoverTarget 0)으로 지금 고도가 0이어도 날던 몸은 추락으로 부서진다.
        if (!_crashOnDeath || _altitude * _altitude01 <= 0f) return false;

        _crashing = true;
        _onCrashImpact = onImpact;
        _fallSpiral = false;
        _fallDuration = _crashFallDuration;
        _fallElapsed = 0f;

        OnCrashStartedEvent?.Invoke();
        return true;
    }

    /// <summary>
    /// 추력을 잃고 떨어진다(살아 있는 채로 — <see cref="WingFlight"/>). <paramref name="driftLocal"/>(몸 쪽 방향)으로 미끄러지며
    /// <paramref name="spin"/>도/초로 돈다. 땅에 닿으면 <paramref name="onImpact"/>. 이미 떨어지는 중이면 false.
    /// 비춤(RemoteDriven)은 고도만 내리고 위치·방향은 호스트를 따른다.
    /// </summary>
    public bool BeginFall(float duration, Vector2 driftLocal, float driftSpeed, float spin, Action onImpact)
    {
        if (_crashing) return false;

        _crashing = true;
        _onCrashImpact = onImpact;
        _fallSpiral = true;
        _fallDuration = Mathf.Max(0.1f, duration);
        _fallElapsed = 0f;
        _fallDriftLocal = driftLocal.sqrMagnitude > 0.0001f ? driftLocal.normalized : Vector2.zero;
        _fallDriftSpeed = driftSpeed;
        _fallSpin = spin;
        _moveDirection = Vector2.zero;

        OnCrashStartedEvent?.Invoke();
        return true;
    }

    /// <summary>날개 추락이 몇 할 진행됐나(0~1). 연출용.</summary>
    public float Fall01 => _crashing && _fallSpiral ? Mathf.Clamp01(_fallElapsed / _fallDuration) : 0f;

    private Vector2 LocalToWorld(Vector2 local)
        => _visualRoot != null ? (Vector2)(_visualRoot.rotation * (Vector3)local) : local;

    private void CrashImpact()
    {
        _crashing = false;
        _rigidbody.linearVelocity = Vector2.zero;

        OnCrashImpactEvent?.Invoke();

        Action impact = _onCrashImpact;
        _onCrashImpact = null;
        impact?.Invoke();
    }

    #endregion

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_all.Clear();
}
