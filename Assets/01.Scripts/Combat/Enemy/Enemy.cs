using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// PVPVE에서 E를 담당. 적 유닛 하나.
///
/// 이동·AI는 별도 <see cref="IAgentComponent"/>가 맡는다. 이 클래스는
/// <b>데이터 주입과 죽음</b>만 책임진다.
///
/// 풀링하지 않고 <see cref="Object.Destroy"/>로 없앤다. <see cref="Agent"/>와
/// <see cref="PoolableMono"/>가 둘 다 MonoBehaviour 직계라 양쪽을 상속할 수 없고,
/// 풀링은 <c>OnDespawn</c>에서 체력·TargetType·구독을 빠짐없이 되돌려야 해서
/// 스폰이 잦아지는 시점에 다시 본다. (docs/MILESTONE.md)
/// </summary>
public class Enemy : Agent
{
    [Header("Enemy")]
    [Tooltip("씬에 직접 놓고 테스트할 때 쓸 데이터. 스포너가 만들면 Setup으로 덮인다.")]
    [SerializeField] private UnitDataSO _data;

    [Tooltip("전리품이 떨어질 위치. 비우면 자기 위치.")]
    [SerializeField] private Transform _dropPoint;

    /// <summary>전리품을 굴릴 때만 잠깐 쓴다. 한 프레임에 여럿 죽어도 순차 실행이라 안전하다.</summary>
    private static readonly List<ItemStack> s_lootBuffer = new();

    /// <summary>기체 구성을 굴릴 때만 잠깐 쓴다. 적마다 리스트를 새로 만들지 않는다.</summary>
    private static readonly List<MechaLoadoutSO.Entry> s_loadoutBuffer = new();

    public UnitDataSO Data => _data;

    /// <summary>지역 위협 등급(1~3, <see cref="RegionThreat"/>). 체급·무기 개량·특수 부품 등급을 정한다. 습격·씬에 놓은 적은 1.</summary>
    public int Threat { get; private set; } = RegionThreat.Min;

    private bool _dataApplied;

    /// <summary>전리품의 확정 칸(<see cref="UnitDataSO.RollLoot"/> exclusive)을 주나. 보통 true. 보스는 죽을 때 <see cref="BossController"/>가 정한다.</summary>
    public bool GrantsExclusiveReward { get; set; } = true;

    /// <summary>부위 잔해에서 특수 부품이 나오나(<see cref="PartWreckLoot"/>). 하이브 경계 증원은 false — 기본 전리품 표만(오래 버티기가 농사가 되지 않게).</summary>
    public bool DropsPartSalvage { get; set; } = true;

    /// <summary>의뢰 처치율에 세나(<see cref="ContractTracker"/>). 보스가 부른 적은 false — 맵 적 수(분모)에 없다.</summary>
    public bool CountsForContracts { get; set; } = true;

    private static readonly List<Enemy> s_all = new();

    /// <summary>살아 있는 적 전부(비춤 포함). 협동 호스트가 자세를 모아 보낸다(<c>NetWorldTransport</c>).</summary>
    public static IReadOnlyList<Enemy> All => s_all;

    /// <summary>
    /// 협동 손님 쪽 비춤(<see cref="NetEnemyView"/>) — 판단·피해·전리품은 호스트에 있고 여기는 보이기만. 오프라인·호스트는 항상 false.
    /// </summary>
    public bool IsRemoteView { get; private set; }

    // 비춤이 쓸 호스트의 구성. Setup이 굴리는 대신 이걸 단다.
    private IReadOnlyList<MechaLoadoutSO.Entry> _remoteEntries;

    protected override void Awake()
    {
        base.Awake();
        s_all.Add(this);
    }

    protected override void OnDestroy()
    {
        s_all.Remove(this);
        base.OnDestroy();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_all.Clear();
        OnAnyDeadEvent = null;
    }

    /// <summary>
    /// 협동 손님 쪽 비춤을 세운다 — 호스트가 굴린 구성(<paramref name="entries"/>)을 그대로 달고 위협 등급 개량·적재·굴림은 하지 않는다(월드 난수를 안 쓴다).
    /// 판단을 끄는 것은 <see cref="NetEnemyView"/>.
    /// </summary>
    public static Enemy CreateRemote(UnitDataSO data, Vector2 position, int threat, IReadOnlyList<MechaLoadoutSO.Entry> entries)
    {
        if (data == null || data.Prefab == null) return null;

        Agent spawned = Instantiate(data.Prefab, position, Quaternion.identity);
        if (spawned is not Enemy enemy)
        {
            Destroy(spawned.gameObject);
            return null;
        }

        enemy.IsRemoteView = true;
        enemy._remoteEntries = entries;
        enemy.Setup(data, threat);
        enemy._remoteEntries = null;
        return enemy;
    }

    private Vector2 DropPosition => _dropPoint != null ? (Vector2)_dropPoint.position : (Vector2)transform.position;

    /// <summary>적 하나를 세운다. 필드 스포너(<see cref="EnemyManager"/>)·습격·전초기지가 같이 쓴다. 실패하면 null.</summary>
    public static Enemy Create(UnitDataSO data, Vector2 position, int threat = RegionThreat.Min)
    {
        if (data == null) return null;

        if (data.Prefab == null)
        {
            Debug.LogError($"[Enemy] {data.EditorName}에 프리팹이 없습니다.", data);
            return null;
        }

        Agent spawned = Instantiate(data.Prefab, position, Quaternion.identity);

        // Agent.Awake가 Instantiate 안에서 이미 끝났다. 그 뒤라야 AgentStatus가 서 있다.
        if (spawned is not Enemy enemy)
        {
            Debug.LogError($"[Enemy] {data.EditorName}의 프리팹이 Enemy가 아닙니다.", data);
            Destroy(spawned.gameObject);
            return null;
        }

        enemy.Setup(data, threat);
        return enemy;
    }

    /// <summary>
    /// 스포너가 찍어낸 직후 부른다. <see cref="Agent.Awake"/>가 이미 끝난 뒤여야
    /// AgentStatus가 초기화되어 있다.
    /// </summary>
    public void Setup(UnitDataSO data, int threat = RegionThreat.Min)
    {
        if (data == null) return;

        _data = data;
        Threat = Mathf.Clamp(threat, RegionThreat.Min, RegionThreat.Max);
        ApplyData();
    }

    protected override void Start()
    {
        base.Start();

        // 씬에 직접 놓인 경우엔 Setup을 불러주는 쪽이 없다.
        if (!_dataApplied)
            ApplyData();

        // TargetBase가 없으면 캐스터가 이 유닛을 대상으로 인식하지 못한다.
        // 총알이 그냥 지나가는데 오류는 하나도 안 나므로 여기서 잡아준다.
        if (GetCompo<TargetBase>() == null)
            Debug.LogError($"[Enemy] {name}에 TargetBase가 없습니다. 공격이 통하지 않습니다.", this);
    }

    private void ApplyData()
    {
        _dataApplied = true;

        if (_data == null) return;

        _data.ApplyTo(AgentStatus);

        // 파츠를 먼저 달아야 한다. 파츠 스탯(체력 +50 등)이 올라간 뒤에 체력을 채워야
        // 가득 찬 상태로 시작한다.
        if (IsRemoteView)
        {
            MechaPartController remoteParts = GetCompo<MechaPartController>();
            if (remoteParts != null && _remoteEntries != null) remoteParts.ApplyEntries(_remoteEntries, null, _data);
        }
        else
        {
            ApplyLoadout();
            ApplyThreat();
        }

        if (AgentHealth != null)
            AgentHealth.SetDefense(_data.Armor, _data.ShieldTraits, _data.OverridePartArmor);

        ApplyPartShields();

        // 최대 체력이 바뀌었으니 현재 체력을 다시 채운다.
        // Health는 비율을 유지하며 따라오지만, 스폰 시점에는 가득 찬 상태여야 한다.
        if (AgentHealth != null)
            AgentHealth.ResetHealth();
    }

    /// <summary>
    /// 기체를 조립한다. 구성은 <see cref="UnitDataSO.LoadoutTable"/>이 <b>매번 굴려서</b> 내놓으므로
    /// 같은 종류라도 다른 조합으로 나온다.
    ///
    /// 테이블이 없으면 아무것도 하지 않는다 — 파츠로 만들어지지 않는 적(짐승·드론)이 그렇다.
    /// </summary>
    // modifier origin — 박싱된 enum 금지(RULES). 적은 풀링하지 않아 떼지 않는다.
    private static readonly object s_threatOrigin = new();

    /// <summary>
    /// 적 무기 위력 배율 = 1 + Σ <c>AgentStatus.Damage</c> 비율 modifier(위협 등급·훈련·첫 습격 약화). 0 아래로 안 감.
    /// 적이 쏘는 두 길(<see cref="UnitWeapon"/>, 조립 적의 <see cref="PlayerRangedWeapon"/>)이 둘 다 이걸 곱한다 — 탄 위력은 무기 수치에서 오고 Damage 스탯을 안 읽기 때문.
    /// </summary>
    public float WeaponDamageScale
    {
        get
        {
            if (AgentStatus == null) return 1f;

            float percent = 0f;
            var modifiers = AgentStatus.Damage.Modifiers;
            for (int i = 0; i < modifiers.Count; i++)
                if (modifiers[i].mode == ModifierMode.Percent) percent += modifiers[i].value;
            return Mathf.Max(0f, 1f + percent);
        }
    }

    /// <summary>주인이 적이면 <see cref="WeaponDamageScale"/>, 아니면(플레이어·포탑) 1.</summary>
    public static float WeaponDamageScaleOf(Agent owner) => owner is Enemy enemy ? enemy.WeaponDamageScale : 1f;

    /// <summary>
    /// 위협 등급만큼 체급(체력·피해 %)을 올리고 무기에 개량을 건다(<see cref="RegionThreat"/>). 조립 뒤·체력 채우기 전.
    /// 개량은 그 무기가 허용하는 것 중에서 <see cref="GameRandom.World"/>로 고른다 — 같은 개량에 여러 단계가 쌓일 수 있다.
    /// </summary>
    private void ApplyThreat()
    {
        if (Threat <= RegionThreat.Min || AgentStatus == null) return;

        AgentStatus.Health.AddModifier(s_threatOrigin, RegionThreat.HealthBonus(Threat), ModifierMode.Percent);
        AgentStatus.Damage.AddModifier(s_threatOrigin, RegionThreat.DamageBonus(Threat), ModifierMode.Percent);

        EquipmentController equipment = GetCompo<EquipmentController>();
        if (equipment == null) return;

        UpgradeArm(equipment.GetStack(EquipSlotType.ArmLeft));
        UpgradeArm(equipment.GetStack(EquipSlotType.ArmRight));
    }

    private void UpgradeArm(ItemStack stack)
    {
        if (stack.IsEmpty || stack.instanceId == 0) return;

        WeaponItemInstance weapon = ItemInstanceRegistry.Get<WeaponItemInstance>(stack.instanceId);
        PlayerWeaponDataSO data = weapon != null ? weapon.WeaponData : null;
        if (data == null || data.AllowedUpgrades.Count == 0) return;

        int levels = RegionThreat.UpgradeLevels(Threat);
        for (int i = 0; i < levels * 4 && levels > 0; i++)
        {
            UpgradeSO pick = data.AllowedUpgrades[GameRandom.World.Range(0, data.AllowedUpgrades.Count)];
            if (pick != null && weapon.TryLevelUp(pick)) levels--;
        }
    }

    private void ApplyLoadout()
    {
        MechaLoadoutTableSO table = _data.LoadoutTable;
        if (table == null) return;

        MechaPartController parts = GetCompo<MechaPartController>();
        if (parts == null)
        {
            Debug.LogWarning(
                $"[Enemy] {name}에 MechaPartController가 없어 구성을 적용할 수 없습니다.", this);
            return;
        }

        s_loadoutBuffer.Clear();
        table.Roll(s_loadoutBuffer);

        parts.ApplyEntries(s_loadoutBuffer, table.CargoItems, table);

        s_loadoutBuffer.Clear();
    }

    /// <summary>유닛 데이터의 파츠 자체 실드를 그 슬롯의 파츠에 붙인다. 조립(<see cref="ApplyLoadout"/>)이 끝난 뒤.</summary>
    private void ApplyPartShields()
    {
        IReadOnlyList<PartShield.Spec> specs = _data.PartShields;
        if (specs.Count == 0) return;

        MechaAssembler assembler = GetCompo<MechaAssembler>();
        if (assembler == null) return;

        for (int i = 0; i < specs.Count; i++)
        {
            // 코어·추진체는 조립기가 세운 파츠, 팔은 손(HandController)이 소켓 아래에 단다 — 팔은 소켓에 붙인다(무기를 갈아도 남는다).
            MechaPartView view = assembler.Get(specs[i].slot);
            Transform host = view != null && specs[i].slot == EquipSlotType.Core ? view.transform
                : assembler.GetMountPoint(specs[i].slot);
            if (host == null && view != null) host = view.transform;
            if (host == null) continue; // 그 슬롯 자리가 없다 — 실드도 없다

            PartShield shield = host.GetComponent<PartShield>();
            if (shield == null) shield = host.gameObject.AddComponent<PartShield>();
            shield.Configure(specs[i]);
            if (TryGetComponent(out HostileLook look)) look.TintPartShield(shield);
        }
    }

    /// <summary>어느 적이든 죽은 순간. 의뢰 처치 비율(<see cref="ContractTracker"/>)이 센다.</summary>
    public static event System.Action<Enemy> OnAnyDeadEvent;

    protected override void HandleDead()
    {
        base.HandleDead();
        if (!IsRemoteView) OnAnyDeadEvent?.Invoke(this);
    }

    // 죽는 순간이 아니라 부서지는 순간에 치운다 — 나는 적은 추락하는 동안 몸이 남아 있어야 한다.
    protected override void HandleWrecked()
    {
        base.HandleWrecked();

        // 비춤의 전리품은 호스트가 만들어 보낸다.
        if (!IsRemoteView) DropLoot();

        // Destroy는 프레임 끝에 처리되므로, 지금 돌고 있는 캐스터 루프 안에서 불려도 안전하다.
        // 그 사이 다시 맞는 것은 TargetBase.IsTargetable이 막는다(IsAlive == false).
        Destroy(gameObject);
    }

    private void DropLoot()
    {
        if (_data == null) return;

        // 잔해 적재함이 있으면 전리품도 그 안에 들어간다(WreckLoot가 굴린다). 바닥에 또 떨구지 않는다.
        WreckLoot wreckLoot = GetComponentInChildren<WreckLoot>();
        if (wreckLoot != null && wreckLoot.HandlesLoot) return;

        s_lootBuffer.Clear();
        _data.RollLoot(s_lootBuffer, Threat, GrantsExclusiveReward);

        if (s_lootBuffer.Count == 0) return;

        WorldItemSpawner.SpawnAll(s_lootBuffer, DropPosition);
        s_lootBuffer.Clear();
    }
}
