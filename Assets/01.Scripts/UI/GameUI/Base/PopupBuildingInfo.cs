using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 건설 모드에서 고른 건물의 창 — 이름·레벨·공사 상태(진행률·남은 시간), 다음 레벨 비용, 업그레이드·철거·계획 취소.
/// 모두 계획이라 드론이 와서 한다(<see cref="BaseBuilder"/>). 고른 건물이 없어지거나 건설 모드가 꺼지면 닫힌다. UI 임시(2026-12-01).
/// </summary>
public class PopupBuildingInfo : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textBody;

    [SerializeField] private UnityEngine.UI.Button _buttonUpgrade;
    [SerializeField] private UnityEngine.UI.Button _buttonDemolish;
    [SerializeField] private UnityEngine.UI.Button _buttonCancel;

    [SerializeField] private Color _lackColor = new(1f, 0.45f, 0.4f, 1f);

    private readonly StringBuilder _sb = new();
    private BuildPlacementController _controller;
    private BuildingRecord _record;
    private string _message;

    private void Start()
    {
        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnRecordSelectedEvent += HandleSelected;

        if (_buttonUpgrade != null) _buttonUpgrade.onClick.AddListener(Upgrade);
        if (_buttonDemolish != null) _buttonDemolish.onClick.AddListener(Demolish);
        if (_buttonCancel != null) _buttonCancel.onClick.AddListener(CancelPlan);
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnRecordSelectedEvent -= HandleSelected;
    }

    private void HandleSelected(BuildingRecord record)
    {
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
        if (_controller != null && _controller.SelectedRecord != null) _controller.SelectRecord(null);
    }

    private void Update()
    {
        if (IsShown) Render();
    }

    private static Inventory Storage => PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Storage : null;

    private void Render()
    {
        BaseBuilder builder = BaseBuilder.Current;
        BuildingDataSO data = _record != null && builder != null ? builder.FindData(_record.dataId) : null;
        if (data == null) return;

        if (_textTitle != null) _textTitle.text = $"{data.DisplayName}  Lv{_record.level}";

        _sb.Clear();

        if (_record.IsWorking)
            _sb.Append(JobName(_record.job)).Append("  ").Append((_record.Progress * 100f).ToString("0")).Append("%  · ")
               .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(_record.jobEndMs))).Append(' ').Append(Localization.Get("ui.build.left", "남음"));
        else if (_record.IsWaiting)
            _sb.Append(JobName(_record.job)).Append(" — ").Append(Localization.Get("ui.build.waitDrone", "드론을 기다리는 중"));
        else
            _sb.Append(Localization.Get("ui.build.idle", "공사 없음"));

        BuildingDataSO.Level next = data.GetLevel(_record.level + 1);
        _sb.Append("\n\n");
        if (next != null && _record.IsOperational)
        {
            _sb.Append(Localization.Get("ui.build.nextLevel", "다음 레벨")).Append(" (").Append(PanelBuild.FormatSeconds(next.buildSeconds)).Append("): ");
            PanelBuild.AppendCost(_sb, next.cost, Storage, _lackColor);
        }
        else if (next == null)
        {
            _sb.Append(Localization.Get("ui.base.maxlevel", "최고 레벨입니다"));
        }

        if (!string.IsNullOrEmpty(_message))
            _sb.Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(_lackColor)).Append('>').Append(_message).Append("</color>");

        if (_textBody != null) _textBody.text = _sb.ToString();

        if (_buttonUpgrade != null) _buttonUpgrade.interactable = !_record.HasJob && _record.IsOperational && next != null;
        if (_buttonDemolish != null) _buttonDemolish.interactable = !_record.HasJob && data.Removable;
        if (_buttonCancel != null) _buttonCancel.interactable = _record.HasJob;
    }

    private static string JobName(BuildJobType job) => job switch
    {
        BuildJobType.Build => Localization.Get("ui.build.job.build", "건설"),
        BuildJobType.Upgrade => Localization.Get("ui.build.job.upgrade", "업그레이드"),
        BuildJobType.Demolish => Localization.Get("ui.build.job.demolish", "철거"),
        _ => "",
    };

    private void Upgrade()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null && !builder.PlanUpgrade(_record, Storage, out string reason)) _message = reason;
        else _message = null;
    }

    private void Demolish()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null && !builder.PlanDemolish(_record, out string reason)) _message = reason;
        else _message = null;
    }

    private void CancelPlan()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder != null) builder.CancelPlan(_record, Storage);
        _message = null;
    }
}
