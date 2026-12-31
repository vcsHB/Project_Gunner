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
/// 가운데에 <b>인벤토리와 같은 칸</b>(<see cref="_grid"/>)을 띄운다.
///
/// | | 칸에 보이는 것 | 표시 |
/// |---|---|---|
/// | 탈출 | 기체 적재함 그 자체(만질 수 있다) | 이번 판에 얻은 것에 노란 점(<see cref="HighlightType.NewItem"/>, 커서를 올리면 꺼짐) |
/// | 파괴 | 잃은 것을 늘어놓은 읽기 전용 칸(<see cref="Inventory.IsReadOnly"/>) | 전부 붉은 판(<see cref="CellInventorySlot.SetLost"/>) |
///
/// 왼쪽에는 글 요약(작전 시간·보스·의뢰·잃은 가치)과 <b>칸에 없는 목록</b>만 — 파괴면 안전 슬롯, 탈출이면 도중에 부서진 파츠(<see cref="RunResult.LostParts"/>).
/// 칸이 보여 주는 들고 나온 것·잃은 것은 글로 다시 적지 않는다(제목이 두 번 나오던 것).
/// 빈 곳 클릭이나 ESC로 닫는다. 닫으면 결과를 비운다 — 다시 뜨지 않게. 같은 아이템은 묶어서 센다.
/// 떠 있는 동안 <see cref="IsOpen"/> — 안내 통신 상자(창 위 층)가 비켜 준다.
/// </summary>
public class PanelRunResult : UIPanelBase
{
    /// <summary>결과 화면이 떠 있나(로컬 화면 상태).</summary>
    public static bool IsOpen => s_open != null;

    // 띄운 인스턴스 — 다른 인스턴스가 사라질 때 남의 상태를 지우지 않게.
    private static PanelRunResult s_open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_open = null;

    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textDetail;
    [SerializeField] private TextMeshProUGUI _textFooter;

    [Header("칸")]
    [SerializeField] private SectionInventoryGrid _grid;
    [SerializeField] private TextMeshProUGUI _textGridTitle;
    [SerializeField] private string _gridExtractedTitle = "들고 나온 적재함";
    [SerializeField] private string _gridWreckedTitle = "잃은 것";

    [Header("문구")]
    [SerializeField] private string _extractedTitle = "탈출 성공";
    [SerializeField] private string _wreckedTitle = "기체 파괴 — 비상 탈출";
    [Tooltip("{0} = 분, {1} = 초")]
    [SerializeField] private string _durationFormat = "작전 시간 {0}:{1:00}";
    [SerializeField] private string _lostHeader = "잃은 것";
    [SerializeField] private string _keptHeader = "창고로 옮긴 것 (안전 슬롯)";
    [SerializeField] private string _nothing = "없음";
    [SerializeField] private string _footer = "클릭하거나 ESC로 닫기";

    [SerializeField] private Color _extractedColor = new(0.55f, 1f, 0.6f);
    [SerializeField] private Color _wreckedColor = new(1f, 0.45f, 0.4f);

    private readonly StringBuilder _builder = new();
    private readonly Dictionary<uint, int> _counts = new();
    private readonly List<uint> _order = new();

    private static PlayerProfile Profile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    // 파괴일 때 칸에 늘어놓을 잃은 것. 판이 끝난 스택이라 아무 데도 속하지 않는다 — 보기만.
    private Inventory _lostView;

    /// <summary>보여 줄 지난 판이 있나. 여는 쪽은 <see cref="GarrisonUILoader"/>(주둔지에 들어올 때).</summary>
    public static bool HasPending => Profile != null && Profile.LastResult != null;

    /// <summary>한 번 보고 마는 창 — 닫히면 없앤다.</summary>
    public override bool ReleaseWhenHidden => true;

    /// <summary>주둔지에 들어오자마자 안내 등이 다른 모달을 열어도 결과가 먼저 — 닫히지 않고 위에 남는다.</summary>
    protected override bool StaysOverModals => true;

    protected override void OnShow()
    {
        s_open = this;
        Render();
    }

    private void OnDestroy()
    {
        if (s_open == this) s_open = null;
    }

    protected override void OnHide()
    {
        if (s_open == this) s_open = null;

        if (_grid != null) _grid.Unbind();

        // 한 번 봤으면 끝. 다음에 주둔지에 올 때 다시 뜨지 않는다.
        PlayerProfile profile = Profile;
        if (profile != null && profile.LastResult != null) HudTutorialComms.Remark(BrokerLine(profile.LastResult));
        if (profile != null) profile.LastResult = null;
    }

    /// <summary>닫은 뒤 중개인 한 줄 — 건진 것 · 잃은 것 · 다음 할 일.</summary>
    public static string BrokerLine(RunResult result)
    {
        int gained = 0, lost = 0;
        foreach (ItemStack s in result.Extracted ? result.Gained : result.Kept) gained += Mathf.Max(1, s.count);
        foreach (ItemStack s in result.Extracted ? result.LostParts : result.Items) lost += Mathf.Max(1, s.count);

        string head = result.Extracted
            ? lost > 0
                ? Localization.Format("ui.result.brokerOut", "잘 빠져나왔어. 건진 것 {0}개, 도중에 잃은 파츠 {1}개.", gained, lost)
                : Localization.Format("ui.result.brokerOutClean", "잘 빠져나왔어. 건진 것 {0}개, 잃은 건 없어.", gained)
            : gained > 0
                ? Localization.Format("ui.result.brokerLost", "기체를 잃었어 — 잃은 것 {0}개, 안전 슬롯으로 건진 것 {1}개.", lost, gained)
                : Localization.Format("ui.result.brokerLostAll", "기체를 잃었어 — 잃은 것 {0}개, 건진 건 없어.", lost);

        string next;
        if (!result.Extracted || result.LostParts.Count > 0)
            next = Localization.Get("ui.result.nextRebuild", "조립기에서 기체부터 다시 갖추고 나가.");
        else if (result.Contracts.Count > 0)
            next = Localization.Get("ui.result.nextContract", "의뢰는 끝냈어 — 새 의뢰는 행성 지도에서 받아.");
        else if (gained > 0)
            next = Localization.Get("ui.result.nextCraft", "건진 재료는 창고에 — 제작소나 작업장에서 써 봐.");
        else
            next = Localization.Get("ui.result.nextSortie", "다음엔 상자부터 뒤지고 초록 탈출구로.");
        return head + " " + next;
    }

    /// <summary>배경 버튼이 부른다.</summary>
    public void Close() => Hide();

    protected override void RefreshLocalization()
    {
        if (IsShown) Render();
    }

    private void Render()
    {
        PlayerProfile profile = Profile;
        RunResult result = profile != null ? profile.LastResult : null;
        if (result == null) return;

        if (_textTitle != null)
        {
            _textTitle.text = result.Extracted ? _extractedTitle : _wreckedTitle;
            _textTitle.color = result.Extracted ? _extractedColor : _wreckedColor;
        }

        _builder.Clear();

        if (!string.IsNullOrEmpty(result.Note)) _builder.Append(result.Note).Append("\n\n");

        int total = Mathf.FloorToInt(result.Duration);
        _builder.AppendFormat(_durationFormat, total / 60, total % 60).Append("\n\n");

        if (!string.IsNullOrEmpty(result.PrototypeName))
        {
            _builder.Append(result.PrototypeLeft <= 0
                    ? string.Format(Localization.Get("ui.result.protoSpent", "프로토타입 소진: {0}"), result.PrototypeName)
                    : string.Format(Localization.Get("ui.result.protoLeft", "프로토타입 {0} — 남은 출격 {1}"), result.PrototypeName, result.PrototypeLeft))
                .Append("\n\n");
        }

        AppendBossKills(result.BossKills, result.Extracted);
        AppendContracts(result.Contracts);

        bool lostParts = result.Extracted && result.LostParts.Count > 0;
        if (!result.Extracted || lostParts) AppendLostValue(result);

        // 들고 나온 것·잃은 것은 오른쪽 칸(제목 포함)이 보여 준다 — 글에는 칸에 없는 것만.
        if (!result.Extracted) AppendList(_keptHeader, result.Kept);
        else if (lostParts) AppendList(_lostHeader, result.LostParts);

        if (_textDetail != null) _textDetail.text = _builder.ToString();
        if (_textFooter != null) _textFooter.text = _footer;

        RenderGrid(result);
    }

    private void RenderGrid(RunResult result)
    {
        if (_grid == null) return;

        if (_textGridTitle != null)
            _textGridTitle.text = result.Extracted ? _gridExtractedTitle : _gridWreckedTitle;

        Inventory shown;

        if (result.Extracted)
        {
            // 들고 온 적재함 그대로 — 여기서 정리해도 된다. 새 아이템 점은 칸이 Highlight를 보고 스스로 켠다.
            Player mecha = PlayerPilot.LocalMecha;
            InventoryController cargo = mecha != null ? mecha.GetCompo<InventoryController>() : null;
            shown = cargo != null ? cargo.Inventory : null;
        }
        else
        {
            _lostView = new Inventory(Mathf.Max(1, result.Items.Count));
            for (int i = 0; i < result.Items.Count; i++) _lostView.SetAt(i, result.Items[i]);
            _lostView.IsReadOnly = true;
            shown = _lostView;
        }

        _grid.Bind(shown);

        // 붉은 판은 칸이 아니라 결과가 정한다 — 같은 칸 프리팹을 인벤토리에서도 쓴다.
        foreach (CellInventorySlot cell in _grid.GetComponentsInChildren<CellInventorySlot>(true))
            cell.SetLost(!result.Extracted && !cell.IsEmpty);
    }

    // "처치: 직조자 (첫 처치)" — 부서졌으면 첫 처치는 기록되지 않는다(결정 J).
    private void AppendBossKills(List<BossKillEntry> kills, bool extracted)
    {
        if (kills == null || kills.Count == 0) return;

        for (int i = 0; i < kills.Count; i++)
        {
            BossKillEntry k = kills[i];
            string tag = !k.first ? ""
                : extracted ? Localization.Get("ui.result.bossFirst", " (첫 처치)")
                : Localization.Get("ui.result.bossFirstLost", " (첫 처치 — 부서져 기록 안 됨)");
            _builder.Append(Localization.Format("ui.result.bossKill", "처치: {0}", k.name)).Append(tag).Append('\n');
        }
        _builder.Append('\n');
    }

    /// <summary>끝낸 의뢰와 평판 변화. 익명 의뢰는 <see cref="ContractDataSO.RevealOnComplete"/>일 때만 세력을 드러낸다.</summary>
    private void AppendContracts(List<ContractOutcome> outcomes)
    {
        if (outcomes == null || outcomes.Count == 0) return;

        UIPaletteSO palette = UIPaletteSO.Current;
        _builder.Append("<b>").Append(Localization.Get("ui.result.contracts", "완료한 의뢰")).Append("</b>\n");

        for (int i = 0; i < outcomes.Count; i++)
        {
            ContractDataSO c = outcomes[i].contract;
            if (c == null) continue;

            bool hidden = c.Anonymous && !c.RevealOnComplete;
            _builder.Append("· ").Append(c.DisplayName).Append(" — ").Append(c.GiverName(c.RevealOnComplete));
            if (!hidden)
            {
                AppendDelta(c.Faction, outcomes[i].giverDelta, palette);
                AppendDelta(c.Faction.Rival(), outcomes[i].rivalDelta, palette);
            }
            _builder.Append('\n');
        }

        _builder.Append('\n');
    }

    private void AppendDelta(ContractFactionType faction, int delta, UIPaletteSO palette)
    {
        if (delta == 0) return;
        string color = palette != null ? UIPaletteSO.Hex(delta > 0 ? palette.good : palette.bad) : (delta > 0 ? "8CFF99" : "FF7366");
        _builder.Append("  <color=#").Append(color).Append('>').Append(faction.DisplayName()).Append(' ')
            .Append(delta > 0 ? "+" : "").Append(delta).Append("</color>");
    }

    // "잃은 가치 (재료 환산) 34 — 강철 18 · 회로 6 · …"
    private void AppendLostValue(RunResult result)
    {
        _builder.Append("<b>").Append(Localization.Format("ui.result.lostValue", "잃은 가치 (재료 환산) {0}", result.LostValueTotal)).Append("</b>");

        for (int i = 0; i < result.LostValue.Count; i++)
        {
            ItemStack entry = result.LostValue[i];
            ItemDataSO data = entry.Resolve();
            _builder.Append(i == 0 ? " — " : " · ").Append(data != null ? data.DisplayName : $"#{entry.itemId}").Append(' ').Append(entry.count);
        }

        _builder.Append("\n\n");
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
