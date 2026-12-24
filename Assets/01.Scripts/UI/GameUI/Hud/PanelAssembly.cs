using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 조립기 화면. <see cref="AssemblyStation"/>이 모은 고를 것을 줄로 늘어놓고, 누르면 실행한다 — 새 기체가 선다(타지 않는다).
/// 줄 = 이름 한 줄 + 제작이면 재료 칸(<see cref="CostStrip"/>).
///
/// 지휘 모드에서는 조립기를 눌러 열고 ESC로 닫는다. 타고 있으면(시험 운전) E로 열고, 조립기에서 멀어지면 닫힌다.
/// 타고 있을 때 떠 있는 동안 카메라는 조립기를 본다(<see cref="CameraFollowEffector.Focus"/>). 지휘 시점은 그대로 둔다.
/// </summary>
public class PanelAssembly : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textHint;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _rowRoot;

    [SerializeField] private Color _disabledTextColor = new(0.5f, 0.5f, 0.5f, 1f);

    [Tooltip("이만큼 멀어지면 닫는다(기체가 있을 때).")]
    [SerializeField, Min(1f)] private float _closeDistance = 4f;

    private readonly List<AssemblyStation.Option> _options = new();
    private readonly List<UnityEngine.UI.Button> _rows = new();
    private readonly StringBuilder _sb = new();

    private AssemblyStation _station;
    private Color _textColor = Color.white;

    protected override void Awake()
    {
        base.Awake();

        PlayerPilot.OnLocalMechaChangedEvent += HandleMechaChanged;

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }

    }

    private void OnDestroy()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= HandleMechaChanged;
    }

    // 탔다 — 할 일이 끝났다.
    private void HandleMechaChanged(Player mecha)
    {
        if (mecha != null && IsShown) Hide();
    }

    /// <summary>
    /// 이 조립기로 연다. 여는 쪽은 <see cref="GarrisonUILoader"/>(조립기의 E·기체 없음 → 처음이면 창을 만든다).
    /// </summary>
    public void Open(AssemblyStation station)
    {
        _station = station;

        if (IsShown) Render();
        // 다른 창(결과 화면)이 떠 있으면 그게 닫힌 뒤에 뜬다(Update) — 둘이 겹치면 ESC가 엉킨다.
        else if (!UIPanelBase.HasCancelable) Show();
    }

    public override bool ReleaseWhenHidden => true;

    /// <summary>이번 실행에서 열린 횟수 — 안내 조건 <see cref="TutorialCondAssemblerOpened"/>가 단계 시작 때 값과 비교. 로컬 화면 값(저장 안 함, 리셋 불필요).</summary>
    public static int OpenCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => OpenCount = 0;

    protected override void OnShow()
    {
        OpenCount++;

        CameraFollowEffector camera = FindAnyObjectByType<CameraFollowEffector>();
        if (camera != null && _station != null && PlayerPilot.LocalMecha != null) camera.Focus(_station.CameraFocus);

        Render();
    }

    protected override void OnHide()
    {
        // 기체가 있으면 카메라를 기체로 되돌린다. 없으면 조립기를 계속 본다.
        Player mecha = PlayerPilot.LocalMecha;
        CameraFollowEffector camera = FindAnyObjectByType<CameraFollowEffector>();
        if (camera != null && mecha != null) camera.Bind(mecha);
    }

    private void Update()
    {
        Player mecha = PlayerPilot.LocalMecha;

        if (!IsShown) return;

        if (mecha != null && _station != null
            && ((Vector2)mecha.transform.position - (Vector2)_station.transform.position).sqrMagnitude > _closeDistance * _closeDistance)
            Hide();
    }

    private void Render()
    {
        if (_station == null) return;

        if (_textTitle != null) _textTitle.text = Localization.Get("ui.assembly.title", "기체 조립");
        if (_textHint != null)
        {
            _textHint.text = PlayerPilot.LocalMecha == null
                ? Localization.Get("ui.assembly.hintCommand", "코어를 골라 새 기체를 세웁니다. 기체를 눌러 출격·탑승합니다.")
                : Localization.Get("ui.assembly.hint", "새 기체는 옆에 세웁니다. B로 내리면 지휘로 돌아갑니다.");
        }

        _station.CollectOptions(_options);
        EnsureRows(_options.Count);

        for (int i = 0; i < _rows.Count; i++)
        {
            bool used = i < _options.Count;
            _rows[i].gameObject.SetActive(used);
            if (!used) continue;

            AssemblyStation.Option option = _options[i];
            _rows[i].interactable = option.affordable;

            TextMeshProUGUI text = _rows[i].GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = Describe(option);
                text.color = option.affordable ? _textColor : _disabledTextColor;
            }

            // 제작 줄만 재료 칸 — 줄 견본의 CostStrip(이름 한 줄 + 칸, 건설 창과 같은 모양).
            CostStrip strip = _rows[i].GetComponentInChildren<CostStrip>(true);
            if (strip != null)
            {
                bool craft = option.kind == AssemblyStation.OptionKind.Craft;
                strip.gameObject.SetActive(craft);
                if (craft) strip.Set(option.core.Composition, StorageRoute.LocalWallet);
            }

            _rows[i].onClick.RemoveAllListeners();
            _rows[i].onClick.AddListener(() => Choose(option));
        }
    }

    private void Choose(AssemblyStation.Option option)
    {
        if (_station == null || !_station.Execute(option))
        {
            Render();
            return;
        }

        Hide();
    }

    private string Describe(AssemblyStation.Option option)
    {
        _sb.Clear();

        switch (option.kind)
        {
            case AssemblyStation.OptionKind.Free:
                _sb.Append(option.core.DisplayName).Append(" — ").Append(Localization.Get("ui.assembly.free", "무료 기본 코어"));
                break;

            case AssemblyStation.OptionKind.Storage:
                _sb.Append(option.core.DisplayName).Append(" — ").Append(Localization.Get("ui.assembly.fromStorage", "창고에서"));
                break;

            case AssemblyStation.OptionKind.Craft:
                _sb.Append(option.core.DisplayName).Append(" — ").Append(Localization.Get("ui.assembly.craft", "제작"));
                break;

            case AssemblyStation.OptionKind.Supply:
                _sb.Append(Localization.Get("ui.supply.receive", "보급 기체 받기")).Append(" — ").Append(Localization.Get("ui.supply.note", "무료 · 출격할 기체가 없을 때"));
                break;

            case AssemblyStation.OptionKind.Parked:
                EquipmentController equipment = option.parked != null ? option.parked.GetCompo<EquipmentController>() : null;
                ItemDataSO core = equipment != null ? equipment.GetStack(EquipSlotType.Core).Resolve() : null;
                _sb.Append(Localization.Get("ui.assembly.board", "탑승")).Append(" — ")
                   .Append(core != null ? core.DisplayName : "?")
                   .Append(" (").Append(Localization.Get("ui.assembly.parked", "세워 둔 기체")).Append(')');
                break;
        }

        return _sb.ToString();
    }

    private void EnsureRows(int count)
    {
        if (_rowTemplate == null || _rowRoot == null) return;

        while (_rows.Count < count)
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, _rowRoot);
            row.gameObject.SetActive(true);
            _rows.Add(row);
        }
    }
}
