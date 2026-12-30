using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 전초기지 — 주둔지 구석에 하나. 본체 + 터렛 + 지키는 적. 본체를 부수면 잔해 적재함이 남고 나머지는 사라진다.
/// 주둔지 시간으로 일정 시간 뒤 한 단계 강해져서 다시 선다. 단계·본체 내구도·재건 시계는 기지 상태에 남는다(<see cref="OutpostState"/>), 터렛·적은 씬을 열 때마다 새로.
///
/// 먼저 쳐들어오지 않는다 — 사거리에 든 <b>포탑·탄 기체</b>만 쏜다(다른 건물은 건드리지 않는다).
/// 자리는 자원 블록·건물이 다 깔린 뒤에 고른다 — 이미 하던 기지의 블록 배치가 바뀌지 않게.
/// </summary>
[DefaultExecutionOrder(150)]
public class OutpostSite : MonoBehaviour, IEnemyDirector
{
    public static OutpostSite Current { get; private set; }

    /// <summary>한 변 칸 수.</summary>
    public const int Size = 4;

    // 건설을 막는 둘레 칸 수.
    private const int Clearance = 3;

    // 구석에서 이만큼까지 들어오며 빈 자리를 찾는다.
    private const int CornerReach = 10;

    [Header("구성")]
    [SerializeField] private GameObject _bodyVisual;
    [SerializeField] private UnitDataSO _turret;
    [SerializeField] private UnitDataSO _guard;

    [SerializeField, Min(1)] private int _bodyHealth = 2000;
    [SerializeField, Min(0)] private int _turrets = 2;
    [SerializeField, Min(0)] private int _maxTurrets = 4;
    [SerializeField, Min(0)] private int _guards = 2;

    [Tooltip("이 안에 들어온 기체를 지키는 적이 쫓는다(본체 가운데 기준, 유닛).")]
    [SerializeField, Min(0f)] private float _guardRadius = 11f;

    [Header("단계")]
    [SerializeField, Min(1)] private int _maxStage = 5;

    [Tooltip("단계마다 본체 내구도에 더해지는 비율(%).")]
    [SerializeField, Min(0)] private int _healthPerStage = 25;

    [SerializeField, Min(1f)] private float _rebuildMinutes = 60f;

    [Header("잔해")]
    [SerializeField] private List<ItemDataSO> _tier1 = new();
    [SerializeField] private List<ItemDataSO> _tier2 = new();
    [SerializeField] private Vector2Int _tier1Count = new(2, 3);

    [Tooltip("단계 하나마다 2등급 부품이 하나 더 나올 확률.")]
    [SerializeField, Range(0f, 1f)] private float _tier2PerStage = 0.25f;

    private readonly List<Enemy> _units = new();
    private readonly Dictionary<EnemyAIController, Vector2> _posts = new();
    private GameObject _body;
    private GameObject _wreck;
    private DurabilityBar _bar;
    private Health _bodyStructure; // 게스트 비춤이 호스트 내구도를 입힌다
    private bool _fell;
    private float _toastAt = -1f; // 게스트: 무너짐 알림을 띄울 때(잔해 거울을 기다린다)
    private const float MirrorToastDelay = 1f;
    private bool _lastHitByPlayer; // 마지막 한 방이 기체였나 — 잔해(특수 부품)는 그때만(포탑이 혼자 부수면 없음, 10-3)

    private static OutpostState State => BaseState.Current.Outpost;

    public bool IsPlaced => State.placed;
    public bool IsStanding => State.placed && !State.destroyed;
    public long RebuildLeftMs => System.Math.Max(0L, WorldClock.SecondsToMs(_rebuildMinutes * 60.0) - State.clockMs);
    public Vector2 Center => BaseGrid.Current != null ? BaseGrid.Current.Grid.FootprintCenter(State.cell, Size) : (Vector2)transform.position;

    /// <summary>습격의 길 지도가 못 지나는 칸 — 본체가 서 있을 때만.</summary>
    public RectInt BlockedCells => IsStanding ? new RectInt(State.cell, new Vector2Int(Size, Size)) : default;

    /// <summary>본체가 부서졌다(가운데 자리). 폭발은 본체 프리팹의 <see cref="OutpostFeedback"/>.</summary>
    public event System.Action<Vector2> OnDestroyedEvent;

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    private void Start()
    {
        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        if (grid == null) return;

        if (!State.placed && !TryPlace(grid))
        {
            Debug.LogWarning("[OutpostSite] 전초기지를 세울 구석이 없다.", this);
            return;
        }

        grid.ReserveRect(State.cell - Vector2Int.one * Clearance, Vector2Int.one * (Size + Clearance * 2));
        if (!State.destroyed) Build();
    }

    #region 자리

    // 센터타워에서 먼 구석부터. 같은 거리면 시드 순서. 구석 = 쓰는 땅 상자(BuildGrid.Area)의 모서리 — 큰 맵은 격자 모서리가 벽이다.
    private static bool TryPlace(BuildGrid grid)
    {
        RectInt area = grid.Area;
        BuildingRecord tower = BaseState.Current.FindTower();
        Vector2 from = tower != null ? (Vector2)tower.cell + Vector2.one * (tower.size * 0.5f) : area.center;

        int left = area.xMin, bottom = area.yMin, right = area.xMax - Size, top = area.yMax - Size;
        List<Vector2Int> corners = new() { new(left, bottom), new(right, bottom), new(left, top), new(right, top) };
        int reachMax = Mathf.Max(CornerReach, Mathf.Min(area.width, area.height) / 4); // 상자 모서리가 벽 속일 수 있어 안쪽으로 더 찾는다

        SeededRandomSource random = new(unchecked(BaseState.Current.Seed * 31 + 7919));
        for (int i = corners.Count - 1; i > 0; i--)
        {
            int j = random.Range(0, i + 1);
            (corners[i], corners[j]) = (corners[j], corners[i]);
        }

        // 삽입 정렬 — 거리가 같으면 섞은 순서를 지킨다.
        for (int i = 1; i < corners.Count; i++)
            for (int j = i; j > 0 && SqrDistance(corners[j], from) > SqrDistance(corners[j - 1], from) + 1f; j--)
                (corners[j], corners[j - 1]) = (corners[j - 1], corners[j]);

        for (int c = 0; c < corners.Count; c++)
        {
            Vector2Int step = new(corners[c].x == left ? 1 : -1, corners[c].y == bottom ? 1 : -1);

            for (int reach = 1; reach <= reachMax; reach++)
            for (int a = 1; a <= reach; a++)
            {
                Vector2Int cell = corners[c] + new Vector2Int(step.x * reach, step.y * a);
                if (!CanSit(grid, cell)) cell = corners[c] + new Vector2Int(step.x * a, step.y * reach);
                if (!CanSit(grid, cell)) continue;

                State.placed = true;
                State.cell = cell;
                return true;
            }
        }

        return false;
    }

    // 상자 안 떨어진 주머니(스폰에서 못 걸어 가는 땅)는 뺀다.
    private static bool CanSit(BuildGrid grid, Vector2Int cell) => grid.CanPlace(cell, Size) && grid.IsPlayable(cell, Size);

    private static float SqrDistance(Vector2Int corner, Vector2 from) => ((Vector2)corner + Vector2.one * (Size * 0.5f) - from).sqrMagnitude;

    #endregion

    #region 세우기

    private int MaxHealth => _bodyHealth * (100 + _healthPerStage * (State.stage - 1)) / 100;

    private void Build()
    {
        if (_wreck != null) Destroy(_wreck);
        if (State.health <= 0) State.health = MaxHealth;

        float size = Size * BaseGrid.Current.Grid.CellSize;

        _body = Instantiate(_bodyVisual, Center, Quaternion.identity, transform);
        _body.name = "OutpostBody";
        StructureSort.ApplyFootprint(_body, Center, size); // 땅에 선 물체 — 건물과 같은 정렬
        Health health = StructureBody.Build(_body.transform, size - 0.2f, FactionType.Enemy, MaxHealth, State.health);
        _bodyStructure = health;

        DurabilityBar bar = DurabilityBar.Create(_body.transform, size);
        bar.Set(State.health, MaxHealth);
        _bar = bar;

        // 협동 게스트: 호스트 것을 비춘다 — 여기서 안 깎이고(내구도는 스냅샷), 지킴이는 호스트 적을 비춤으로 받는다.
        if (BaseAuthority.IsMirror)
        {
            health.Ignores = _ => true;
            return;
        }

        health.OnHealthChangedEvent += (current, _) =>
        {
            State.health = Mathf.CeilToInt(current);
            bar.Set(State.health, MaxHealth);
        };
        _lastHitByPlayer = false;
        health.OnDamagedEvent += data => _lastHitByPlayer = data.origin is Player;
        health.OnWreckedEvent += () => _fell = true; // 피해를 돌리는 중이다 — 치우는 건 Update에서

        int extra = State.stage - 1;
        SpawnRing(_turret, Mathf.Min(_maxTurrets, _turrets + extra), size * 0.5f + 1f, 25f);
        SpawnRing(_guard, _guards + extra, size * 0.5f + 2.4f, 0f);
    }

    // 본체 둘레에 고르게 — 맵 안쪽부터 채운다. 맵 밖·막힌 칸은 건너뛴다.
    private void SpawnRing(UnitDataSO unit, int count, float radius, float angleOffset)
    {
        if (unit == null) return;

        BuildGrid grid = BaseGrid.Current.Grid;
        Vector2 inward = grid.AreaCenter - Center;
        float start = Mathf.Atan2(inward.y, inward.x) * Mathf.Rad2Deg + angleOffset;

        for (int i = 0, placed = 0; i < 9 && placed < count; i++)
        {
            float angle = (start + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 40f) * Mathf.Deg2Rad;
            Vector2 at = Center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

            Vector2Int cell = grid.WorldToCell(at);
            if (!grid.IsInside(cell) || (grid[cell] != BuildGrid.Empty && grid[cell] != BuildGrid.Reserved)) continue;

            Enemy enemy = Enemy.Create(unit, at);
            if (enemy == null) return;

            placed++;
            _units.Add(enemy);
            DefenseTurret.TrackKills(enemy);

            EnemyAIController ai = enemy.GetCompo<EnemyAIController>();
            if (ai == null) continue;
            _posts[ai] = at;
            ai.SetDirector(this);
        }
    }

    #endregion

    #region 부서짐·재건

    private void Update()
    {
        if (BaseAuthority.IsMirror)
        {
            MirrorTick();
            return;
        }

        if (!_fell) return;
        _fell = false;
        Fall();
    }

    private void Fall()
    {
        State.destroyed = true;
        State.health = 0;
        State.clockMs = 0;

        for (int i = 0; i < _units.Count; i++)
            if (_units[i] != null && !_units[i].IsDead) Destroy(_units[i].gameObject);
        _units.Clear();
        _posts.Clear();

        List<ItemStack> loot = new();
        if (_lastHitByPlayer) RollLoot(loot);

        BecomeWreck();
        if (loot.Count > 0) _wreck.AddComponent<LootContainer>().Fill(loot);

        OnDestroyedEvent?.Invoke(Center);
        ToastFell(loot.Count > 0);
    }

    // 본체가 그대로 잔해가 된다 — 몸과 막대만 떼고 어둡게.
    private void BecomeWreck()
    {
        _wreck = _body;
        _body = null;
        _bodyStructure = null;
        Health structure = _wreck.GetComponentInChildren<Health>(true);
        if (structure != null) Destroy(structure.gameObject);
        if (_bar != null) Destroy(_bar.gameObject);
        foreach (SpriteRenderer r in _wreck.GetComponentsInChildren<SpriteRenderer>())
            r.color = new Color(r.color.r * 0.35f, r.color.g * 0.35f, r.color.b * 0.35f, r.color.a);
    }

    // 게스트: 호스트 기록(스냅샷)을 따라 세우고·깎고·무너뜨린다. 잔해 적재함은 호스트가 따로 보낸다(NetWorldTransport).
    private void MirrorTick()
    {
        if (!State.placed || BaseGrid.Current == null) return;

        if (State.destroyed)
        {
            // 잔해 적재함은 다른 소식(명단)으로 온다 — 조금 기다렸다가 거울이 있으면 "특수 부품" 알림.
            if (_toastAt >= 0f && Time.unscaledTime >= _toastAt)
            {
                _toastAt = -1f;
                ToastFell(HasMirrorLoot());
            }

            if (_body == null)
            {
                if (_wreck != null) return;
                // 늦게 들어왔다 — 이미 무너진 것을 그린다(알림 없이). Build는 0 내구도를 채우므로 되돌린다.
                int health = State.health;
                Build();
                State.health = health;
                BecomeWreck();
                return;
            }
            BecomeWreck();
            OnDestroyedEvent?.Invoke(Center);
            _toastAt = Time.unscaledTime + MirrorToastDelay;
            return;
        }
        _toastAt = -1f;

        if (_body == null)
        {
            Build();
            return;
        }

        if (_bodyStructure != null && Mathf.CeilToInt(_bodyStructure.CurrentHealth) != State.health && State.health > 0)
        {
            _bodyStructure.SetRange(MaxHealth, State.health);
            if (_bar != null) _bar.Set(State.health, MaxHealth);
        }
    }

    private bool HasMirrorLoot()
    {
        float reach = Size * (BaseGrid.Current != null ? BaseGrid.Current.Grid.CellSize : 1f);
        IReadOnlyList<LootContainer> all = LootContainer.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].IsMirror && !all[i].IsEmpty && Vector2.Distance(all[i].transform.position, Center) <= reach) return true;
        return false;
    }

    private void ToastFell(bool withLoot)
    {
        int minutes = Mathf.CeilToInt(_rebuildMinutes);
        Toast.Show(withLoot
            ? Localization.Format("ui.outpost.destroyed", "전초기지 파괴 — 잔해에 특수 부품이 있습니다. {0}분 뒤 다시 섭니다", minutes)
            : Localization.Format("ui.outpost.destroyedNoLoot", "전초기지 파괴 — 기체가 직접 부숴야 잔해를 건집니다. {0}분 뒤 다시 섭니다", minutes));
    }

    private void RollLoot(List<ItemStack> loot)
    {
        if (_tier1.Count > 0)
        {
            int count = GameRandom.World.Range(_tier1Count.x, _tier1Count.y + 1);
            for (int i = 0; i < count; i++) loot.Add(new ItemStack(_tier1[GameRandom.World.Range(0, _tier1.Count)].Id, 1));
        }

        if (_tier2.Count > 0 && GameRandom.World.Value < _tier2PerStage * (State.stage - 1))
            loot.Add(new ItemStack(_tier2[GameRandom.World.Range(0, _tier2.Count)].Id, 1));
    }

    /// <summary>주둔지 시간이 흘렀다(<see cref="RaidDirector"/>의 시계).</summary>
    internal void Advance(long ms)
    {
        if (!State.placed || !State.destroyed) return;

        State.clockMs += ms;
        if (RebuildLeftMs <= 0 && !RaidDirector.IsUnderAttack) Rebuild();
    }

    /// <summary>한 단계 올려 다시 세운다. 재건 시계가 다 되면 저절로, 치트로도.</summary>
    public void Rebuild()
    {
        if (!State.placed || !State.destroyed) return;

        State.destroyed = false;
        State.health = 0;
        State.clockMs = 0;
        State.stage = Mathf.Min(_maxStage, State.stage + 1);
        Build();
        Toast.Warn(Localization.Format("ui.outpost.rebuilt", "전초기지가 다시 섰습니다 — {0}단계", State.stage));
    }

    /// <summary>[치트] 지금 부순다.</summary>
    public void DestroyNow()
    {
        if (_body == null) return;
        _lastHitByPlayer = true; // 치트는 기체가 부순 것으로
        _body.GetComponentInChildren<Health>().Kill();
    }

    #endregion

    #region 지키기

    public TargetBase PickTarget(EnemyAIController ai) => RaidDirector.Nearest(ai, ai.transform.position, ai.AttackRange, turretsOnly: true);

    public Vector2 MarchDirection(EnemyAIController ai)
    {
        Vector2 at = ai.transform.position;

        for (int i = 0; i < PlayerPilot.All.Count; i++)
        {
            Player mecha = PlayerPilot.All[i].Mecha;
            if (mecha != null && !mecha.IsDead && ((Vector2)mecha.transform.position - Center).sqrMagnitude <= _guardRadius * _guardRadius)
                return (Vector2)mecha.transform.position - at;
        }

        // 제자리로.
        if (!_posts.TryGetValue(ai, out Vector2 post)) return Vector2.zero;
        Vector2 back = post - at;
        return back.sqrMagnitude > 0.5f ? back : Vector2.zero;
    }

    #endregion
}
