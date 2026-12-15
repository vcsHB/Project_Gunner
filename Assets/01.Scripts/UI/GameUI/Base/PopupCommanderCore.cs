using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// <b>커맨더 코어 창 — 격납고</b>(2026-12-16). 지휘 모드에서 코어를 누르면 건물 창 대신 뜬다.
///
/// | 구역 | 내용 |
/// |---|---|
/// | 왼쪽 목록 | 격납고 기체(세워 둔 것 전부) — 코어 이름 · 코어 체력 · 상태(대기 / 수리 중 남은 시간 / 손상). <see cref="UIListRow"/> |
/// | 오른쪽 상세 | 고른 기체 — <see cref="MechaDetailView"/>(맵에서 기체를 눌렀을 때와 같은 부품: 출격·탑승·수리) |
/// | 목적지 | "목적지: 기본 구역" 한 줄 — 자리만(PLAN 단계 6) |
/// | 아래 | 코어 출고함 받기 |
///
/// 목록에서 고르면 카메라가 그 기체로 간다. 정보 창 자리(<see cref="UIWindowSlot.Info"/>)라 건물·기체 창과 함께 뜨지 않는다.
/// 처음 코어를 누를 때 만들어진다(<see cref="GarrisonUILoader"/>) — 구독은 Awake에서.
/// </summary>
public class PopupCommanderCore : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;

    [SerializeField] private UIListRow _rowTemplate;
    [SerializeField] private RectTransform _rowRoot;
    [SerializeField] private TextMeshProUGUI _textEmpty;

    [SerializeField] private MechaDetailView _detail;
    [SerializeField] private TextMeshProUGUI _textDestination;

    [SerializeField] private TextMeshProUGUI _textOutput;
    [SerializeField] private UnityEngine.UI.Button _buttonCollect;

    private const float ListInterval = 0.5f;

    private readonly List<UIListRow> _rows = new();
    private readonly List<Player> _mechas = new();
    private BuildPlacementController _controller;
    private CameraFollowEffector _camera;
    private BuildingRecord _record;
    private float _nextList;

    protected override void Awake()
    {
        base.Awake();

        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnRecordSelectedEvent += HandleRecordSelected;

        if (_buttonCollect != null) _buttonCollect.onClick.AddListener(Collect);
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnRecordSelectedEvent -= HandleRecordSelected;
    }

    public static bool IsCore(BuildingRecord record)
    {
        CommanderCore core = CommanderCore.Current;
        return record != null && core != null && core.Building != null && core.Building.Record == record;
    }

    /// <summary>창이 처음 만들어질 때 이미 지나간 고르기를 넘겨받는다(<see cref="GarrisonUILoader"/>).</summary>
    public void HandleRecordSelected(BuildingRecord record)
    {
        if (!IsCore(record))
        {
            _record = null;
            Hide();
            return;
        }

        _record = record;
        Show();

        if (_frame != null) _frame.Title = CommanderCore.Current.Building.Data.DisplayName;
        if (_textDestination != null)
            _textDestination.text = Localization.Get("ui.hangar.destination", "목적지: 기본 구역");

        RenderList();
        if (_detail != null && !MechaDetailView.IsShowable(_detail.Mecha)) Pick(_mechas.Count > 0 ? _mechas[0] : null, moveCamera: false);
        RenderOutput();
    }

    protected override void OnHide()
    {
        // 자기 것(코어)이 골라져 있을 때만 거둔다 — 다른 정보 창이 열려 닫힌 것이면 그 고르기를 건드리지 않는다.
        if (_controller != null && _controller.SelectedRecord != null && IsCore(_controller.SelectedRecord)) _controller.SelectRecord(null);
        _record = null;
    }

    private void Update()
    {
        if (!IsShown) return;

        if (_record == null || CommanderCore.Current == null)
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
        }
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
            _rows[i].Set(core != null ? core.IconSprite : null, core != null ? core.DisplayName : mecha.name, sub, MechaDetailView.ShortState(mecha), mecha == picked);
        }

        if (_textEmpty != null)
        {
            _textEmpty.gameObject.SetActive(_mechas.Count == 0);
            _textEmpty.text = Localization.Get("ui.hangar.empty", "격납고가 비었습니다 — 조립기에서 기체를 세웁니다");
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
        CommanderCore core = CommanderCore.Current;
        OutputBin bin = core != null ? core.Output : null;
        int count = bin != null ? bin.Count : 0;

        if (_textOutput != null)
            _textOutput.text = count > 0
                ? Localization.Format("ui.hangar.output", "코어 출고함 {0}칸", count)
                : Localization.Get("ui.hangar.outputEmpty", "코어 출고함 비었음");

        if (_buttonCollect != null) _buttonCollect.interactable = count > 0;
    }

    private void Collect()
    {
        CommanderCore core = CommanderCore.Current;
        PlayerPilot pilot = PlayerPilot.Local;
        if (core == null || core.Output == null || pilot == null) return;

        if (!core.Output.TakeInto(pilot.Profile)) Toast.Warn(Localization.Get("ui.storage.full", "창고가 가득 찼습니다"));
        RenderOutput();
    }
}
