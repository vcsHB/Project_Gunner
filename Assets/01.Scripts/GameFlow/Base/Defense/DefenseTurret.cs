using TMPro;
using UnityEngine;

/// <summary>
/// 방어 포탑 — 적 터렛의 무기(<see cref="UnitWeapon"/>)를 그대로 쓰고, 탄은 <b>기지 창고</b>에서 한 발에 하나.
/// 건물 프리팹의 다 지은 모습(BuiltVisual)에 <see cref="Agent"/>와 같이 붙는다 — 다 지어야 켜진다. 맞는 몸은 따로다(<see cref="BuildingBody"/>).
/// </summary>
[RequireComponent(typeof(Agent))]
public class DefenseTurret : MonoBehaviour, IAgentComponent, IAimDirectionProvider, IAimTargetProvider
{
    [Tooltip("도는 머리.")]
    [SerializeField] private Transform _head;

    [Tooltip("리소스가 그려진 정면. 보정은 여기 한 곳에서만.")]
    [SerializeField] private FacingType _spriteFacing = FacingType.Up;

    [SerializeField, Min(1f)] private float _turnSpeed = 220f;

    [Tooltip("이 각도 안으로 돌았을 때만 쏜다(도).")]
    [SerializeField, Range(1f, 45f)] private float _fireAngle = 6f;

    [Tooltip("한 발에 하나씩 쓰는 탄(기지 창고).")]
    [SerializeField] private ItemDataSO _ammo;

    [Tooltip("레벨 하나마다 더해지는 위력 비율.")]
    [SerializeField, Min(0f)] private float _damagePerLevel = 0.3f;

    [Tooltip("탄이 없을 때 켜는 글.")]
    [SerializeField] private TextMeshPro _emptyMark;

    private const float SearchInterval = 0.25f;

    private Building _building;
    private UnitWeapon _weapon;
    private TargetBase _target;
    private float _searchLeft;
    private float _angle = 90f;

    public ItemDataSO Ammo => _ammo;
    public float Range => _weapon != null ? _weapon.Range : 0f;
    public bool HasAmmo { get; private set; } = true;
    public TargetBase AimTarget => _target != null && _target.IsTargetable ? _target : null;

    public Vector2 AimDirection
    {
        get
        {
            float r = _angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
        }
    }

    public void Initialize(Agent owner) => _building = GetComponentInParent<Building>();

    public void AfterInitialize()
    {
        _weapon = GetComponentInChildren<UnitWeapon>(true);
        if (_weapon != null) _weapon.FireGate = TakeAmmo;
        RefreshEmptyMark();
        Localization.OnChangedEvent += RefreshEmptyMark;
    }

    public void Dispose()
    {
        if (_weapon != null) _weapon.FireGate = null;
        Localization.OnChangedEvent -= RefreshEmptyMark;
    }

    private void RefreshEmptyMark()
    {
        if (_emptyMark != null) _emptyMark.text = Localization.Get("ui.turret.noAmmo", "탄 없음");
    }

    // Remove는 못 뺀 개수를 돌려준다.
    // 게스트(비춤)는 창고를 건드리지 않는다 — 탄·피해는 호스트 몫.
    private bool TakeAmmo() => !BaseAuthority.IsMirror && _ammo != null && BaseState.Current.Storage.Remove(_ammo.Id, 1) == 0;

    private void Update()
    {
        if (_weapon == null || _building == null) return;

        _searchLeft -= Time.deltaTime;
        if (_searchLeft <= 0f)
        {
            _searchLeft = SearchInterval;
            HasAmmo = _ammo != null && BaseState.Current.Storage.Has(_ammo.Id);
            _weapon.DamageScale = 1f + _damagePerLevel * Mathf.Max(0, _building.Record != null ? _building.Record.level - 1 : 0);
            _target = _building.IsOperational ? FindTarget() : null;
            if (_emptyMark != null) _emptyMark.gameObject.SetActive(_building.IsOperational && !HasAmmo);
        }

        TargetBase target = AimTarget;
        if (target == null || !HasAmmo || !_building.IsOperational || BaseAuthority.IsMirror)
        {
            _weapon.Stop(false);
            return;
        }

        Vector2 to = target.AimPosition - (Vector2)transform.position;
        float want = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
        _angle = Mathf.MoveTowardsAngle(_angle, want, _turnSpeed * Time.deltaTime);
        if (_head != null) _head.rotation = _spriteFacing.ToRotation(_angle);

        _weapon.Tick(Mathf.Abs(Mathf.DeltaAngle(_angle, want)) <= _fireAngle, Time.deltaTime);
    }

    private TargetBase FindTarget()
    {
        TargetBase best = null;
        float bestDistance = _weapon.Range;

        for (int i = 0; i < TargetBase.Active.Count; i++)
        {
            TargetBase t = TargetBase.Active[i];
            if (t == null || t.Faction != FactionType.Enemy || !t.IsTargetable || !_weapon.CanHit(t)) continue;

            float d = t.DistanceFrom(transform.position);
            if (d > bestDistance) continue;

            bestDistance = d;
            best = t;
        }

        return best;
    }

    /// <summary>이 적을 포탑이 마지막으로 때려 죽이면 그 포탑의 처치 수에 센다.</summary>
    internal static void TrackKills(Enemy enemy)
    {
        Health health = enemy.AgentHealth;
        if (health == null) return;

        // 피해 알림은 체력을 깎은 뒤, 죽음 처리 앞에 온다.
        health.OnDamagedEvent += data =>
        {
            if (health.IsDead || health.CurrentHealth > 0f || data.origin == null) return;
            if (data.origin.TryGetComponent(out DefenseTurret turret) && turret._building != null && turret._building.Record != null)
                turret._building.Record.kills++;
        };
    }
}
