using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 첫 출격 훈련 — 필드 씬의 숨긴 오브젝트 하나(씬과 함께 사라짐). <see cref="TutorialDirector"/>가 안내가 돌고 아직 탈출한 적이 없을 때(<see cref="TutorialProgress.HasExtracted"/> false) 만든다.
/// 하는 일: 시작 지점 근처에 하이브 훈련조(드론 2 → 호위 1)를 <see cref="GameRandom.World"/>로 세우고, 필드 단계 조건이 읽을 값(이동 거리·양팔 사격·명중·대시·처치·부위 파괴·전리품)을 이 판 동안 센다.
/// 값은 판 단위로 쌓인다 — 단계보다 먼저 한 행동도 "이미 끝남"으로 센다(순서가 꼬여도 안 막힘).
/// 로컬 화면 것(로컬 조종권만 본다). 저장 안 함 — 죽고 다시 나오면 지금 단계 기준으로 남은 조만 다시 세운다.
/// </summary>
public sealed class TutorialFieldSession : MonoBehaviour
{
    /// <summary>단계 Id — 이 단계까지는 그 조가 필요하다(목록 순서로 비교). 에셋 Id와 맞춘다.</summary>
    public const int StepShoot = 10;
    public const int StepKillDrones = 12;
    public const int StepKillEscort = 14;
    public const int StepLoot = 15; // 훈련(9~15)의 마지막 — 여기까지 탄 보충·주변 맵 적 잠재움

    // 아이템 Id(UnitDataSO 대역) — 드론 사수 / 정찰 대장기(팔이 떨어지는 기체).
    private const uint DroneUnitId = 9004;
    private const uint EscortUnitId = 9011;
    private const int DroneCount = 2;
    private const float SpotDistanceMin = 9f;
    private const float SpotDistanceMax = 12f;
    private const float EscortDelay = 1.5f;
    private const float TeleportJump = 5f;
    private const float LootPollSeconds = 0.2f;

    // 탄 보충 — 훈련 동안 적재 탄이 이 아래로 내려가면 시작 때 양까지 채운다(돌격총은 누르는 동안 초당 30발 넘게 쓴다).
    private const int AmmoTopUpBelow = 60;
    private const float AmmoPollSeconds = 0.5f;

    // 훈련 자리 둘레 이 거리(유닛) 안의 맵 적 자리는 훈련 동안 잠재운다(FieldEnemySpawner.SetHold).
    // 30이면 못 미친다 — 자리는 맵 자리에서 가장 먼 곳이라 가장 가까운 자리도 ~47. 깨우는 거리(32) + 훈련 중 돌아다닐 폭(~28).
    private const float MapEnemyHoldRadius = 60f;

    // 약화 — 첫 전투가 배우는 자리가 되게. % modifier(UnitDataSO 값을 안 건드린다).
    private const float DroneDamageBonus = -0.5f;
    private const float EscortHealthBonus = -0.3f;
    private const float EscortDamageBonus = -0.5f;
    private const float EscortArmWearRatio = 0.75f; // 팔 부위 체력을 미리 이만큼 깎아 둔다 — 몇 발이면 떨어진다

    // modifier origin — 박싱 enum 금지(RULES). 적은 풀링하지 않아 떼지 않는다.
    private static readonly object s_weakenOrigin = new();

    public static TutorialFieldSession Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    #region 조건이 읽는 값

    /// <summary>로컬 기체가 이 판에서 움직인 거리(순간이동 제외).</summary>
    public float Moved { get; private set; }
    public bool FiredLeft { get; private set; }
    public bool FiredRight { get; private set; }

    /// <summary>적(아무 적)이 피해를 입었다 — 맞힌 것.</summary>
    public bool HitEnemy { get; private set; }
    public int Dashes { get; private set; }
    public bool DronesCleared { get; private set; }
    public bool EscortPartBroken { get; private set; }
    public bool EscortDead { get; private set; }

    /// <summary>적재함에 필드에서 얻은 것이 들어왔다(어떤 Id든 시작·최저보다 늘었다 — 탄을 쏴서 준 것은 안 셈).</summary>
    public bool LootGained { get; private set; }

    /// <summary>훈련 동안 적재함에 보충해 준 탄 합계(확인용).</summary>
    public int AmmoToppedUp { get; private set; }

    /// <summary>훈련 중(안내 9~15단계) — 하이브 경계 시계를 멈춘다(<see cref="HiveAlert"/>).</summary>
    public bool IsTraining => StepAtOrBefore(StepLoot);

    /// <summary>호위가 나왔다(살아 있거나 죽었거나).</summary>
    public bool EscortSpawned => _escortSpawned;

    #endregion

    private UnitDataSO _droneData;
    private UnitDataSO _escortData;
    private readonly List<Enemy> _drones = new();
    private Enemy _escort;
    private MechaPartHealth _escortParts;
    private bool _dronesSpawned;
    private bool _escortSpawned;
    private float _escortAt = -1f;
    private Vector2 _spot;
    private bool _hasSpot;

    private Player _mecha;
    private PlayerHandController _hands;
    private PlayerMoveController _move;
    private PlayerRangedWeapon _left;
    private PlayerRangedWeapon _right;
    private Vector2 _lastPos;
    private bool _hasLastPos;

    private readonly Dictionary<uint, int> _cargoFloor = new();
    private readonly Dictionary<uint, int> _cargoScratch = new();
    private readonly List<uint> _keyScratch = new();
    private bool _hasCargoFloor;
    private int _cargoFloorFrame;
    private float _nextLootPoll;

    private readonly Dictionary<uint, int> _ammoStart = new();
    private bool _hasAmmoStart;
    private float _nextAmmoPoll;
    private readonly Dictionary<uint, int> _ammoSpent = new(); // 쏴서 뺀 탄 — 보충은 이만큼까지만(상자에 넣었다 빼는 복제 막음, 리뷰 P-2)

    private FieldEnemySpawner _spawner;
    private bool _holding;

    private RunController _run;

    /// <summary>필드 씬에 하나 만든다. 이미 있으면 그것.</summary>
    public static TutorialFieldSession Ensure()
    {
        if (Current != null) return Current;
        GameObject go = new("[TutorialFieldSession]") { hideFlags = HideFlags.HideInHierarchy };
        Current = go.AddComponent<TutorialFieldSession>();
        return Current;
    }

    private void Awake()
    {
        _droneData = LoadUnit(DroneUnitId);
        _escortData = LoadUnit(EscortUnitId);

        PlayerPilot.OnLocalMechaChangedEvent += Bind;
        Health.OnAnyDamagedEvent += HandleAnyDamaged;
        Enemy.OnAnyDeadEvent += HandleEnemyDead;
        WeaponAmmoController.OnAnyAmmoSpentEvent += HandleAmmoSpent;

        _run = FindAnyObjectByType<RunController>();
        if (_run != null) _run.OnRunStartedEvent += HandleRunStarted;

        Bind(PlayerPilot.LocalMecha);
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        PlayerPilot.OnLocalMechaChangedEvent -= Bind;
        Health.OnAnyDamagedEvent -= HandleAnyDamaged;
        Enemy.OnAnyDeadEvent -= HandleEnemyDead;
        WeaponAmmoController.OnAnyAmmoSpentEvent -= HandleAmmoSpent;
        if (_run != null) _run.OnRunStartedEvent -= HandleRunStarted;
        if (_escortParts != null) _escortParts.OnPartDestroyedEvent -= HandleEscortPartDestroyed;
        SetMapHold(false);
        Bind(null);
    }

    private static UnitDataSO LoadUnit(uint id)
        => ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(id, out ItemDataSO data) ? data as UnitDataSO : null;

    #region 조 세우기

    private void Update()
    {
        if (SceneFlow.IsLoading || GameTime.IsPaused) return;

        TrackMove();
        PollCargo();
        TopUpAmmo();
        UpdateMapHold();
        SpawnPending();
    }

    private TutorialProgress Progress => PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Tutorial : null;

    /// <summary>지금 단계가 목록에서 <paramref name="stepId"/> 이하인가(그 조가 아직 필요하다).</summary>
    private bool StepAtOrBefore(int stepId)
    {
        TutorialProgress progress = Progress;
        TutorialSequenceSO sequence = TutorialSequenceSO.Instance;
        if (progress == null || !progress.IsActive || sequence == null) return false;
        int now = sequence.IndexOf(progress.StepId);
        int limit = sequence.IndexOf(stepId);
        return now >= 0 && limit >= 0 && now <= limit;
    }

    /// <summary>지금 단계가 목록에서 <paramref name="stepId"/> 이상인가(그 단계가 시작됐다).</summary>
    private bool StepAtOrAfter(int stepId)
    {
        TutorialProgress progress = Progress;
        TutorialSequenceSO sequence = TutorialSequenceSO.Instance;
        if (progress == null || !progress.IsActive || sequence == null) return false;
        int now = sequence.IndexOf(progress.StepId);
        int from = sequence.IndexOf(stepId);
        return now >= 0 && from >= 0 && now >= from;
    }

    private void SpawnPending()
    {
        if (_mecha == null || FieldMap.Current == null) return;

        if (!_dronesSpawned && !DronesCleared)
        {
            // 사격 단계부터 — 이동을 배우는 동안엔 싸우지 않게.
            if (!StepAtOrBefore(StepKillDrones)) DronesCleared = true; // 이미 지난 단계 — 다시 나와도 세우지 않는다
            else if (StepAtOrAfter(StepShoot)) SpawnDrones();
        }

        if (_escortSpawned || EscortDead) return;
        if (!StepAtOrBefore(StepKillEscort)) { EscortDead = true; return; }

        // 드론을 다 잡았거나, 드론 단계를 (시간 끝으로) 지나쳤으면 호위가 온다.
        if (_escortAt < 0f && (DronesCleared || !StepAtOrBefore(StepKillDrones))) _escortAt = Time.time + EscortDelay;
        if (_escortAt >= 0f && Time.time >= _escortAt) SpawnEscort();
    }

    private EnemyManager Enemies => FindAnyObjectByType<EnemyManager>();

    private void SpawnDrones()
    {
        EnemyManager enemies = Enemies;
        if (enemies == null || _droneData == null) { DronesCleared = true; return; }

        _dronesSpawned = true;
        _drones.Clear();
        enemies.SpawnGroup(_droneData, Spot(), DroneCount, _drones, RegionThreat.Min);
        for (int i = 0; i < _drones.Count; i++) Weaken(_drones[i], 0f, DroneDamageBonus);
        if (_drones.Count == 0) DronesCleared = true;
        Debug.Log($"[Tutorial] 훈련조 드론 {_drones.Count} — {_spot}");
    }

    private void SpawnEscort()
    {
        EnemyManager enemies = Enemies;
        _escortSpawned = true;
        if (enemies == null || _escortData == null) { EscortPartBroken = true; EscortDead = true; return; }

        _escort = enemies.SpawnAt(_escortData, Spot(), RegionThreat.Min);
        if (_escort == null) { EscortPartBroken = true; EscortDead = true; return; }

        Weaken(_escort, EscortHealthBonus, EscortDamageBonus);

        _escortParts = _escort.GetCompo<MechaPartHealth>();
        if (_escortParts != null)
        {
            _escortParts.OnPartDestroyedEvent += HandleEscortPartDestroyed;
            WearArm(EquipSlotType.ArmLeft);
            WearArm(EquipSlotType.ArmRight);
        }
        else EscortPartBroken = true; // 뗄 부위가 없는 종류 — 이 목표는 지나간다

        Debug.Log($"[Tutorial] 훈련조 호위 — {_escort.transform.position}");
    }

    private void WearArm(EquipSlotType slot)
    {
        float max = _escortParts.GetMax(slot);
        if (max > 0f && !_escortParts.IsDestroyed(slot)) _escortParts.TryAbsorb(slot, max * EscortArmWearRatio);
    }

    private static void Weaken(Enemy enemy, float healthBonus, float damageBonus)
    {
        if (enemy == null || enemy.AgentStatus == null) return;
        if (healthBonus != 0f) enemy.AgentStatus.Health.AddModifier(s_weakenOrigin, healthBonus, ModifierMode.Percent);
        if (damageBonus != 0f) enemy.AgentStatus.Damage.AddModifier(s_weakenOrigin, damageBonus, ModifierMode.Percent);
        if (enemy.AgentHealth != null) enemy.AgentHealth.ResetHealth();
    }

    /// <summary>
    /// 훈련 자리 — 시작 지점에서 9~12칸, 벽·구렁·시야가 막히지 않은 곳. 여러 번 굴려 맵의 적 자리(<see cref="MapDataSO.Enemies"/>)에서 가장 먼 것.
    /// 한 판에 한 번 정한다(드론과 호위가 같은 자리).
    /// </summary>
    private Vector2 Spot()
    {
        if (_hasSpot) return _spot;

        FieldMap map = FieldMap.Current;
        Vector2 start = map.SpawnPosition;
        MapGrid grid = map.Grid;
        Vector2 best = start;
        bool found = false;
        float bestScore = float.MinValue;

        for (int attempt = 0; attempt < 24; attempt++)
        {
            float angle = GameRandom.World.Range(0f, Mathf.PI * 2f);
            float distance = GameRandom.World.Range(SpotDistanceMin, SpotDistanceMax);
            Vector2 p = start + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;

            if (!IsOpenSpot(grid, start, p)) continue;

            float score = NearestSiteDistance(map, p);
            if (score > bestScore) { bestScore = score; best = p; found = true; }
        }

        // 다 막혔다 — 시작점에서 8방향으로 가까이 오며 열린 곳. 그것도 없으면 시작점(막히지만 않게).
        for (int r = Mathf.FloorToInt(SpotDistanceMin); !found && r >= 3; r -= 2)
            for (int d = 0; d < 8 && !found; d++)
            {
                float a = d * Mathf.PI * 0.25f;
                Vector2 p = start + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (IsOpenSpot(grid, start, p)) { best = p; found = true; }
            }

        _spot = best;
        _hasSpot = true;
        return _spot;
    }

    /// <summary>벽·구렁·맵 밖이 아니고 시작점에서 시야가 트였다.</summary>
    private static bool IsOpenSpot(MapGrid grid, Vector2 start, Vector2 p)
    {
        if (grid == null) return true;
        if (!grid.Contains(grid.WorldToCell(p)) || grid.OverlapsWall(p, 1.5f) || grid.At(p) == TerrainType.Chasm) return false;
        return !MapGrid.IsBlocked(start, p);
    }

    private static float NearestSiteDistance(FieldMap map, Vector2 p)
    {
        if (map.Data == null || map.Grid == null) return 0f;
        float nearest = float.MaxValue;
        IReadOnlyList<MapDataSO.EnemySpot> sites = map.Data.Enemies;
        for (int i = 0; i < sites.Count; i++)
            nearest = Mathf.Min(nearest, Vector2.Distance(p, map.Grid.CellCenter(sites[i].cell)));
        return nearest;
    }

    /// <summary>필드에서 새 판(죽고 필드에서 다시) — 적이 다 지워졌다. 아직 안 끝난 조는 다시 세운다.</summary>
    private void HandleRunStarted()
    {
        if (!DronesCleared) { _dronesSpawned = false; _drones.Clear(); }
        if (!EscortDead)
        {
            if (_escortParts != null) _escortParts.OnPartDestroyedEvent -= HandleEscortPartDestroyed;
            _escortParts = null;
            _escort = null;
            _escortSpawned = false;
            _escortAt = -1f;
        }
        _hasLastPos = false;
        ResetCargoFloor();
    }

    /// <summary>적재 기준을 다시 잡는다 — 몇 프레임 뒤에(기록 입히기·적재 복원이 끝난 뒤. 시작 적재가 "얻은 것"으로 세지지 않게).</summary>
    private void ResetCargoFloor()
    {
        _hasCargoFloor = false;
        _hasAmmoStart = false;
        _ammoSpent.Clear();
        _nextAmmoPoll = 0f; // 탄 시작 양을 적재 기준과 같은 프레임에 잡게
        _nextLootPoll = 0f;
        _cargoFloorFrame = Time.frameCount + 2;
    }

    /// <summary>
    /// 훈련(~15단계) 동안 훈련 자리 둘레의 맵 적을 잠재운다 — 원래 맵 무리(드론 떼 등)가 훈련에 끼어들지 않게. 훈련조는 맵 자리가 아니라 상관없다.
    /// 훈련이 끝나면(탈출 단계·안내 끔) 풀린다 — 가까우면 평소대로 나온다.
    /// </summary>
    private void UpdateMapHold()
    {
        bool want = StepAtOrBefore(StepLoot) && _mecha != null && FieldMap.Current != null && FieldMap.Current.Grid != null;
        if (want == _holding) return;
        SetMapHold(want);
    }

    private void SetMapHold(bool hold)
    {
        if (_spawner == null) _spawner = FindAnyObjectByType<FieldEnemySpawner>();
        if (_spawner == null) return; // 아직 없음 — _holding을 안 바꿔 다음 프레임에 다시
        _holding = hold;

        if (!hold) { _spawner.ReleaseHold(); return; }
        _spawner.SetHold(Spot(), MapEnemyHoldRadius);
        Debug.Log($"[Tutorial] 맵 적 잠재움 — {_spot} 반경 {MapEnemyHoldRadius}");
    }

    /// <summary>
    /// 훈련(~15단계) 동안 적재 탄 보충 — 시작 때 실려 있던 탄 Id마다, <see cref="AmmoTopUpBelow"/>(또는 시작 양) 아래로 내려가면 시작 양까지.
    /// 단 <b>쏴서 쓴 만큼(<see cref="_ammoSpent"/>)까지만</b> — 버리거나 상자에 넣어 준 것은 안 채운다(다시 주우면 시작보다 많아지는 복제).
    /// 보충한 만큼 전리품 기준(<see cref="_cargoFloor"/>)도 올린다 — 보충이 "주운 것"으로 세지지 않게.
    /// </summary>
    private void TopUpAmmo()
    {
        if (Time.unscaledTime < _nextAmmoPoll) return;
        if (!_hasAmmoStart && Time.frameCount < _cargoFloorFrame) return; // 기준 프레임 전엔 폴링 시간을 안 씀 — 적재 기준과 같은 프레임에 잡힌다
        _nextAmmoPoll = Time.unscaledTime + AmmoPollSeconds;

        InventoryController inventory = _mecha != null ? _mecha.GetCompo<InventoryController>() : null;
        Inventory cargo = inventory != null ? inventory.Inventory : null;
        if (cargo == null) return;

        if (!_hasAmmoStart)
        {
            _ammoStart.Clear();
            for (int i = 0; i < cargo.Capacity; i++)
            {
                ItemStack stack = cargo[i];
                if (stack.IsEmpty || stack.Resolve<AmmoDataSO>() == null) continue;
                _ammoStart.TryGetValue(stack.itemId, out int n);
                _ammoStart[stack.itemId] = n + stack.count;
            }
            _hasAmmoStart = true;
            return;
        }

        if (_ammoStart.Count == 0 || !StepAtOrBefore(StepLoot)) return;

        foreach (KeyValuePair<uint, int> kv in _ammoStart)
        {
            int now = cargo.CountOf(kv.Key);
            if (now >= Mathf.Min(AmmoTopUpBelow, kv.Value)) continue;

            _ammoSpent.TryGetValue(kv.Key, out int spent);
            int want = Mathf.Min(kv.Value - now, spent);
            if (want <= 0) continue;
            int added = want - cargo.Add(kv.Key, want);
            if (added <= 0) continue;

            AmmoToppedUp += added;
            _ammoSpent[kv.Key] = spent - added;
            if (_hasCargoFloor) _cargoFloor[kv.Key] = now + added;
        }
    }

    private void HandleAmmoSpent(InventoryController owner, uint ammoId, int count)
    {
        if (!_hasAmmoStart || _mecha == null || owner == null || owner != _mecha.GetCompo<InventoryController>()) return;
        _ammoSpent.TryGetValue(ammoId, out int n);
        _ammoSpent[ammoId] = n + count;
    }

    #endregion

    #region 세기

    private void HandleEnemyDead(Enemy enemy)
    {
        if (enemy == null) return;

        if (_escort != null && enemy == _escort)
        {
            EscortDead = true;
            EscortPartBroken = true; // 부위를 못 뗐어도 다음으로 — 막히지 않게
            return;
        }

        if (!_drones.Contains(enemy)) return;
        bool anyAlive = false;
        for (int i = 0; i < _drones.Count; i++)
            if (_drones[i] != null && _drones[i] != enemy && !_drones[i].IsDead) { anyAlive = true; break; }
        if (!anyAlive) DronesCleared = true;
    }

    private void HandleEscortPartDestroyed(EquipSlotType slot) => EscortPartBroken = true;

    private void HandleAnyDamaged(Health health, DamageData data)
    {
        if (health != null && health.Owner is Enemy) HitEnemy = true;
    }

    private void TrackMove()
    {
        if (_mecha == null) return;
        Vector2 pos = _mecha.transform.position;
        if (_hasLastPos)
        {
            float step = Vector2.Distance(pos, _lastPos);
            if (step < TeleportJump) Moved += step;
        }
        _lastPos = pos;
        _hasLastPos = true;
    }

    /// <summary>적재함 Id별 개수의 최저를 기억한다 — 최저보다 늘면 얻은 것(탄을 쏴서 준 뒤 다시 주워도 센다).</summary>
    private void PollCargo()
    {
        if (LootGained || Time.unscaledTime < _nextLootPoll) return;
        if (!_hasCargoFloor && Time.frameCount < _cargoFloorFrame) return;
        _nextLootPoll = Time.unscaledTime + LootPollSeconds;

        InventoryController inventory = _mecha != null ? _mecha.GetCompo<InventoryController>() : null;
        if (inventory == null || inventory.Inventory == null) return;

        _cargoScratch.Clear();
        Inventory cargo = inventory.Inventory;
        for (int i = 0; i < cargo.Capacity; i++)
        {
            ItemStack stack = cargo[i];
            if (stack.IsEmpty) continue;
            _cargoScratch.TryGetValue(stack.itemId, out int n);
            _cargoScratch[stack.itemId] = n + stack.count;
        }

        if (!_hasCargoFloor)
        {
            _cargoFloor.Clear();
            foreach (KeyValuePair<uint, int> kv in _cargoScratch) _cargoFloor[kv.Key] = kv.Value;
            _hasCargoFloor = true;
            return;
        }

        // 사라진 Id는 최저 0.
        _keyScratch.Clear();
        _keyScratch.AddRange(_cargoFloor.Keys);
        for (int i = 0; i < _keyScratch.Count; i++)
            if (!_cargoScratch.ContainsKey(_keyScratch[i])) _cargoFloor[_keyScratch[i]] = 0;

        foreach (KeyValuePair<uint, int> kv in _cargoScratch)
        {
            if (!_cargoFloor.TryGetValue(kv.Key, out int floor)) { LootGained = true; return; }
            if (kv.Value > floor) { LootGained = true; return; }
            if (kv.Value < floor) _cargoFloor[kv.Key] = kv.Value;
        }
    }

    #endregion

    #region 기체 구독

    private void Bind(Player mecha)
    {
        if (_hands != null) _hands.OnHandChangedEvent -= HandleHandChanged;
        if (_move != null) _move.OnDashEvent -= HandleDash;
        SubscribeLeft(null);
        SubscribeRight(null);
        _hands = null;
        _move = null;

        _mecha = mecha;
        _hasLastPos = false;
        ResetCargoFloor();
        if (mecha == null) return;

        _hands = mecha.GetCompo<PlayerHandController>();
        _move = mecha.GetCompo<PlayerMoveController>();
        if (_move != null) _move.OnDashEvent += HandleDash;
        if (_hands != null)
        {
            _hands.OnHandChangedEvent += HandleHandChanged;
            SubscribeLeft(_hands.Get(EquipSlotType.ArmLeft));
            SubscribeRight(_hands.Get(EquipSlotType.ArmRight));
        }
    }

    private void HandleHandChanged(EquipSlotType slot, HandActionBase hand)
    {
        if (slot == EquipSlotType.ArmLeft) SubscribeLeft(hand);
        else if (slot == EquipSlotType.ArmRight) SubscribeRight(hand);
    }

    private void SubscribeLeft(HandActionBase hand)
    {
        if (_left != null) _left.OnFiredEvent -= HandleFiredLeft;
        _left = hand as PlayerRangedWeapon;
        if (_left != null) _left.OnFiredEvent += HandleFiredLeft;
    }

    private void SubscribeRight(HandActionBase hand)
    {
        if (_right != null) _right.OnFiredEvent -= HandleFiredRight;
        _right = hand as PlayerRangedWeapon;
        if (_right != null) _right.OnFiredEvent += HandleFiredRight;
    }

    private void HandleFiredLeft(float recoil) => FiredLeft = true;
    private void HandleFiredRight(float recoil) => FiredRight = true;
    private void HandleDash(Vector2 direction) => Dashes++;

    #endregion
}
