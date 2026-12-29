using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// <b>센터타워 창 — 격납고</b>. 지휘 모드에서 타워를 누르면 건물 창 대신 뜬다.
///
/// | 구역 | 내용 |
/// |---|---|
/// | 왼쪽 목록 | 격납고 기체(세워 둔 것 전부) — 코어 이름 · 코어 체력 · 상태(대기 / 수리 중 남은 시간 / 손상). <see cref="UIListRow"/> |
/// | 목록 아래 | "보급 기체 받기" — 출격할 기체가 하나도 없을 때만(<see cref="SupplyMecha"/>). 도착 지점 근처에 선다 |
/// | 오른쪽 상세 | 고른 기체 — <see cref="MechaDetailView"/>(맵에서 기체를 눌렀을 때와 같은 부품: 출격·탑승·수리) |
/// | 목적지 | "목적지: 지역 이름"(<see cref="BaseState.SelectedRegion"/>) + 행성 지도 버튼(<see cref="PanelPlanetMap"/>). 확보 지역이면 "출발" — 주둔지로(탈출과 같음, C-3 전 임시) |
/// | 타워 줄 | 레벨 · 건설 드론 수 · 기본 채굴(광석 n/상한) |
/// | 업그레이드 | 다음 레벨 시간·드론 + 비용 칸 + 버튼(센터타워 레벨 = 드론 수) |
/// | 아래 | 센터타워 출고함 받기 |
/// | 머리줄 | "작업 현황" — <see cref="PanelBaseTasks"/> |
///
/// 목록에서 고르면 카메라가 그 기체로 간다. 정보 창 자리(<see cref="UIWindowSlot.Info"/>)라 건물·기체 창과 함께 뜨지 않는다.
/// 처음 타워를 누를 때 만들어진다(<see cref="GarrisonUILoader"/>) — 구독은 Awake에서.
/// </summary>
public class PopupCenterTower : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;

    [SerializeField] private UIListRow _rowTemplate;
    [SerializeField] private RectTransform _rowRoot;
    [SerializeField] private TextMeshProUGUI _textEmpty;

    [Tooltip("보급 기체 받기(SupplyMecha). 출격할 기체가 없을 때만 보인다.")]
    [SerializeField] private UnityEngine.UI.Button _buttonSupply;

    [SerializeField] private MechaDetailView _detail;
    [SerializeField] private TextMeshProUGUI _textDestination;
    [Tooltip("행성 지도(PanelPlanetMap) 열기 — 출격 목적지 고르기.")]
    [SerializeField] private UnityEngine.UI.Button _buttonPlanet;

    [UnityEngine.Serialization.FormerlySerializedAs("_textCore")]
    [SerializeField] private TextMeshProUGUI _textTower;
    [SerializeField] private TextMeshProUGUI _textNext;
    [SerializeField] private CostStrip _nextCost;
    [SerializeField] private UnityEngine.UI.Button _buttonUpgrade;

    [SerializeField] private TextMeshProUGUI _textOutput;
    [SerializeField] private UnityEngine.UI.Button _buttonCollect;

    [Tooltip("작업 현황 창(PanelBaseTasks) 열기. 머리줄 닫기 버튼 왼쪽.")]
    [SerializeField] private UnityEngine.UI.Button _buttonTasks;

    private const float ListInterval = 0.5f;

    private readonly List<UIListRow> _rows = new();
    private readonly List<Player> _mechas = new();
    private BuildPlacementController _controller;
    private CameraFollowEffector _camera;
    private BuildingRecord _record;
    private float _nextList;
    private TextMeshProUGUI _planetLabel;
    private string _planetText;

    protected override void Awake()
    {
        base.Awake();

        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnRecordSelectedEvent += HandleRecordSelected;

        if (_buttonCollect != null) _buttonCollect.onClick.AddListener(Collect);
        if (_buttonUpgrade != null) _buttonUpgrade.onClick.AddListener(Upgrade);
        if (_buttonTasks != null) _buttonTasks.onClick.AddListener(OpenTasks);
        if (_buttonPlanet != null)
        {
            _buttonPlanet.onClick.AddListener(OpenPlanet);
            _planetLabel = _buttonPlanet.GetComponentInChildren<TextMeshProUGUI>(true);
            if (_planetLabel != null) _planetText = _planetLabel.text;
        }
        if (_buttonSupply != null) _buttonSupply.onClick.AddListener(ReceiveSupply);
    }

    private void ReceiveSupply()
    {
        // 목록을 그린 뒤 조건이 바뀌었을 수 있다 — Grant가 다시 본다.
        Player mecha = SupplyMecha.Grant(MechaSpawner.Current != null ? MechaSpawner.Current.ArrivalPosition : Vector2.zero);
        if (mecha == null) Toast.Warn(Localization.Get("ui.supply.unavailable", "지금은 보급 기체를 받을 수 없습니다"));
        RenderList();
        if (mecha != null) Pick(mecha, moveCamera: true);
    }

    private static void OpenPlanet()
    {
        // 확보 지역 — 같은 자리가 "출발"(주둔지로, 탄 기체와 적재물을 들고). 탈출과 같은 결과 창
        if (SceneFlow.IsInCapturedRegion)
        {
            if (RaidDirector.IsUnderAttack) Toast.Warn(Localization.Get("ui.sortie.raid", "습격 중에는 출격할 수 없습니다"));
            else if (!SceneFlow.IsLoading) SceneFlow.ReturnToGarrison(withMecha: true);
            return;
        }

        PanelPlanetMap panel = GarrisonUILoader.Current != null ? GarrisonUILoader.Current.Get<PanelPlanetMap>() : null;
        if (panel != null) panel.Show();
    }

    private static void OpenTasks()
    {
        PanelBaseTasks panel = GarrisonUILoader.Current != null ? GarrisonUILoader.Current.Get<PanelBaseTasks>() : null;
        if (panel != null) panel.Show();
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnRecordSelectedEvent -= HandleRecordSelected;
    }

    public static bool IsTower(BuildingRecord record)
    {
        CenterTower core = CenterTower.Current;
        return record != null && core != null && core.Building != null && core.Building.Record == record;
    }

    /// <summary>창이 처음 만들어질 때 이미 지나간 고르기를 넘겨받는다(<see cref="GarrisonUILoader"/>).</summary>
    public void HandleRecordSelected(BuildingRecord record)
    {
        if (!IsTower(record))
        {
            _record = null;
            Hide();
            return;
        }

        _record = record;
        Show();

        RenderList();
        if (_detail != null && !MechaDetailView.IsShowable(_detail.Mecha)) Pick(_mechas.Count > 0 ? _mechas[0] : null, moveCamera: false);
        RenderOutput();
        RenderTower();
        RenderDestination();
    }

    protected override void OnHide()
    {
        // 자기 것(타워)이 골라져 있을 때만 거둔다 — 다른 정보 창이 열려 닫힌 것이면 그 고르기를 건드리지 않는다.
        if (_controller != null && _controller.SelectedRecord != null && IsTower(_controller.SelectedRecord)) _controller.SelectRecord(null);
        _record = null;
    }

    private void Update()
    {
        if (!IsShown) return;

        if (_record == null || CenterTower.Current == null)
        {
            Hide();
            return;
        }

        if (_detail != null)
        {
            if (_detail.Mecha != null && !MechaDetailView.IsShowable(_detail.Mecha)) _detail.Bind(null);
            _detail.Tick();
        }

        if (Time.unscaledTime >= _nextList)
        {
            RenderList();
            RenderOutput();
            RenderTower();
            RenderDestination();
        }
    }

    private void RenderDestination()
    {
        bool captured = SceneFlow.IsInCapturedRegion;
        if (_planetLabel != null) _planetLabel.text = captured ? Localization.Get("ui.hangar.depart", "출발") : _planetText;
        if (_textDestination == null) return;

        if (captured)
        {
            _textDestination.text = Localization.Get("ui.hangar.departGarrison", "주둔지로 출발 — 탄 기체와 적재물을 들고");
            return;
        }

        RegionDataSO region = BaseState.Current.SelectedRegion;
        _textDestination.text = Localization.Format("ui.hangar.destination", "목적지: {0}", region != null ? region.DisplayName : Localization.Get("ui.hangar.destinationNone", "없음"));
    }

    private void RenderTower()
    {
        BuildingDataSO data = CenterTower.Current.Building.Data;
        BaseState state = BaseState.Current;

        if (_frame != null) _frame.Title = $"{data.DisplayName}  Lv{_record.level}";

        if (_textTower != null)
        {
            System.Text.StringBuilder sb = new();
            sb.Append(Localization.Get("ui.tower.drones", "건설 드론")).Append(' ').Append(state.WorkingCount).Append(" / ").Append(state.DroneCount);

            IReadOnlyList<CenterTower.ExtractEntry> extract = CenterTower.Current.Extract;
            if (extract.Count > 0) sb.Append("   ·   ").Append(Localization.Get("ui.tower.extract", "기본 채굴"));
            for (int i = 0; i < extract.Count; i++)
            {
                if (extract[i].ore == null) continue;
                sb.Append("  ").Append(extract[i].ore.DisplayName).Append(' ')
                  .Append(Mathf.Min(state.Storage.CountOf(extract[i].ore.Id), extract[i].cap)).Append('/').Append(extract[i].cap);
            }

            _textTower.text = sb.ToString();
        }

        BuildingDataSO.Level next = data.GetLevel(_record.level + 1);
        bool show = next != null && !_record.HasJob;
        TechNodeSO tech = null;
        bool locked = show && TechEffects.IsLocked(data, _record.level + 1, out tech);

        if (_textNext != null)
        {
            _textNext.text = locked ? TechEffects.NeedText(tech) : _record.HasJob
                ? $"{Localization.Get("ui.build.job.upgrade", "업그레이드")} {PanelBuild.FormatSeconds(_record.IsWorking ? BuildingRecord.JobRemainingSeconds(_record.jobEndMs) : _record.jobMs * 0.001)}"
                : next == null
                    ? Localization.Get("ui.base.maxlevel", "최고 레벨입니다")
                    : $"{Localization.Get("ui.build.nextLevel", "다음 레벨")}  {PanelBuild.FormatSeconds(next.buildSeconds)}  ·  {Localization.Get("ui.tower.drones", "건설 드론")} {next.drones}";
        }

        if (_nextCost != null)
        {
            if (show) _nextCost.Set(next.cost, StorageRoute.LocalWallet);
            else _nextCost.Clear();
        }

        if (_buttonUpgrade != null) _buttonUpgrade.interactable = show && !locked;
    }

    private void Upgrade()
    {
        if (!BaseCommands.Run(BaseCommands.On(BaseCommandType.Upgrade, _record), out string reason) && reason != null) Toast.Warn(reason);
        RenderTower();
    }

    private void RenderList()
    {
        _nextList = Time.unscaledTime + ListInterval;

        _mechas.Clear();
        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.InstanceID))
            if (MechaDetailView.IsShowable(mecha)) _mechas.Add(mecha);

        UIListRow.EnsureRows(_rows, _rowTemplate, _rowRoot, _mechas.Count, HandleRowClicked);

        Player picked = _detail != null ? _detail.Mecha : null;
        for (int i = 0; i < _mechas.Count; i++)
        {
            Player mecha = _mechas[i];
            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            EquipableItemDataSO core = equipment != null ? equipment.Get(EquipSlotType.Core) : null;
            Health health = mecha.GetCompo<Health>();

            string sub = health != null
                ? $"{Localization.Get("ui.mecha.core", "코어")} {Mathf.CeilToInt(health.CurrentHealth)} / {Mathf.CeilToInt(health.MaxHealth)}"
                : string.Empty;

            _rows[i].Payload = mecha;
            _rows[i].Set(core != null ? core.IconSprite : null, core != null ? core.DisplayName : Localization.Get("ui.hangar.noCore", "빈 기체 (코어 없음)"), sub, MechaDetailView.ShortState(mecha), mecha == picked);
        }

        bool supply = SupplyMecha.IsAvailable();
        if (_buttonSupply != null) _buttonSupply.gameObject.SetActive(supply);

        // 보급 버튼이 떠 있으면 그걸 가리키는 문구 — "조립기에서 세운다"만 쓰면 바로 아래 버튼과 말이 어긋난다.
        if (_textEmpty != null)
        {
            _textEmpty.gameObject.SetActive(_mechas.Count == 0);
            _textEmpty.text = supply
                ? Localization.Get("ui.hangar.emptySupply", "격납고가 비었습니다 — 아래에서 보급 기체를 받거나 조립기에서 세웁니다")
                : Localization.Get("ui.hangar.empty", "격납고가 비었습니다 — 조립기에서 기체를 세웁니다");
        }
    }

    private void HandleRowClicked(UIListRow row) => Pick(row.Payload as Player, moveCamera: true);

    private void Pick(Player mecha, bool moveCamera)
    {
        if (_detail != null) _detail.Bind(mecha);
        RenderList();

        if (!moveCamera || mecha == null) return;
        if (_camera == null) _camera = FindAnyObjectByType<CameraFollowEffector>();
        if (_camera != null) _camera.CenterBuildView(mecha.transform.position);
    }

    private void RenderOutput()
    {
        CenterTower core = CenterTower.Current;
        OutputBin bin = core != null ? core.Output : null;
        int count = bin != null ? bin.Count : 0;

        if (_textOutput != null)
            _textOutput.text = count > 0
                ? Localization.Format("ui.hangar.output", "센터타워 출고함 {0}칸", count)
                : Localization.Get("ui.hangar.outputEmpty", "센터타워 출고함 비었음");

        if (_buttonCollect != null) _buttonCollect.interactable = count > 0;
    }

    private void Collect()
    {
        CenterTower core = CenterTower.Current;
        PlayerPilot pilot = PlayerPilot.Local;
        if (core == null || core.Output == null || pilot == null) return;

        if (!BaseCommands.Run(BaseCommands.Take(core.Building.Record.id), out string reason) && reason != null) Toast.Warn(reason);
        RenderOutput();
    }
}
