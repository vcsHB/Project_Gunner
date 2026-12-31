using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주둔지 창과 필드 지도를 <b>처음 쓸 때 만든다</b>. 씬·캔버스 프리팹에 미리 두지 않는다.
/// 프리팹은 <c>Resources/UI/Base/{타입 이름}</c>. 캔버스 프리팹(MainCanvas/GameCanvas)에 하나 — 필드에서는 지도 둘만 만든다.
///
/// | 계기 | 만드는 것 | 놓아주기 |
/// |---|---|---|
/// | 주둔지에 들어옴 + 지난 판 결과가 있음 | <see cref="PanelRunResult"/> | 닫히면 |
/// | 조립기 열기(E·지휘 모드에서 누름) | <see cref="PanelAssembly"/> | 닫히면 |
/// | 지휘 모드에서 기체를 처음 누름 | <see cref="PopupMechaInfo"/> | 씬 동안 둔다 |
/// | 지휘 모드에서 센터타워를 처음 누름 | <see cref="PopupCenterTower"/> | 씬 동안 둔다 |
/// | 건설 모드 처음 켜짐 | <see cref="PanelBuild"/> + <see cref="PopupBuildingInfo"/> | 씬 동안 둔다 |
/// | 제작소 처음 열기(E·건물 창 버튼) | <see cref="PanelFabricator"/> | 씬 동안 둔다 |
/// | 작업장 처음 열기 | <see cref="PanelWorkshop"/> | 씬 동안 둔다 |
/// | 연구소 처음 열기 | <see cref="PanelResearch"/> | 씬 동안 둔다 |
/// | 센터타워 창 "작업 현황" 처음 누름 | <see cref="PanelBaseTasks"/> | 씬 동안 둔다 |
/// | 주둔지에 들어옴 | HUD — <see cref="HudBaseResources"/>·<see cref="HudMinimap"/>(창이 아님, <c>Resources/UI/Base/Hud*</c>) | 씬 동안 |
/// | 미니맵 누름·M | <see cref="PanelBaseMap"/> | 씬 동안 둔다 |
/// | 필드에 들어옴(맵이 있음) | <see cref="HudFieldMinimap"/> | 씬 동안 |
/// | 필드 미니맵 누름·M | <see cref="PanelFieldMap"/> | 씬 동안 둔다 |
/// | 주둔지·필드 | HUD <see cref="HudMapPings"/> · 지도 휠클릭 → <see cref="PopupMapPing"/> | 씬 동안 |
///
/// <b>메모리</b> —
/// <list type="bullet">
/// <item>프리팹은 만들 때만 읽고 들고 있지 않는다. 인스턴스만 쥔다</item>
/// <item>놓아줄 창(<see cref="UIPanelBase.ReleaseWhenHidden"/>)은 닫힘이 화면까지 끝나면(<see cref="UIPanelBase.OnHideCompletedEvent"/>) 인스턴스를 없앤다</item>
/// <item>읽어 둔 프리팹 에셋은 <b>씬이 바뀔 때</b> 유니티가 거둔다(Single 로드 = 안 쓰는 에셋 정리). 창을 닫을 때마다
///   <c>Resources.UnloadUnusedAssets</c>를 부르지 않는다 — 전체를 훑어 끊김이 생긴다</item>
/// <item>자주 여닫는 창은 씬 동안 둔다 — 매번 만들면 할당·GC가 더 비싸다</item>
/// </list>
///
/// 창은 자기 구독을 Awake에서 한다. 만들게 한 이벤트는 이미 지나갔으므로 여기서 대신 연다.
/// 실행 순서 -50 — 건설 컨트롤러의 Start(지휘 모드 켜기)보다 먼저 듣고 있어야 건설 창이 함께 뜬다.
/// 나중에 Addressables로 옮기면 <see cref="Get{T}"/>·<see cref="Release"/>만 바뀐다(핸들을 쥐고 Release).
/// </summary>
[DefaultExecutionOrder(-50)]
public class GarrisonUILoader : MonoBehaviour
{
    public const string Folder = "UI/Base/";

    [Tooltip("창을 둘 부모(GameCanvas/WindowLayer). 비우면 이 오브젝트.")]
    [SerializeField] private RectTransform _parent;

    [Tooltip("HUD(Hud*)를 둘 부모(GameCanvas/HudLayer). 비우면 창 부모.")]
    [SerializeField] private RectTransform _hudParent;

    private readonly Dictionary<Type, UIPanelBase> _loaded = new();

    public static GarrisonUILoader Current { get; private set; }
    private BuildPlacementController _controller;

    private void Awake()
    {
        Current = this;
        Fabricator.OnOpenRequestedEvent += HandleFabricatorOpen;
        Workshop.OnOpenRequestedEvent += HandleWorkshopOpen;
        ResearchLab.OnOpenRequestedEvent += HandleResearchOpen;
        AssemblyStation.OnOpenRequestedEvent += HandleAssemblyOpen;
    }

    private void Start()
    {
        BindController();
        FieldSiteHost.OnEnabledEvent += HandleSiteEnabled;

        if (SceneFlow.IsInBase) SpawnHud("HudBaseResources"); // 확보 지역도 — 그 터의 보관함
        if (SceneFlow.IsInCapturedRegion) SpawnHud("HudRaid"); // 확보 지역 습격(C-5)
        if (SceneFlow.IsInGarrison)
        {
            SpawnHud("HudMinimap");
            SpawnHud("HudRaid");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SpawnHud("HudNetDebug", true); // [개발] 협동 시험 — F8
#endif
        }
        else if (FieldMap.Current != null)
        {
            SpawnHud("HudFieldMinimap");
            SpawnHud("HudComms");
            SpawnHud("HudBoss");
            SpawnHud("HudHiveAlert");
            SpawnHud("HudKillStreak"); // 연속 처치 (R-2)
        }
        if (SceneFlow.IsInGarrison || FieldMap.Current != null)
        {
            SpawnHud("HudObjective"); // 목표 줄·화살표 / 주둔지 받은 의뢰
            SpawnHud("HudMapPings"); // 지도 핑 표식·가장자리 표시(U-4)
        }
        SpawnHud("HudTutorialComms", true); // 두 씬 다 — 안 돌면 스스로 숨는다. 창 위(PopupGroup) — 연구·제작 창을 연 채 17~19단계 글이 보이게

        if (SceneFlow.IsInGarrison && PanelRunResult.HasPending)
        {
            PanelRunResult result = Get<PanelRunResult>();
            if (result != null) result.Show();
        }
    }

    private void BindController()
    {
        if (_controller != null) return;

        _controller = BuildPlacementController.Current;
        if (_controller != null)
        {
            _controller.OnModeChangedEvent += HandleBuildMode;
            _controller.OnMechaSelectedEvent += HandleMechaSelected;
            _controller.OnRecordSelectedEvent += HandleRecordSelected;
        }
    }

    // 판 도중 확보(FieldSiteHost.Enable) — 건설 배치가 막 생겼다.
    private void HandleSiteEnabled()
    {
        if (_controller != null) return;

        BindController();
        SpawnHud("HudBaseResources");
        SpawnHud("HudRaid"); // 방어 중(Pending)엔 스스로 숨는다
    }

    private const string PopupLayerName = "PopupGroup";

    /// <param name="aboveWindows">창 층 위(GameCanvas/PopupGroup, 토스트 아래)에 둔다. 없으면 HUD 층.</param>
    private void SpawnHud(string name, bool aboveWindows = false)
    {
        GameObject prefab = Resources.Load<GameObject>(Folder + name);
        if (prefab == null) { Debug.LogWarning($"[GarrisonUILoader] Resources/{Folder}{name} 프리팹이 없습니다.", this); return; }

        Transform parent = _hudParent != null ? _hudParent : _parent != null ? _parent : transform;
        Transform popupLayer = aboveWindows && parent.parent != null ? parent.parent.Find(PopupLayerName) : null;
        if (popupLayer != null) parent = popupLayer;

        GameObject hud = Instantiate(prefab, parent, false);
        hud.name = prefab.name;
        if (popupLayer != null) hud.transform.SetAsLastSibling();
        else hud.transform.SetAsFirstSibling(); // 고정 HUD(PartHud)·창들 뒤에
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        FieldSiteHost.OnEnabledEvent -= HandleSiteEnabled;
        Fabricator.OnOpenRequestedEvent -= HandleFabricatorOpen;
        Workshop.OnOpenRequestedEvent -= HandleWorkshopOpen;
        ResearchLab.OnOpenRequestedEvent -= HandleResearchOpen;
        AssemblyStation.OnOpenRequestedEvent -= HandleAssemblyOpen;
        if (_controller != null)
        {
            _controller.OnModeChangedEvent -= HandleBuildMode;
            _controller.OnMechaSelectedEvent -= HandleMechaSelected;
            _controller.OnRecordSelectedEvent -= HandleRecordSelected;
        }

        foreach (UIPanelBase panel in _loaded.Values)
            if (panel != null) panel.OnHideCompletedEvent -= HandleHideCompleted;

        _loaded.Clear(); // 인스턴스는 캔버스와 같이 사라진다
    }

    private void HandleFabricatorOpen(Fabricator fabricator)
    {
        PanelFabricator panel = Get<PanelFabricator>();
        if (panel != null) panel.Open(fabricator);
    }

    private void HandleWorkshopOpen(Workshop workshop)
    {
        PanelWorkshop panel = Get<PanelWorkshop>();
        if (panel != null) panel.Open(workshop);
    }

    private void HandleResearchOpen(ResearchLab lab)
    {
        PanelResearch panel = Get<PanelResearch>();
        if (panel != null) panel.Open(lab);
    }

    private void HandleAssemblyOpen(AssemblyStation station)
    {
        PanelAssembly panel = Get<PanelAssembly>();
        if (panel != null) panel.Open(station);
    }

    // 기체 창은 처음 고를 때 만든다 — 만든 뒤에는 창이 스스로 듣는다.
    private void HandleMechaSelected(Player mecha)
    {
        if (mecha == null || IsLoaded<PopupMechaInfo>()) return;

        PopupMechaInfo popup = Get<PopupMechaInfo>();
        if (popup != null) popup.HandleSelected(mecha);
    }

    // 센터타워 창은 처음 타워를 누를 때 만든다 — 만든 뒤에는 창이 스스로 듣는다.
    private void HandleRecordSelected(BuildingRecord record)
    {
        if (!PopupCenterTower.IsTower(record) || IsLoaded<PopupCenterTower>()) return;

        PopupCenterTower popup = Get<PopupCenterTower>();
        if (popup != null) popup.HandleRecordSelected(record);
    }

    private void HandleBuildMode(bool active)
    {
        if (!active) return;

        bool first = !IsLoaded<PanelBuild>();
        PanelBuild build = Get<PanelBuild>();
        Get<PopupBuildingInfo>();

        // 이번 켜짐은 창이 생기기 전에 지나갔다.
        if (first && build != null) build.Show();
    }

    public bool IsLoaded<T>() where T : UIPanelBase => _loaded.TryGetValue(typeof(T), out UIPanelBase panel) && panel != null;

    /// <summary>그 창. 없으면 Resources에서 읽어 만든다. 프리팹이 없으면 null(경고).</summary>
    public T Get<T>() where T : UIPanelBase
    {
        if (_loaded.TryGetValue(typeof(T), out UIPanelBase existing) && existing != null) return (T)existing;

        string path = Folder + typeof(T).Name;
        T prefab = Resources.Load<T>(path);
        if (prefab == null)
        {
            Debug.LogWarning($"[GarrisonUILoader] Resources/{path} 프리팹이 없습니다.", this);
            return null;
        }

        Transform parent = _parent != null ? _parent : transform;
        T instance = Instantiate(prefab, parent, false);
        instance.name = prefab.name;
        instance.OnHideCompletedEvent += HandleHideCompleted;

        _loaded[typeof(T)] = instance;

        // 결과 화면은 주둔지에 들어오자마자 뜨고, 건설 창 등은 그 뒤에 만들어진다 — 늦게 만든 창이 결과를 덮지 않게.
        if (_loaded.TryGetValue(typeof(PanelRunResult), out UIPanelBase result) && result != null && result != instance && result.IsShown)
        {
            result.transform.SetAsLastSibling();
            UIBackdrop.MarkDirty();
        }

        return instance;
    }

    /// <summary>그 창을 없앤다. 다음에 쓸 때 다시 만든다.</summary>
    public void Release(UIPanelBase panel)
    {
        if (panel == null) return;

        panel.OnHideCompletedEvent -= HandleHideCompleted;
        if (_loaded.TryGetValue(panel.GetType(), out UIPanelBase current) && current == panel) _loaded.Remove(panel.GetType());

        Destroy(panel.gameObject);
    }

    private void HandleHideCompleted(UIPanelBase panel)
    {
        if (panel != null && !panel.IsShown && panel.ReleaseWhenHidden) Release(panel);
    }
}
