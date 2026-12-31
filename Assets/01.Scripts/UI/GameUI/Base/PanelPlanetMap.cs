using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <b>행성 지도</b> — 출격 목적지 고르기. 센터타워 창(격납고)의 목적지 줄에서 연다. 작업 창 자리(<see cref="UIWindowSlot.Work"/>).
///
/// | 구역 | 내용 |
/// |---|---|
/// | 왼쪽 목록 | 지역 전부(<see cref="RegionDatabaseSO"/>) — 이름 · 위협/탐사도 또는 "잠김" · 목적지 표시. <see cref="UIListRow"/> |
/// | 가운데 | 3D 행성(<see cref="PlanetView"/>, RawImage) — 끌어 돌리기, 눌러 고르기. 고르면 그 지역이 앞으로 돈다 |
/// | 오른쪽 탭 | 지역 정보(위협·다음 변동까지·특수 부품 계열·탐사도·밝힌 곳 미리보기) / 의뢰(받은 것 위·제안 아래, 고르면 그 지역이 앞으로, 받기·포기, 평판) / 지원(<see cref="PlanetSupportTab"/>) / 게이트(<see cref="PlanetGateTab"/>). 목적지 버튼은 정보 탭에서만 |
/// | 아래 | 목적지 줄 + "목적지로 정하기"(열린 지역만) |
///
/// 고르기(보기)와 목적지(<see cref="RegionState.selectedId"/>, 기지 저장)는 다르다 — 정하기를 눌러야 목적지가 바뀐다. 출격은 격납고 창에서.
/// 행성은 창이 처음 열릴 때 만들고, 닫히면 카메라를 끈다.
/// </summary>
public class PanelPlanetMap : UIPanelBase
{
    [SerializeField] private UIWindowFrame _frame;

    [Header("목록")]
    [SerializeField] private UIListRow _rowTemplate;
    [SerializeField] private RectTransform _rowRoot;

    [Header("행성")]
    [SerializeField] private RawImage _planetImage;
    [SerializeField] private PlanetViewport _planetInput;
    [SerializeField] private Material _planetMaterial;
    [SerializeField] private int _textureSize = 768;

    [Header("탭")]
    [SerializeField] private UnityEngine.UI.Button _tabInfo;
    [SerializeField] private UnityEngine.UI.Button _tabContracts;
    [SerializeField] private GameObject _infoRoot;
    [SerializeField] private GameObject _contractsRoot;
    [SerializeField] private UnityEngine.UI.Button _tabSupport;
    [SerializeField] private PlanetSupportTab _support;
    [SerializeField] private UnityEngine.UI.Button _tabGate;
    [SerializeField] private PlanetGateTab _gate;
    [Tooltip("의뢰 상세(평판 줄 포함).")]
    [SerializeField] private TextMeshProUGUI _textContracts;
    [SerializeField] private RectTransform _contractRowRoot;
    [SerializeField] private UnityEngine.UI.Button _buttonContract;
    [SerializeField] private TextMeshProUGUI _textContractButton;

    [Header("지역 정보")]
    [SerializeField] private TextMeshProUGUI _textName;
    [SerializeField] private TextMeshProUGUI _textBody;
    [SerializeField] private RawImage _preview;
    [SerializeField] private TextMeshProUGUI _textPreview;
    [Tooltip("미리보기 칸 색(mapColor). 필드 맵이 쓰는 것과 같은 타일 세트.")]
    [SerializeField] private MapTileSetSO _tileSet;

    [Header("목적지")]
    [SerializeField] private TextMeshProUGUI _textDestination;
    [SerializeField] private UnityEngine.UI.Button _buttonSetDestination;

    private static readonly Color32 HiddenCell = new(10, 11, 14, 255);
    private const float TickInterval = 1f;

    private readonly List<UIListRow> _rows = new();
    private PlanetView _planet;
    private RegionDataSO _viewed;
    private Texture2D _previewTexture;
    private const int TabInfo = 0, TabContracts = 1, TabSupport = 2, TabGate = 3;
    private int _tab;
    private readonly List<UIListRow> _contractRows = new();
    private readonly List<ContractDataSO> _shownContracts = new();
    private readonly List<ContractDataSO> _offerBuffer = new();
    private ContractDataSO _pickedContract;
    private float _nextTick;

    protected override void Awake()
    {
        // 이 창 프리팹은 따로 관리한다(커밋 제외) — 종류는 코드에서 정한다.
        SetKind(UIWindowKind.Modal, overModal: false);
        base.Awake();

        if (_planetInput != null)
        {
            _planetInput.OnDragEvent += HandleDrag;
            _planetInput.OnClickEvent += HandleClick;
        }

        if (_tabInfo != null) _tabInfo.onClick.AddListener(() => SetTab(TabInfo));
        if (_tabContracts != null) _tabContracts.onClick.AddListener(() => SetTab(TabContracts));
        if (_tabSupport != null) _tabSupport.onClick.AddListener(() => SetTab(TabSupport));
        if (_tabGate != null) _tabGate.onClick.AddListener(() => SetTab(TabGate));
        if (_buttonSetDestination != null) _buttonSetDestination.onClick.AddListener(SetDestination);
        if (_buttonContract != null) _buttonContract.onClick.AddListener(HandleContractButton);
    }

    private void OnDestroy()
    {
        if (_planet != null) Destroy(_planet.gameObject);
        if (_previewTexture != null) Destroy(_previewTexture);
    }

    protected override void OnShow()
    {
        if (_planet == null && _planetMaterial != null)
        {
            _planet = PlanetView.Create(_planetMaterial, _textureSize);
            if (_planetImage != null) _planetImage.texture = _planet.Texture;
        }

        if (_planet != null) _planet.SetVisible(true);

        RegionDataSO destination = BaseState.Current.SelectedRegion;
        View(destination != null ? destination : FirstRegion(), focus: true);
        SetTab(_tab);
        RefreshLocalization();
    }

    protected override void OnHide()
    {
        if (_planet != null) _planet.SetVisible(false);
    }

    protected override void RefreshLocalization()
    {
        if (_frame != null) _frame.Title = Localization.Get("ui.planet.title", "행성 지도");
    }

    private void Update()
    {
        if (!IsShown || Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + TickInterval;
        Render();
    }

    private static RegionDataSO FirstRegion()
    {
        RegionDatabaseSO db = RegionDatabaseSO.Instance;
        return db != null && db.Regions.Count > 0 ? db.Regions[0] : null;
    }

    private void HandleDrag(Vector2 delta)
    {
        if (_planet != null) _planet.Drag(delta);
    }

    private void HandleClick(Vector2 viewport)
    {
        if (_planet == null) return;
        RegionDataSO region = _planet.Pick(viewport);
        if (region != null) View(region, focus: true);
    }

    private void HandleRowClicked(UIListRow row) => View(row.Payload as RegionDataSO, focus: true);

    private void View(RegionDataSO region, bool focus)
    {
        _viewed = region;
        if (_planet != null)
        {
            _planet.Select(region);
            if (focus) _planet.Focus(region);
        }

        RenderPreview();
        Render();
    }

    private void SetTab(int tab)
    {
        _tab = tab;
        if (_infoRoot != null) _infoRoot.SetActive(tab == TabInfo);
        if (_contractsRoot != null) _contractsRoot.SetActive(tab == TabContracts);
        if (_support != null) _support.gameObject.SetActive(tab == TabSupport);
        if (_gate != null) _gate.gameObject.SetActive(tab == TabGate);
        // 목적지 버튼은 패널 오른쪽 아래 — 다른 탭의 버튼 줄과 겹친다.
        if (_buttonSetDestination != null) _buttonSetDestination.gameObject.SetActive(tab == TabInfo);
        if (_tabInfo != null) _tabInfo.interactable = tab != TabInfo;
        if (_tabContracts != null) _tabContracts.interactable = tab != TabContracts;
        if (_tabSupport != null) _tabSupport.interactable = tab != TabSupport;
        if (_tabGate != null) _tabGate.interactable = tab != TabGate;
        if (tab == TabContracts) RenderContracts();
        if (tab == TabSupport && _support != null) _support.Render();
        if (tab == TabGate && _gate != null) _gate.Render();
    }

    private void SetDestination()
    {
        if (_viewed == null || !_viewed.IsOpen) return;

        BaseState.Current.Regions.selectedId = _viewed.Id;
        Toast.Show(Localization.Format("ui.planet.destinationSet", "목적지: {0}", _viewed.DisplayName));
        Render();
    }

    // ── 그리기 ──

    private void Render()
    {
        _nextTick = Time.unscaledTime + TickInterval;
        RenderList();
        RenderInfo();
        RenderDestination();
        if (_tab == TabContracts) RenderContracts();
        if (_tab == TabSupport && _support != null) _support.Render();
        if (_tab == TabGate && _gate != null) _gate.Render();
    }

    private void RenderList()
    {
        RegionDatabaseSO db = RegionDatabaseSO.Instance;
        int count = db != null ? db.Regions.Count : 0;
        UIListRow.EnsureRows(_rows, _rowTemplate, _rowRoot, count, HandleRowClicked);

        RegionDataSO destination = BaseState.Current.SelectedRegion;
        UIPaletteSO palette = UIPaletteSO.Current;
        for (int i = 0; i < count; i++)
        {
            RegionDataSO region = db.Regions[i];
            _rows[i].Payload = region;

            string sub = region.IsOpen
                ? $"{ThreatText(region)}  ·  {Localization.Get("ui.planet.explored", "탐사")} {ExploreText(region)}"
                : $"<color=#{UIPaletteSO.Hex(palette.textDim)}>{(ProjectService.IsRevealed(region.Id) ? Localization.Get("ui.planet.revealed", "좌표 확보 · 지형 자료 없음") : Localization.Get("ui.planet.locked", "잠김"))}</color>";
            string state = region == destination ? $"<color=#{UIPaletteSO.Hex(palette.accent)}>{Localization.Get("ui.planet.destination", "목적지")}</color>" : string.Empty;
            if (BaseState.Current.HasSite(region.Id))
            {
                string captured = $"<color=#{UIPaletteSO.Hex(palette.good)}>{Localization.Get("ui.planet.captured", "확보")}</color>";
                state = state.Length > 0 ? $"{captured} · {state}" : captured;
            }

            _rows[i].Set(null, region.DisplayName, sub, state, region == _viewed);
        }
    }

    private void RenderInfo()
    {
        if (_viewed == null)
        {
            if (_textName != null) _textName.text = string.Empty;
            if (_textBody != null) _textBody.text = string.Empty;
            return;
        }

        if (_textName != null) _textName.text = _viewed.DisplayName;
        if (_textBody == null) return;

        StringBuilder sb = new();
        sb.Append(_viewed.Description).Append("\n\n");

        if (!_viewed.IsOpen)
        {
            sb.Append(LockedText(_viewed));
            _textBody.text = sb.ToString();
            return;
        }

        long now = WorldClock.NowMs;
        int minutes = Mathf.Max(1, Mathf.CeilToInt((RegionThreat.NextChangeMs(now) - now) / 60000f));
        sb.Append(ThreatText(_viewed)).Append("   ")
          .Append(Localization.Format("ui.planet.nextChange", "{0}분 뒤 변동", minutes)).Append('\n');
        sb.Append(ThreatEffectText(RegionThreat.Of(_viewed, now))).Append("\n\n");

        sb.Append(Localization.Get("ui.planet.salvageMain", "주로 나오는 특수 부품")).Append("  ").Append(FamiliesText(_viewed));

        sb.Append('\n').Append(Localization.Get("ui.planet.explored", "탐사")).Append("  ").Append(ExploreText(_viewed));

        SiteState site = BaseState.Current.FindSite(_viewed.Id);
        if (site != null) sb.Append("\n\n").Append(SiteText(site));
        _textBody.text = sb.ToString();
    }

    /// <summary>확보 지역 기지 요약(C-7) — 창고 칸·건물 수·습격 시계(그 터에 있을 때만 흐름).</summary>
    public static string SiteText(SiteState site)
    {
        StringBuilder sb = new();
        sb.Append(Localization.Get("ui.planet.siteHeader", "확보 지역 기지")).Append('\n');
        sb.Append(Localization.Format("ui.planet.siteStorage", "창고 {0}/{1}칸", site.Storage.UsedSlots, site.Storage.Capacity)).Append("   ");
        sb.Append(Localization.Format("ui.planet.siteBuildings", "건물 {0}", site.Buildings.Count)).Append('\n');

        long interval = RaidDirector.Current != null ? RaidDirector.Current.IntervalMs : 0L;
        if (interval > 0)
        {
            int minutes = Mathf.Max(1, Mathf.CeilToInt((interval - site.Raid.clockMs) / 60000f));
            sb.Append(Localization.Format("ui.planet.siteRaid", "습격까지 {0}분 — 그 지역에 있을 때만 흐름", minutes));
        }
        return sb.ToString();
    }

    private void RenderDestination()
    {
        RegionDataSO destination = BaseState.Current.SelectedRegion;
        if (_textDestination != null)
            _textDestination.text = destination != null && destination.SalvageFamilies.Count > 0
                ? Localization.Format("ui.planet.destinationLineLoot", "목적지: {0} · 주로 {1} 부품", destination.DisplayName, FamiliesText(destination))
                : Localization.Format("ui.planet.destinationLine", "목적지: {0}", destination != null ? destination.DisplayName : "-");

        if (_buttonSetDestination != null)
            _buttonSetDestination.interactable = _viewed != null && _viewed.IsOpen && _viewed != destination;
    }

    // 밝힌 칸만 타일 색, 나머지는 어둡게. 지역을 바꿀 때·창을 열 때 다시 그린다(필드에서 밝힌 것이 기지 저장에 남아 있다).
    private void RenderPreview()
    {
        MapDataSO map = _viewed != null && _viewed.IsOpen ? _viewed.Map : null;
        RegionRecord record = map != null ? BaseState.Current.Regions.Find(_viewed.Id) : null;
        bool fresh = record != null && record.Matches(map);

        if (_preview != null) _preview.enabled = map != null;
        if (_textPreview != null)
        {
            _textPreview.gameObject.SetActive(map == null || !fresh || record.seenCount == 0);
            _textPreview.text = map == null
                ? Localization.Get("ui.planet.previewLocked", "정보 없음")
                : Localization.Get("ui.planet.previewNone", "아직 밝힌 곳이 없습니다");
        }
        if (map == null || _preview == null) return;

        if (_previewTexture == null || _previewTexture.width != map.Width || _previewTexture.height != map.Height)
        {
            if (_previewTexture != null) Destroy(_previewTexture);
            _previewTexture = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "RegionPreview" };
        }

        Color32[] pixels = new Color32[map.Width * map.Height];
        byte[] terrain = map.Terrain;
        for (int i = 0; i < pixels.Length; i++)
        {
            MapTileSetSO.Entry entry = fresh && record.IsSeen(i) && _tileSet != null ? _tileSet.Find((TerrainType)terrain[i]) : null;
            pixels[i] = entry != null ? (Color32)entry.mapColor : HiddenCell;
        }

        _previewTexture.SetPixels32(pixels);
        _previewTexture.Apply(false);
        _preview.texture = _previewTexture;

        // 칸 비율 유지 — 미리보기 틀 안에 맞춘다.
        AspectRatioFitter fitter = _preview.GetComponent<AspectRatioFitter>();
        if (fitter != null) fitter.aspectRatio = map.Width / (float)map.Height;
    }

    // ── 의뢰 ──

    private void RenderContracts()
    {
        ContractState state = ContractService.State;
        _shownContracts.Clear();
        if (state != null)
        {
            ContractService.Offers(_offerBuffer); // Sync 포함 — 열린 메인이 받은 상태가 된다
            for (int i = 0; i < state.active.Count; i++)
            {
                ContractDataSO c = ContractDatabaseSO.Find(state.active[i].contractId);
                if (c != null) _shownContracts.Add(c);
            }
            _shownContracts.AddRange(_offerBuffer);
        }

        if (_pickedContract != null && !_shownContracts.Contains(_pickedContract)) _pickedContract = null;
        if (_pickedContract == null && _shownContracts.Count > 0) _pickedContract = _shownContracts[0];

        UIListRow.EnsureRows(_contractRows, _rowTemplate, _contractRowRoot, _shownContracts.Count, HandleContractClicked);
        UIPaletteSO palette = UIPaletteSO.Current;
        for (int i = 0; i < _shownContracts.Count; i++)
        {
            ContractDataSO c = _shownContracts[i];
            bool taken = state.IsActive(c.Id);
            _contractRows[i].Payload = c;
            string sub = $"{ContractService.KindName(c.Kind)} · {c.GiverName()} · {RegionName(ContractService.RegionOf(c))}";
            string mark = taken ? $"<color=#{UIPaletteSO.Hex(palette.accent)}>{Localization.Get("ui.contract.taken", "받음")}</color>" : string.Empty;
            _contractRows[i].Set(null, c.DisplayName, sub, mark, c == _pickedContract);
        }

        RenderContractDetail(state, palette);
    }

    private void RenderContractDetail(ContractState state, UIPaletteSO palette)
    {
        if (_textContracts == null) return;

        StringBuilder sb = new();
        sb.Append(Localization.Get("ui.contract.reputation", "평판")).Append("  ")
          .Append(ReputationText(ContractFactionType.Frontier, state, palette)).Append("   ")
          .Append(ReputationText(ContractFactionType.Consortium, state, palette)).Append("\n\n");

        int count = state != null ? state.active.Count : 0;
        if (_pickedContract == null)
        {
            sb.Append(Localization.Get("ui.planet.contractsNone", "받을 수 있는 의뢰가 없습니다"));
            _textContracts.text = sb.ToString();
            SetContractButton(null, false);
            return;
        }

        ContractDataSO c = _pickedContract;
        ActiveContract active = state.Find(c.Id);
        string dim = UIPaletteSO.Hex(palette.textDim);

        sb.Append("<b>").Append(c.DisplayName).Append("</b>\n");
        sb.Append($"<color=#{dim}>{ContractService.KindName(c.Kind)} · {c.GiverName()}</color>\n");
        if (!string.IsNullOrEmpty(c.Description)) sb.Append(c.Description).Append('\n');
        sb.Append('\n').Append(Localization.Get("ui.contract.goal", "목표")).Append("  ").Append(ContractService.ObjectiveText(c, active)).Append('\n');

        sb.Append(Localization.Get("ui.contract.reward", "보상")).Append("  ");
        bool anyReward = false;
        for (int i = 0; i < c.Rewards.Count; i++)
        {
            if (!c.Rewards[i].IsValid) continue;
            if (anyReward) sb.Append(" · ");
            sb.Append(c.Rewards[i].item.DisplayName).Append(" ×").Append(c.Rewards[i].count);
            anyReward = true;
        }
        if (!anyReward) sb.Append('-');
        sb.Append('\n');

        // 메인처럼 평판이 움직이지 않는 의뢰는 줄을 뺀다.
        bool moves = c.Faction != ContractFactionType.None && (c.Reputation != 0 || c.RivalPenalty != 0);
        if (moves && c.Anonymous)
            sb.Append($"<color=#{dim}>{Localization.Get("ui.contract.repHidden", "평판 — 누구의 의뢰인지 알 수 없습니다")}</color>");
        else if (moves)
        {
            sb.Append(Localization.Get("ui.contract.reputation", "평판")).Append("  ")
              .Append($"<color=#{UIPaletteSO.Hex(palette.good)}>{c.Faction.DisplayName()} +{c.Reputation}</color>");
            if (c.RivalPenalty > 0)
                sb.Append("  ").Append($"<color=#{UIPaletteSO.Hex(palette.bad)}>{c.Faction.Rival().DisplayName()} -{c.RivalPenalty}</color>");
        }

        sb.Append("\n\n").Append($"<color=#{dim}>{Localization.Format("ui.contract.slots", "받은 의뢰 {0}/{1}", count, ContractState.MaxActive)}</color>");
        _textContracts.text = sb.ToString();
        SetContractButton(c, active != null);
    }

    private void SetContractButton(ContractDataSO c, bool taken)
    {
        if (_buttonContract == null) return;

        bool show = c != null && c.Kind != ContractKindType.Main;
        _buttonContract.gameObject.SetActive(show);
        if (!show) return;

        _buttonContract.interactable = taken || ContractService.AcceptBlockReason(c) == null;
        if (_textContractButton != null)
            _textContractButton.text = taken ? Localization.Get("ui.contract.abandon", "포기") : Localization.Get("ui.contract.accept", "받기");
    }

    private void HandleContractClicked(UIListRow row)
    {
        _pickedContract = row.Payload as ContractDataSO;
        RegionDataSO region = _pickedContract != null ? RegionDatabaseSO.Find(ContractService.RegionOf(_pickedContract)) : null;
        if (region != null && region != _viewed) View(region, focus: true);
        else RenderContracts();
    }

    private void HandleContractButton()
    {
        ContractDataSO c = _pickedContract;
        ContractState state = ContractService.State;
        if (c == null || state == null) return;

        if (state.IsActive(c.Id))
        {
            if (BaseCommands.Run(BaseCommands.Global(BaseCommandType.ContractAbandon, c.Id), out _)) Toast.Show(Localization.Format("ui.contract.abandoned", "의뢰 포기 — {0}", c.DisplayName));
        }
        else
        {
            string reason = ContractService.AcceptBlockReason(c);
            if (reason != null) { Toast.Warn(reason); return; }
            if (BaseCommands.Run(BaseCommands.Global(BaseCommandType.ContractAccept, c.Id), out reason)) Toast.Show(Localization.Format("ui.contract.accepted", "의뢰 수락 — {0}", c.DisplayName));
            else if (BaseCommands.IsRemote && reason != null) Toast.Warn(reason);
        }

        RenderContracts();
    }

    private static string ReputationText(ContractFactionType faction, ContractState state, UIPaletteSO palette)
    {
        int value = state != null ? state.Reputation(faction) : 0;
        Color color = value > 0 ? palette.good : value < 0 ? palette.bad : palette.text;
        return $"{faction.DisplayName()} <color=#{UIPaletteSO.Hex(color)}>{(value > 0 ? "+" : "")}{value}</color>";
    }

    private static string RegionName(int regionId)
    {
        RegionDataSO region = RegionDatabaseSO.Find(regionId);
        return region != null ? region.DisplayName : Localization.Get("contract.anywhere", "아무 지역");
    }

    // ── 글 ──

    public static string ThreatText(RegionDataSO region)
    {
        int threat = RegionThreat.Of(region, WorldClock.NowMs);
        UIPaletteSO palette = UIPaletteSO.Current;
        Color color = threat >= 3 ? palette.bad : threat == 2 ? palette.warn : palette.good;
        return $"<color=#{UIPaletteSO.Hex(color)}>{Localization.Get("ui.planet.threat", "위협")} {threat}</color>";
    }

    /// <summary>잠긴 까닭 — 전진 게이트가 아직 / 밝혔지만 맵 없음 / 그냥 맵 없음.</summary>
    private static string LockedText(RegionDataSO region)
    {
        if (!ProjectService.IsReachable(region.Id))
            return Localization.Get("ui.planet.lockedGate", "전진 게이트를 더 지어야 갈 수 있는 지역입니다");
        if (ProjectService.IsRevealed(region.Id))
            return Localization.Get("ui.planet.lockedRevealed", "게이트로 좌표를 밝혔지만 아직 지형 자료가 없습니다");
        return Localization.Get("ui.planet.lockedLong", "아직 갈 수 없는 지역입니다");
    }

    private static string ThreatEffectText(int threat)
    {
        if (threat <= RegionThreat.Min) return Localization.Get("ui.planet.threat1", "평소 전력");
        return Localization.Format("ui.planet.threatUp", "적 수 늘어남 · 체력 +{0}% · 피해 +{1}% · 무기 개량 {2}단계 · 특수 부품 등급 +{3}",
            Mathf.RoundToInt(RegionThreat.HealthBonus(threat) * 100f), Mathf.RoundToInt(RegionThreat.DamageBonus(threat) * 100f),
            RegionThreat.UpgradeLevels(threat), threat - RegionThreat.Min);
    }

    private static string ExploreText(RegionDataSO region)
    {
        int permille = BaseState.Current.Regions.ExplorePermille(region.Id);
        return $"{permille / 10}.{permille % 10}%";
    }

    private static string FamiliesText(RegionDataSO region)
    {
        IReadOnlyList<SalvageFamilyType> families = region.SalvageFamilies;
        if (families.Count == 0) return "-";
        StringBuilder sb = new();
        for (int i = 0; i < families.Count; i++)
        {
            if (i > 0) sb.Append('·');
            sb.Append(FamilyName(families[i]));
        }
        return sb.ToString();
    }

    private static string FamilyName(SalvageFamilyType family) => family switch
    {
        SalvageFamilyType.Weapon => Localization.Get("ui.salvage.weapon", "무기"),
        SalvageFamilyType.Propulsion => Localization.Get("ui.salvage.propulsion", "추진"),
        SalvageFamilyType.Core => Localization.Get("ui.salvage.core", "코어"),
        _ => family.ToString(),
    };
}
