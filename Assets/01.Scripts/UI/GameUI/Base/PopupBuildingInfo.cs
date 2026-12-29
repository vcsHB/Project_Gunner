using System.Text;
using TMPro;
using UnityEngine;


/// <summary>
/// 건설 모드에서 고른 건물의 창(UI 임시).
///
/// | 구역 | 내용 |
/// |---|---|
/// | 머리 | 이름 · 레벨 |
/// | 내구도 | 막대 + 현재/최대(정수). 짓는 중이면 "건설 중" |
/// | 진행 | 기능의 진행 막대 — 채굴기(다음 하나까지, 제목에 속도 "1/m"), 제작소(맨 앞 제작), 수리 시설. 없으면 숨김 |
/// | 공사 | 하는 중(진행률·남은 시간) / 드론 기다림 / 없음 |
/// | 시설 | 건물 기능별 상태 — 수리 시설(수리 중인 기체·진행률·남은 시간·건 사람), 제작소(대기열·출고함) |
/// | 다음 레벨 | 시간 + 재료 칸(<see cref="CostStrip"/>) |
/// | 버튼 | 업그레이드 · 철거 · 계획 취소 · 수리 중단(건 사람만) · 열기(제작소·조립기) · 출고함 받기(지휘 모드) |
///
/// 계획은 드론이 와서 한다(<see cref="BaseBuilder"/>). 고른 건물이 없어지거나 건설 모드가 꺼지면 닫힌다.
/// 처음 쓸 때 만들어진다(<see cref="GarrisonUILoader"/>) — 구독은 Awake에서.
/// </summary>
public class PopupBuildingInfo : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textBody;

    [Header("내구도")]
    [SerializeField] private SimpleGauge _healthGauge;

    [Tooltip("\"현재 / 최대\". 짓는 중이면 \"건설 중\".")]
    [SerializeField] private TextMeshProUGUI _textHealth;

    [Header("진행")]
    [Tooltip("기능의 진행 막대. 없으면 숨긴다.")]
    [SerializeField] private SimpleGauge _facilityGauge;
    [SerializeField] private TextMeshProUGUI _textFacilityTitle;
    [SerializeField] private TextMeshProUGUI _textFacilityValue;

    [Header("다음 레벨")]
    [SerializeField] private TextMeshProUGUI _textNext;
    [SerializeField] private CostStrip _nextCost;

    [Header("버튼")]
    [SerializeField] private UnityEngine.UI.Button _buttonUpgrade;
    [SerializeField] private UnityEngine.UI.Button _buttonDemolish;
    [SerializeField] private UnityEngine.UI.Button _buttonCancel;
    [SerializeField] private UnityEngine.UI.Button _buttonStopRepair;

    [Tooltip("건물 기능 열기 — 제작소면 제작 창. 기능 창이 없는 건물이면 숨긴다.")]
    [SerializeField] private UnityEngine.UI.Button _buttonOpen;

    [Tooltip("출고함을 창고로 받는다. 비었으면 숨긴다.")]
    [SerializeField] private UnityEngine.UI.Button _buttonCollect;


    private readonly StringBuilder _sb = new();
    private BuildPlacementController _controller;
    private BuildingRecord _record;
    private string _message;

    protected override void Awake()
    {
        base.Awake();

        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnRecordSelectedEvent += HandleSelected;

        if (_buttonUpgrade != null) _buttonUpgrade.onClick.AddListener(Upgrade);
        if (_buttonDemolish != null) _buttonDemolish.onClick.AddListener(Demolish);
        if (_buttonCancel != null) _buttonCancel.onClick.AddListener(CancelPlan);
        if (_buttonStopRepair != null) _buttonStopRepair.onClick.AddListener(StopRepair);
        if (_buttonOpen != null) _buttonOpen.onClick.AddListener(OpenFacility);
        if (_buttonCollect != null) _buttonCollect.onClick.AddListener(Collect);
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnRecordSelectedEvent -= HandleSelected;
    }

    private void HandleSelected(BuildingRecord record)
    {
        // 센터타워는 센터타워 창(격납고)이 맡는다.
        if (PopupCenterTower.IsTower(record)) record = null;

        _record = record;
        _message = null;

        if (record == null) Hide();
        else
        {
            Show();
            Render();
        }
    }

    protected override void OnHide()
    {
        // 자기 것이 골라져 있을 때만 거둔다 — 같은 자리의 다른 창(센터타워·기체)이 열려 닫힌 것이면 그 고르기를 건드리지 않는다.
        if (_controller != null && _controller.SelectedRecord != null && _controller.SelectedRecord == _record) _controller.SelectRecord(null);
        _record = null;
    }

    private void Update()
    {
        if (IsShown) Render();
    }

    // 비용 = 기지 창고 + 내 개인 창고(StorageRoute.LocalWallet).
    private static CostWallet Storage => StorageRoute.LocalWallet;

    private void Render()
    {
        BaseBuilder builder = BaseBuilder.Current;
        BuildingDataSO data = _record != null && builder != null ? builder.FindData(_record.dataId) : null;
        if (data == null) return;

        if (_textTitle != null) _textTitle.text = $"{data.DisplayName}  Lv{_record.level}";

        RenderHealth();
        RenderFacilityGauge();

        _sb.Clear();
        AppendJob();
        AppendFacility(builder);

        if (!string.IsNullOrEmpty(_message))
            _sb.Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)).Append('>').Append(_message).Append("</color>");

        if (_textBody != null) _textBody.text = _sb.ToString();

        BuildingDataSO.Level next = data.GetLevel(_record.level + 1);
        RenderNext(data, next);

        RepairJob repair = BaseState.Current.FindRepair(_record.id);

        // 고치기는 저절로 걸리는 것이라 다른 공사를 막지 않는다 — 걸면 거둬지고 재료가 돌아온다.
        bool free = !_record.HasJob || _record.job == BuildJobType.Repair;

        if (_buttonUpgrade != null) _buttonUpgrade.interactable = free && _record.IsOperational && next != null && !TechEffects.IsLocked(data, _record.level + 1, out _);
        if (_buttonDemolish != null) _buttonDemolish.interactable = free && data.Removable && repair == null;
        if (_buttonCancel != null) _buttonCancel.gameObject.SetActive(!free); // 계획이 없으면 숨김(다듬기 1)
        if (_buttonStopRepair != null)
        {
            _buttonStopRepair.gameObject.SetActive(repair != null);
            _buttonStopRepair.interactable = repair != null && PlayerPilot.Local != null && PlayerPilot.Local.Profile.Id == repair.ownerId;
        }

        if (_buttonOpen != null)
        {
            bool has = HasFacility(_record);
            _buttonOpen.gameObject.SetActive(has);
            _buttonOpen.interactable = has && _record.IsOperational;
        }

        if (_buttonCollect != null)
        {
            OutputBin output = BaseState.Current.FindOutput(_record.id);
            _buttonCollect.gameObject.SetActive(output != null && !output.IsEmpty);
        }
    }

    // 기능 창이 있는 건물 — 제작소·작업장·조립기. 늘면 여기와 OpenFacility에 더한다.
    private static Building BuildingOf(BuildingRecord record)
    {
        BaseBuilder builder = BaseBuilder.Current;
        return builder != null && record != null ? builder.Find(record) : null;
    }

    private static bool HasFacility(BuildingRecord record)
    {
        Building building = BuildingOf(record);
        return building != null && (building.GetComponent<Fabricator>() != null || building.GetComponent<Workshop>() != null || building.GetComponent<ResearchLab>() != null || building.GetComponent<AssemblyStation>() != null);
    }

    private void RenderHealth()
    {
        bool built = _record.maxHealth > 0;

        if (_healthGauge != null) _healthGauge.UpdateProgress(built ? _record.health : 0, Mathf.Max(1, _record.maxHealth));

        if (_textHealth != null)
        {
            _textHealth.text = built
                ? $"{_record.health} / {_record.maxHealth}"
                : Localization.Get("ui.build.underConstruction", "건설 중");
        }
    }

    private void AppendJob()
    {
        if (_record.IsBroken) AppendBad(Localization.Get("ui.build.broken", "부서짐 — 고칠 때까지 멈춤"));
        if (_record.IsDamaged && !_record.HasJob && BaseBuilder.Current != null && BaseBuilder.Current.IsRepairStalled(_record.id))
            AppendBad(Localization.Get("ui.build.repairStalled", "고칠 재료가 모자랍니다"));

        if (_record.IsDroneFlying)
            _sb.Append(JobName(_record.job)).Append(" — ").Append(Localization.Get("ui.build.droneFlying", "드론 이동 중")).Append(' ')
               .Append(PanelBuild.FormatSeconds(BuildingRecord.JobRemainingSeconds(_record.jobStartMs)));
        else if (_record.IsWorking)
            _sb.Append(JobName(_record.job)).Append("  ").Append((_record.Progress * 100f).ToString("0")).Append("%  · ")
               .Append(PanelBuild.FormatSeconds(BuildingRecord.JobRemainingSeconds(_record.jobEndMs))).Append(' ').Append(Localization.Get("ui.build.left", "남음"));
        else if (_record.IsWaiting)
            _sb.Append(JobName(_record.job)).Append(" — ").Append(Localization.Get("ui.build.waitDrone", "드론을 기다리는 중"));
        else
            _sb.Append(Localization.Get("ui.build.idle", "공사 없음"));
    }

    private void AppendBad(string text)
        => _sb.Append("<color=#").Append(UIPaletteSO.Hex(UIPaletteSO.Current.bad)).Append('>').Append(text).Append("</color>\n");

    // 건물 기능별 상태. 기능이 늘면 여기에 줄을 더한다.
    private void AppendFacility(BaseBuilder builder)
    {
        RepairJob repair = BaseState.Current.FindRepair(_record.id);
        if (repair != null)
        {
            _sb.Append("\n\n").Append(Localization.Get("ui.repair.title", "수리 중")).Append("  ")
               .Append((repair.Progress * 100f).ToString("0")).Append("%  · ")
               .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(repair.endMs))).Append(' ').Append(Localization.Get("ui.build.left", "남음"))
               .Append('\n').Append(Localization.Get("ui.repair.parts", "고치는 파츠")).Append(' ').Append(repair.instanceIds.Count);

            if (PlayerPilot.Local != null && PlayerPilot.Local.Profile.Id != repair.ownerId)
                _sb.Append("  ·  ").Append(Localization.Get("ui.repair.otherOwner", "다른 플레이어의 기체"));
        }
        else if (builder.Find(_record) is Building building && building.GetComponent<RepairBay>() != null && _record.IsOperational)
        {
            _sb.Append("\n\n").Append(Localization.Get("ui.repair.idleCommand", "비어 있음 — 깎인 기체를 눌러 수리"));
        }

        WorkshopState shop = BaseState.Current.FindWorkshop(_record.id);
        if (shop != null && shop.Jobs.Count > 0)
            _sb.Append("\n\n").Append(Localization.Get("ui.workshop.slots", "동시 개량")).Append(' ').Append(shop.Jobs.Count).Append('/').Append(shop.Slots);

        FabricatorState fab = BaseState.Current.FindFabricator(_record.id);
        if (fab != null)
        {
            _sb.Append("\n\n").Append(Localization.Get("ui.fab.queue", "대기열")).Append(' ').Append(fab.Queue.Count)
               .Append(" (").Append(Localization.Get("ui.fab.slots", "동시 제작")).Append(' ').Append(fab.WorkingCount).Append('/').Append(fab.Slots).Append(')');
        }

        MinerState miner = BaseState.Current.FindMiner(_record.id);
        if (miner != null && _record.IsOperational)
        {
            BaseState.Current.SettleMiner(_record.id);
            _sb.Append("\n\n");

            // 남은 양 = 이 채굴기가 닿은 블록들의 남은 개수 합. 블록마다 양이 다르고(시드), 채굴기마다 닿은 블록이 달라 다르게 나온다.
            if (miner.exhausted)
                _sb.Append(Localization.Get("ui.miner.exhausted", "캘 블록이 없습니다 — 멈춤"));
            else
                _sb.Append(string.Format(Localization.Get("ui.miner.left", "닿은 블록 {0}개 · 남은 양 {1}"), LiveTargets(miner), OreLeft(miner)));
        }

        // 벨트 — 칸이면 줄의 상태, 출발·도착 건물이면 이어졌다는 것.
        BeltLine belt = BaseState.Current.FindBeltLineOf(_record.id);
        if (belt != null)
        {
            BuildingRecord from = BaseState.Current.Find(belt.sourceId);
            BuildingRecord to = BaseState.Current.Find(belt.sinkId);
            BuildingDataSO fromData = from != null ? builder.FindData(from.dataId) : null;
            BuildingDataSO toData = to != null ? builder.FindData(to.dataId) : null;

            _sb.Append("\n\n").Append(Localization.Get("ui.belt.line", "벨트")).Append("  ")
               .Append(fromData != null ? fromData.DisplayName : "?").Append(" → ").Append(toData != null ? toData.DisplayName : "?")
               .Append("  ·  ").Append(belt.tileIds.Count).Append(Localization.Get("ui.belt.tiles", "칸"))
               .Append("  ·  ").Append(Localization.Get("ui.belt.cargo", "실린 것")).Append(' ').Append(belt.cargo.Count);
        }
        else if (builder.Find(_record) is Building tileBuilding && tileBuilding.GetComponent<Conveyor>() != null)
        {
            _sb.Append("\n\n").Append(Localization.Get("ui.belt.broken", "이어지지 않음 — 채굴기·제작소 옆에서 센터타워까지"));
        }

        DefenseTurret turret = builder.Find(_record) is Building turretBuilding ? turretBuilding.GetComponentInChildren<DefenseTurret>(true) : null;
        if (turret != null && turret.Ammo != null)
            _sb.Append("\n\n").Append(turret.Ammo.DisplayName).Append(' ').Append(BaseState.Current.Storage.CountOf(turret.Ammo.Id))
               .Append("  ·  ").Append(Localization.Get("ui.turret.kills", "처치")).Append(' ').Append(_record.kills);

        // 출고함은 건물 공통(제작소·센터타워·채굴기).
        OutputBin output = BaseState.Current.FindOutput(_record.id);
        if (output != null && !output.IsEmpty)
            _sb.Append(fab != null || (miner != null && _record.IsOperational) ? "  ·  " : "\n\n").Append(Localization.Get("ui.fab.output", "출고함")).Append(' ').Append(output.Count);

        if (_record.ownerId != 0 && PlayerPilot.Local != null && PlayerPilot.Local.Profile.Id != _record.ownerId)
            _sb.Append('\n').Append(Localization.Get("ui.base.otherOwner", "다른 플레이어의 건물"));
    }

    // 진행 막대 — 기능마다 하나. 해당 없으면 숨긴다.
    private void RenderFacilityGauge()
    {
        if (_facilityGauge == null) return;

        string title = null, value = null;
        float ratio = 0f;
        BaseState state = BaseState.Current;

        MinerState miner = _record.IsOperational ? state.FindMiner(_record.id) : null;
        RepairJob repair = state.FindRepair(_record.id);
        FabricatorState fab = state.FindFabricator(_record.id);

        if (miner != null && !miner.exhausted)
        {
            state.SettleMiner(_record.id);
            long period = miner.PeriodFor(_record.level);
            if (period > 0)
            {
                long now = WorldClock.NowMs;
                ratio = Mathf.Clamp01((float)(now - miner.lastMs) / period);
                title = $"{Localization.Get("ui.miner.rate", "채굴")}  {FormatRate(period)}";
                value = PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(miner.lastMs + period));
            }
        }
        else if (repair != null)
        {
            ratio = repair.Progress;
            title = Localization.Get("ui.repair.title", "수리 중");
            value = PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(repair.endMs));
        }
        else if (fab != null)
        {
            FabricationJob job = null;
            for (int i = 0; i < fab.Queue.Count && job == null; i++)
                if (fab.Queue[i].IsWorking) job = fab.Queue[i];

            if (job != null)
            {
                ratio = job.Progress;
                title = Localization.Get("ui.fab.working", "제작 중");
                value = PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs));
            }
        }

        bool show = title != null;
        _facilityGauge.gameObject.SetActive(show);
        if (!show) return;

        _facilityGauge.UpdateProgress(ratio);
        if (_textFacilityTitle != null) _textFacilityTitle.text = title;
        if (_textFacilityValue != null) _textFacilityValue.text = value;
    }

    /// <summary>
    /// 한 개 시간 → 속도 글. 초당 1개 이상이면 "/s", 분당 1개 이상이면 "/m", 아니면 "/h". 소수는 한 자리까지(CONVENTIONS).
    /// 예: 1초 → "1/s", 40초 → "1.5/m", 60초 → "1/m", 2시간 → "0.5/h".
    /// </summary>
    public static string FormatRate(long periodMs)
    {
        if (periodMs <= 0) return "-";

        double perSecond = 1000.0 / periodMs;
        if (perSecond >= 1.0) return $"{perSecond:0.#}/s";

        double perMinute = perSecond * 60.0;
        if (perMinute >= 1.0) return $"{perMinute:0.#}/m";

        return $"{perMinute * 60.0:0.#}/h";
    }

    private static int LiveTargets(MinerState miner)
    {
        int n = 0;
        for (int i = 0; i < miner.targets.Count; i++)
            if (BaseState.Current.Nodes.TryGetValue(miner.targets[i].nodeIndex, out int left) && left > 0) n++;

        return n;
    }

    private static int OreLeft(MinerState miner)
    {
        int sum = 0;
        for (int i = 0; i < miner.targets.Count; i++)
            if (BaseState.Current.Nodes.TryGetValue(miner.targets[i].nodeIndex, out int n)) sum += n;

        return sum;
    }

    private void RenderNext(BuildingDataSO data, BuildingDataSO.Level next)
    {
        bool show = next != null && _record.IsOperational;
        TechNodeSO tech = null;
        bool locked = next != null && TechEffects.IsLocked(data, _record.level + 1, out tech);

        if (_textNext != null)
        {
            _textNext.text = locked && show
                ? TechEffects.NeedText(tech)
                : next == null
                ? Localization.Get("ui.base.maxlevel", "최고 레벨입니다")
                : show
                    ? $"{Localization.Get("ui.build.nextLevel", "다음 레벨")}  {PanelBuild.FormatSeconds(next.buildSeconds)}  ·  {Localization.Get("ui.build.health", "내구도")} {next.maxHealth}"
                    : "";
        }

        if (_nextCost == null) return;

        if (show) _nextCost.Set(next.cost, Storage);
        else _nextCost.Clear();
    }

    private static string JobName(BuildJobType job) => job switch
    {
        BuildJobType.Build => Localization.Get("ui.build.job.build", "건설"),
        BuildJobType.Upgrade => Localization.Get("ui.build.job.upgrade", "업그레이드"),
        BuildJobType.Demolish => Localization.Get("ui.build.job.demolish", "철거"),
        BuildJobType.Repair => Localization.Get("ui.build.job.repair", "고치기"),
        _ => "",
    };

    private void Upgrade()
    {
        if (!BaseCommands.Run(BaseCommands.On(BaseCommandType.Upgrade, _record), out string reason) && reason != null) Toast.Warn(_message = reason);
        else _message = null;
    }

    private void Demolish()
    {
        if (!BaseCommands.Run(BaseCommands.On(BaseCommandType.Demolish, _record), out string reason) && reason != null) Toast.Warn(_message = reason);
        else _message = null;
    }

    private void CancelPlan()
    {
        // 혼자면 예전처럼 조용히. 함께 하는 중엔 남이 건 계획을 못 거둔 까닭을 알린다.
        if (!BaseCommands.Run(BaseCommands.On(BaseCommandType.CancelPlan, _record), out string reason) && reason != null && NetSession.IsOnline) Toast.Warn(reason);
        _message = null;
    }

    // 기능 창을 연다 — 이 창은 닫는다(둘이 겹치지 않게).
    private void OpenFacility()
    {
        Building building = BuildingOf(_record);
        if (building == null || !_record.IsOperational) return;

        Fabricator fabricator = building.GetComponent<Fabricator>();
        Workshop workshop = building.GetComponent<Workshop>();
        ResearchLab lab = building.GetComponent<ResearchLab>();
        AssemblyStation station = building.GetComponent<AssemblyStation>();
        if (fabricator == null && workshop == null && lab == null && station == null) return;

        if (_controller != null) _controller.SelectRecord(null);
        if (fabricator != null) fabricator.Open();
        else if (workshop != null) workshop.Open();
        else if (lab != null) lab.Open();
        else station.Open();
    }

    private void Collect()
    {
        OutputBin output = BaseState.Current.FindOutput(_record.id);
        if (output == null || output.IsEmpty || PlayerPilot.Local == null) return;

        _message = BaseCommands.Run(BaseCommands.Take(_record.id), out string reason) ? null : reason;
        if (_message != null) Toast.Warn(_message);
    }

    private void StopRepair()
    {
        BaseBuilder builder = BaseBuilder.Current;
        Building building = builder != null ? builder.Find(_record) : null;
        RepairBay bay = building != null ? building.GetComponent<RepairBay>() : null;

        if (bay == null) { _message = Localization.Get("ui.repair.none", "수리 중이 아닙니다"); return; }
        if (BaseAuthority.IsMirror) { Toast.Warn(_message = RepairBay.GuestBlockedText); return; }
        _message = bay.Cancel(PlayerPilot.Local, out string reason) ? null : reason;
    }
}
