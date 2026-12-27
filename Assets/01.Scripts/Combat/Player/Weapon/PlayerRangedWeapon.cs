using System;
using UnityEngine;

/// <summary>
/// 투사체를 쏘는 무기. 발사 모드, 쿨타임, 산탄, 탄약 소모가 여기 모인다.
///
/// 이펙트·소리·카메라 흔들림은 <b>하지 않는다.</b> 이벤트만 쏘고 표현은 구독자가 한다.
/// 전투 로직이 직접 재생하기 시작하면 서버 권한 구조로 옮길 수 없다.
///
/// 타이머를 코루틴 대신 Update로 도는 이유는 무기가 장비 교체 때 파괴되기 때문이다.
/// 파괴 도중 코루틴이 살아있으면 이미 없는 무기가 한 발 더 쏜다.
/// </summary>
public class PlayerRangedWeapon : PlayerWeaponBase
{
    [Tooltip("탄이 생기는 위치. 비워두면 자식 중 'Muzzle'을 찾고, 그것도 없으면 무기 본체에서 나간다.")]
    [SerializeField] private Transform _muzzle;

    /// <summary>프리팹 안에서 이름으로 찾을 총구. 드래그 한 번을 아낀다.</summary>
    private const string MuzzleName = "Muzzle";




    /// <summary>실제로 한 발 나갔을 때. 인자는 반동 세기다. (머즐 플래시, 소리, 화면 흔들림용)</summary>
    public event Action<float> OnFiredEvent;

    /// <summary>탄이 없어 격발이 실패했을 때.</summary>
    public event Action OnDryFireEvent;

    public WeaponAmmoController Ammo { get; private set; }

    private IAimDirectionProvider _aim;

    private float _cooldown;
    private bool _triggerHeld;

    // 점사
    private int _burstLeft;
    private float _burstTimer;

    // 차지
    private bool _isCharging;
    private float _chargeElapsed;

    /// <summary>차지가 하나도 안 됐을 때의 최소 위력. 0으로 두면 실수 격발이 완전 낭비가 된다.</summary>
    private const float MinChargeRatio = 0.25f;

    public bool IsCharging => _isCharging;

    /// <summary>탄이 생기는 자리. 총구가 없으면 무기 본체. 총구 화염도 여기서 터진다.</summary>
    public Transform Muzzle => _muzzle != null ? _muzzle : transform;

    /// <summary>
    /// 탄이 나가는 방향(퍼짐 적용 전). 조준점을 아는 쪽(<see cref="IAimPointProvider"/>, 플레이어)이면 <b>총구 → 조준점</b>(2026-12-17 — 보이는 팔 방향과 맞는 방향을 같게),
    /// 조준점이 몸 가까이면 겨누는 방향. 겨누는 쪽이 없으면 무기가 보고 있는 쪽이다.
    /// 팔에 달린 것은 아트 공간에 살아서 +Y가 앞이다(HandActionBase) — right를 쓰면 90도 틀어진다.
    /// </summary>
    public Vector2 FireDirection
    {
        get
        {
            if (_aim == null) return transform.up;

            if (_aim is IAimPointProvider point && AimPointRule.UsesPoint(point))
            {
                Vector2 toPoint = point.AimPosition - (Vector2)Muzzle.position;
                if (toPoint.sqrMagnitude > 0.01f && Vector2.Dot(toPoint, _aim.AimDirection) > 0f) return toPoint.normalized;
            }

            return _aim.AimDirection;
        }
    }

    /// <summary>0~1. 차지 무기 UI가 그대로 쓴다.</summary>
    public float ChargeRatio01 => _isCharging ? ChargeRatio() : 0f;

    public override void Initialize(Agent owner, EquipSlotType slot, ItemStack stack)
    {
        base.Initialize(owner, slot, stack);

        ResolveMuzzle();

        InventoryController inventoryController = null;
        if (owner != null)
        {
            _aim = owner.GetCompo<IAimDirectionProvider>();
            inventoryController = owner.GetCompo<InventoryController>();
        }

        Ammo = new WeaponAmmoController(this, inventoryController);
    }

    /// <summary>
    /// 총구를 지정하지 않았으면 이름으로 찾는다. 무기 프리팹마다 드래그하는 일을 없앤다.
    /// 끝내 못 찾으면 무기 본체에서 나가는데, 그건 보통 틀린 위치라 경고를 남긴다.
    /// </summary>
    private void ResolveMuzzle()
    {
        if (_muzzle != null) return;

        Transform[] children = GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name != MuzzleName) continue;

            _muzzle = children[i];
            return;
        }

        Debug.LogWarning($"[Weapon] {name}에 '{MuzzleName}'이 없습니다. 탄이 무기 중심에서 나갑니다.", this);
    }

    public override void OnUnequipped()
    {
        // 차지를 먼저 끈다. base가 OnUseReleased를 부르는데,
        // 차지 중이면 그게 격발로 이어져서 무기를 떼는 것만으로 한 발이 나간다.
        _isCharging = false;
        _chargeElapsed = 0f;
        _burstLeft = 0;

        base.OnUnequipped();

        // 떼면 식는다. 교체는 안전지대에서만 일어나므로 그때 식는 것이 자연스럽고,
        // 들고 있는 동안에만 뜨겁다는 규칙이 저장할 상태를 없앤다.
        Heat?.Reset();
    }

    #region Input

    /// <summary>
    /// 연사만 잡고 있으면 된다. 단발·점사는 눌렀다 떼야 다음 발이 나가고,
    /// 차지는 떼는 순간 나간다. (<see cref="HandActionBase.HoldsTrigger"/>)
    /// </summary>
    public override bool HoldsTrigger => CurrentFireMode == WeaponFireMode.Auto;

    /// <summary>차지는 다 차야 제 위력이 나온다. 그만큼 눌러두라고 알려준다.</summary>
    public override float TriggerHoldTime
        => CurrentFireMode == WeaponFireMode.Charge
            ? Mathf.Max(0f, Status.Value(WeaponStatType.ChargeTime))
            : 0f;

    public override void OnUsePressed()
    {
        _triggerHeld = true;

        switch (CurrentFireMode)
        {
            case WeaponFireMode.Charge:
                _isCharging = true;
                _chargeElapsed = 0f;
                break;

            case WeaponFireMode.Burst:
                if (_cooldown <= 0f && _burstLeft <= 0)
                {
                    _burstLeft = Mathf.Max(1, Mathf.RoundToInt(Status.Value(WeaponStatType.BurstCount)));
                    _burstTimer = 0f;
                }
                break;

            default:
                TryFire(1f);
                break;
        }
    }

    /// <summary>팔이 부서졌다. 차지·점사를 쏘지 않고 버린다.</summary>
    protected override void Interrupt()
    {
        _triggerHeld = false;
        _isCharging = false;
        _chargeElapsed = 0f;
        _burstLeft = 0;
    }

    public override void OnUseReleased()
    {
        _triggerHeld = false;

        if (!_isCharging) return;

        // 차지는 뗄 때 나간다. 덜 찼으면 덜 찬 만큼만.
        float ratio = ChargeRatio();
        _isCharging = false;
        _chargeElapsed = 0f;

        TryFire(ratio);
    }


    #endregion

    protected override void Update()
    {
        base.Update();

        // Initialize 전에는 스탯도 급탄도 없다. 프리팹을 씬에 직접 놓고 켜두면 여기로 들어온다.
        if (Ammo == null) return;

        float deltaTime = Time.deltaTime;

        if (_cooldown > 0f)
            _cooldown -= deltaTime;

        if (_isCharging)
            _chargeElapsed += deltaTime;

        TickBurst(deltaTime);

        if (_triggerHeld && CurrentFireMode == WeaponFireMode.Auto)
            TryFire(1f);
    }

    private void TickBurst(float deltaTime)
    {
        if (_burstLeft <= 0) return;

        if (_burstTimer > 0f)
        {
            _burstTimer -= deltaTime;
            return;
        }

        // 점사 중에는 쿨타임을 보지 않는다. 묶음이 끝난 뒤에 한 번만 건다.
        if (!Shoot(1f))
        {
            _burstLeft = 0;
            return;
        }

        _burstLeft--;

        if (_burstLeft > 0)
            _burstTimer = Mathf.Max(0f, Status.Value(WeaponStatType.BurstInterval));
        else
            _cooldown = Mathf.Max(0f, Status.Value(WeaponStatType.AttackCooltime));
    }

    private float ChargeRatio()
    {
        float chargeTime = Status.Value(WeaponStatType.ChargeTime);
        if (chargeTime <= 0f) return 1f;

        return Mathf.Clamp(_chargeElapsed / chargeTime, MinChargeRatio, 1f);
    }

    /// <summary>쿨타임을 확인하고 쏜다.</summary>
    private void TryFire(float powerRatio)
    {
        if (_cooldown > 0f) return;
        if (!Shoot(powerRatio)) return;

        _cooldown = Mathf.Max(0f, Status.Value(WeaponStatType.AttackCooltime));
    }

    /// <summary>실제 격발. 쿨타임은 보지 않는다(점사가 자기 간격으로 돌기 때문).</summary>
    private bool Shoot(float powerRatio)
    {
        // Initialize를 거치지 않은 무기다. 입력은 나중에 오지만 AI는 만들어진 프레임에
        // 바로 당길 수 있어서, 이 경로가 실제로 열린다. 터지기 전에 알려준다.
        if (Ammo == null)
        {
            Debug.LogError($"[Weapon] {name}이 초기화되지 않은 채 격발되었습니다.", this);
            return false;
        }

        // 팔이 부서졌다. 빈 격발 소리도 내지 않는다 — 탄이 없는 게 아니라 팔이 없다.
        if (IsDisabled) return false;

        // 죽은 기체는 쏘지 않는다. 방아쇠를 잡은 채로 죽으면 연사가 이어지므로 쓰는 쪽에서 막는다.
        if (Owner != null && Owner.IsDead) return false;

        // 과열로 잠겨 있으면 트리거를 당겨도 나가지 않는다. 기다리면 풀리므로
        // 트리거를 놓게 하지 않는다 — 식자마자 연사가 이어지는 쪽이 자연스럽다.
        if (Heat != null && Heat.IsLocked) return false;

        // 내구도가 다 닳은 무기는 탄이 있어도 나가지 않는다.
        // 슬롯의 _itemNotUseable과 같은 판정을 쓴다 — 표시와 동작이 갈리면 안 된다.
        if (Instance != null && Instance.IsBroken)
        {
            OnDryFireEvent?.Invoke();
            _triggerHeld = false;
            return false;
        }

        // 적재함이 비었다. 재장전이 없으므로 보급 전까지는 이 무기가 끝난 것이다.
        if (!Ammo.CanFire)
        {
            OnDryFireEvent?.Invoke();
            _triggerHeld = false;
            return false;
        }

        if (!Ammo.TryConsumeForShot()) return false;

        FireProjectiles(powerRatio);

        // 실제로 나간 뒤에만 달아오른다. 빈 격발로 과열되면 억울하다.
        Heat?.AddShot();

        OnFiredEvent?.Invoke(Status.Value(WeaponStatType.Recoil));
        return true;
    }

    /// <summary>
    /// 협동 발사 길(<see cref="NetMechaTransport"/>가 세션 동안 붙인다). 혼자면 null — 예전 그대로 이 컴퓨터에서 판정한다.
    /// </summary>
    public interface INetShots
    {
        /// <summary>이 발을 선에 실을지. true면 시드(주인·기체·팔·발 번호)와 보이기만 할지(호스트가 아니면 true)를 준다.</summary>
        bool TryClaim(PlayerRangedWeapon weapon, int shotIndex, out int seed, out bool visualOnly);

        /// <summary>이 컴퓨터에서 쏜 직후 — 남들에게 보낸다.</summary>
        void Send(PlayerRangedWeapon weapon, ShotWire shot);
    }

    public static INetShots NetShots { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => NetShots = null;

    // 이 무기가 쏜 발 수 — 협동 시드의 한 몫. 무기가 새로 붙으면 0부터(시드에 기체·팔도 섞여 겹치지 않는다).
    private int _shotIndex;

    // 발마다 새로 만들지 않는다 — 보낼 때는 Send 안에서 바로 JSON으로 굳는다.
    private readonly ShotWire _scratch = new();

    private void FireProjectiles(float powerRatio)
    {
        PoolType pool = ResolveProjectilePool();
        if (pool == PoolType.None)
        {
            Debug.LogError($"[Weapon] {Data.DisplayName}에 투사체가 지정되지 않았습니다.", this);
            return;
        }

        Vector2 origin = Muzzle.position;
        Vector2 aim = FireDirection;
        float spread = Mathf.Max(0f, Status.Value(WeaponStatType.Spread));
        DamageProfile profile = ResolveDamageProfile();

        ShotWire shot = _scratch;
        shot.i = _shotIndex++;
        shot.t = WorldClock.NowMs;
        shot.pool = (int)pool;
        shot.ox = origin.x;
        shot.oy = origin.y;
        shot.dx = aim.x;
        shot.dy = aim.y;
        shot.n = Mathf.Max(1, Mathf.RoundToInt(Status.Value(WeaponStatType.ProjectileCount)));
        shot.sp = spread;
        shot.v = Mathf.Max(0.01f, Status.Value(WeaponStatType.ProjectileSpeed)) * powerRatio;
        shot.rg = Mathf.Max(0.01f, Status.Value(WeaponStatType.Range));
        shot.dmg = Status.Value(WeaponStatType.Damage) * powerRatio * Enemy.WeaponDamageScaleOf(Owner); // 조립 적만 — 플레이어는 1
        shot.cr = Status.Value(WeaponStatType.CriticalRate);
        shot.kb = Mathf.Max(0f, Status.Value(WeaponStatType.Knockback));
        shot.pen = Mathf.Max(0, Mathf.RoundToInt(Status.Value(WeaponStatType.Penetration)));
        shot.ex = Mathf.Max(0f, Status.Value(WeaponStatType.ExplosionRadius));
        shot.rc = Status.Value(WeaponStatType.Recoil);
        shot.pf = profile;
        shot.hp = false;
        shot.px = shot.py = 0f;
        shot.sd = 0;

        if (_aim is IAimPointProvider point)
        {
            shot.hp = true;
            shot.px = point.AimPosition.x;
            shot.py = point.AimPosition.y;
        }

        // 협동이면 시드를 정해 선에 싣는다(호스트가 아니면 내 탄은 보이기만). 혼자면 판정 난수에서 한 번 — 퍼짐이 있을 때만 뽑는다.
        INetShots net = NetShots;
        bool visualOnly = false;
        bool claimed = net != null && net.TryClaim(this, shot.i, out shot.sd, out visualOnly);
        if (!claimed && spread > 0f) shot.sd = GameRandom.Combat.Range(int.MinValue, int.MaxValue);

        // 유도 대상은 판정하는 컴퓨터만 찾는다 — 보이기만 탄은 어느 화면에서나 직진(남의 화면 사본과 같게).
        TargetBase homing = visualOnly ? null : FindLockOnTarget(origin, aim, shot.hp ? shot.AimPoint : (Vector2?)null);
        LaunchShot(shot, ResolveHitFactions(), homing, visualOnly);

        if (claimed) net.Send(this, shot);
    }

    /// <summary>발 하나의 알갱이를 다 띄운다 — 이 컴퓨터에서 쏜 것과 남이 보낸 것(<see cref="FireRemote"/>)이 같은 길.</summary>
    private void LaunchShot(ShotWire shot, FactionType? hitFactions, TargetBase homingTarget, bool visualOnly)
    {
        ProjectileLaunchData data = new()
        {
            owner = Owner,
            speed = shot.v,
            range = shot.rg,
            power = new CastPower(shot.dmg, shot.cr, shot.pf) { knockback = shot.kb },
            penetration = shot.pen,
            explosionRadius = shot.ex,
            hitFactions = hitFactions,
            homingTarget = homingTarget,
            visualOnly = visualOnly,
        };

        PoolType pool = (PoolType)shot.pool;
        if (!ObjectPool.PrefabIs<Projectile>(pool))
        {
            Debug.LogWarning($"[Weapon] 풀 {pool}은 투사체가 아님 — 안 쏨", this);
            return;
        }

        Vector2 origin = shot.Origin;
        for (int i = 0; i < shot.n; i++)
        {
            data.direction = shot.DirectionAt(i);

            PoolableMono item = ObjectPool.Get(pool);
            if (!(item is Projectile projectile))
            {
                ObjectPool.Release(item);
                return;
            }

            projectile.Launch(origin, data);
        }
    }

    /// <summary>
    /// 협동: 주인 컴퓨터에서 쏜 발을 이 비춤 기체의 무기로 다시 띄운다(<see cref="NetMechaTransport"/>). 열·탄·쿨타임은 안 본다(주인 몫).
    /// 호스트면 판정(<paramref name="visualOnly"/> false, 락온은 받은 조준점으로 여기서 찾음), 아니면 보이기만. 총구 연출은 같은 이벤트로.
    /// </summary>
    public void FireRemote(ShotWire shot, bool visualOnly)
    {
        if (shot == null || Data == null) return;

        TargetBase homing = visualOnly ? null : FindLockOnTarget(shot.Origin, shot.Aim, shot.hp ? shot.AimPoint : (Vector2?)null);
        LaunchShot(shot, ResolveHitFactions(), homing, visualOnly);

        OnFiredEvent?.Invoke(shot.rc);
    }

    /// <summary>
    /// 맞힐 편. <b>적의 팔에 들리면 적을 빼고</b> — 메카 적끼리(나중의 소대) 서로 쏘지 않게. 단일 기체 무기의 기본값(플레이어·중립)과 같은 규칙이다.
    /// 플레이어 손에서는 지정하지 않는다(프리팹 값 = 전부) — PVPVE라 플레이어끼리도 맞는다.
    /// </summary>
    private FactionType? ResolveHitFactions()
    {
        TargetBase self = Owner != null ? Owner.GetCompo<TargetBase>() : null;
        if (self == null || self.Faction != FactionType.Enemy) return null;

        return FactionType.All & ~FactionType.Enemy;
    }

    /// <summary>
    /// 락온(<see cref="PlayerWeaponDataSO.LockOnRadius"/> &gt; 0) — 조준점에서 반경 안의 가장 가까운 적. 쏠 때 한 번 잡는다.
    /// Agent가 있는 대상만(미사일 몸 빼고), 내 편·중립 빼고. 조준점을 모르면 총구 앞 사거리 절반.
    /// </summary>
    private TargetBase FindLockOnTarget(Vector2 origin, Vector2 aim, Vector2? aimPoint)
    {
        float radius = Data.LockOnRadius;
        if (radius <= 0f) return null;

        Vector2 point = aimPoint ?? origin + aim * (Status.Value(WeaponStatType.Range) * 0.5f);

        TargetBase self = Owner != null ? Owner.GetCompo<TargetBase>() : null;
        FactionType selfFaction = self != null ? self.Faction : FactionType.Player;

        TargetBase best = null;
        float bestSqr = radius * radius;

        var active = TargetBase.Active;
        for (int i = 0; i < active.Count; i++)
        {
            TargetBase target = active[i];
            if (target == null || target == self || !target.IsTargetable) continue;
            if (target.Owner == null || target.Owner == Owner) continue;
            if (target.Faction == selfFaction || target.Faction == FactionType.Neutral) continue;

            float sqr = (target.AimPosition - point).sqrMagnitude;
            if (sqr > bestSqr) continue;

            bestSqr = sqr;
            best = target;
        }

        return best;
    }

    /// <summary>
    /// 이 발의 피해 프로필 — 물린 탄의 것(없으면 무기의 것). 실드 관통·도탄은 <b>스탯</b>으로 덮어쓴다:
    /// 탄 델타·모듈·개량이 그 길로 들어와 있다(스탯 적용 경로는 하나).
    /// </summary>
    private DamageProfile ResolveDamageProfile()
    {
        AmmoDataSO ammo = Ammo != null ? Ammo.LoadedAmmo : null;
        DamageProfile profile = (ammo != null ? ammo.DamageProfile : Data.DamageProfile).Resolved;

        profile.shieldPenetration = Mathf.Clamp01(Status.Value(WeaponStatType.ShieldPenetration));
        profile.ricochetChance = Mathf.Clamp01(Status.Value(WeaponStatType.RicochetChance));
        return profile;
    }

    /// <summary>탄약이 자기 투사체를 지정했으면 그것, 아니면 무기의 기본 투사체.</summary>
    private PoolType ResolveProjectilePool()
    {
        AmmoDataSO ammo = Ammo.LoadedAmmo;
        if (ammo != null && ammo.ProjectilePool != PoolType.None)
            return ammo.ProjectilePool;

        return Data.DefaultProjectile;
    }
}
