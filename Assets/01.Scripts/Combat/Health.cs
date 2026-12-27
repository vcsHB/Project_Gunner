using System;
using UnityEngine;

public class Health : MonoBehaviour, IDamageable, IAgentComponent
{
    [SerializeField] private float _currentHealth;
    [SerializeField] private float _maxHealth = 100f;

    public event Action<DamageData> OnDamagedEvent;

    /// <summary>누군가 맞았다(맞은 쪽, 피해). 화면 전체가 듣는 연출(피해 숫자 <see cref="DamageNumbers"/>)용 — 판정은 듣지 말 것.</summary>
    public static event Action<Health, DamageData> OnAnyDamagedEvent;

    public Agent Owner => _owner;
    public event Action<float, float> OnHealthChangedEvent; // (current, max)
    /// <summary>
    /// 죽었다 — <b>조종을 잃은 순간.</b> 입력·AI·조준·판정이 여기서 꺼진다.
    /// 몸이 부서지는 연출(폭발·잔해·흔들림·새 판)은 <see cref="OnWreckedEvent"/>를 들을 것 — 떠 있으면 추락하는 동안 둘이 벌어진다.
    /// </summary>
    public event Action OnDeadEvent;

    /// <summary>몸이 부서졌다(땅에 닿아 폭발). 땅에서 죽으면 <see cref="OnDeadEvent"/> 바로 뒤, 떠 있었으면 추락이 끝날 때.</summary>
    public event Action OnWreckedEvent;

    /// <summary>죽어 있다가 되살아났다(새 판·리스폰). 사망 연출을 되돌릴 쪽이 듣는다.</summary>
    public event Action OnRevivedEvent;

    public bool IsDead { get; private set; }

    private void RaiseDamaged(DamageData damageData)
    {
        OnDamagedEvent?.Invoke(damageData);
        OnAnyDamagedEvent?.Invoke(this, damageData);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => OnAnyDamagedEvent = null;

    /// <summary>몸이 부서졌다. 죽었지만 아직 추락 중이면 false.</summary>
    public bool IsWrecked { get; private set; }

    /// <summary>협동 비춤: 죽어도(땅·추락 끝) 스스로 부서지지 않는다 — 호스트 소식(<see cref="ForceWreck"/>)을 기다린다. 잔해 그림이 거울 적재함과 같은 프레임에 붙게.</summary>
    public bool HoldWreck { get; set; }

    /// <summary>대시/스폰 무적 등에서 외부가 켜고 끈다.</summary>
    public bool IsInvincible { get; set; }

    public float CurrentHealth => _currentHealth;
    public float MaxHealth => _maxHealth;
    public float Normalized => _maxHealth <= 0f ? 0f : _currentHealth / _maxHealth;

    /// <summary>true를 돌려주면 그 피해는 없던 것(건물 ← 같은 편). 탄은 막힌다.</summary>
    public Func<DamageData, bool> Ignores { get; set; }

    /// <summary>들어오는 피해에 곱한다(실드·장갑 계산 전). 없으면 1. 건물 ← 첫 습격 동안 절반(<see cref="RaidDirector.StructureDamageScale"/>).</summary>
    public Func<float> IncomingScale { get; set; }

    /// <summary>죽기 직전에 묻는다. true면 죽지 않고 체력 1로 남는다(주둔지의 대파 — <see cref="GarrisonZone"/>).</summary>
    public Func<bool> DeathGuard { get; set; }

    /// <summary>
    /// 앞 방패(<see cref="UnitFrontGuard"/>) — 탄 직격(입사각을 잰 것)이 이 방향(바라보는 쪽) 앞 반각 안에서 오면 장갑 몫 0, 튕김 연출.
    /// 폭발·근접·지속 피해는 막지 않는다. 화염 탄은 막혀도 작열은 건다(불길이 방패를 돌아 든다). null이면 없음.
    /// </summary>
    public Func<Vector2> GuardFacing { get; set; }

    /// <summary>앞 방패의 반각(도).</summary>
    public float GuardHalfAngle { get; set; } = 60f;

    /// <summary>공격이 나아가던 방향 <paramref name="incoming"/>(공격자 → 대상)이 바라보는 쪽 <paramref name="facing"/> 앞 반각 안에서 왔나.</summary>
    public static bool IsFromFront(Vector2 facing, Vector2 incoming, float halfAngle)
    {
        if (facing.sqrMagnitude <= Mathf.Epsilon || incoming.sqrMagnitude <= Mathf.Epsilon) return false;
        return Vector2.Angle(facing, -incoming) <= halfAngle;
    }

    private Agent _owner;
    private AgentStatus _status;
    private ShieldStatus _shield;
    private MechaPartHealth _parts;
    private EquipmentController _equipment;

    [Header("장갑·실드 특성 (파츠 없는 유닛 / 메카의 빈 슬롯)")]
    [SerializeField] private ArmorTraits _bodyArmor;
    [SerializeField] private ShieldTraits _bodyShield;
    private bool _overridePartArmor;
    private bool _initialized;

    private void Awake()
    {
        // Agent가 없는 단독 대상(폭발통, 파괴 가능한 엄폐물)은 아무도 Initialize를 불러주지 않는다.
        if (GetComponentInParent<Agent>() == null)
            EnsureInitialized();
    }

    public void Initialize(Agent owner)
    {
        _owner = owner;
    }

    public void AfterInitialize()
    {
        EnsureInitialized();
    }

    public void Dispose()
    {
        if (_status != null)
            _status.Health.OnChangedEvent -= HandleMaxHealthChanged;
    }

    private void OnDestroy() => Dispose();

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        // Agent가 없으면 스탯도 없다. 이 경우 인스펙터의 _maxHealth를 그대로 쓴다.
        _status = _owner != null ? _owner.GetCompo<AgentStatus>() : null;
        _shield = _owner != null ? _owner.GetCompo<ShieldStatus>() : null;
        _parts = _owner != null ? _owner.GetCompo<MechaPartHealth>() : null;
        _equipment = _owner != null ? _owner.GetCompo<EquipmentController>() : null;

        if (_status != null)
        {
            _status.Health.OnChangedEvent += HandleMaxHealthChanged;
            _maxHealth = _status.Health.TotalValue;
        }

        ResetHealth();
    }

    /// <summary>
    /// 한 발의 피해. 순서(docs/arch/combat.md "피해 계산"):
    /// <list type="number">
    /// <item><b>실드 고르기</b> — 원형 실드가 남아 있으면 그것, 아니면 맞은 파츠의 자체 실드(<see cref="DamageData.partShield"/>)</item>
    /// <item><b>나누기</b> — 실드가 있으면 실드 (1−p)·실드 배수 / 장갑 p. 화염은 발화 저항 실드에서 배수 1, 에너지는 반사 실드에서 p 0·배수 0.5·튕김</item>
    /// <item><b>도탄</b> — 실드를 거치지 않은 장갑 직격이 <see cref="DamageRules.RicochetAngle"/> 이상이면 도탄 확률 × 장갑 보정으로 굴린다(시드). 튕기면 장갑 몫 0</item>
    /// <item><b>장갑</b> — 장갑 배수(경/중) → 방어력·저항 → 맞은 파츠 HP, 없거나 부서졌으면 본체</item>
    /// <item><b>작열</b> — 화염 탄이 장갑에 실제로 들어갔고 내화가 아니면</item>
    /// </list>
    /// 실드·장갑이 각각 받은 양과 튕김은 <see cref="OnDamagedEvent"/>의 데이터에 실려 연출이 읽는다.
    /// </summary>
    public DamageResponse ApplyDamage(DamageData damageData)
    {
        if (IsDead || IsInvincible || damageData.damage <= 0f)
            return DamageResponse.Miss;

        if (Ignores != null && Ignores(damageData))
            return DamageResponse.Miss;

        DamageProfile profile = damageData.profile.Resolved;
        float damage = IncomingScale != null ? damageData.damage * Mathf.Max(0f, IncomingScale()) : damageData.damage;
        float armorShare = damage;

        // 1·2. 실드가 먼저 받는다 — 관통률만큼은 장갑으로 간다.
        bool roundUp = _shield != null && _shield.HasShield;
        PartShield partShield = !roundUp && damageData.partShield != null && damageData.partShield.IsUp ? damageData.partShield : null;

        if (roundUp || partShield != null)
        {
            ShieldTraits traits = roundUp ? RoundShieldTraits : partShield.Traits;
            float penetration = Mathf.Clamp01(profile.shieldPenetration);
            float shieldMultiplier = profile.shieldMultiplier;

            if (profile.element == DamageElement.Fire && traits.fireResistant)
                shieldMultiplier = Mathf.Min(shieldMultiplier, 1f);

            if (profile.element == DamageElement.Energy && traits.reflective)
            {
                penetration = 0f;
                shieldMultiplier = DamageRules.ReflectiveShieldMultiplier;
                damageData.reflected = true;
            }

            float shieldShare = damage * (1f - penetration) * shieldMultiplier;
            armorShare = damage * penetration;

            if (roundUp) _shield.Absorb(shieldShare);
            else partShield.Absorb(shieldShare);

            damageData.shieldDamage = shieldShare;
        }
        else if (_shield != null)
        {
            _shield.Absorb(0f); // 실드가 0이어도 맞았으면 회복 대기는 처음부터
        }

        EquipSlotType part = damageData.hitPart;
        ArmorTraits armor = ArmorAt(part);

        // 3. 도탄 — 실드를 지나온 몫은 튕기지 않는다(장갑 직격만).
        bool direct = damageData.shieldDamage <= 0f && !damageData.hitShield;

        // 3a. 앞 방패 — 정면 탄 직격은 장갑에 닿지 않는다. 옆·뒤, 폭발, 불길(작열)이 답이다.
        if (direct && armorShare > 0f && GuardFacing != null && damageData.incidence >= 0f
            && IsFromFront(GuardFacing(), damageData.direction, GuardHalfAngle))
        {
            damageData.ricocheted = true;
            damageData.guarded = true;
            damageData.armorDamage = 0f;
            if (profile.ignites && !armor.fireproof && _owner != null)
            {
                AgentConditionEffector burn = _owner.GetCompo<AgentConditionEffector>();
                if (burn != null) burn.AddCondition(ConditionType.Burn, DamageRules.BurnLevel, DamageRules.BurnDuration, damageData.origin);
            }
            RaiseDamaged(damageData);
            return DamageResponse.Hit();
        }

        // 갑각(deflective)은 각도 문턱이 없다 — 입사각을 잰 탄(incidence ≥ 0)이면 굴린다.
        bool steep = damageData.incidence >= DamageRules.RicochetAngle || armor.deflective && damageData.incidence >= 0f;
        if (direct && armorShare > 0f && profile.ricochetChance > 0f && steep)
        {
            float chance = profile.ricochetChance * DamageRules.RicochetFactor(armor.armorClass);
            if (GameRandom.Combat.Value < chance)
            {
                armorShare = 0f;
                damageData.ricocheted = true;
            }
        }

        // 4. 장갑
        float finalDamage = 0f;
        if (armorShare > 0f)
        {
            float defense = _status != null ? _status.Defense.TotalValue : 0f;
            float resistance = _status != null ? _status.DamageResistance.TotalValue : 0f;
            finalDamage = DamageHandler.CalculateFinalDamage(armorShare * profile.ArmorMultiplier(armor.armorClass), defense, resistance);
        }

        damageData.armorDamage = finalDamage;
        damageData.blockedByShield = damageData.shieldDamage > 0f && finalDamage <= 0f;

        if (finalDamage <= 0f)
        {
            RaiseDamaged(damageData);
            return DamageResponse.Hit();
        }

        // 5. 작열
        if (profile.ignites && !armor.fireproof && _owner != null)
        {
            AgentConditionEffector conditions = _owner.GetCompo<AgentConditionEffector>();
            if (conditions != null)
                conditions.AddCondition(ConditionType.Burn, DamageRules.BurnLevel, DamageRules.BurnDuration, damageData.origin);
        }

        // 보스 부위(다리 등)에 맞았으면 그 부위가 받는다. 부서졌으면 몸통으로.
        if (damageData.bossPart != null && damageData.bossPart.TryAbsorb(finalDamage, damageData.origin))
        {
            RaiseDamaged(damageData);
            return DamageResponse.Hit();
        }

        // 팔·추진체에 맞았으면 그 부위가 받는다. 부위가 없거나 이미 부서졌으면 본체(코어)로 온다.
        if (_parts != null && _parts.TryAbsorb(part, finalDamage))
        {
            RaiseDamaged(damageData);
            return DamageResponse.Hit();
        }

        SetHealth(_currentHealth - finalDamage);
        RaiseDamaged(damageData);

        if (_currentHealth <= 0f)
        {
            Die();

            // 막는 쪽(DeathGuard)이 살렸으면 처치가 아니다. 자해(origin이 자신)도 아니다.
            if (IsDead && damageData.origin != null && damageData.origin != _owner)
                damageData.origin.NotifyKill(this);
        }

        return DamageResponse.Hit();
    }

    /// <summary>
    /// 그 부위의 장갑 특성. 메카면 그 슬롯에 낀 파츠의 데이터(<see cref="EquipableItemDataSO.Armor"/>),
    /// 비었거나 메카가 아니면 몸(<see cref="SetDefense"/> — 유닛 데이터)의 값.
    /// </summary>
    public ArmorTraits ArmorAt(EquipSlotType part)
    {
        if (_overridePartArmor) return _bodyArmor;

        EquipableItemDataSO item = _equipment != null ? _equipment.Get(part == EquipSlotType.None ? EquipSlotType.Core : part) : null;
        return item != null ? item.Armor : _bodyArmor;
    }

    /// <summary>원형 실드의 특성 — 낀 코어(<see cref="CoreDataSO.ShieldTraits"/>), 없으면 몸의 값.</summary>
    public ShieldTraits RoundShieldTraits
        => _equipment != null && _equipment.Get(EquipSlotType.Core) is CoreDataSO core ? core.ShieldTraits : _bodyShield;

    /// <summary>파츠 없는 유닛(드론·터렛)의 장갑·실드 특성. <see cref="Enemy"/>가 유닛 데이터에서 넣는다.</summary>
    /// <param name="overrideParts">켜면 메카의 파츠 장갑도 이 값으로(방어 유형 적).</param>
    public void SetDefense(ArmorTraits armor, ShieldTraits shield, bool overrideParts = false)
    {
        _bodyArmor = armor;
        _bodyShield = shield;
        _overridePartArmor = overrideParts;
    }

    /// <summary>
    /// 방어력·저항을 무시하는 피해. 굶주림·탈수처럼 전투가 아닌 원인에 쓴다.
    /// 갑옷을 입었다고 덜 굶지는 않는다. 실드도 거치지 않는다 — 연료 고갈은 안에서 생기는 손상이다.
    /// </summary>
    public void ApplyDirectDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;

        SetHealth(_currentHealth - amount);

        if (_currentHealth <= 0f)
            Die();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        SetHealth(_currentHealth + amount);
    }

    /// <summary>
    /// 남은 체력을 비율로 맞춘다. 깎인 코어를 끼웠을 때(<see cref="MechaPartHealth"/>) 쓴다 — 피해가 아니라 상태 복원이라 죽이지 않는다(최소 1).
    /// </summary>
    public void RestoreRatio(float ratio)
    {
        if (IsDead || _maxHealth <= 0f) return;

        SetHealth(Mathf.Max(1f, _maxHealth * Mathf.Clamp01(ratio)));
    }

    /// <summary>기록에서 되살린다(건물·전초기지) — 최대·현재를 그대로. 0이면 죽은 채. 사망·부활 알림은 없다.</summary>
    public void SetRange(float max, float current)
    {
        _maxHealth = Mathf.Max(1f, max);
        IsDead = current <= 0f;
        IsWrecked = IsDead;
        SetHealth(current);
    }

    /// <summary>풀에서 재사용하거나 리스폰할 때 호출. 실드도 같이 채운다.</summary>
    public void ResetHealth()
    {
        bool wasDead = IsDead;

        IsDead = false;
        IsWrecked = false;
        IsInvincible = false;
        SetHealth(_maxHealth);

        if (_shield != null)
            _shield.ResetShield();

        if (_parts != null)
            _parts.ResetAll();

        if (wasDead)
            OnRevivedEvent?.Invoke();
    }

    /// <summary>
    /// 즉사. 실드·방어력·무적을 전부 무시한다. 착지 불가 지역으로의 추락처럼 "맞아서"가 아닌 죽음에 쓴다.
    /// </summary>
    /// <param name="allowCrash">false면 떠 있어도 추락하지 않고 그 자리에서 부서진다 — 자폭처럼 "스스로 터지는" 죽음.</param>
    public void Kill(bool allowCrash = true)
    {
        if (IsDead) return;

        SetHealth(0f);
        Die(allowCrash);
    }

    private void SetHealth(float value)
    {
        _currentHealth = Mathf.Clamp(value, 0f, _maxHealth);
        OnHealthChangedEvent?.Invoke(_currentHealth, _maxHealth);
    }

    private void Die(bool allowCrash = true)
    {
        if (IsDead) return;

        if (DeathGuard != null && DeathGuard())
        {
            SetHealth(Mathf.Min(1f, _maxHealth));
            return;
        }

        IsDead = true;
        OnDeadEvent?.Invoke();

        // 떠 있으면 추락이 끝날 때 부서진다. 리스너가 되살렸으면(그럴 일은 없지만) 거기서 멈춘다.
        if (!IsDead) return;

        IDeathCrash crash = allowCrash && _owner != null ? _owner.GetCompo<IDeathCrash>() : null;
        if (crash != null && crash.TryBeginCrash(Wreck)) return;

        Wreck();
    }

    /// <summary>
    /// 협동 비춤(<see cref="NetEnemyView"/>): 호스트에서 맞은 것을 연출로만 — 체력은 안 바뀐다(값은 자세가 맞춘다). 불꽃·숫자·번쩍임이 듣는 두 이벤트를 그대로 낸다.
    /// </summary>
    public void PlayRemoteHit(DamageData damageData)
    {
        if (IsDead) return;
        RaiseDamaged(damageData);
    }

    /// <summary>협동 비춤: 호스트에서 부서졌다 — 추락 중이어도 지금 부순다(죽지 않았으면 먼저 죽인다, 추락 없이).</summary>
    public void ForceWreck()
    {
        if (!IsDead) Kill(false);
        HoldWreck = false;
        Wreck();
    }

    /// <summary>몸이 부서진다. 추락이 땅에 닿을 때 <see cref="IDeathCrash"/>가 부른다. 되살아난 뒤에 늦게 와도 무시한다.</summary>
    private void Wreck()
    {
        if (!IsDead || IsWrecked || HoldWreck) return;

        IsWrecked = true;
        OnWreckedEvent?.Invoke();
    }

    // 버프 등으로 최대 체력이 변하면 현재 체력의 비율을 유지한다.
    private void HandleMaxHealthChanged(float newMaxHealth)
    {
        float ratio = Normalized;
        _maxHealth = newMaxHealth;
        SetHealth(_maxHealth * ratio);
    }
}
