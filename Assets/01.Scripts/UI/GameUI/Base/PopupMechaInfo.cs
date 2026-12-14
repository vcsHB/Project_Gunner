using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 지휘 모드에서 고른 기체의 창(2026-12-14, UI 임시). 세워 둔 기체를 누르면 뜬다(<see cref="BuildPlacementController.OnMechaSelectedEvent"/>).
///
/// | 구역 | 내용 |
/// |---|---|
/// | 머리 | 코어 이름 |
/// | 본문 | 코어 체력 · 파츠 내구도 · 수리 상태 |
/// | 수리 비용 | 깎였으면 재료 칸(<see cref="CostStrip"/>, 기지 창고 기준) |
/// | 버튼 | 출격(타고 필드로) · 탑승(시험 운전, B로 내린다) · 수리(가장 가까운 빈 수리 시설) |
///
/// 수리 중인 기체는 출격할 수 없다. 기체가 사라지거나 지휘 모드가 꺼지면 닫힌다.
/// 처음 쓸 때 만들어진다(<see cref="GarrisonUILoader"/>) — 구독은 Awake에서.
/// </summary>
public class PopupMechaInfo : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textBody;
    [SerializeField] private CostStrip _repairCost;

    [Header("버튼")]
    [SerializeField] private UnityEngine.UI.Button _buttonSortie;
    [SerializeField] private UnityEngine.UI.Button _buttonBoard;
    [SerializeField] private UnityEngine.UI.Button _buttonRepair;

    [SerializeField] private Color _lackColor = new(1f, 0.45f, 0.4f, 1f);

    private const float RenderInterval = 0.2f;

    private readonly StringBuilder _sb = new();
    private BuildPlacementController _controller;
    private Player _mecha;
    private string _message;
    private float _nextRender;

    protected override void Awake()
    {
        base.Awake();

        _controller = BuildPlacementController.Current;
        if (_controller != null) _controller.OnMechaSelectedEvent += HandleSelected;

        if (_buttonSortie != null) _buttonSortie.onClick.AddListener(Sortie);
        if (_buttonBoard != null) _buttonBoard.onClick.AddListener(Board);
        if (_buttonRepair != null) _buttonRepair.onClick.AddListener(Repair);
    }

    private void OnDestroy()
    {
        if (_controller != null) _controller.OnMechaSelectedEvent -= HandleSelected;
    }

    /// <summary>창이 처음 만들어질 때 이미 지나간 고르기를 넘겨받는다(<see cref="GarrisonUILoader"/>).</summary>
    public void HandleSelected(Player mecha)
    {
        _mecha = mecha;
        _message = null;

        if (mecha == null) Hide();
        else
        {
            Show();
            Render();
        }
    }

    protected override void OnHide()
    {
        if (_controller != null && _controller.SelectedMecha != null) _controller.SelectMecha(null);
    }

    private void Update()
    {
        if (!IsShown) return;

        if (_mecha == null || _mecha.IsDead || _mecha.IsPiloted)
        {
            Hide();
            return;
        }

        if (Time.unscaledTime < _nextRender) return;
        Render();
    }

    private void Render()
    {
        if (_mecha == null) return;
        _nextRender = Time.unscaledTime + RenderInterval;

        EquipmentController equipment = _mecha.GetCompo<EquipmentController>();
        EquipableItemDataSO core = equipment != null ? equipment.Get(EquipSlotType.Core) : null;

        if (_textTitle != null) _textTitle.text = core != null ? core.DisplayName : _mecha.name;

        bool underRepair = RepairBay.IsUnderRepair(_mecha);
        RepairBay bay = underRepair ? null : RepairBay.NearestFree(_mecha.transform.position);
        RepairQuote quote = bay != null ? bay.Quote(_mecha) : null;

        _sb.Clear();
        AppendHealth(equipment);
        AppendRepair(underRepair, bay, quote);

        if (!string.IsNullOrEmpty(_message))
            _sb.Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(_lackColor)).Append('>').Append(_message).Append("</color>");

        if (_textBody != null) _textBody.text = _sb.ToString();

        if (_repairCost != null)
        {
            bool showCost = quote != null && quote.IsNeeded;
            _repairCost.gameObject.SetActive(showCost);
            if (showCost) _repairCost.Set(quote.Cost, StorageRoute.Payer);
        }

        if (_buttonSortie != null) _buttonSortie.interactable = !underRepair && !SceneFlow.IsLoading;
        if (_buttonBoard != null) _buttonBoard.interactable = !SceneFlow.IsLoading;
        if (_buttonRepair != null) _buttonRepair.interactable = quote != null && quote.IsNeeded && quote.CanPay(StorageRoute.Payer);
    }

    private void AppendHealth(EquipmentController equipment)
    {
        Health health = _mecha.GetCompo<Health>();
        if (health != null)
            _sb.Append(Localization.Get("ui.mecha.core", "코어")).Append(' ')
               .Append(Mathf.CeilToInt(health.CurrentHealth)).Append(" / ").Append(Mathf.CeilToInt(health.MaxHealth));

        MechaPartHealth parts = _mecha.GetCompo<MechaPartHealth>();
        if (parts == null || equipment == null) return;

        for (int i = 0; i < parts.Slots.Count; i++)
        {
            EquipSlotType slot = parts.Slots[i];
            EquipableItemDataSO data = equipment.Get(slot);
            if (data == null) continue;

            float max = parts.GetMax(slot);
            int percent = max > 0f ? Mathf.CeilToInt(parts.GetCurrent(slot) / max * 100f) : 0;
            _sb.Append('\n').Append(data.DisplayName).Append("  ").Append(percent).Append('%');
        }
    }

    private void AppendRepair(bool underRepair, RepairBay bay, RepairQuote quote)
    {
        _sb.Append("\n\n");

        if (underRepair)
        {
            RepairJob job = BaseState.Current.FindRepairOf(RepairBay.CoreInstanceIdOf(_mecha));
            _sb.Append(Localization.Get("ui.repair.title", "수리 중"));
            if (job != null)
                _sb.Append("  ").Append((job.Progress * 100f).ToString("0")).Append("%  · ")
                   .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs))).Append(' ').Append(Localization.Get("ui.build.left", "남음"));
            return;
        }

        if (bay == null)
        {
            _sb.Append(Localization.Get("ui.mecha.noBay", "빈 수리 시설이 없습니다"));
            return;
        }

        if (quote == null || !quote.IsNeeded)
        {
            _sb.Append(Localization.Get("ui.mecha.intact", "고칠 곳 없음"));
            return;
        }

        _sb.Append(Localization.Format("ui.repair.start", "수리 ({0}초)", bay.SecondsFor(_mecha)));
    }

    private void Sortie()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (_mecha == null || pilot == null || SceneFlow.IsLoading) return;

        if (RepairBay.IsUnderRepair(_mecha))
        {
            Toast.Warn(_message = Localization.Get("ui.mecha.repairing", "수리 중인 기체는 출격할 수 없습니다"));
            return;
        }

        if (!pilot.Board(_mecha)) return;
        SceneFlow.Sortie();
    }

    private void Board()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (_mecha == null || pilot == null) return;

        pilot.Board(_mecha); // 탑승하면 지휘 모드가 꺼지며 이 창도 닫힌다
    }

    private void Repair()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (_mecha == null || pilot == null) return;

        RepairBay bay = RepairBay.NearestFree(_mecha.transform.position);
        if (bay == null)
        {
            Toast.Warn(_message = Localization.Get("ui.mecha.noBay", "빈 수리 시설이 없습니다"));
            return;
        }

        if (!bay.TryStart(_mecha, StorageRoute.Payer, pilot.Profile.Id))
            Toast.Warn(_message = Localization.Get("ui.repair.cost", "재료가 모자랍니다"));
        else
            _message = null;

        Render();
    }
}
