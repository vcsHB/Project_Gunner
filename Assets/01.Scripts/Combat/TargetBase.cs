using System;
using UnityEngine;

/// <summary>
/// "전투에서 하나의 대상으로 취급되는 단위". 피해 계산이 아니라 선택되는 방식을 담당한다.
/// - HitBox가 여러 개여도 대상은 하나라는 동일성 기준
/// - TargetType 분류와 물리 레이어 동기화
/// - 대상이 바뀌거나 사라졌음을 알리는 단일 구독 창구
/// - 조준점
/// </summary>
public class TargetBase : MonoBehaviour, IAgentComponent
{
    [SerializeField] private TargetType _defaultTargetType = TargetType.Ground;

    [Tooltip("누구 편인가. 캐스터가 때릴 편을 고를 때 본다. 지상/공중과는 다른 축이다.")]
    [SerializeField] private FactionType _faction = FactionType.Neutral;

    [Tooltip("비워두면 자기 transform. 큰 유닛은 피벗이 발밑이라 따로 잡아주는 게 좋다.")]
    [SerializeField] private Transform _aimPoint;

    [Tooltip("비워두면 자식에서 찾는다. 파괴 불가 대상이면 비워둔 채로 둔다.")]
    [SerializeField] private Health _health;

    [Tooltip("비워두면 자식 Collider2D를 전부 수집한다. TargetType이 바뀌면 이 콜라이더들의 레이어가 함께 바뀐다.")]
    [SerializeField] private Collider2D[] _colliders;

    /// <summary>(대상, 이전 타입, 새 타입)</summary>
    public event Action<TargetBase, TargetType, TargetType> OnTargetTypeChangedEvent;

    /// <summary>사망 또는 풀 반납. 참조를 캐시해 둔 쪽(유도탄, AI 어그로, 락온 UI)은 이것만 구독하면 된다.</summary>
    public event Action<TargetBase> OnTargetLostEvent;

    public Agent Owner { get; private set; }

    /// <summary>
    /// 투사체 몸(미사일)만 — 이 몸을 쏜 쪽. 같은 발사자의 캐스터는 이 몸을 안 맞힌다(<see cref="CasterBase"/>).
    /// 한 번에 여러 발(다연장 랙)이 같은 자리에서 나와 서로 맞고 총구에서 터지지 않게. <see cref="Owner"/>와 따로 둔다 — Owner는 AI·피해 귀속이 Agent로 본다.
    /// <see cref="Projectile"/>가 발사 때 넣고 반납 때 비운다.
    /// </summary>
    public Agent Launcher { get; set; }

    /// <summary>null이면 피해를 받지 않는 대상(디코이, 파괴 불가 엄폐물).</summary>
    public IDamageable Damageable => _health;

    public TargetType CurrentTargetType { get; private set; }

    /// <summary>누구 편인가. 전투 중에 바뀌지 않는다 — 바뀔 일이 생기면 그때 이벤트를 단다.</summary>
    public FactionType Faction => _faction;

    public bool IsAlive => _health == null || !_health.IsDead;

    /// <summary>None이면 일시적으로 노려질 수 없다. (회피 중 무적 등)</summary>
    public bool IsTargetable => CurrentTargetType != TargetType.None && IsAlive;

    public Vector2 AimPosition => _aimPoint != null ? _aimPoint.position : transform.position;

    /// <summary>몸이 정사각형으로 큰 대상(건물)의 반 변. 0이면 점으로 본다 — 거리를 조준점까지 잰다.</summary>
    public float BodyHalfSize { get; private set; }

    /// <summary>몸 표면까지의 거리. 큰 건물은 가운데까지 재면 코앞에서도 사정권 밖이다.</summary>
    public float DistanceFrom(Vector2 point)
    {
        Vector2 delta = point - AimPosition;
        if (BodyHalfSize <= 0f) return delta.magnitude;

        return new Vector2(Mathf.Max(0f, Mathf.Abs(delta.x) - BodyHalfSize), Mathf.Max(0f, Mathf.Abs(delta.y) - BodyHalfSize)).magnitude;
    }

    /// <summary>코드로 세운 몸(건물·전초기지)의 설정. <b>오브젝트를 켜기 전에</b> — Awake가 이 값으로 레이어를 입힌다.</summary>
    public void Setup(FactionType faction, TargetType type, Health health, float bodyHalfSize)
    {
        _faction = faction;
        _defaultTargetType = type;
        _health = health;
        BodyHalfSize = bodyHalfSize;
    }

    private bool _initialized;

    private static readonly System.Collections.Generic.List<TargetBase> s_active = new();

    /// <summary>켜져 있는 대상 전부. 표시(타게팅 마크)가 훑는다 — 판정은 물리 질의(캐스터)로 한다.</summary>
    public static System.Collections.Generic.IReadOnlyList<TargetBase> Active => s_active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_active.Clear();

    private void OnEnable()
    {
        if (!s_active.Contains(this)) s_active.Add(this);
    }

    private void OnDisable() => s_active.Remove(this);

    private void Awake()
    {
        Owner = GetComponentInParent<Agent>();

        // Agent가 없는 단독 대상(폭발통 등)은 아무도 Initialize를 불러주지 않는다.
        if (Owner == null)
            EnsureInitialized();
    }

    public void Initialize(Agent owner)
    {
        Owner = owner;
    }

    public void AfterInitialize()
    {
        EnsureInitialized();
    }

    public void Dispose()
    {
        if (_health != null)
            _health.OnDeadEvent -= HandleDead;
    }

    private void OnDestroy() => Dispose();

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        if (_health == null)
            _health = GetComponentInChildren<Health>(true);

        if (HasNoCollider())
            RefreshColliders();

        if (_health != null)
            _health.OnDeadEvent += HandleDead;

        CurrentTargetType = _defaultTargetType;
        ApplyLayer(CurrentTargetType);
    }

    /// <summary>
    /// 히트박스를 다시 모은다. <b>몸이 갈아끼워지면 불러야 한다.</b>
    ///
    /// 파츠가 프리팹에서 생성되므로 콜라이더도 같이 생겼다 없어진다. 초기화 때 한 번만 모으면
    /// 그 뒤에 붙은 몸은 피격 판정이 통째로 빠지고, <b>아무 에러도 나지 않는다.</b>
    /// 레이어도 다시 입혀야 한다 — 새로 생긴 콜라이더는 프리팹의 레이어를 달고 온다.
    /// </summary>
    public void RefreshColliders()
    {
        _colliders = GetComponentsInChildren<Collider2D>(true);

        ApplyLayer(CurrentTargetType);
    }

    private bool HasNoCollider()
    {
        if (_colliders == null || _colliders.Length == 0) return true;

        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] != null) return false;
        }

        // 길이는 있는데 전부 비어 있는 경우. 몸이 갈리고 난 뒤의 모습이다.
        return true;
    }

    /// <summary>
    /// 분류를 바꾸고 콜라이더 레이어까지 맞춘다.
    /// 물리로 매번 새로 찾는 캐스터는 이것만으로 자동으로 맞고,
    /// 참조를 들고 있는 쪽은 이벤트를 받아 다시 판단해야 한다.
    /// </summary>
    public void SetTargetType(TargetType next)
    {
        // 다른 컴포넌트의 AfterInitialize가 먼저 불러도 나중 초기화가 기본값으로 덮지 않게 — 순서 무관.
        EnsureInitialized();
        if (CurrentTargetType == next) return;

        TargetType prev = CurrentTargetType;
        CurrentTargetType = next;
        ApplyLayer(next);

        OnTargetTypeChangedEvent?.Invoke(this, prev, next);
    }

    public void ResetTargetType() => SetTargetType(_defaultTargetType);

    /// <summary>풀 반납처럼 사망이 아닌 이유로 사라질 때 호출한다.</summary>
    public void NotifyLost() => OnTargetLostEvent?.Invoke(this);

    private void ApplyLayer(TargetType type)
    {
        // None은 대응 레이어가 없다. 레이어는 그대로 두고 IsTargetable로 걸러진다.
        if (type == TargetType.None) return;

        int layer = TargetLayerTableSO.LayerOf(type);
        if (layer < 0) return;

        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] == null) continue;

            _colliders[i].gameObject.layer = layer;
        }
    }

    private void HandleDead() => NotifyLost();

#if UNITY_EDITOR
    private void OnValidate()
    {
        // TargetType은 캐스터가 조합해서 쓰라고 Flags지만, 유닛 본인은 하나만 가져야 한다.
        // 조합된 값은 레이어 대응표에서 찾을 수 없다.
        if (_defaultTargetType != TargetType.None && !Mathf.IsPowerOfTwo((int)_defaultTargetType))
            Debug.LogWarning($"[TargetBase] {name}: TargetType은 하나만 선택해야 합니다.", this);

        // 같은 이유로 편도 하나다. 조합된 값은 "누구 편인지 모르는" 상태라 때릴 수도 못 때릴 수도 있다.
        if (_faction != FactionType.None && !Mathf.IsPowerOfTwo((int)_faction))
            Debug.LogWarning($"[TargetBase] {name}: Faction은 하나만 선택해야 합니다.", this);
    }
#endif
}
