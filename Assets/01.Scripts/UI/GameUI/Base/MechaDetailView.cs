using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 격납고 기체 하나의 <b>상세</b> — 기체 창(<see cref="PopupMechaInfo"/>)과 센터타워 창(<see cref="PopupCenterTower"/>)이 같이 쓴다.
///
/// | 구역 | 내용 |
/// |---|---|
/// | 본문 | 코어 체력 · 파츠 내구도 · 탄종(맞는 탄이 둘 이상인 팔만, 누르면 다음 탄) · 수리 상태 |
/// | 수리 비용 | 깎였으면 재료 칸(<see cref="CostStrip"/>, 지갑 기준) |
/// | 버튼 | 출격(타고 필드로) · 탑승(시험 운전, B로 내린다) · 수리(가장 가까운 빈 수리 시설) · 장비(타지 않고 인벤토리 창 — 장비 칸·적재함·창고, <see cref="PanelInventory.OpenFor"/>) |
///
/// 수리 중인 기체는 출격할 수 없다. 창(호스트)이 <see cref="Bind"/>로 기체를 넘기고, 떠 있는 동안 <see cref="Tick"/>을 부른다.
/// </summary>
public class MechaDetailView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _textBody;
    [SerializeField] private CostStrip _repairCost;

    [Header("버튼")]
    [SerializeField] private UnityEngine.UI.Button _buttonSortie;
    [SerializeField] private UnityEngine.UI.Button _buttonBoard;
    [SerializeField] private UnityEngine.UI.Button _buttonRepair;

    private const float RenderInterval = 0.2f;

    private readonly StringBuilder _sb = new();
    private Player _mecha;
    private string _message;
    private float _nextRender;
    private UIButtonStyle _sortieStyle;
    private UnityEngine.UI.Button _buttonEquip;
    private bool _hasLink;
    private readonly List<uint> _ammoBuffer = new();

    // 본문 링크 id — 팔마다 하나.
    private const string AmmoLinkLeft = "ammo.L";
    private const string AmmoLinkRight = "ammo.R";

    public Player Mecha => _mecha;

    /// <summary>머리에 쓸 이름 — 코어 이름.</summary>
    public string Title
    {
        get
        {
            if (_mecha == null) return string.Empty;
            EquipmentController equipment = _mecha.GetCompo<EquipmentController>();
            EquipableItemDataSO core = equipment != null ? equipment.Get(EquipSlotType.Core) : null;
            return core != null ? core.DisplayName : _mecha.name;
        }
    }

    /// <summary>보여 줄 수 있는 기체인가 — 살아 있고 아무도 타지 않았다.</summary>
    public static bool IsShowable(Player mecha) => mecha != null && !mecha.IsDead && !mecha.IsPiloted && !mecha.IsRemoteView;

    private void Awake()
    {
        if (_buttonSortie != null) _buttonSortie.onClick.AddListener(Sortie);
        if (_buttonBoard != null) _buttonBoard.onClick.AddListener(Board);
        if (_buttonRepair != null) _buttonRepair.onClick.AddListener(Repair);
        CreateEquipButton();

        TextLinkClick link = TextLinkClick.Ensure(_textBody);
        if (link != null) link.OnLinkClickedEvent += HandleLink;
    }

    public void Bind(Player mecha)
    {
        _mecha = mecha;
        _message = null;
        _nextRender = 0f;
        Render();
    }

    public void Tick()
    {
        if (Time.unscaledTime < _nextRender) return;
        Render();
    }

    private void Render()
    {
        _nextRender = Time.unscaledTime + RenderInterval;

        bool has = IsShowable(_mecha);
        SetButtons(has);
        if (!has)
        {
            if (_textBody != null)
            {
                _textBody.text = Localization.Get("ui.hangar.none", "고른 기체가 없습니다");
                _textBody.raycastTarget = false;
            }
            if (_repairCost != null) _repairCost.gameObject.SetActive(false);
            return;
        }

        EquipmentController equipment = _mecha.GetCompo<EquipmentController>();

        bool underRepair = RepairBay.IsUnderRepair(_mecha);
        RepairBay bay = underRepair ? null : RepairBay.NearestFree(_mecha.transform.position);
        RepairQuote quote = bay != null ? bay.Quote(_mecha) : null;
        CostWallet wallet = StorageRoute.LocalWallet;

        _sb.Clear();
        _hasLink = false;
        AppendHealth(equipment);
        AppendAmmo(EquipSlotType.ArmLeft, AmmoLinkLeft);
        AppendAmmo(EquipSlotType.ArmRight, AmmoLinkRight);
        AppendRepair(underRepair, bay, quote);

        if (!string.IsNullOrEmpty(_message))
            _sb.Append("\n<color=#").Append(UIPaletteSO.Hex(UIPaletteSO.Current.bad)).Append('>').Append(_message).Append("</color>");

        if (_textBody != null)
        {
            _textBody.text = _sb.ToString();
            _textBody.raycastTarget = _hasLink; // 링크(탄종 줄)가 있을 때만 클릭을 받는다 — 없으면 아래를 막지 않게
        }

        if (_repairCost != null)
        {
            bool showCost = quote != null && quote.IsNeeded;
            _repairCost.gameObject.SetActive(showCost);
            if (showCost) _repairCost.Set(quote.Cost, wallet);
        }

        if (_buttonSortie != null) _buttonSortie.interactable = !underRepair && !SceneFlow.IsLoading;
        SetSortieReady(!underRepair && !SceneFlow.IsLoading && SceneFlow.CanSortie(out _)
            && SupplyMecha.CanSortie(_mecha) && SceneFlow.CheckLoadout(_mecha, out _) == SceneFlow.LoadoutIssue.None);
        if (_buttonBoard != null) _buttonBoard.interactable = !SceneFlow.IsLoading;
        if (_buttonEquip != null) _buttonEquip.interactable = !SceneFlow.IsLoading;
        if (_buttonRepair != null) _buttonRepair.interactable = quote != null && quote.IsNeeded && quote.CanPay(wallet);
    }

    /// <summary>
    /// 출격 버튼의 주 강조(주황)는 지금 막힘·경고 없이 나갈 때만 — 코어 + 팔 무기(<see cref="SupplyMecha.CanSortie(Player)"/>, 장비 없음 = 안 됨)이고 장비 점검(<see cref="SceneFlow.CheckLoadout"/>, 도구만·탄 없음 경고 포함)이 None이고 습격·타워·수리·로딩에 안 막힘.
    /// 아니면 보조 색. 꺼진 틴트만으로는 주황이 남아 고른 기체가 없는데도 강조돼 보였다. 누르면 까닭이 뜨는 건 그대로(interactable은 따로).
    /// </summary>
    private void SetSortieReady(bool ready)
    {
        if (_buttonSortie == null) return;
        if (_sortieStyle == null) _sortieStyle = _buttonSortie.GetComponent<UIButtonStyle>();
        UIButtonKind kind = ready ? UIButtonKind.Primary : UIButtonKind.Secondary;
        if (_sortieStyle != null && _sortieStyle.Kind != kind) _sortieStyle.Kind = kind;
    }

    private void SetButtons(bool has)
    {
        if (has) return;
        SetSortieReady(false);
        if (_buttonSortie != null) _buttonSortie.interactable = false;
        if (_buttonBoard != null) _buttonBoard.interactable = false;
        if (_buttonEquip != null) _buttonEquip.interactable = false;
        if (_buttonRepair != null) _buttonRepair.interactable = false;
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

    #region 탄종 고르기

    private WeaponAmmoController AmmoOf(EquipSlotType slot)
    {
        PlayerHandController hands = _mecha != null ? _mecha.GetCompo<PlayerHandController>() : null;
        PlayerRangedWeapon weapon = hands != null ? hands.Get(slot) as PlayerRangedWeapon : null;
        WeaponAmmoController ammo = weapon != null ? weapon.Ammo : null;
        return ammo != null && ammo.UsesAmmo ? ammo : null;
    }

    /// <summary>적재함에 맞는 탄이 둘 이상일 때만 — 하나뿐이면 고를 게 없다. 고른 탄은 무기 개체(<see cref="WeaponItemInstance.LoadedAmmoId"/>)에 남아 출격에 따라간다.</summary>
    private void AppendAmmo(EquipSlotType slot, string linkId)
    {
        WeaponAmmoController ammo = AmmoOf(slot);
        if (ammo == null) return;

        ammo.CollectAvailableAmmo(_ammoBuffer);
        if (_ammoBuffer.Count < 2) return;

        AmmoDataSO loaded = ammo.LoadedAmmo;
        string name = loaded != null ? loaded.DisplayName : "-";

        _hasLink = true;
        _sb.Append("\n<link=\"").Append(linkId).Append("\"><color=#").Append(UIPaletteSO.Hex(UIPaletteSO.Current.accent)).Append("><u>")
           .Append(Localization.Format("ui.mecha.ammoPick", "{0} 탄 · {1} ×{2}  ▸", ItemText.SlotName(slot), name, ammo.Loaded))
           .Append("</u></color></link>");
    }

    private void HandleLink(string id)
    {
        EquipSlotType slot = id == AmmoLinkLeft ? EquipSlotType.ArmLeft : id == AmmoLinkRight ? EquipSlotType.ArmRight : EquipSlotType.None;
        if (slot == EquipSlotType.None || !IsShowable(_mecha)) return;

        CycleAmmo(slot);
        Render();
    }

    /// <summary>다음 탄으로. 칸 순서(<see cref="WeaponAmmoController.CollectAvailableAmmo"/>)를 따라 돈다.</summary>
    public bool CycleAmmo(EquipSlotType slot)
    {
        WeaponAmmoController ammo = AmmoOf(slot);
        if (ammo == null) return false;

        ammo.CollectAvailableAmmo(_ammoBuffer);
        if (_ammoBuffer.Count < 2) return false;

        AmmoDataSO loaded = ammo.LoadedAmmo;
        int index = loaded != null ? _ammoBuffer.IndexOf(loaded.Id) : -1;
        return ammo.SelectAmmo(_ammoBuffer[(index + 1) % _ammoBuffer.Count]);
    }

    #endregion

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

        _sb.Append(Localization.Format("ui.repair.startWear", "파츠 내구도 {0}% — 수리 ({1}초)", quote.LowestPercent, bay.SecondsFor(_mecha)));
    }

    private static readonly RepairQuote s_stateQuote = new();

    /// <summary>목록 줄의 짧은 상태 — 대기 / 수리 중 남은 시간 / 손상 %.</summary>
    public static string ShortState(Player mecha)
    {
        if (mecha == null) return string.Empty;

        if (RepairBay.IsUnderRepair(mecha))
        {
            RepairJob job = BaseState.Current.FindRepairOf(RepairBay.CoreInstanceIdOf(mecha));
            string left = job != null ? " " + PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)) : "";
            return $"<color=#{UIPaletteSO.Hex(UIPaletteSO.Current.info)}>{Localization.Get("ui.repair.title", "수리 중")}{left}</color>";
        }

        Health health = mecha.GetCompo<Health>();
        if (health != null && health.CurrentHealth < health.MaxHealth - 0.5f)
            return $"<color=#{UIPaletteSO.Hex(UIPaletteSO.Current.warn)}>{Localization.Get("ui.hangar.damaged", "손상")} {Mathf.CeilToInt(health.CurrentHealth / health.MaxHealth * 100f)}%</color>";

        // 체력은 가득해도 파츠 내구도가 닳았으면 "대기" 대신 내구도 — 상세의 수리 줄과 말이 맞게.
        s_stateQuote.Build(mecha.GetCompo<EquipmentController>());
        if (s_stateQuote.IsNeeded)
            return $"<color=#{UIPaletteSO.Hex(UIPaletteSO.Current.warn)}>{Localization.Get("ui.hangar.worn", "내구도")} {s_stateQuote.LowestPercent}%</color>";

        return $"<color=#{UIPaletteSO.Hex(UIPaletteSO.Current.good)}>{Localization.Get("ui.hangar.ready", "대기")}</color>";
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

        if (!SceneFlow.CanSortie(out string reason))
        {
            Toast.Warn(_message = reason);
            return;
        }

        // 타기 전에 묻는다 — 경고에 멈추면 기체에 탄 채로 남지 않게.
        if (!SceneFlow.ConfirmLoadout(_mecha)) return;

        if (!pilot.Board(_mecha)) return;
        SceneFlow.Sortie();
    }

    private void Board()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (_mecha == null || pilot == null) return;

        pilot.Board(_mecha); // 탑승하면 지휘 모드가 꺼지며 창도 닫힌다
    }

    // 탑승 버튼을 복제해 버튼 줄 끝에 둔다 — 프리팹을 고치지 않는다. 기체 창은 3열 격자의 둘째 줄, 센터타워 창은 가로 줄에 하나 더.
    private void CreateEquipButton()
    {
        if (_buttonBoard == null) return;

        _buttonEquip = Instantiate(_buttonBoard, _buttonBoard.transform.parent);
        _buttonEquip.name = "ButtonEquip";
        // 새 이벤트로 — RemoveAllListeners는 인스펙터(persistent) 연결을 못 지워, 있으면 복제가 탑승한다.
        _buttonEquip.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        _buttonEquip.onClick.AddListener(OpenEquipment);
        // 탑승 글이 다시 켜지거나 언어가 바뀔 때 되살아나지 않게(PanelGamePause와 같은 방식). 글은 RefreshEquipLabel이.
        foreach (LocalizedText localized in _buttonEquip.GetComponentsInChildren<LocalizedText>(true)) Destroy(localized);

        Transform icon = _buttonEquip.transform.Find("Icon");
        if (icon != null) icon.gameObject.SetActive(false); // 탑승 아이콘이 따라오면 헷갈린다

        RefreshEquipLabel();
        Localization.OnChangedEvent += RefreshEquipLabel;
    }

    private void OnDestroy() => Localization.OnChangedEvent -= RefreshEquipLabel;

    private void RefreshEquipLabel()
    {
        TextMeshProUGUI text = _buttonEquip != null ? _buttonEquip.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        if (text != null) text.text = Localization.Get("ui.mecha.equip", "장비");
    }

    /// <summary>타지 않고 장비·적재함을 연다. 이 창(호스트)은 닫는다 — 인벤토리 창과 겹치지 않게.</summary>
    /// <remarks>
    /// GetComponentInParent가 아니라 같은 오브젝트의 패널 전부 중 떠 있는 것 — 센터타워 창 루트에는 PopupMechaInfo(꺼짐)와
    /// PopupCenterTower(떠 있음)가 같이 붙어 있어, InParent는 앞의 PopupMechaInfo를 돌려준다(런타임 확인 2026-12-26).
    /// </remarks>
    private void OpenEquipment()
    {
        if (!IsShowable(_mecha) || !PanelInventory.OpenFor(_mecha)) return;

        UIPanelBase[] hosts = GetComponents<UIPanelBase>();
        for (int i = 0; i < hosts.Length; i++)
            if (hosts[i].IsShown) hosts[i].Hide();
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

        if (BaseAuthority.IsMirror)
            Toast.Warn(_message = RepairBay.GuestBlockedText);
        else if (!bay.TryStart(_mecha, StorageRoute.LocalWallet, pilot.Profile.Id))
            Toast.Warn(_message = Localization.Get("ui.repair.cost", "재료가 모자랍니다"));
        else
            _message = null;

        Render();
    }
}
