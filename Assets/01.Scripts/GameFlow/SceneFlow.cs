using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 주둔지 ↔ 필드. <b>씬을 바꾸는 곳은 여기 하나</b>다.
///
/// | 언제 | 부르는 것 | 탄 기체 |
/// |---|---|---|
/// | 출격구에 들어간다 | <see cref="Sortie"/> | 들고 간다 |
/// | 탈출에 성공한다 | <see cref="ReturnToGarrison"/>(true) | 들고 온다 — 손상·적재함 그대로 |
/// | 기체가 부서진다 | <see cref="ReturnToGarrison"/>(false) | 잃는다 |
///
/// 들고 가는 방법 — 떠나는 씬에서 기체를 기록(<see cref="MechaRecord"/>)으로 적고(<see cref="PlayerPilot.LeaveScene"/>),
/// 도착한 씬의 기체에 다시 입힌다(<see cref="PlayerPilot"/>가 씬이 열릴 때). 기체 오브젝트는 씬과 함께 사라진다.
/// 판 밖 상태(창고·격납고)는 조종권이 씬 밖(DontDestroyOnLoad)에서 들고 있다.
///
/// 타이틀(<see cref="TitleScene"/>, 빌드 첫 씬)에서는 <see cref="SaveSystem.Continue"/>·<see cref="SaveSystem.NewGame"/>로 주둔지에 들어오고,
/// 일시정지의 "타이틀로"가 <see cref="GoToTitle"/>로 나간다.
///
/// 맵 에디터(<see cref="MapEditorScene"/>)는 타이틀에서만 오간다(<see cref="OpenMapEditor"/>·<see cref="LeaveMapEditor"/>) — 판 상태 없음.
/// 에디터의 시험 출격(<see cref="TestSortie"/>)은 주둔지 없이 필드로 가고, 판이 끝나면(탈출·파괴·일시정지 "에디터로") <see cref="ReturnToMapEditor"/>.
///
/// 네 씬은 Build Settings에 있어야 한다.
/// </summary>
public static class SceneFlow
{
    public const string GarrisonScene = "GarrisonScene";
    public const string FieldScene = "IngameScene";
    public const string TitleScene = "TitleScene";
    public const string MapEditorScene = "MapEditorScene";

    /// <summary>씬을 여는 중. 두 번 눌러 두 번 넘어가지 않게.</summary>
    public static bool IsLoading { get; private set; }

    public static bool IsInGarrison => SceneManager.GetActiveScene().name == GarrisonScene;

    /// <summary>확보한 지역의 필드 — 그 지역 터(<see cref="SiteState"/>)가 켜져 있다(<see cref="FieldSiteHost"/>).</summary>
    public static bool IsInCapturedRegion
    {
        get
        {
            if (IsInGarrison) return false;
            FieldMap map = FieldMap.Current;
            return map != null && map.Region != null && map.Region.Id != SiteState.GarrisonId
                && BaseState.Current.ActiveSiteId == map.Region.Id && !BaseState.Current.ActiveSite.Pending;
        }
    }

    /// <summary>
    /// 기지 안 — 주둔지 또는 확보한 지역. 보관함·수리·기지 자원 표시처럼 "터가 있는 곳"이면 되는 것.
    /// 탑뷰 지휘·세워 둔 기체·튜토리얼처럼 주둔지 씬 자체에 매인 것은 <see cref="IsInGarrison"/>.
    /// </summary>
    public static bool IsInBase => IsInGarrison || IsInCapturedRegion;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        IsLoading = false;
        _confirmMecha = null;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    /// <summary>지금 출격할 수 있는가 — 습격 중이거나 센터타워가 부서져 있거나 열린 지역이 없으면(고른 파일이 없을 때) 막힌다.</summary>
    public static bool CanSortie(out string reason)
    {
        reason = null;
        BuildingRecord tower = BaseState.Current.FindTower();

        if (RaidDirector.IsUnderAttack) reason = Localization.Get("ui.sortie.raid", "습격 중에는 출격할 수 없습니다");
        else if (tower != null && tower.IsBroken) reason = Localization.Get("ui.sortie.tower", "센터타워를 고쳐야 출격할 수 있습니다");
        else if (SortieMap.PendingName == null && BaseState.Current.SelectedRegion == null) reason = Localization.Get("ui.sortie.noRegion", "갈 수 있는 지역이 없습니다");

        return reason == null;
    }

    /// <summary>
    /// 목적지 맵을 다 읽어 검사까지 한다. 고른 지역 맵이 못 읽히면(파일 없음·검사 오류) 다음 열린 지역으로 바뀐다 — 그때 토스트로 알린다.
    /// 갈 곳이 하나도 없으면 false(필드로 가지 않는다).
    /// </summary>
    private static bool ResolveDestination()
    {
        RegionDataSO picked = RegionDatabaseSO.Find(BaseState.Current.Regions.selectedId);
        RegionDataSO destination = null;
        for (int g = 0; g < 64; g++)
        {
            destination = BaseState.Current.SelectedRegion;
            if (destination == null || destination.Map != null) break; // Map 실패 = HasMap false → 다음 회차에 다른 지역
        }

        if (destination == null || destination.Map == null)
        {
            Toast.Warn(Localization.Get("ui.sortie.noRegion", "갈 수 있는 지역이 없습니다"));
            return false;
        }

        if (picked != null && picked != destination && !picked.HasMap && ProjectService.IsReachable(picked.Id))
            Toast.Warn(Localization.Format("ui.sortie.regionFallback", "{0} 맵을 읽지 못해 {1}(으)로 출격합니다", picked.DisplayName, destination.DisplayName));
        return true;
    }

    /// <summary>출격. 탄 기체를 그대로 들고 필드로. 막혀 있으면 까닭을 띄우고 그대로 있는다.</summary>
    public static void Sortie()
    {
        if (!CanSortie(out string reason))
        {
            Toast.Warn(reason);
            return;
        }

        if (!ConfirmLoadout(PlayerPilot.LocalMecha)) return;

        // 협동 게스트 — 호스트가 필드면 그 판(지역·위협·시드)으로 합류한다. 아니면 혼자 판.
        NetWorldTransport.PrepareSortie();
        if (!NetWorldTransport.IsJoined && SortieMap.PendingName == null && !ResolveDestination()) return;

        Go(FieldScene, carryMecha: true);
    }

    #region 무장 확인

    // 무장이 빈약하면 한 번 경고하고, 이 시간 안에 다시 누르면 그대로 나간다. 창 확인 대화 대신 — 출격구(E)와 창 버튼이 같은 길을 쓴다.
    private const float ConfirmWindow = 3f;
    private static Player _confirmMecha;
    private static float _confirmUntil;

    /// <summary>
    /// 이 기체로 나가도 되는가. 팔이 둘 다 비면 막는다. 무기가 없거나(도구만) 적재함에 맞는 탄이 하나도 없으면
    /// 경고하고 false — <see cref="ConfirmWindow"/>초 안에 다시 부르면 true.
    /// </summary>
    public static bool ConfirmLoadout(Player mecha)
    {
        if (mecha == null) return true;

        LoadoutIssue issue = CheckLoadout(mecha, out string reason);
        if (issue == LoadoutIssue.None) return true;

        if (issue == LoadoutIssue.Block)
        {
            Toast.Warn(reason);
            return false;
        }

        // 창 버튼은 타기 전과 SceneFlow.Sortie에서 두 번 묻는다 — 창 안이면 둘 다 통과.
        if (_confirmMecha == mecha && Time.unscaledTime < _confirmUntil) return true;

        _confirmMecha = mecha;
        _confirmUntil = Time.unscaledTime + ConfirmWindow;
        Toast.Warn(Localization.Format("ui.sortie.confirm", "{0} — 한 번 더 누르면 출격", reason));
        return false;
    }

    public enum LoadoutIssue
    {
        None,
        /// <summary>경고만 — 다시 누르면 나간다.</summary>
        Warn,
        /// <summary>나갈 수 없다.</summary>
        Block,
    }

    /// <summary>무장 점검. 팔 둘이 비었으면 Block, 무기가 없거나 쏠 탄이 없으면 Warn.</summary>
    public static LoadoutIssue CheckLoadout(Player mecha, out string reason)
    {
        reason = null;
        EquipmentController equipment = mecha != null ? mecha.GetCompo<EquipmentController>() : null;
        if (equipment == null) return LoadoutIssue.None;

        EquipableItemDataSO left = equipment.Get(EquipSlotType.ArmLeft);
        EquipableItemDataSO right = equipment.Get(EquipSlotType.ArmRight);
        if (left == null && right == null)
        {
            reason = Localization.Get("ui.sortie.noArms", "팔에 무기를 달아야 출격할 수 있습니다");
            return LoadoutIssue.Block;
        }

        PlayerWeaponDataSO weaponL = left as PlayerWeaponDataSO;
        PlayerWeaponDataSO weaponR = right as PlayerWeaponDataSO;
        if (weaponL == null && weaponR == null)
        {
            reason = Localization.Get("ui.sortie.noWeapon", "무기가 없습니다");
            return LoadoutIssue.Warn;
        }

        InventoryController inventoryController = mecha.GetCompo<InventoryController>();
        Inventory cargo = inventoryController != null ? inventoryController.Inventory : null;
        if (CanShoot(weaponL, cargo) || CanShoot(weaponR, cargo)) return LoadoutIssue.None;

        reason = Localization.Get("ui.sortie.noAmmo", "적재함에 맞는 탄이 없습니다");
        return LoadoutIssue.Warn;
    }

    private static bool CanShoot(PlayerWeaponDataSO weapon, Inventory cargo)
    {
        if (weapon == null) return false;
        if (!weapon.UsesAmmo) return true;
        if (cargo == null) return false;

        for (int i = 0; i < cargo.Capacity; i++)
        {
            ItemStack slot = cargo[i];
            if (slot.IsEmpty) continue;

            AmmoDataSO ammo = slot.Resolve<AmmoDataSO>();
            if (ammo != null && ammo.FitsIn(weapon)) return true;
        }

        return false;
    }

    #endregion

    /// <summary>주둔지로. <paramref name="withMecha"/>가 false면 기체를 잃은 채로 돌아온다(조립기에서 새로 만든다).
    /// 시험 출격(<see cref="SortieMap.IsTest"/>)이면 맵 에디터로 간다.</summary>
    public static void ReturnToGarrison(bool withMecha)
    {
        if (SortieMap.IsTest)
        {
            ReturnToMapEditor();
            return;
        }

        Go(GarrisonScene, withMecha);
    }

    /// <summary>
    /// 맵 에디터 → 필드 시험 출격. 맵은 검사를 마친 런타임 그릇(<see cref="SortieMap.SetTest"/>로 넘긴다). 주둔지·저장 판 없이 —
    /// 필드 씬의 조종권이 기본 기체로 선다. 문서는 에디터가 들고 있다가 돌아오면 다시 편다.
    /// </summary>
    public static bool TestSortie(MapDataSO map)
    {
        if (IsLoading || map == null)
        {
            SortieMap.Discard(map);
            return false;
        }

        if (!Application.CanStreamedLevelBeLoaded(FieldScene))
        {
            Debug.LogError($"[SceneFlow] {FieldScene}이 Build Settings에 없습니다.");
            SortieMap.Discard(map);
            return false;
        }

        SaveSystem.CloseSession(); // 시험 판은 저장 판이 아니다 — 끝에 주둔지로 새도 저장을 덮지 않게(SaveSystem.SessionOpen)
        SortieMap.SetTest(map);
        LoadPlain(FieldScene);
        return true;
    }

    /// <summary>시험 출격 → 맵 에디터. 시험 기체·판 상태를 버린다(저장하지 않는다). 에디터 씬이 없으면 타이틀로 — 필드에 갇히지 않게.</summary>
    public static void ReturnToMapEditor()
    {
        if (IsLoading) return;

        string scene = MapEditorScene;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError($"[SceneFlow] {MapEditorScene}이 Build Settings에 없습니다 — 타이틀로.");
            scene = TitleScene;
            MapEditorController.ClearStash();
        }

        for (int i = PlayerPilot.All.Count - 1; i >= 0; i--)
            if (PlayerPilot.All[i] != null) Object.Destroy(PlayerPilot.All[i].gameObject);

        SaveSystem.CloseSession();
        SortieMap.EndTest();
        LoadPlain(scene);
    }

    /// <summary>[개발] 주둔지를 다시 연다. 기체를 세워 둔 뒤(격납고에 적힌 뒤) <paramref name="beforeLoad"/>를 부르고 연다 — 스냅샷 불러오기가 격납고를 덮어쓸 자리.</summary>
    public static void ReloadGarrison(System.Action beforeLoad)
    {
        if (IsLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(GarrisonScene))
        {
            Debug.LogError($"[SceneFlow] {GarrisonScene}이 Build Settings에 없습니다.");
            return;
        }

        LeaveAll(carryMecha: false, endsRun: false, startsRun: false);
        ActivateGarrisonSite();
        beforeLoad?.Invoke();
        ActivateGarrisonSite(); // 불러온 기지도 주둔지로(Rebuild가 이미 그렇다 — 겹쳐 둔다)

        IsLoading = true;
        SceneManager.LoadScene(GarrisonScene);
    }

    /// <summary>
    /// 타이틀로 — 주둔지에서만. 저장한 뒤 조종권(씬 밖)과 기지·아이템 개체를 비우고 연다.
    /// 타이틀에서 이어 하기는 저장 파일을 다시 읽는다(<see cref="SaveSystem.Continue"/>) — 켠 직후와 같은 길.
    /// </summary>
    public static void GoToTitle()
    {
        if (IsLoading || !IsInBase) return; // 확보 지역도 — 저장이 기체를 격납고에 적는다
        if (IsInCapturedRegion && CombatWindow.IsActive) return; // 교전 직후엔 못 나간다(PanelGamePause가 알린다)

        if (!Application.CanStreamedLevelBeLoaded(TitleScene))
        {
            Debug.LogError($"[SceneFlow] {TitleScene}이 Build Settings에 없습니다.");
            return;
        }

        // 협동 세션부터 나온다 — 호스트는 게스트 개체를 정리, 게스트는 개인 것만 끼우고 평소 저장을 막는다
        ProfileService.RequestLeave(ProfileService.LeaveMode.Keep);
        SaveSystem.SaveLeavingSession();

        // 조종권은 DontDestroyOnLoad라 씬과 함께 사라지지 않는다 — 다음에 주둔지가 열리면 씬의 조종권이 새로 선다.
        for (int i = PlayerPilot.All.Count - 1; i >= 0; i--)
            if (PlayerPilot.All[i] != null) Object.Destroy(PlayerPilot.All[i].gameObject);

        SaveSystem.CloseSession();
        SortieMap.ClearPending();

        IsLoading = true;
        SceneManager.LoadScene(TitleScene);
    }

    /// <summary>타이틀에서 주둔지를 연다(<see cref="SaveSystem.Continue"/>). 조종권이 없으니 떠날 것도 없다.</summary>
    public static void EnterGarrison()
    {
        if (IsLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(GarrisonScene))
        {
            Debug.LogError($"[SceneFlow] {GarrisonScene}이 Build Settings에 없습니다.");
            return;
        }

        ActivateGarrisonSite();
        IsLoading = true;
        SceneManager.LoadScene(GarrisonScene);
    }

    /// <summary>타이틀 → 맵 에디터. 판이 열려 있지 않은 타이틀에서만.</summary>
    public static void OpenMapEditor() => LoadPlain(MapEditorScene);

    /// <summary>맵 에디터 → 타이틀.</summary>
    public static void LeaveMapEditor() => LoadPlain(TitleScene);

    // 조종권·판 상태가 없는 씬 사이(타이틀 ↔ 맵 에디터).
    private static void LoadPlain(string scene)
    {
        if (IsLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError($"[SceneFlow] {scene}이 Build Settings에 없습니다.");
            return;
        }

        IsLoading = true;
        SceneManager.LoadScene(scene);
    }

    private static void Go(string scene, bool carryMecha)
    {
        if (IsLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError($"[SceneFlow] {scene}이 Build Settings에 없습니다.");
            return;
        }

        // 확보 지역을 떠난다 — 블럭 차이를 터에 적는다(건물·광맥은 바뀔 때마다 이미 적혀 있다).
        if (IsInCapturedRegion && FieldSiteHost.Current != null) FieldSiteHost.Current.CaptureBlocks();

        // 필드 → 주둔지는 판이 끝나는 이동이다. 결과를 적는다.
        bool endsRun = scene == GarrisonScene && !IsInGarrison;
        bool startsRun = scene == FieldScene && IsInGarrison;
        LeaveAll(carryMecha, endsRun, startsRun);

        // 출격 직전 저장 — 세워 둔 기체가 격납고에 적힌 뒤, 출격 기체는 빠진 채로(필드에서 끄면 잃는다).
        if (startsRun) SaveSystem.SaveBeforeSortie();

        ActivateGarrisonSite();
        IsLoading = true;
        SceneManager.LoadScene(scene);
    }

    // 씬을 바꾸기 전에 주둔지 터로 — 다음 씬이 깰 때(Awake) 주둔지 것을 본다. 확보 지역이면 FieldSiteHost가 다시 그 터를 켠다.
    private static void ActivateGarrisonSite()
    {
        BaseState state = BaseState.Current;
        SiteState left = state.ActiveSite;
        if (left.IsGarrison) return;

        state.SetActiveSite(SiteState.GarrisonId);
        if (left.Pending) state.RemoveSite(left.RegionId); // 확보 퀘스트를 못 끝내고 떠났다 — 그 터는 없던 일
    }

    private static void LeaveAll(bool carryMecha, bool endsRun, bool startsRun)
    {
        for (int i = 0; i < PlayerPilot.All.Count; i++)
            PlayerPilot.All[i].LeaveScene(carryMecha, endsRun, startsRun);
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        IsLoading = false;
        // 플레이 시작 첫 씬은 mode가 Single이 아니다(에디터 4) — Additive만 거른다.
        if (mode != LoadSceneMode.Additive && scene.name == GarrisonScene)
        {
            SortieMap.PreloadRegions();
            NetWorldTransport.HandleGarrisonLoaded(); // 같이 출격한 판이 끝났다
        }
    }
}
