using UnityEngine;

/// <summary>
/// <b>센터타워</b>의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다. <b>맵에 하나</b>, 6×6, 철거 불가, 처음부터 서 있다.
/// 주인이 없다(기지 것, <see cref="BuildingRecord.ownerId"/> = 0).
///
/// | 하는 일 | |
/// |---|---|
/// | 창고의 입구 | 벨트로 들어온 것 → 기지 물자는 기지 창고(<see cref="BaseState.Deposit"/>). 장비·파츠(개인 것)는 주인이 없어 <b>센터타워 출고함</b>에 쌓인다 — 누군가 받아 간다 |
/// | 받기 | 건물 창의 "출고함 받기"(지휘 모드) 또는 타고 있으면 E. 받는 사람의 개인 창고로 |
/// | 도착 자리 | 주둔지에 들어온 기체가 여기(<see cref="ArrivalPosition"/>)에 선다(<see cref="MechaSpawner.ArrivalPosition"/>) |
/// | 기본 채굴 | 바닥 보장 — 구리·납·주석을 느리게, 기지 창고에 상한 미만일 때만(<see cref="BaseState.SettleTowerExtract"/>). 수치는 여기 → 들어올 때 상태에 맞춘다 |
/// | 드론 | 레벨 = 건설 드론 수(<see cref="BuildingDataSO.Level.drones"/>) |
///
/// 들어오는 일은 기지 상태가 한다 — 씬이 없어도(필드에 있어도) 쌓인다. 이건 창구와 찾기다.
/// </summary>
[RequireComponent(typeof(Building))]
public class CenterTower : MonoBehaviour, IInteractable, IBuildingActivity
{
    [System.Serializable]
    public class ExtractEntry
    {
        public MaterialDataSO ore;
        [Min(0.1f)] public float seconds = 10f;
        [Min(0)] public int cap = 200;
    }

    [Tooltip("기본 채굴 — 광석마다 한 개 시간(초)·상한(기지 창고에 이만큼 있으면 멈춤).")]
    [SerializeField] private System.Collections.Generic.List<ExtractEntry> _extract = new();

    [SerializeField, Min(0.1f)] private float _settleInterval = 1f;

    private float _nextSettle;

    public System.Collections.Generic.IReadOnlyList<ExtractEntry> Extract => _extract;

    [Tooltip("들어온 기체가 서는 자리. 비우면 건물 가운데 아래.")]
    [SerializeField] private Transform _arrivalPoint;

    [Tooltip("받기 거리를 재는 곳. 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    /// <summary>이 씬의 센터타워. 없으면 null.</summary>
    public static CenterTower Current { get; private set; }

    private Building _building;

    public Building Building => _building;

    /// <summary>타워의 출고함(개인 것·창고가 차서 남은 것). 없으면 null.</summary>
    public OutputBin Output => _building != null && _building.Record != null ? BaseState.Current.FindOutput(_building.Record.id) : null;

    public Vector2 ArrivalPosition => _arrivalPoint != null ? (Vector2)_arrivalPoint.position : (Vector2)transform.position + Vector2.down * 4f;

    public Vector2 InteractPosition => _interactPoint != null ? (Vector2)_interactPoint.position : (Vector2)transform.position;

    public string InteractLabel
    {
        get
        {
            OutputBin bin = Output;
            return Localization.Format("ui.tower.collect", "받기 ({0})", bin != null ? bin.Count : 0);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    /// <summary>늘 돈다(작동 그림) — 부서짐은 보는 쪽이 거른다.</summary>
    public bool IsBusy => true;

    private void Awake() => _building = GetComponent<Building>();

    private void Start()
    {
        BaseState state = BaseState.Current;
        for (int i = 0; i < _extract.Count; i++)
            if (_extract[i].ore != null) state.ConfigureTowerExtract(_extract[i].ore.Id, WorldClock.SecondsToMs(_extract[i].seconds), _extract[i].cap);

        state.SettleTowerExtract();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextSettle) return;
        _nextSettle = Time.unscaledTime + _settleInterval;
        BaseState.Current.SettleTowerExtract();
    }

    private void OnEnable()
    {
        if (Current != null && Current != this)
            Debug.LogWarning("[CenterTower] 센터타워가 둘입니다. 나중 것을 씁니다.", this);

        Current = this;
        InteractableRegistry.Register(this);
    }

    private void OnDisable()
    {
        if (Current == this) Current = null;
        InteractableRegistry.Unregister(this);
    }

    // 받을 것이 있을 때만 뜬다 — 평소에는 지나가도 안내가 안 뜬다.
    public bool CanInteract(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null || mecha.Pilot != PlayerPilot.Local) return false;

        if (_building == null || !_building.IsOperational) return false; // 부서지면 출고함도 멈춘다

        OutputBin bin = Output;
        return bin != null && !bin.IsEmpty;
    }

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;

        PlayerPilot pilot = ((Player)who).Pilot;
        if (pilot != PlayerPilot.Local) return; // 남의 기체는 그 사람 화면에서
        if (BaseCommands.Run(BaseCommands.Take(_building.Record.id), out string reason)) return;
        if (BaseCommands.IsRemote) Toast.Warn(reason);
        else Debug.Log("[CenterTower] 창고가 가득 차 일부만 받았다.", this);
    }
}
