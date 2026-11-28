using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 결과 화면. 주둔지에 돌아오면 지난 판(<see cref="PlayerProfile.LastResult"/>)을 한 번 보여 준다.
///
/// | | 제목 | 목록 |
/// |---|---|---|
/// | 탈출 | 탈출 성공 | 들고 나온 적재함 |
/// | 파괴 | 기체 파괴 | 잃은 것(파츠·적재함) + 창고로 옮긴 안전 슬롯 |
///
/// 클릭이나 ESC로 닫는다. 닫으면 결과를 비운다 — 다시 뜨지 않게.
/// 같은 아이템은 묶어서 센다. 가치·점수는 아이템 가치가 정해지면 더한다.
/// </summary>
public class PanelRunResult : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textDetail;
    [SerializeField] private TextMeshProUGUI _textFooter;

    [Header("문구")]
    [SerializeField] private string _extractedTitle = "탈출 성공";
    [SerializeField] private string _wreckedTitle = "기체 파괴 — 비상 탈출";
    [Tooltip("{0} = 분, {1} = 초")]
    [SerializeField] private string _durationFormat = "작전 시간 {0}:{1:00}";
    [SerializeField] private string _broughtHeader = "들고 나온 것";
    [SerializeField] private string _lostHeader = "잃은 것";
    [SerializeField] private string _keptHeader = "창고로 옮긴 것 (안전 슬롯)";
    [SerializeField] private string _nothing = "없음";
    [SerializeField] private string _footer = "클릭하거나 ESC로 닫기";

    [SerializeField] private Color _extractedColor = new(0.55f, 1f, 0.6f);
    [SerializeField] private Color _wreckedColor = new(1f, 0.45f, 0.4f);

    private readonly StringBuilder _builder = new();
    private readonly Dictionary<uint, int> _counts = new();
    private readonly List<uint> _order = new();

    private PlayerProfile _profile;

    private void Start()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        _profile = pilot != null ? pilot.Profile : null;

        if (_profile?.LastResult != null)
            Show();
    }

    protected override void OnShow() => Render();

    protected override void OnHide()
    {
        // 한 번 봤으면 끝. 다음에 주둔지에 올 때 다시 뜨지 않는다.
        if (_profile != null) _profile.LastResult = null;
    }

    /// <summary>배경 버튼이 부른다.</summary>
    public void Close() => Hide();

    protected override void RefreshLocalization()
    {
        if (IsShown) Render();
    }

    private void Render()
    {
        RunResult result = _profile?.LastResult;
        if (result == null) return;

        if (_textTitle != null)
        {
            _textTitle.text = result.Extracted ? _extractedTitle : _wreckedTitle;
            _textTitle.color = result.Extracted ? _extractedColor : _wreckedColor;
        }

        _builder.Clear();

        int total = Mathf.FloorToInt(result.Duration);
        _builder.AppendFormat(_durationFormat, total / 60, total % 60).Append("\n\n");

        AppendList(result.Extracted ? _broughtHeader : _lostHeader, result.Items);

        if (!result.Extracted)
        {
            _builder.Append('\n');
            AppendList(_keptHeader, result.Kept);
        }

        if (_textDetail != null) _textDetail.text = _builder.ToString();
        if (_textFooter != null) _textFooter.text = _footer;
    }

    private void AppendList(string header, List<ItemStack> stacks)
    {
        _builder.Append("<b>").Append(header).Append("</b>\n");

        _counts.Clear();
        _order.Clear();

        for (int i = 0; i < stacks.Count; i++)
        {
            ItemStack stack = stacks[i];
            if (stack.IsEmpty) continue;

            if (!_counts.ContainsKey(stack.itemId))
            {
                _counts[stack.itemId] = 0;
                _order.Add(stack.itemId);
            }

            _counts[stack.itemId] += stack.count;
        }

        if (_order.Count == 0)
        {
            _builder.Append(_nothing).Append('\n');
            return;
        }

        for (int i = 0; i < _order.Count; i++)
        {
            ItemDataSO data = ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(_order[i], out ItemDataSO found) ? found : null;
            string name = data != null ? data.DisplayName : $"#{_order[i]}";

            _builder.Append(name);
            if (_counts[_order[i]] > 1) _builder.Append(" ×").Append(_counts[_order[i]]);
            _builder.Append('\n');
        }
    }
}
