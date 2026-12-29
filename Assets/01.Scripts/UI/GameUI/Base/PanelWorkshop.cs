using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 작업장 창 — <see cref="Workshop"/>의 "열기". 구역:
///
/// | 구역 | 줄 | 누르면 |
/// |---|---|---|
/// | 무기 | 개인 창고 + 세워 둔 기체 팔의 무기. 개량 요약·"기체" | 고른다 |
/// | 모듈 | 고른 무기의 모듈 칸 | 빈 칸 = 후보(개인 창고) 펼침 → 후보를 누르면 끼움 / 찬 칸 = 빼서 개인 창고로 |
/// | 개량 | 경로마다 지금/최대·다음 효과·비용 | 개량을 건다(시간 작업) |
/// | 수치 | 지금 → 미리보기(후보·개량 줄에 마우스) — <see cref="WeaponStatusBuilder.BuildPreview"/> | |
/// | 진행 중·출고함 | 개량 진행 / 다 된 무기 | 취소 / 받기 |
///
/// 줄 견본 하나(Button + Text + <see cref="CostStrip"/> + <see cref="UIHover"/>)를 모든 구역이 같이 쓴다.
/// 멀어지면 닫힌다(타고 있을 때). 진행률이 흐르니 떠 있는 동안 진행 중 줄을 다시 그린다.
/// </summary>
public class PanelWorkshop : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textMessage;
    [SerializeField] private TextMeshProUGUI _textStats;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI + CostStrip + UIHover.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _weaponRoot;
    [SerializeField] private RectTransform _moduleRoot;
    [SerializeField] private RectTransform _upgradeRoot;
    [SerializeField] private RectTransform _jobRoot;
    [SerializeField] private RectTransform _outputRoot;

    [SerializeField] private UnityEngine.UI.Button _buttonCollectAll;

    [SerializeField, Min(1f)] private float _closeDistance = 5f;

    private sealed class WeaponEntry
    {
        public ItemStack stack;
        public int storageIndex = -1;
        public Player mecha;
        /// <summary>모듈을 끼우는 쪽 — 무기·코어·추진체.</summary>
        public ModdableItemInstance Host => stack.ResolveInstance() as ModdableItemInstance;
        /// <summary>무기일 때만 — 개량·무기 수치는 무기 전용.</summary>
        public WeaponItemInstance Weapon => stack.ResolveInstance() as WeaponItemInstance;
        public bool OnMecha => mecha != null;
    }

    private enum RowKind { None, Weapon, Slot, Candidate, Upgrade, Job, Output }

    private sealed class RowInfo
    {
        public RowKind kind;
        public WeaponEntry entry;
        public ModuleSlotType slot;
        public ModuleDataSO module;
        public UpgradeSO upgrade;
        public UpgradeJob job;
        public int index;
    }

    private readonly List<WeaponEntry> _entries = new();
    private readonly List<UnityEngine.UI.Button> _weaponRows = new();
    private readonly List<UnityEngine.UI.Button> _moduleRows = new();
    private readonly List<UnityEngine.UI.Button> _upgradeRows = new();
    private readonly List<UnityEngine.UI.Button> _jobRows = new();
    private readonly List<UnityEngine.UI.Button> _outputRows = new();
    private readonly Dictionary<UnityEngine.UI.Button, RowInfo> _info = new();
    private readonly List<ItemStatLine> _now = new();
    private readonly List<ItemStatLine> _preview = new();
    private readonly StringBuilder _sb = new();

    private Workshop _workshop;
    private uint _selected;              // 고른 무기 개체
    private ModuleSlotType _pickSlot;    // 후보를 펼친 칸
    private RowInfo _hover;              // 미리보기 중인 줄
    private string _message;
    private Color _textColor = Color.white;

    private static CostWallet Wallet => StorageRoute.LocalWallet;
    private static Inventory Personal => PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Storage : null;

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }

        if (_buttonCollectAll != null) _buttonCollectAll.onClick.AddListener(() => Collect(-1));

        BaseState.OnWorkshopChangedEvent += HandleChanged;
        BaseState.OnOutputChangedEvent += HandleChanged;
    }

    private void OnDestroy()
    {
        BaseState.OnWorkshopChangedEvent -= HandleChanged;
        BaseState.OnOutputChangedEvent -= HandleChanged;
    }

    public void Open(Workshop workshop)
    {
        _workshop = workshop;
        _message = null;
        _pickSlot = ModuleSlotType.None;
        _hover = null;

        if (IsShown) Render();
        else Show();
    }

    /// <summary>이번 실행에서 열린 횟수 — 안내 조건 <see cref="TutorialCondWorkshopUsed"/>가 단계 시작 때 값과 비교. 로컬 화면 값(저장 안 함).</summary>
    public static int OpenCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOpenCount() { OpenCount = 0; IsOpenNow = false; }

    /// <summary>지금 작업장 창이 떠 있다 — 안내 단계가 창을 연 채로 보이면 이미 쓴 것으로 친다.</summary>
    public static bool IsOpenNow { get; private set; }

    protected override void OnShow()
    {
        OpenCount++;
        IsOpenNow = true;
        Render();
    }

    protected override void OnHide() => IsOpenNow = false;

    private void HandleChanged(int buildingId)
    {
        if (IsShown && _workshop != null && _workshop.Building.Record != null && _workshop.Building.Record.id == buildingId) Render();
    }

    private void Update()
    {
        if (!IsShown) return;

        Player mecha = PlayerPilot.LocalMecha;
        if (_workshop == null || !_workshop.Building.IsOperational
            || (mecha != null && ((Vector2)mecha.transform.position - _workshop.InteractPosition).sqrMagnitude > _closeDistance * _closeDistance))
        {
            Hide();
            return;
        }

        RenderJobs();
    }

    #region 그리기

    private void Render()
    {
        if (_workshop == null || _workshop.State == null) return;

        WorkshopState state = _workshop.State;
        if (_textTitle != null)
            _textTitle.text = $"{_workshop.Building.Data.DisplayName}  Lv{_workshop.Level}  ·  {Localization.Get("ui.workshop.slots", "동시 개량")} {state.Jobs.Count}/{state.Slots}";

        CollectEntries();
        WeaponEntry selected = Selected();
        if (selected == null && _entries.Count > 0) { _selected = _entries[0].stack.instanceId; selected = _entries[0]; }

        RenderWeapons();
        RenderModules(selected);
        RenderUpgrades(selected);
        RenderStats(selected);
        RenderJobs();
        RenderOutput();

        if (_textMessage != null)
            _textMessage.text = string.IsNullOrEmpty(_message) ? "" : $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)}>{_message}</color>";
    }

    private void CollectEntries()
    {
        _entries.Clear();

        Inventory personal = Personal;
        if (personal != null)
            for (int i = 0; i < personal.Capacity; i++)
                if (IsHost(personal[i]))
                    _entries.Add(new WeaponEntry { stack = personal[i], storageIndex = i });

        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.InstanceID))
        {
            if (!MechaDetailView.IsShowable(mecha)) continue;
            EquipmentController equipment = mecha.GetCompo<EquipmentController>();
            if (equipment == null) continue;

            AddMechaArm(mecha, equipment, EquipSlotType.ArmLeft);
            AddMechaArm(mecha, equipment, EquipSlotType.ArmRight);
            AddMechaArm(mecha, equipment, EquipSlotType.Core);
            AddMechaArm(mecha, equipment, EquipSlotType.Booster);
        }
    }

    private void AddMechaArm(Player mecha, EquipmentController equipment, EquipSlotType slot)
    {
        ItemStack stack = equipment.GetStack(slot);
        if (IsHost(stack)) _entries.Add(new WeaponEntry { stack = stack, mecha = mecha });
    }

    // 모듈 칸이 하나라도 있는 개체만 — 칸 없는 무기(보급형)는 개량 때문에 무기면 넣는다.
    private static bool IsHost(ItemStack stack)
    {
        if (stack.ResolveInstance() is not ModdableItemInstance host) return false;
        return host is WeaponItemInstance || (host.ModuleSlots != null && host.ModuleSlots.Count > 0);
    }

    private WeaponEntry Selected()
    {
        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i].stack.instanceId == _selected) return _entries[i];
        return null;
    }

    private void RenderWeapons()
    {
        EnsureRows(_weaponRows, _weaponRoot, _entries.Count);

        for (int i = 0; i < _weaponRows.Count; i++)
        {
            WeaponEntry entry = i < _entries.Count ? _entries[i] : null;
            UnityEngine.UI.Button row = _weaponRows[i];
            row.gameObject.SetActive(entry != null);
            if (entry == null) continue;

            ModdableItemInstance host = entry.Host;
            WeaponItemInstance weapon = entry.Weapon;
            bool picked = entry.stack.instanceId == _selected;

            _sb.Clear();
            if (picked) _sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.accent)).Append(">▶ </color>");
            _sb.Append(host.Data != null ? host.Data.DisplayName : "?");
            if (entry.OnMecha) _sb.Append("  <size=80%>[").Append(Localization.Get("ui.workshop.onMechaTag", "기체")).Append("]</size>");

            string summary = ItemStatSheet.UpgradeSummary(weapon);
            if (!string.IsNullOrEmpty(summary)) _sb.Append("\n<size=80%>").Append(summary).Append("</size>");

            Bind(row, new RowInfo { kind = RowKind.Weapon, entry = entry }, _sb.ToString(), true, null);
        }
    }

    private void RenderModules(WeaponEntry entry)
    {
        ModdableItemInstance weapon = entry?.Host;
        IReadOnlyList<ModuleSlotType> slots = weapon != null ? weapon.ModuleSlots : null;

        List<RowInfo> rows = new();
        if (slots != null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                rows.Add(new RowInfo { kind = RowKind.Slot, entry = entry, slot = slots[i], module = weapon.GetModule(slots[i]) });
                if (slots[i] != _pickSlot) continue;

                // 펼친 칸 — 개인 창고에서 이 칸에 맞는 모듈.
                Inventory personal = Personal;
                HashSet<uint> seen = new();
                for (int s = 0; personal != null && s < personal.Capacity; s++)
                {
                    ModuleDataSO module = personal[s].Resolve<ModuleDataSO>();
                    if (module == null || module.Slot != slots[i] || !seen.Add(module.Id)) continue;
                    rows.Add(new RowInfo { kind = RowKind.Candidate, entry = entry, slot = slots[i], module = module });
                }
            }
        }

        EnsureRows(_moduleRows, _moduleRoot, rows.Count);
        for (int i = 0; i < _moduleRows.Count; i++)
        {
            RowInfo info = i < rows.Count ? rows[i] : null;
            _moduleRows[i].gameObject.SetActive(info != null);
            if (info == null) continue;

            _sb.Clear();
            if (info.kind == RowKind.Slot)
            {
                _sb.Append(ItemText.ModuleSlotName(info.slot)).Append(" : ");
                if (info.module != null)
                    _sb.Append(info.module.DisplayName).Append("   <size=80%>").Append(Localization.Get("ui.workshop.clickDetach", "눌러서 빼기")).Append("</size>");
                else
                    _sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.textDim)).Append('>')
                       .Append(Localization.Get("ui.workshop.empty", "빈 칸")).Append("</color>   <size=80%>")
                       .Append(info.slot == _pickSlot ? Localization.Get("ui.workshop.clickClose", "눌러서 접기") : Localization.Get("ui.workshop.clickPick", "눌러서 고르기")).Append("</size>");
                Bind(_moduleRows[i], info, _sb.ToString(), true, null);
            }
            else
            {
                bool can = weapon.CanAttach(info.module);
                _sb.Append("    → ").Append(info.module.DisplayName).Append(" ×").Append(Personal.CountOf(info.module.Id));
                if (!can) _sb.Append("  <size=80%>").Append(weapon.GetAttachBlockReason(info.module)).Append("</size>");
                Bind(_moduleRows[i], info, _sb.ToString(), can, null);
            }
        }
    }

    private void RenderUpgrades(WeaponEntry entry)
    {
        WeaponItemInstance weapon = entry?.Weapon;
        IReadOnlyList<UpgradeSO> paths = weapon != null && weapon.WeaponData != null ? weapon.WeaponData.AllowedUpgrades : null;
        int count = paths != null ? paths.Count : 0;

        EnsureRows(_upgradeRows, _upgradeRoot, count);
        CostWallet wallet = Wallet;

        for (int i = 0; i < _upgradeRows.Count; i++)
        {
            UpgradeSO upgrade = i < count ? paths[i] : null;
            _upgradeRows[i].gameObject.SetActive(upgrade != null);
            if (upgrade == null) continue;

            int level = weapon.GetUpgradeLevel(upgrade);
            WeaponUpgradeLevel next = upgrade.GetLevel(level + 1);
            string reason = _workshop.UpgradeBlockReason(weapon, upgrade, wallet, entry.OnMecha);

            _sb.Clear();
            _sb.Append(upgrade.DisplayName).Append("  ").Append(level).Append('/').Append(upgrade.MaxLevel);
            if (next != null)
            {
                _sb.Append("  ").Append(PanelBuild.FormatSeconds(next.seconds))
                   .Append("\n<size=80%>").Append(next.BuildDescription()).Append("</size>");
                if (reason != null)
                    _sb.Append("  <size=80%><color=#").Append(ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)).Append('>').Append(reason).Append("</color></size>");
            }
            else _sb.Append("  ").Append(Localization.Get("ui.workshop.maxed", "최대 단계"));

            Bind(_upgradeRows[i], new RowInfo { kind = RowKind.Upgrade, entry = entry, upgrade = upgrade }, _sb.ToString(), reason == null, next != null ? next.cost : null);
        }
    }

    private void RenderStats(WeaponEntry entry)
    {
        if (_textStats == null) return;

        if (entry != null && entry.Weapon == null && entry.Host != null)
        {
            RenderPartStats(entry);
            return;
        }

        WeaponItemInstance weapon = entry?.Weapon;
        if (weapon == null || weapon.WeaponData == null)
        {
            _textStats.text = Localization.Get("ui.workshop.noWeapon", "개인 창고나 세워 둔 기체에 무기가 없습니다");
            return;
        }

        WeaponStatus now = WeaponStatusBuilder.Build(weapon);
        WeaponStatus preview = null;
        if (_hover != null && _hover.entry != null && _hover.entry.stack.instanceId == weapon.InstanceId)
        {
            if (_hover.kind == RowKind.Candidate)
                preview = WeaponStatusBuilder.BuildPreview(weapon, null, 0, _hover.slot, _hover.module);
            else if (_hover.kind == RowKind.Slot && _hover.module != null)
                preview = WeaponStatusBuilder.BuildPreview(weapon, null, 0, _hover.slot, null);
            else if (_hover.kind == RowKind.Upgrade && weapon.GetUpgradeLevel(_hover.upgrade) < _hover.upgrade.MaxLevel)
                preview = WeaponStatusBuilder.BuildPreview(weapon, _hover.upgrade, weapon.GetUpgradeLevel(_hover.upgrade) + 1);
        }

        _now.Clear();
        _preview.Clear();
        ItemStatSheet.CollectWeaponStatus(weapon.WeaponData, now, _now);
        if (preview != null) ItemStatSheet.CollectWeaponStatus(weapon.WeaponData, preview, _preview);

        UIPaletteSO palette = UIPaletteSO.Current;
        _sb.Clear();
        _sb.Append(weapon.WeaponData.DisplayName).Append('\n');

        for (int i = 0; i < _now.Count; i++)
        {
            ItemStatLine line = _now[i];
            if (line.IsText) continue;

            _sb.Append(line.label).Append("  ").Append(ItemStatSheet.Format(line.value, line.format));

            if (preview != null && ItemStatSheet.TryFindValue(_preview, line.key, out float after) && ItemStatSheet.IsMeaningful(after - line.value))
            {
                bool better = (after > line.value) == line.higherIsBetter;
                _sb.Append("  →  <color=#").Append(ColorUtility.ToHtmlStringRGB(better ? palette.good : palette.bad)).Append('>')
                   .Append(ItemStatSheet.Format(after, line.format)).Append("</color>");
            }

            _sb.Append('\n');
        }

        _textStats.text = _sb.ToString();
    }

    // 코어·추진체 — 기체 수치(파츠 + 끼운 모듈 합). 미리보기 없음.
    private void RenderPartStats(WeaponEntry entry)
    {
        _now.Clear();
        ItemStatSheet.Collect(entry.stack, _now);

        _sb.Clear();
        _sb.Append(entry.Host.Data != null ? entry.Host.Data.DisplayName : "?").Append('\n');
        for (int i = 0; i < _now.Count; i++)
        {
            ItemStatLine line = _now[i];
            _sb.Append(line.label).Append("  ").Append(line.IsText ? line.text : ItemStatSheet.Format(line.value, line.format)).Append('\n');
        }

        _textStats.text = _sb.ToString();
    }

    private void RenderJobs()
    {
        if (_workshop == null || _workshop.State == null) return;

        List<UpgradeJob> jobs = _workshop.State.Jobs;
        EnsureRows(_jobRows, _jobRoot, jobs.Count);

        for (int i = 0; i < _jobRows.Count; i++)
        {
            UpgradeJob job = i < jobs.Count ? jobs[i] : null;
            _jobRows[i].gameObject.SetActive(job != null);
            if (job == null) continue;

            ItemDataSO data = job.weapon.Resolve();
            UpgradeSO upgrade = UpgradeSO.Find(job.upgradeId);

            _sb.Clear();
            _sb.Append(data != null ? data.DisplayName : "?").Append(" — ")
               .Append(upgrade != null ? upgrade.DisplayName : "?").Append(' ').Append(job.targetLevel)
               .Append("  ").Append((job.Progress * 100f).ToString("0")).Append("%  ")
               .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)))
               .Append("   <size=80%>").Append(Localization.Get("ui.fab.clickCancel", "눌러서 취소")).Append("</size>");

            Bind(_jobRows[i], new RowInfo { kind = RowKind.Job, job = job }, _sb.ToString(), true, null);
        }
    }

    private void RenderOutput()
    {
        List<ItemStack> output = _workshop.State.Output.Items;
        EnsureRows(_outputRows, _outputRoot, output.Count);

        for (int i = 0; i < _outputRows.Count; i++)
        {
            bool used = i < output.Count;
            _outputRows[i].gameObject.SetActive(used);
            if (!used) continue;

            ItemStack stack = output[i];
            ItemDataSO data = stack.Resolve();

            _sb.Clear();
            _sb.Append(data != null ? data.DisplayName : $"#{stack.itemId}");
            if (stack.count > 1) _sb.Append(" ×").Append(stack.count);
            string summary = ItemStatSheet.UpgradeSummary(stack.ResolveInstance() as WeaponItemInstance);
            if (!string.IsNullOrEmpty(summary)) _sb.Append("  <size=80%>").Append(summary).Append("</size>");

            Bind(_outputRows[i], new RowInfo { kind = RowKind.Output, index = i }, _sb.ToString(), true, null);
        }

        if (_buttonCollectAll != null) _buttonCollectAll.interactable = output.Count > 0;
    }

    #endregion

    #region 누르기

    private void HandleClick(UnityEngine.UI.Button row)
    {
        if (!_info.TryGetValue(row, out RowInfo info)) return;

        _message = null;
        Inventory personal = Personal;

        switch (info.kind)
        {
            case RowKind.Weapon:
                _selected = info.entry.stack.instanceId;
                _pickSlot = ModuleSlotType.None;
                _hover = null;
                break;

            case RowKind.Slot:
                if (info.module != null)
                {
                    if (!Workshop.DetachModule(info.entry.Host, info.slot, personal, out string reason)) _message = reason;
                    _hover = null;
                }
                else _pickSlot = _pickSlot == info.slot ? ModuleSlotType.None : info.slot;
                break;

            case RowKind.Candidate:
                if (Workshop.AttachModule(info.entry.Host, info.module, personal, out string attachReason)) _pickSlot = ModuleSlotType.None;
                else _message = attachReason;
                _hover = null;
                break;

            case RowKind.Upgrade:
                if (info.entry.OnMecha) { _message = Localization.Get("ui.workshop.onMecha", "기체에서 내려야 개량"); break; }
                if (!BaseCommands.Run(BaseCommands.At(BaseCommandType.WorkshopStart, _workshop, info.upgrade.Id, info.entry.storageIndex, info.entry.stack.itemId), out string upgradeReason)) _message = upgradeReason;
                else _selected = 0;
                _hover = null;
                break;

            case RowKind.Job:
                int jobIndex = _workshop.State != null ? _workshop.State.Jobs.IndexOf(info.job) : -1;
                if (!BaseCommands.Run(BaseCommands.At(BaseCommandType.WorkshopCancel, _workshop, info.job.upgradeId, jobIndex), out string cancelReason) && BaseCommands.IsRemote) _message = cancelReason;
                break;

            case RowKind.Output:
                Collect(info.index);
                return;
        }

        if (_message != null) Toast.Warn(_message);
        Render();
    }

    private void HandleHover(UIHover hover, bool entered)
    {
        UnityEngine.UI.Button row = hover != null ? hover.GetComponent<UnityEngine.UI.Button>() : null;
        RowInfo info = row != null && _info.TryGetValue(row, out RowInfo found) ? found : null;

        if (entered && info != null && (info.kind == RowKind.Candidate || info.kind == RowKind.Upgrade || info.kind == RowKind.Slot)) _hover = info;
        else if (!entered && _hover == info) _hover = null;
        else return;

        if (IsShown) RenderStats(Selected());
    }

    private void Collect(int index)
    {
        _message = BaseCommands.Run(BaseCommands.Take(_workshop, index), out string reason) ? null : BaseCommands.IsRemote ? reason : Localization.Get("ui.fab.storageFull", "창고가 가득 찼습니다");
        Render();
    }

    #endregion

    private void Bind(UnityEngine.UI.Button row, RowInfo info, string label, bool interactable, IReadOnlyList<ItemAmount> cost)
    {
        _info[row] = info;
        row.interactable = interactable;

        TextMeshProUGUI text = row.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text != null)
        {
            text.text = label;
            text.color = interactable ? _textColor : UIPaletteSO.Current.textDim;
        }

        CostStrip strip = row.GetComponentInChildren<CostStrip>(true);
        if (strip != null)
        {
            if (cost != null) strip.Set(cost, Wallet);
            else strip.Clear();
        }
    }

    private void EnsureRows(List<UnityEngine.UI.Button> rows, RectTransform root, int count)
    {
        if (_rowTemplate == null || root == null) return;

        while (rows.Count < count)
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, root);
            row.gameObject.SetActive(true);
            row.onClick.AddListener(() => HandleClick(row));

            UIHover hover = row.GetComponent<UIHover>();
            if (hover != null) hover.OnHoverEvent += HandleHover;

            rows.Add(row);
        }
    }
}
