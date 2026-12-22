using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 행성 지도의 "지원" 탭 — 출격 지원 담기(<see cref="SupportService"/>). 줄 = 지원 종류, 고르고 담기/빼기.
/// 값은 지금 내지 않는다 — 출격할 때 기지 창고에서. 이 화면은 "지금이면 낼 수 있나"만 색으로.
/// 탭 루트에 붙는다. <see cref="PanelPlanetMap"/>가 켜고 끈다.
/// </summary>
public class PlanetSupportTab : MonoBehaviour
{
    [SerializeField] private UIListRow _rowTemplate;
    [SerializeField] private RectTransform _rowRoot;
    [SerializeField] private TextMeshProUGUI _text;
    [SerializeField] private UnityEngine.UI.Button _buttonAdd;
    [SerializeField] private TextMeshProUGUI _textAdd;
    [SerializeField] private UnityEngine.UI.Button _buttonRemove;
    [SerializeField] private TextMeshProUGUI _textRemove;

    private readonly List<UIListRow> _rows = new();
    private readonly List<ItemStack> _cost = new();
    private SupportDataSO _picked;

    private static PlayerProfile Profile => PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;

    private void Awake()
    {
        if (_buttonAdd != null) _buttonAdd.onClick.AddListener(() => { SupportService.AddPick(Profile, _picked != null ? _picked.Type : SupportType.None); Render(); });
        if (_buttonRemove != null) _buttonRemove.onClick.AddListener(() => { SupportService.RemovePick(Profile, _picked != null ? _picked.Type : SupportType.None); Render(); });
    }

    public void Render()
    {
        IReadOnlyList<SupportDataSO> all = SupportService.All;
        PlayerProfile profile = Profile;
        int discount = SupportService.DiscountPermille;
        UIPaletteSO palette = UIPaletteSO.Current;
        CostWallet wallet = StorageRoute.WalletOf(profile);

        if (_picked == null && all.Count > 0) _picked = all[0];

        UIListRow.EnsureRows(_rows, _rowTemplate, _rowRoot, all.Count, row => { _picked = row.Payload as SupportDataSO; Render(); });
        for (int i = 0; i < all.Count; i++)
        {
            SupportDataSO d = all[i];
            int n = SupportService.CountPicked(profile, d.Type);
            SupportService.CostOf(d, discount, _cost);
            bool afford = wallet.CanAfford(_cost);
            string cost = $"<color=#{UIPaletteSO.Hex(afford ? palette.textDim : palette.bad)}>{SupportService.CostText(d, discount)}</color>";
            // 값이 길어 오른쪽 표시와 겹친다 — 담은 수는 제목에 붙인다.
            string title = n > 0 ? $"{d.DisplayName} <color=#{UIPaletteSO.Hex(palette.accent)}>×{n}</color>" : d.DisplayName;
            _rows[i].Payload = d;
            _rows[i].Set(null, title, cost, string.Empty, d == _picked);
        }

        if (_text != null) _text.text = Detail(profile, discount, palette);

        int picked = profile != null ? profile.SupportPicks.Count : 0;
        if (_buttonAdd != null) _buttonAdd.interactable = _picked != null && picked < SupportService.Slots;
        if (_buttonRemove != null) _buttonRemove.interactable = _picked != null && SupportService.CountPicked(profile, _picked.Type) > 0;
        if (_textAdd != null) _textAdd.text = Localization.Get("ui.support.add", "담기");
        if (_textRemove != null) _textRemove.text = Localization.Get("ui.support.remove", "빼기");
    }

    private string Detail(PlayerProfile profile, int discount, UIPaletteSO palette)
    {
        string dim = UIPaletteSO.Hex(palette.textDim);
        StringBuilder sb = new();

        sb.Append(Localization.Get("ui.support.slots", "지원 칸")).Append("  ");
        for (int i = 0; i < SupportService.Slots; i++)
        {
            if (i > 0) sb.Append(" · ");
            SupportDataSO d = profile != null && i < profile.SupportPicks.Count ? SupportService.Find(profile.SupportPicks[i]) : null;
            sb.Append(d != null ? d.DisplayName : $"<color=#{dim}>{Localization.Get("ui.support.empty", "빈 칸")}</color>");
        }

        sb.Append('\n');
        if (discount > 0)
            sb.Append($"<color=#{UIPaletteSO.Hex(palette.good)}>{Localization.Format("ui.support.discount", "컨소시엄 할인 {0}%", discount / 10)}</color>\n");

        if (_picked != null)
        {
            sb.Append("\n<b>").Append(_picked.DisplayName).Append("</b>\n");
            if (!string.IsNullOrEmpty(_picked.Description)) sb.Append(_picked.Description).Append('\n');
            sb.Append(Localization.Get("ui.support.cost", "값")).Append("  ").Append(SupportService.CostText(_picked, discount)).Append('\n');
        }

        sb.Append($"\n<color=#{dim}>{Localization.Get("ui.support.hint", "값은 출격할 때 기지 창고에서 낸다. 안 쓴 지원은 돌아오면 돌려받는다. 필드에서 C로 부른다.")}</color>");
        return sb.ToString();
    }
}
