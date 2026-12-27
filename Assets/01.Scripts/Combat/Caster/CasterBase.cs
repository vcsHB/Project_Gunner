using System;
using System.Collections.Generic;
using UnityEngine;

public abstract class CasterBase : MonoBehaviour
{
    protected const int MaxTargetCount = 32;

    public event Action OnCastEvent;

    [Tooltip("때릴 수 있는 대상 분류. 물리 LayerMask는 여기서 자동으로 만들어진다.")]
    [SerializeField] private TargetType _targetTypes = TargetType.Ground | TargetType.Air;

    [Tooltip("때릴 수 있는 편. 적의 공격은 보통 Player + Neutral만 켠다. " +
             "전부 켜두면 적끼리 서로 때린다 — 자기 자신만 자동으로 빠진다.")]
    [SerializeField] private FactionType _hitFactions = FactionType.All;

    /// <summary>
    /// 이 캐스터를 발사한 주체. 투사체처럼 Agent 밑에 있지 않은 경우 스폰 시점에 넣어준다.
    /// </summary>
    public Agent Owner { get; set; }

    /// <summary>
    /// 발사자가 지정한 위력. 무기 스탯으로 쏜 투사체는 Agent 스탯 대신 이걸 쓴다.
    /// null이면 이펙터가 알아서(Owner 스탯 또는 고정값) 판단한다.
    /// </summary>
    public CastPower? Power { get; set; }

    /// <summary>직전 Cast에서 실제로 효과가 들어간 대상 수. 히트박스 중복은 이미 접힌 뒤의 값이다.</summary>
    public int LastHitCount { get; private set; }

    /// <summary>
    /// 보이기만 하는 탄(<see cref="ProjectileLaunchData.visualOnly"/>) — 대상은 찾되(<see cref="LastHitCount"/>, 맞으면 멈춤) 이펙터·<see cref="ApplyWorld"/>는 안 돈다.
    /// 쓰는 쪽(<see cref="Projectile"/>)이 발사마다 정하고 풀로 돌아갈 때 끈다.
    /// </summary>
    public bool VisualOnly { get; set; }

    private ICastEffector[] _castEffectors;
    private readonly Collider2D[] _colliderBuffer = new Collider2D[MaxTargetCount];
    private ContactFilter2D _contactFilter;

    // 같은 TargetBase가 히트박스 여러 개로 잡히는 걸 접기 위한 것
    private readonly List<CastHit> _hits = new();
    private readonly Dictionary<TargetBase, int> _hitIndices = new();

    /// <summary>지금 때릴 수 있는 대상 분류. 덮어쓰지 않았으면 프리팹에 찍힌 값이다.</summary>
    public TargetType TargetTypes { get; private set; }

    private FactionType? _factionOverride;

    /// <summary>지금 때릴 수 있는 편. 덮어쓰지 않았으면 프리팹 값.</summary>
    public FactionType HitFactions => _factionOverride ?? _hitFactions;

    /// <summary>때릴 편을 덮어쓴다. 같은 탄 프리팹을 플레이어와 적이 나눠 쓸 때(적은 적을 맞히지 않는다).</summary>
    public void OverrideHitFactions(FactionType factions) => _factionOverride = factions;

    public void ResetHitFactions() => _factionOverride = null;

    protected virtual void Awake()
    {
        Owner = GetComponentInParent<Agent>();

        ApplyTargetTypes(_targetTypes);

        _castEffectors = GetComponentsInChildren<ICastEffector>();
        for (int i = 0; i < _castEffectors.Length; i++)
        {
            _castEffectors[i].Initialize();
        }
    }

    /// <summary>
    /// 때릴 대상 분류를 덮어쓴다. 같은 투사체 프리팹을 지상 전용·공중 전용 무기가 나눠 쓸 때(<see cref="UnitWeaponSO"/>).
    /// 마스크는 여전히 <see cref="TargetLayerTableSO"/>가 만든다 — 레이어를 직접 받지 않는다.
    /// </summary>
    public void OverrideTargetTypes(TargetType types) => ApplyTargetTypes(types);

    /// <summary>프리팹에 찍힌 값으로 되돌린다. 풀에서 다시 나온 투사체가 이전 무기의 설정을 들고 있으면 안 된다.</summary>
    public void ResetTargetTypes() => ApplyTargetTypes(_targetTypes);

    private void ApplyTargetTypes(TargetType types)
    {
        if (TargetTypes == types && _contactFilter.useLayerMask) return;

        TargetTypes = types;
        _contactFilter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = TargetLayerTableSO.MaskOf(types),
            useTriggers = true,
        };
    }

    public void Cast()
    {
        int count = CastTarget(_contactFilter, _colliderBuffer);

        ResolveHits(_colliderBuffer, count);
        ApplyEffectors();
        if (!VisualOnly) ApplyWorld(_hits);
        AfterCast(_hits);

        OnCastEvent?.Invoke();
    }

    /// <summary>
    /// 도형에 맞는 방식으로 콜라이더를 찾아 buffer에 담고, 담은 개수를 반환한다.
    /// </summary>
    protected abstract int CastTarget(ContactFilter2D filter, Collider2D[] buffer);

    /// <summary>탐색 없이 이미 알고 있는 콜라이더에 바로 적용한다.</summary>
    public void ForceCast(Collider2D[] colliders) => ForceCast(colliders, colliders.Length);

    /// <summary>
    /// 재사용 버퍼를 넘길 때 쓴다. 배열 길이가 아니라 실제로 채워진 개수를 받아야
    /// 지난 번에 남아있던 콜라이더를 다시 때리지 않는다.
    /// </summary>
    public void ForceCast(Collider2D[] colliders, int count)
    {
        ResolveHits(colliders, count);
        ApplyEffectors();
        if (!VisualOnly) ApplyWorld(_hits);
        AfterCast(_hits);

        OnCastEvent?.Invoke();
    }

    /// <summary>
    /// 대상 하나를 더 걸러낸다. 관통 투사체가 이미 맞힌 대상을 제외할 때 쓴다.
    /// 생존·자기 자신 제외는 이 호출 전에 이미 끝나 있다.
    /// </summary>
    protected virtual bool CanAffect(TargetBase target) => true;

    /// <summary>
    /// 공격이 시작된 자리. 맞은 지점(대상 표면에서 이 자리에 가장 가까운 점)을 구하는 기준이다.
    /// 근접·폭발은 캐스터 중심, 투사체는 이번 프레임에 훑기 시작한 자리.
    /// </summary>
    public virtual Vector2 HitOrigin => transform.position;

    /// <summary>공격이 나아가던 방향(공격자 → 대상). 피격 연출의 방향과 넉백에 쓴다.</summary>
    public virtual Vector2 GetHitDirection(in CastHit hit)
    {
        Vector2 delta = hit.Position - HitOrigin;
        return delta.sqrMagnitude > Mathf.Epsilon ? delta.normalized : (Vector2)transform.right;
    }

    /// <summary>
    /// 효과가 다 들어간 뒤. 무엇을 맞혔는지 기록해야 하는 쪽(관통 카운트)이 여기서 처리한다.
    /// 장부만 — 월드를 바꾸는 일은 <see cref="ApplyWorld"/>에(보이기만 탄도 여기는 돈다).
    /// </summary>
    protected virtual void AfterCast(IReadOnlyList<CastHit> hits) { }

    /// <summary>대상 말고 월드를 바꾸는 부수 효과(블럭 깎기 등). <see cref="VisualOnly"/>면 안 돈다.</summary>
    protected virtual void ApplyWorld(IReadOnlyList<CastHit> hits) { }

    /// <summary>
    /// 콜라이더 목록을 대상 목록으로 접는다.
    /// 한 유닛이 히트박스를 여럿 갖고 있어도 효과는 한 번만 들어가야 한다.
    /// </summary>
    private void ResolveHits(Collider2D[] colliders, int count)
    {
        _hits.Clear();
        _hitIndices.Clear();

        for (int i = 0; i < count; i++)
        {
            if (!TryResolve(colliders[i], out CastHit hit)) continue;
            if (!hit.Target.IsTargetable) continue;
            if (Owner != null && hit.Target.Owner == Owner) continue;
            // 같은 발사자의 투사체 몸(다연장 랙의 짝 미사일). 떨어진 미사일의 폭발은 Owner가 비어 여기 안 걸린다 — 연쇄는 그대로.
            if (Owner != null && hit.Target.Launcher == Owner) continue;

            // 편 거르기. 레이어로는 못 나눈다 — 플레이어와 적이 둘 다 지상 유닛이라 같은 레이어다.
            if ((HitFactions & hit.Target.Faction) == 0) continue;

            // 협동: 사람 사이 아군 사격 없음 — 플레이어 기체의 공격은 다른 사람 기체를 안 맞힌다. 혼자면 늘 같은 사람.
            if (Owner is Player shooter && hit.Target.Owner is Player victim && !Player.SamePerson(shooter, victim)) continue;

            if (!CanAffect(hit.Target)) continue;

            if (_hitIndices.TryGetValue(hit.Target, out int index))
            {
                // 원형 실드가 같이 걸리면 실드가 이긴다 — 바깥 껍데기다(장갑 몫은 판정이 안쪽 파츠를 찾아 준다).
                // 그 밖에는 배율이 높은 쪽을 남긴다.
                bool keptShield = _hits[index].HitBox != null && _hits[index].HitBox.IsShield;
                bool newShield = hit.HitBox != null && hit.HitBox.IsShield;

                if (newShield && !keptShield)
                    _hits[index] = hit;
                else if (newShield == keptShield && _hits[index].DamageMultiplier < hit.DamageMultiplier)
                    _hits[index] = hit;

                continue;
            }

            _hitIndices.Add(hit.Target, _hits.Count);
            _hits.Add(hit);
        }

        LastHitCount = _hits.Count;
    }

    private static bool TryResolve(Collider2D collider, out CastHit hit)
    {
        hit = default;
        if (collider == null) return false;

        // 빠른 경로. 히트박스가 소속 대상을 직접 물고 있다.
        if (collider.TryGetComponent(out HitBox hitBox))
        {
            if (hitBox.Target == null) return false;

            hit = new CastHit(hitBox.Target, hitBox, collider);
            return true;
        }

        // 히트박스를 나누지 않은 단순한 대상
        TargetBase target = collider.GetComponentInParent<TargetBase>();
        if (target == null) return false;

        hit = new CastHit(target, null, collider);
        return true;
    }

    private void ApplyEffectors()
    {
        if (VisualOnly || _castEffectors == null) return; // null = Awake 전(에디터 테스트)

        for (int i = 0; i < _castEffectors.Length; i++)
        {
            for (int j = 0; j < _hits.Count; j++)
                _castEffectors[i].Cast(_hits[j]);
        }
    }
}
