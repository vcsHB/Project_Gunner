using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>자동 채굴기</b>의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다.
///
/// | 하는 일 | |
/// |---|---|
/// | 자리 | 자원 블록 <b>옆</b>(변이 맞닿게)에 짓는다. 남은 블록이 하나도 안 닿으면 계획이 안 걸린다(<see cref="BaseBuilder.CanPlace"/>) |
/// | 캐기 | 닿은 블록을 순서대로, 레벨별 한 개 시간(<see cref="_secondsPerItem"/>)마다 하나. <b>타이머 없이</b> 마지막으로 거둔 시각으로 계산(<see cref="MinerState"/>) |
/// | 받기 [E] | 출고함 → 창고. 기지 것이라 누구나. 벨트도 같은 출고함에서 꺼낸다 |
///
/// 상태는 기지 상태(<see cref="BaseState.Miners"/>)에 있다 — 씬이 없어도(필드·꺼짐) 보는 순간 그만큼 캐져 있다. 이건 창구와 표현이다.
/// 씬에 있는 동안은 <see cref="_settleInterval"/>마다 거둬 블록이 눈앞에서 줄게 한다.
/// 캘 블록은 <b>계획할 때</b> 씬에서 찾아 적는다(<see cref="Prepare"/>) — 블록의 아이템·양은 씬의 생성기가 시드로 정하기 때문.
/// </summary>
[RequireComponent(typeof(Building))]
public class AutoMiner : MonoBehaviour, IInteractable, IBeltSource, IBuildingActivity
{
    [Tooltip("레벨별 한 개 캐는 실제 시간(초). [0] = 레벨 1. 모자라면 마지막 값.")]
    [SerializeField] private List<float> _secondsPerItem = new() { 60f, 40f };

    [Tooltip("씬에 있는 동안 거두는 간격(초). 표현용 — 결과는 간격과 무관하다.")]
    [SerializeField, Min(0.1f)] private float _settleInterval = 1f;

    [Tooltip("캐는 블록에 이어 그리는 선. 비우면 없음.")]
    [SerializeField] private LineRenderer _beam;

    [Tooltip("받기 거리를 재는 곳. 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    private static readonly List<AutoMiner> s_active = new();

    /// <summary>켜진 채굴기(씬). 채굴 파티클(<see cref="MiningParticles"/>)이 돈다.</summary>
    public static IReadOnlyList<AutoMiner> Active => s_active;

    /// <summary>채굴기가 켜졌다 — 표현(채굴 파티클)이 이걸로 생긴다.</summary>
    public static event Action<AutoMiner> OnEnabledEvent;

    private Building _building;
    private float _nextSettle;
    private bool _periodsSynced;

    /// <summary>지금 캐는 블록(빔이 닿는 곳). 안 일하면 null. 표현용.</summary>
    public ResourceNode BeamTarget { get; private set; }

    public Vector2 WorkPosition => _building.WorkPoint.position;

    public Building Building => _building;

    /// <summary>캘 블록이 남았다(작동 그림).</summary>
    public bool IsBusy => State != null && !State.exhausted;

    public MinerState State => _building != null && _building.Record != null ? BaseState.Current.FindMiner(_building.Record.id) : null;
    public OutputBin Output => _building != null && _building.Record != null ? BaseState.Current.FindOutput(_building.Record.id) : null;

    public Vector2 InteractPosition => _interactPoint != null ? (Vector2)_interactPoint.position : (Vector2)transform.position;

    public string InteractLabel
    {
        get
        {
            OutputBin bin = Output;
            return Localization.Format("ui.tower.collect", "받기 ({0})", bin != null ? bin.Count : 0);
        }
    }

    #region 계획 (프리팹에서 부른다)

    /// <summary>레벨별 한 개 시간(밀리초) — 기록에 정수로 적는다.</summary>
    public long[] BuildPeriods()
    {
        long[] periods = new long[_secondsPerItem.Count];
        for (int i = 0; i < periods.Length; i++)
            periods[i] = WorldClock.SecondsToMs(Mathf.Max(0.1f, _secondsPerItem[i]));

        return periods;
    }

    /// <summary>
    /// 그 자리(왼쪽 아래 <paramref name="cell"/>, 한 변 <paramref name="size"/>)에 변이 맞닿은 블록을 찾는다. 발견 순서대로, 중복 없이.
    /// <paramref name="onlyWithOre"/>면 남은 것만. 주둔지 블록 생성기(<see cref="ResourceFieldGenerator.Base"/>)가 없으면 0개.
    /// </summary>
    public static int FindTargets(BuildGrid grid, Vector2Int cell, int size, List<MinerTarget> into, bool onlyWithOre)
    {
        ResourceFieldGenerator field = ResourceFieldGenerator.Base;
        if (grid == null || field == null) return 0;

        int found = 0;
        for (int i = 0; i < size; i++)
        {
            found += TryAdd(cell + new Vector2Int(i, -1));
            found += TryAdd(cell + new Vector2Int(i, size));
            found += TryAdd(cell + new Vector2Int(-1, i));
            found += TryAdd(cell + new Vector2Int(size, i));
        }

        return found;

        int TryAdd(Vector2Int c)
        {
            int owner = grid[c];
            if (!BuildGrid.IsNode(owner)) return 0;

            int index = -owner - 1;
            if (!field.TryGetNode(index, out ResourceNode node) || node == null || node.Ore == null) return 0;
            if (onlyWithOre && node.IsDepleted) return 0;

            if (into != null)
            {
                for (int k = 0; k < into.Count; k++)
                    if (into[k].nodeIndex == index) return 0;

                into.Add(new MinerTarget { nodeIndex = index, itemId = node.Ore.Id });
            }

            return 1;
        }
    }

    /// <summary>계획된(또는 다 지은) 채굴기의 상태를 기지 상태에 적는다 — 닿은 블록과 그 남은 양.</summary>
    public void Prepare(BaseState state, BuildingRecord record, BuildGrid grid, int size)
    {
        List<MinerTarget> targets = new();
        FindTargets(grid, record.cell, size, targets, onlyWithOre: false);

        // 아직 안 캔 블록은 기지 상태에 양이 없다 — 씬의 양을 적어 둔다(씬 밖에서도 줄여야 해서).
        ResourceFieldGenerator field = ResourceFieldGenerator.Base;
        for (int i = 0; i < targets.Count; i++)
            if (!state.Nodes.ContainsKey(targets[i].nodeIndex) && field != null && field.TryGetNode(targets[i].nodeIndex, out ResourceNode node))
                state.Nodes[targets[i].nodeIndex] = node.Remaining;

        state.AddMiner(record, targets, BuildPeriods());
    }

    #endregion

    private void Awake()
    {
        _building = GetComponent<Building>();
        if (_beam != null) _beam.enabled = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_active.Clear();
        OnEnabledEvent = null;
    }

    private void OnEnable()
    {
        InteractableRegistry.Register(this);
        s_active.Add(this);
        OnEnabledEvent?.Invoke(this);
    }

    private void OnDisable()
    {
        InteractableRegistry.Unregister(this);
        s_active.Remove(this);
        BeamTarget = null;
    }

    private void Update()
    {
        MinerState state = State;
        if (state == null)
        {
            BeamTarget = null;
            return;
        }

        // 수치를 바꿨으면 씬에 들어올 때 따라간다(밸런스 조정이 이미 지은 채굴기에도 닿게).
        if (!_periodsSynced)
        {
            state.periodMs = BuildPeriods();
            _periodsSynced = true;
        }

        if (Time.unscaledTime >= _nextSettle)
        {
            _nextSettle = Time.unscaledTime + _settleInterval;
            BaseState.Current.SettleMiner(state.buildingId);
        }

        UpdateBeam(state);
    }

    private void UpdateBeam(MinerState state)
    {
        ResourceNode target = _building.IsOperational && !state.exhausted ? CurrentTarget(state) : null;
        BeamTarget = target;
        if (_beam == null) return;

        _beam.enabled = target != null;
        if (target == null) return;

        // 윗면이 올라간 만큼(V-2a) — 두께 있는 그림의 윗면에 닿게.
        _beam.SetPosition(0, StructureSort.Lifted(_building.WorkPoint.position, StructureSort.LiftOf(_building.gameObject)));
        _beam.SetPosition(1, StructureSort.Lifted(target.transform.position, StructureSort.LiftOf(target.gameObject)));
    }

    private static ResourceNode CurrentTarget(MinerState state)
    {
        ResourceFieldGenerator field = ResourceFieldGenerator.Base;
        if (field == null) return null;

        for (int i = 0; i < state.targets.Count; i++)
            if (field.TryGetNode(state.targets[i].nodeIndex, out ResourceNode node) && node != null && !node.IsDepleted) return node;

        return null;
    }

    // 받을 것이 있을 때만 뜬다.
    public bool CanInteract(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null || mecha.Pilot != PlayerPilot.Local) return false;

        OutputBin bin = Output;
        return bin != null && !bin.IsEmpty;
    }

    public void Interact(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null) return;

        if (mecha.Pilot != PlayerPilot.Local || Output == null) return; // 남의 기체는 그 사람 화면에서
        if (BaseCommands.Run(BaseCommands.Take(_building.Record.id), out string reason)) return;
        if (BaseCommands.IsRemote) Toast.Warn(reason);
        else Debug.Log("[AutoMiner] 창고가 가득 차 일부만 받았다.", this);
    }
}
