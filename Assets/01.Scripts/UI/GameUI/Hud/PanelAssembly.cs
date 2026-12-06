using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 조립기 화면. <see cref="AssemblyStation"/>이 모은 고를 것을 줄로 늘어놓고, 누르면 실행한다 — 새 기체가 서고 탄다.
///
/// 떠 있는 동안 카메라는 조립기를 본다(<see cref="CameraFollowEffector.Focus"/>). 타면 기체로 돌아간다.
/// <b>기체가 없으면 닫히지 않는다</b> — 닫혀도 다음 프레임에 다시 뜬다. 기체 없이는 할 수 있는 게 없다.
/// 기체가 있으면 ESC로 닫히고, 조립기에서 멀어지면 닫힌다.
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

    /// <summary>탄 기체가 있을 때만 놓아준다 — 기체가 없으면 닫혀도 다시 떠야 한다(Update).</summary>
    public override bool ReleaseWhenHidden => PlayerPilot.LocalMecha != null;

    protected override void OnShow()
    {
        CameraFollowEffector camera = FindAnyObjectByType<CameraFollowEffector>();
        if (camera != null && _station != null) camera.Focus(_station.CameraFocus);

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

        if (!IsShown)
        {
            // 기체 없이 닫혔다 — 다시 띄운다.
            if (mecha == null && _station != null && !PanelGamePause.IsOpen && !UIPanelBase.HasCancelable) Show();
            return;
        }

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
                ? Localization.Get("ui.assembly.hintNoMecha", "탈 기체가 없습니다. 코어를 골라 조립하세요.")
                : Localization.Get("ui.assembly.hint", "새 기체를 조립하면 지금 기체는 이 자리에 세워 둡니다.");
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
                _sb.Append(option.core.DisplayName).Append(" — ").Append(Localization.Get("ui.assembly.craft", "제작")).Append(": ");
                IReadOnlyList<ItemAmount> cost = option.core.Composition;
                for (int i = 0; i < cost.Count; i++)
                {
                    if (!cost[i].IsValid) continue;
                    if (i > 0) _sb.Append(", ");
                    _sb.Append(cost[i].item.DisplayName).Append(" ×").Append(cost[i].count);
                }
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
