using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 수리 시설의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다. <b>지금 타고 있는 기체</b>를 고친다.
///
/// | 상황 | [E] |
/// |---|---|
/// | 깎인 기체로 다가옴 | 드는 재료·시간이 뜨고, E → 지갑(기지 창고 + 개인 창고)에서 내고 수리를 건다 |
/// | 수리 중인 기체에 타고 있음 | 내린다 — 지휘 모드로 |
///
/// <b>지휘 모드</b> — 기체 창(<see cref="PopupMechaInfo"/>)의 수리 버튼이 빈 시설을 찾아(<see cref="NearestFree"/>) 건다.
///
/// <b>수리 중인 기체는 시설에 묶인다</b> — 자리(<see cref="_dock"/>)로 끌려가 움직이지 못하고(<see cref="PlayerMoveController.Hold"/>),
/// 장비도 잠긴다(<see cref="GarrisonZone.ApplyEquipmentRules"/>). 끝나면 풀린다.
/// <b>중단</b>은 건물 창(<see cref="PopupBuildingInfo"/>)에서 건 사람만 — 흐른 만큼 채우고 남은 비율의 재료를 돌려받는다(<see cref="Cancel"/>).
/// 비용은 안내 문구 아래 비용 칸으로 보인다(<see cref="IInteractCost"/>).
///
/// 시간과 결과는 기지 상태(<see cref="BaseState.StartRepair"/>)에 있다 — 다른 기체로 출격해도 끝난다. 이건 창구와 묶기다.
/// 기체는 코어 개체 번호로 찾는다 — 격납에서 다시 선 기체도 수리 중이면 다시 묶는다. 연출(드론·빔)은 <see cref="RepairDrone"/>.
/// </summary>
[RequireComponent(typeof(Building))]
public class RepairBay : MonoBehaviour, IInteractable, IInteractCost, IBuildingActivity
{
    [Tooltip("수리받는 기체가 서는 자리. 상호작용 거리도 여기서 잰다. 비우면 건물 가운데.")]
    [SerializeField] private Transform _dock;

    [Tooltip("파츠 하나를 통째로(내구도 0 → 가득) 고치는 시간(초). 잃은 만큼 비례. 레벨로 나눈다.")]
    [SerializeField, Min(0.1f)] private float _secondsPerPart = 30f;

    [Tooltip("가장 짧은 수리 시간(초).")]
    [SerializeField, Min(0f)] private float _minSeconds = 5f;

    [Tooltip("기체를 자리로 끄는 속도(유닛/초).")]
    [SerializeField, Min(0.1f)] private float _pullSpeed = 4f;

    private const float SearchInterval = 0.5f;
    private const float QuoteInterval = 0.25f;

    private Building _building;
    private Player _held;
    private Rigidbody2D _heldBody;
    private float _nextSearch;

    // 견적은 상호작용 검사(매 프레임)마다 부르므로 잠깐 들고 있는다.
    private readonly RepairQuote _quote = new();
    private Player _quoteFor;
    private float _quoteTime = float.NegativeInfinity;

    private static readonly List<ItemStack> s_empty = new();

    public Building Building => _building;

    /// <summary>이 시설의 수리. 없으면 null.</summary>
    public RepairJob Job => _building != null && _building.Record != null ? BaseState.Current.FindRepair(_building.Record.id) : null;

    /// <summary>묶어 둔 기체(씬에 있을 때). 연출이 읽는다.</summary>
    public Player Held => _held;

    public Vector2 DockPosition => _dock != null ? (Vector2)_dock.position : (Vector2)transform.position;

    public Vector2 InteractPosition => DockPosition;

    #region 조회 (정적)

    public static uint CoreInstanceIdOf(Player mecha)
    {
        EquipmentController equipment = mecha != null ? mecha.GetCompo<EquipmentController>() : null;
        return equipment != null ? equipment.GetStack(EquipSlotType.Core).instanceId : 0;
    }

    /// <summary>이 기체가 어느 시설에서든 수리 중인가.</summary>
    public static bool IsUnderRepair(Player mecha) => BaseState.Current.FindRepairOf(CoreInstanceIdOf(mecha)) != null;

    #endregion

    /// <summary>수리 중(작동 그림).</summary>
    public bool IsBusy => Job != null;

    private void Awake() => _building = GetComponent<Building>();

    private void OnEnable()
    {
        InteractableRegistry.Register(this);
        BaseState.OnRepairStartedEvent += HandleRepairStarted;
        BaseState.OnRepairEndedEvent += HandleRepairEnded;
    }

    private void OnDisable()
    {
        InteractableRegistry.Unregister(this);
        BaseState.OnRepairStartedEvent -= HandleRepairStarted;
        BaseState.OnRepairEndedEvent -= HandleRepairEnded;
        ReleaseHeld();
    }

    #region 상호작용

    public bool CanInteract(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null || mecha.Pilot != PlayerPilot.Local) return false;
        if (_building == null || !_building.IsOperational) return false;

        RepairJob job = Job;
        if (job != null) return job.coreInstanceId == CoreInstanceIdOf(mecha); // 수리 중인 기체에서 내리기

        if (IsUnderRepair(mecha)) return false; // 다른 시설에 묶여 있다
        return QuoteFor(mecha).IsNeeded;
    }

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;

        Player mecha = (Player)who;

        if (Job != null)
        {
            mecha.Pilot.Disembark(); // 지휘 모드로 돌아간다
            return;
        }

        if (BaseAuthority.IsMirror) { Toast.Warn(GuestBlockedText); return; }
        TryStart(mecha, StorageRoute.LocalWallet);
    }

    public string InteractLabel
    {
        get
        {
            Player mecha = PlayerPilot.LocalMecha;
            RepairJob job = Job;

            if (job != null)
                return Localization.Format("ui.repair.leave", "내리기 — 수리 중 {0}초", Mathf.CeilToInt((float)WorldClock.RemainingSeconds(job.endMs)));

            RepairQuote quote = QuoteFor(mecha);
            CostWallet payer = StorageRoute.LocalWallet;

            return quote.CanPay(payer)
                ? Localization.Format("ui.repair.startWear", "파츠 내구도 {0}% — 수리 ({1}초)", quote.LowestPercent, SecondsOf(quote))
                : Localization.Get("ui.repair.cost", "재료가 모자랍니다");
        }
    }

    /// <summary>안내 문구 아래 비용 칸. 수리 중이면 없다.</summary>
    public IReadOnlyList<ItemStack> InteractCost => Job == null ? QuoteFor(PlayerPilot.LocalMecha).Cost : s_empty;

    #endregion

    #region 수리 걸기

    /// <summary>남의 기지(게스트)에서는 수리를 걸고 거두지 못한다 — 기체가 호스트 기지에 없다.</summary>
    public static string GuestBlockedText => Localization.Get("ui.repair.guest", "다른 사람의 기지에서는 수리할 수 없습니다");

    /// <summary>이 기체의 수리를 건다. 재료는 지금 낸다. <paramref name="ownerId"/> 0이면 탄 사람(지휘 모드에서는 건 사람을 직접 준다).</summary>
    public bool TryStart(Player mecha, CostWallet payer, int ownerId = 0)
    {
        if (BaseAuthority.IsMirror) return false;
        if (_building == null || _building.Record == null || !_building.IsOperational || Job != null) return false;

        RepairQuote quote = QuoteFor(mecha, force: true);
        if (!quote.IsNeeded || !quote.CanPay(payer)) return false;

        RepairJob job = new()
        {
            buildingId = _building.Record.id,
            ownerId = ownerId != 0 ? ownerId : mecha.Pilot != null ? mecha.Pilot.Profile.Id : 0,
            coreInstanceId = quote.CoreInstanceId,
            durationMs = DurationMsOf(quote),
        };
        job.instanceIds.AddRange(quote.InstanceIds);
        job.startDurability.AddRange(quote.Durability);

        for (int i = 0; i < quote.Cost.Count; i++)
        {
            payer.Remove(quote.Cost[i].itemId, quote.Cost[i].count);
            job.paid.Add(quote.Cost[i]);
        }

        if (BaseState.Current.StartRepair(job)) return true;

        // 걸리지 않았다(그 사이 다른 수리) — 낸 것을 돌려준다.
        for (int i = 0; i < job.paid.Count; i++)
        {
            ItemStack left = payer.Refund(job.paid[i].itemId, job.paid[i].count);
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, DockPosition);
        }

        return false;
    }

    /// <summary>
    /// 수리를 중단한다 — 건 사람만. 흐른 만큼 채우고 남은 비율의 재료를 그 사람 창고로(차면 시설 앞에 떨어뜨린다).
    /// </summary>
    public bool Cancel(PlayerPilot by, out string reason)
    {
        reason = null;
        RepairJob job = Job;

        if (job == null) { reason = Localization.Get("ui.repair.none", "수리 중이 아닙니다"); return false; }
        if (BaseAuthority.IsMirror) { reason = GuestBlockedText; return false; }
        if (by == null || by.Profile.Id != job.ownerId) { reason = Localization.Get("ui.repair.notOwner", "건 사람만 중단할 수 있습니다"); return false; }

        List<ItemStack> refund = new();
        BaseState.Current.CancelRepair(job.buildingId, refund);

        for (int i = 0; i < refund.Count; i++)
        {
            ItemStack left = StorageRoute.Store(refund[i], by.Profile, markNew: false);
            if (!left.IsEmpty) WorldItemSpawner.Spawn(left, DockPosition);
        }

        return true;
    }

    #region 지휘 모드 (2026-12-14)

    /// <summary>지금 수리를 받을 수 있는가 — 다 지었고 비어 있다.</summary>
    public bool IsFree => _building != null && _building.Record != null && _building.IsOperational && Job == null;

    /// <summary>이 기체의 견적(잠깐 들고 있는 것 — 바로 읽고 버린다).</summary>
    public RepairQuote Quote(Player mecha) => QuoteFor(mecha);

    /// <summary>이 기체를 고치는 데 드는 초.</summary>
    public int SecondsFor(Player mecha) => SecondsOf(QuoteFor(mecha));

    /// <summary>비어 있는 수리 시설 중 가장 가까운 것. 기체 창(PopupMechaInfo)이 누를 때만 찾는다.</summary>
    public static RepairBay NearestFree(Vector2 from)
    {
        RepairBay best = null;
        float bestSqr = float.MaxValue;

        foreach (RepairBay bay in FindObjectsByType<RepairBay>(FindObjectsSortMode.None))
        {
            if (bay == null || !bay.IsFree) continue;

            float sqr = (bay.DockPosition - from).sqrMagnitude;
            if (sqr >= bestSqr) continue;

            bestSqr = sqr;
            best = bay;
        }

        return best;
    }

    #endregion

    private RepairQuote QuoteFor(Player mecha, bool force = false)
    {
        if (force || mecha != _quoteFor || Time.unscaledTime - _quoteTime >= QuoteInterval)
        {
            _quoteFor = mecha;
            _quoteTime = Time.unscaledTime;
            _quote.Build(mecha != null ? mecha.GetCompo<EquipmentController>() : null);
        }

        return _quote;
    }

    private long DurationMsOf(RepairQuote quote)
        => quote.DurationMs(WorldClock.SecondsToMs(_secondsPerPart), WorldClock.SecondsToMs(_minSeconds), _building != null ? _building.Level : 1);

    private int SecondsOf(RepairQuote quote) => (int)((DurationMsOf(quote) + 999) / 1000);

    #endregion

    #region 묶기

    private void Update()
    {
        RepairJob job = Job;

        if (job == null)
        {
            if (!ReferenceEquals(_held, null)) ReleaseHeld();
            return;
        }

        // 묶은 기체가 사라졌거나(씬을 떠남) 다른 기체다 — 놓고 다시 찾는다.
        if (_held == null || CoreInstanceIdOf(_held) != job.coreInstanceId)
        {
            ReleaseHeld();

            if (Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + SearchInterval;
                Player found = FindMecha(job.coreInstanceId);
                if (found != null) Hold(found);
            }
        }
    }

    private void FixedUpdate()
    {
        if (_heldBody == null) return;

        _heldBody.position = Vector2.MoveTowards(_heldBody.position, DockPosition, _pullSpeed * Time.fixedDeltaTime);
    }

    private void HandleRepairStarted(RepairJob job)
    {
        if (!IsMine(job)) return;

        _nextSearch = 0f;
        Player found = FindMecha(job.coreInstanceId);
        if (found != null) Hold(found);
    }

    private void HandleRepairEnded(RepairJob job, bool completed)
    {
        if (!IsMine(job)) return;

        Player mecha = _held != null ? _held : FindMecha(job.coreInstanceId);
        ReleaseHeld();

        if (mecha == null) return;

        MechaPartHealth parts = mecha.GetCompo<MechaPartHealth>();
        if (parts != null) parts.ReloadDurability();
    }

    private bool IsMine(RepairJob job) => job != null && _building != null && _building.Record != null && job.buildingId == _building.Record.id;

    private void Hold(Player mecha)
    {
        _held = mecha;
        _heldBody = mecha.GetComponent<Rigidbody2D>();

        PlayerMoveController move = mecha.GetCompo<PlayerMoveController>();
        if (move != null) move.Hold(this);

        GarrisonZone.ApplyEquipmentRules(mecha);
    }

    private void ReleaseHeld()
    {
        Player mecha = _held;
        _held = null;
        _heldBody = null;

        if (mecha == null) return; // 이미 사라진 기체

        PlayerMoveController move = mecha.GetCompo<PlayerMoveController>();
        if (move != null) move.ReleaseHold(this);

        GarrisonZone.ApplyEquipmentRules(mecha);
    }

    private static Player FindMecha(uint coreInstanceId)
    {
        if (coreInstanceId == 0) return null;

        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsDead && !mecha.IsRemoteView && CoreInstanceIdOf(mecha) == coreInstanceId) return mecha;

        return null;
    }

    #endregion
}
