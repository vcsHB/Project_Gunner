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
/// | 오른쪽 탭 | 지역 정보(위협·다음 변동까지·특수 부품 계열·탐사도·밝힌 곳 미리보기) / 의뢰(자리만 — 의뢰는 다음 조각) |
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
    [SerializeField] private TextMeshProUGUI _textContracts;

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
    private bool _contractsTab;
    private float _nextTick;

    protected override void Awake()
    {
        base.Awake();

        if (_planetInput != null)
        {
            _planetInput.OnDragEvent += HandleDrag;
            _planetInput.OnClickEvent += HandleClick;
        }

        if (_tabInfo != null) _tabInfo.onClick.AddListener(() => SetTab(false));
        if (_tabContracts != null) _tabContracts.onClick.AddListener(() => SetTab(true));
        if (_buttonSetDestination != null) _buttonSetDestination.onClick.AddListener(SetDestination);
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
        SetTab(_contractsTab);
        RefreshLocalization();
    }

    protected override void OnHide()
    {
        if (_planet != null) _planet.SetVisible(false);
    }

    protected override void RefreshLocalization()
    {
        if (_frame != null) _frame.Title = Localization.Get("ui.planet.title", "행성 지도");
        if (_textContracts != null) _textContracts.text = Localization.Get("ui.planet.contractsSoon", "받을 수 있는 의뢰가 없습니다");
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

    private void SetTab(bool contracts)
    {
        _contractsTab = contracts;
        if (_infoRoot != null) _infoRoot.SetActive(!contracts);
        if (_contractsRoot != null) _contractsRoot.SetActive(contracts);
        if (_tabInfo != null) _tabInfo.interactable = contracts;
        if (_tabContracts != null) _tabContracts.interactable = !contracts;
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
                : $"<color=#{UIPaletteSO.Hex(palette.textDim)}>{Localization.Get("ui.planet.locked", "잠김")}</color>";
            string state = region == destination ? $"<color=#{UIPaletteSO.Hex(palette.accent)}>{Localization.Get("ui.planet.destination", "목적지")}</color>" : string.Empty;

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
            sb.Append(Localization.Get("ui.planet.lockedLong", "아직 갈 수 없는 지역입니다"));
            _textBody.text = sb.ToString();
            return;
        }

        long now = WorldClock.NowMs;
        int minutes = Mathf.Max(1, Mathf.CeilToInt((RegionThreat.NextChangeMs(now) - now) / 60000f));
        sb.Append(ThreatText(_viewed)).Append("   ")
          .Append(Localization.Format("ui.planet.nextChange", "{0}분 뒤 변동", minutes)).Append('\n');
        sb.Append(ThreatEffectText(RegionThreat.Of(_viewed, now))).Append("\n\n");

        sb.Append(Localization.Get("ui.planet.salvage", "특수 부품")).Append("  ");
        IReadOnlyList<SalvageFamilyType> families = _viewed.SalvageFamilies;
        for (int i = 0; i < families.Count; i++)
        {
            if (i > 0) sb.Append(" · ");
            sb.Append(FamilyName(families[i]));
        }
        if (families.Count == 0) sb.Append('-');

        sb.Append('\n').Append(Localization.Get("ui.planet.explored", "탐사")).Append("  ").Append(ExploreText(_viewed));
        _textBody.text = sb.ToString();
    }

    private void RenderDestination()
    {
        RegionDataSO destination = BaseState.Current.SelectedRegion;
        if (_textDestination != null)
            _textDestination.text = Localization.Format("ui.planet.destinationLine", "목적지: {0}", destination != null ? destination.DisplayName : "-");

        if (_buttonSetDestination != null)
            _buttonSetDestination.interactable = _viewed != null && _viewed.IsOpen && _viewed != destination;
    }

    // 밝힌 칸만 타일 색, 나머지는 어둡게. 지역을 바꿀 때·창을 열 때 다시 그린다(필드에서 밝힌 것이 기지 저장에 남아 있다).
    private void RenderPreview()
    {
        MapDataSO map = _viewed != null && _viewed.IsOpen ? _viewed.Map : null;
        RegionRecord record = map != null ? BaseState.Current.Regions.Find(_viewed.Id) : null;
        bool fresh = record != null && record.width == map.Width && record.height == map.Height;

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

    // ── 글 ──

    public static string ThreatText(RegionDataSO region)
    {
        int threat = RegionThreat.Of(region, WorldClock.NowMs);
        UIPaletteSO palette = UIPaletteSO.Current;
        Color color = threat >= 3 ? palette.bad : threat == 2 ? palette.warn : palette.good;
        return $"<color=#{UIPaletteSO.Hex(color)}>{Localization.Get("ui.planet.threat", "위협")} {threat}</color>";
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

    private static string FamilyName(SalvageFamilyType family) => family switch
    {
        SalvageFamilyType.Weapon => Localization.Get("ui.salvage.weapon", "무기"),
        SalvageFamilyType.Propulsion => Localization.Get("ui.salvage.propulsion", "추진"),
        SalvageFamilyType.Core => Localization.Get("ui.salvage.core", "코어"),
        _ => family.ToString(),
    };
}
