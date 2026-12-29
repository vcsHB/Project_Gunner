using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>저장 파일 하나 — 머리 + 내용(<see cref="BaseSnapshot"/>, 개발 스냅샷과 같은 모양).</summary>
[Serializable]
public sealed class SaveFile
{
    public int version;
    public long savedMs;

    /// <summary>[개발] F1로 감은 양(<see cref="WorldClock.SkippedMs"/>). 켤 때 되돌린다 — 감은 시각으로 적힌 끝 시각이 어긋나지 않게.</summary>
    public long skippedMs;

    /// <summary>출격 중에 적은 저장인가 — 이대로 켜지면 그 기체는 잃은 것(필드에서 끔).</summary>
    public bool inSortie;
    public string sortieName;

    public BaseSnapshot data;
}

/// <summary>
/// <b>정식 저장</b> — 슬롯 하나(<c>persistentDataPath/Save/save.json</c>), 켜면 자동으로 이어한다.
/// 내용은 개발 스냅샷과 같다(<see cref="BaseState.Capture"/>) — 다른 점은 <b>시각을 밀지 않는다</b>: 꺼진 동안이 그대로 흐른 것.
///
/// | 언제 | 무엇 |
/// |---|---|
/// | 켤 때(첫 씬 전) · 타이틀의 이어 하기 | 읽어서 기지를 세운다. 개인 것은 조종권이 생길 때(<see cref="BaseState.ApplyPendingPersonal"/>). 시작 구성은 건너뛴다 |
/// | 출격 직전 | 세워 둔 기체를 격납고에 적은 뒤, 출격 기체는 뺀 채 + <see cref="SaveFile.inSortie"/> → 필드에서 끄면 그 기체를 잃는다 |
/// | 주둔지에 들어와 1초 뒤 · 그 뒤 1분마다 | 채굴기·벨트 정산 + 씬에 선 기체 |
/// | 확보 지역에 들어와 1초 뒤 · 그 뒤 1분마다 | 위와 같음 + 탄 기체를 격납고에, 출격 표시 없이(켜면 주둔지) |
/// | 끌 때 | 주둔지·확보 지역이면 저장. 적 지역 필드면 쓰지 않는다(출격 직전 저장이 남아 있다) |
///
/// 쓰기 = 임시 파일 → 바꿔치기, 직전 것은 <c>save.prev.json</c>. 읽기 실패면 직전 것. 버전이 다르면 <c>save.v{n}.bak.json</c>으로 옮기고 새 게임.
/// <b>타이틀·주둔지에서 켠 실행만</b> 저장한다(<see cref="Enabled"/>) — 에디터에서 필드 씬으로 바로 시험한 상태가 저장을 덮지 않게.
/// 언어 설정은 여기가 아니라 <see cref="Localization"/>(PlayerPrefs).
/// </summary>
public static class SaveSystem
{
    /// <summary>형식 버전. 담는 모양이 바뀌면 올린다 — 옛 저장은 백업으로 옮기고 새 게임(개발 중 결정, 2026-12-18).
    /// 2 = 주둔지가 고정 맵(BaseCamp_0, U-7)으로 — 옛 50×36 주둔지 건물·광맥 칸이 새 맵과 안 맞는다.</summary>
    public const int Version = 2;

    public const float AutosaveSeconds = 60f;

    /// <summary>이 실행에서 저장하는가 — 타이틀·주둔지에서 켰을 때만.</summary>
    public static bool Enabled { get; private set; }

    /// <summary>이 실행이 저장을 읽어 이어 하는 중 — 시작 구성(<see cref="GarrisonBootstrap"/>)을 입히지 않는다. 새 게임이면 꺼진다.</summary>
    public static bool Continued { get; private set; }

    /// <summary>
    /// 저장 판이 열려 있다 — 주둔지에서 켰거나 이어 하기·새 게임으로 채웠다. <see cref="CloseSession"/>(타이틀로·시험 출격)이 닫는다.
    /// 닫혀 있으면 주둔지 저장을 쓰지 않는다 — 빈 기지·시험 판이 진짜 저장을 덮지 않게.
    /// </summary>
    public static bool SessionOpen { get; private set; }

    /// <summary>
    /// 협동 세션을 나온 게스트 — 아직 자기 주둔지를 다시 읽지 않았다(필드에서 나옴·타이틀로·끄는 중).
    /// 그동안 평소 저장은 안 쓴다 — 기지 부분은 참가 시점 그대로. 주둔지에 오면 <see cref="ResumeAfterGuest"/>(<see cref="SaveDriver"/>).
    /// </summary>
    public static bool ReloadPending { get; private set; }

    // 게스트 중이거나 다시 읽기 전 — 이 실행의 상태로 파일을 쓰지 않는다(ProfileService).
    private static bool WritesBlocked => ProfileService.IsGuest || ReloadPending || s_versionBackupFailed;

    // 옛 버전 저장을 백업하지 못했다 — 이 실행은 저장 파일을 쓰지도 치우지도 않는다(옛 판을 지우지 않게).
    private static bool s_versionBackupFailed;

    /// <summary>저장했다(화면 표시용).</summary>
    public static event Action OnSavedEvent;

    private static readonly List<(string text, bool warn)> s_notices = new();

    public static string Folder => Path.Combine(Application.persistentDataPath, "Save");
    public static string PathMain => Path.Combine(Folder, "save.json");
    private static string PathPrev => Path.Combine(Folder, "save.prev.json");
    /// <summary>새 게임이 치운 지난 판(본 파일). 켤 때 읽지 않는다 — 손으로 되살릴 때만.</summary>
    private static string PathDiscarded => Path.Combine(Folder, "save.discarded.json");
    private static string PathTemp => Path.Combine(Folder, "save.tmp");

    public static bool Exists => File.Exists(PathMain);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Enabled = false;
        Continued = false;
        SessionOpen = false;
        ResetGuest();
        s_versionBackupFailed = false;
        s_quitting = false;
        OnSavedEvent = null;
        s_notices.Clear();
    }

    #region 켤 때

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        string first = SceneManager.GetActiveScene().name;
        Enabled = first == SceneFlow.GarrisonScene || first == SceneFlow.TitleScene;
        Application.quitting -= HandleQuitting;
        Application.quitting += HandleQuitting;

        if (!Enabled)
        {
            Debug.Log("[SaveSystem] 주둔지·타이틀이 아닌 씬에서 시작 — 이 실행은 저장을 읽지도 쓰지도 않는다.");
            return;
        }

        // 타이틀에서 켰으면 고를 때(이어 하기 / 새 게임) 읽는다. 에디터에서 주둔지를 바로 켰으면 지금 이어 한다.
        if (first == SceneFlow.GarrisonScene)
        {
            TryLoad();
            SessionOpen = true; // 못 읽었으면 주둔지가 새 게임 구성으로 연다 — 그것도 저장 판
        }
    }

    /// <summary>개발 씬(UI 확인 등) — 이 실행은 저장을 쓰지 않는다. 씬 이름 규칙(<see cref="Boot"/>)과 별도로 못 박는다.</summary>
    public static void DisableForDevScene()
    {
        Enabled = false;
        SessionOpen = false;
    }

    /// <summary>
    /// 이어 할 저장이 있는가 — 타이틀의 이어 하기 버튼. 본 파일이 깨졌어도 직전 파일이 있으면 있다.
    /// 직전 파일만 남는 건 쓰다 꺼졌을 때뿐이다 — 새 게임은 두 파일을 다 치운다(<see cref="StartNew"/>).
    /// </summary>
    public static bool HasSave => File.Exists(PathMain) || File.Exists(PathPrev);

    /// <summary>
    /// 타이틀의 이어 하기 — 저장을 읽어 기지를 세우고 주둔지를 연다. 못 읽으면(깨짐·버전) 알림과 함께 새 게임.
    /// 이 실행의 저장을 켠다 — 타이틀에서만 불리고, 타이틀로 켠 실행은 이미 켜져 있다(그 밖의 씬에서 켠 개발 실행은 여기 올 길이 없다).
    /// </summary>
    public static void Continue()
    {
        if (SceneFlow.IsLoading) return;

        Enabled = true;
        ResetGuest();
        CloseSession(); // 타이틀로 나갔다 온 경우 — 지난 기지의 타이머·개체를 거둔다
        if (!TryLoad())
        {
            StartNew(); // 못 읽은 까닭 알림(깨짐·버전)은 남긴다
            return;
        }

        SessionOpen = true;
        SceneFlow.EnterGarrison();
    }

    /// <summary>
    /// 지금 기지·아이템 개체를 비운다(타이머 거둠). 조종권은 부르는 쪽(<see cref="SceneFlow.GoToTitle"/>)이 없앤다.
    /// 다음에 주둔지가 열리기 전에 <see cref="Continue"/>나 <see cref="NewGame"/>이 다시 채운다.
    /// </summary>
    public static void CloseSession()
    {
        BaseState.ResetForNewGame();
        ItemInstanceRegistry.Clear();
        Continued = false;
        SessionOpen = false;
        ResetGuest();
    }

    // 읽어서 기지를 세운다. 개인 것은 조종권이 생길 때. 읽은 게 없으면 false(새 게임).
    private static bool TryLoad()
    {
        SaveFile file = ReadForBoot();
        if (file == null || file.data == null) return false;

        WorldClock.RestoreSkip(file.skippedMs);
        BaseState.Restore(file.data, null, shiftTime: false);
        Continued = true;

        long away = WorldClock.NowMs - file.savedMs;
        if (away >= 60_000)
            Notice(string.Format(Localization.Get("ui.save.away", "자리를 비운 동안 {0}이 지났습니다"), FormatAway(away)), false);

        if (file.inSortie)
        {
            string name = string.IsNullOrEmpty(file.sortieName) ? Localization.Get("ui.tasks.mecha", "기체") : file.sortieName;
            Notice(string.Format(Localization.Get("ui.save.sortieLost", "출격 중 종료 — {0} 손실"), name), true);
        }

        Debug.Log($"[SaveSystem] 이어 하기: {PathMain} (자리 비움 {away / 1000}초, 출격 중 {file.inSortie})");
        return true;
    }

    // 본 파일 → 직전 파일. 버전이 다르면 백업으로 옮기고 null(새 게임).
    private static SaveFile ReadForBoot()
    {
        if (!File.Exists(PathMain) && !File.Exists(PathPrev)) return null;

        SaveFile file = TryRead(PathMain);
        string readPath = PathMain;
        if (file == null && File.Exists(PathMain))
        {
            file = TryRead(PathPrev);
            readPath = PathPrev;
            Notice(file != null
                ? Localization.Get("ui.save.corruptPrev", "저장 파일이 깨져 직전 저장으로 이어 합니다")
                : Localization.Get("ui.save.corruptNew", "저장을 읽지 못해 새로 시작합니다"), true);
        }
        else if (file == null)
        {
            // 본 파일 없이 직전 파일만 — 저장 바꿔치기 중에 꺼졌다(새 게임은 둘 다 치운다)
            file = TryRead(PathPrev);
            readPath = PathPrev;
            if (file != null) Notice(Localization.Get("ui.save.prevOnly", "마지막 저장이 끝나지 않아 직전 저장으로 이어 합니다"), true);
        }

        if (file == null) return null;

        if (file.version != Version)
        {
            string backup = Path.Combine(Folder, $"save.v{file.version}.bak.json");
            if (BackupOldVersion(readPath, backup, PathMain, PathPrev))
            {
                Notice(Localization.Get("ui.save.version", "저장 형식이 바뀌어 새로 시작합니다"), true);
                Debug.LogWarning($"[SaveSystem] 버전 {file.version} ≠ {Version} — {readPath}를 {backup}로 옮기고 새 게임.");
            }
            else
            {
                // 못 옮겼으면 지우지 않는다 — 이 실행은 저장을 끈다(새 판 첫 자동 저장이 옛 판을 덮지 않게).
                s_versionBackupFailed = true;
                Enabled = false;
                Notice(Localization.Get("ui.save.versionBackupFailed", "옛 저장을 백업하지 못해 이번 실행은 저장하지 않습니다"), true);
                Debug.LogWarning($"[SaveSystem] 버전 {file.version} ≠ {Version} — 백업 실패, 파일은 그대로 두고 저장을 끈다.");
            }
            return null;
        }

        return file;
    }

    /// <summary>
    /// 옛 버전 저장 치우기 — <paramref name="readPath"/>(실제로 읽은 파일: 본 또는 직전)를 <paramref name="backup"/>으로 복사한 뒤에만 본·직전을 지운다.
    /// 복사가 실패하면 아무것도 지우지 않고 false. 경로를 받는 건 테스트(임시 폴더)용.
    /// </summary>
    public static bool BackupOldVersion(string readPath, string backup, string main, string prev)
    {
        try
        {
            File.Copy(readPath, backup, true);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[SaveSystem] 옛 저장 백업 실패 {readPath} → {backup}: {e.Message}");
            return false;
        }

        try
        {
            if (File.Exists(main)) File.Delete(main);
            if (File.Exists(prev)) File.Delete(prev);
        }
        catch (Exception e) { Debug.LogException(e); }
        return true;
    }

    private static SaveFile TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            SaveFile file = JsonUtility.FromJson<SaveFile>(File.ReadAllText(path));
            return file != null && file.data != null ? file : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[SaveSystem] 읽기 실패 {path}: {e.Message}");
            return null;
        }
    }

    private static void Notice(string text, bool warn) => s_notices.Add((text, warn));

    /// <summary>켤 때 모아 둔 알림을 띄운다 — 주둔지가 뜬 뒤(토스트 뷰가 있을 때) <see cref="SaveDriver"/>가 부른다.</summary>
    internal static void FlushNotices()
    {
        for (int i = 0; i < s_notices.Count; i++)
        {
            if (s_notices[i].warn) Toast.Warn(s_notices[i].text);
            else Toast.Show(s_notices[i].text);
        }

        s_notices.Clear();
    }

    private static string FormatAway(long ms)
    {
        long minutes = ms / 60_000;
        long hours = minutes / 60;
        long days = hours / 24;

        if (days > 0) return string.Format(Localization.Get("ui.save.awayDays", "{0}일 {1}시간"), days, hours % 24);
        if (hours > 0) return string.Format(Localization.Get("ui.save.awayHours", "{0}시간 {1}분"), hours, minutes % 60);
        return string.Format(Localization.Get("ui.save.awayMinutes", "{0}분"), minutes);
    }

    #endregion

    #region 쓸 때

    /// <summary>
    /// 기지(주둔지·확보 지역)에서 지금 상태를 저장한다 — 채굴기·벨트를 정산하고 씬에 선 기체(탄 것 포함)를 격납고 기록으로 같이.
    /// 확보 지역 = 탄 기체를 격납고에 적고 출격 표시 없이(거기서 꺼도 안 잃는다, 켜면 주둔지) + 블럭 차이를 터에.
    /// </summary>
    public static void SaveGarrison()
    {
        if (!Enabled || !SessionOpen || !SceneFlow.IsInBase || SceneFlow.IsLoading) return;
        if (RaidDirector.IsUnderAttack) return; // 습격 중에 끄면 그 습격은 없던 일 — 시작할 때 적은 저장이 남는다

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return;

        if (ProfileService.IsGuest)
        {
            // 게스트 — 개인 것만 파일에 끼운다(모아서). 호스트 사본은 받을 때 런타임에 입혔다 — 손에 든 것이 최신
            s_guestQueued = CaptureLocalProfile();
            return;
        }
        if (WritesBlocked) return;

        if (SceneFlow.IsInCapturedRegion && FieldSiteHost.Current != null) FieldSiteHost.Current.CaptureBlocks();
        BaseState.Current.SettleAllMiners();
        BaseState.Current.SettleBelts();

        // 확보 지역에서 교전 직후·재출격 대기 — 출격 중 저장(탄 기체·적재물 손실, 켜면 알림). 교전에서 끄고 빠져나가지 못하게
        bool lost = CapturedSaveLosesMecha;
        string name = lost ? MechaName(PlayerPilot.LocalMecha != null ? MechaRecord.Capture(PlayerPilot.LocalMecha) : null) : null;
        Write(BaseState.Current.Capture(pilot.Profile, lost ? null : CaptureParked()), inSortie: lost, sortieName: name);
    }

    /// <summary>
    /// 확보 지역에서 지금 저장하면 기체를 잃는가 — 최근 교전(<see cref="CombatWindow"/>, 받거나 준 피해 10초) 또는 탄 기체가 없거나 부서졌다(재출격 대기).
    /// </summary>
    public static bool CapturedSaveLosesMecha
    {
        get
        {
            if (!SceneFlow.IsInCapturedRegion) return false;
            Player local = PlayerPilot.LocalMecha;
            return CombatWindow.IsActive || local == null || local.IsDead || local.IsRemoteView;
        }
    }

    /// <summary>
    /// 확보 지역을 잃은 순간(습격에 핵심 파괴, C-6) — 터는 빠지고(<see cref="SiteState.Pending"/>) 폐허가 지역 기록에 적힌다.
    /// 이제 필드 판이라 탄 기체는 출격 중으로 적는다(교전 중 확보 지역 저장과 같다) — 끄고 켜서 상실을 되돌리지 못하게.
    /// </summary>
    public static void SaveSiteLost()
    {
        if (!Enabled || !SessionOpen || SceneFlow.IsLoading || ProfileService.IsGuest || WritesBlocked) return;

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return;

        Player mecha = PlayerPilot.LocalMecha;
        Write(BaseState.Current.Capture(pilot.Profile, null), inSortie: true, sortieName: MechaName(mecha != null ? MechaRecord.Capture(mecha) : null));
    }

    /// <summary>
    /// 세션을 끝내며 저장한다(타이틀로·끄기). 확보 지역이면 먼저 탈출과 같은 판 끝 정리(<see cref="PlayerPilot.EndRunWithoutResult"/>) — 정기 저장은 판을 닫지 않는다.
    /// </summary>
    public static void SaveLeavingSession()
    {
        bool write = Enabled && SessionOpen && !SceneFlow.IsLoading && !ProfileService.IsGuest && !WritesBlocked && !RaidDirector.IsUnderAttack;
        if (write && SceneFlow.IsInCapturedRegion && PlayerPilot.Local != null)
            PlayerPilot.Local.EndRunWithoutResult(extracted: !CapturedSaveLosesMecha);
        SaveGarrison();
    }

    private static string MechaName(MechaRecord mecha)
    {
        if (mecha == null) return null;
        ItemStack core = mecha.GetEquipped(EquipSlotType.Core);
        return !core.IsEmpty && ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(core.itemId, out ItemDataSO data) ? data.DisplayName : null;
    }

    // 주둔지에 있는 동안 격납고 기록은 비어 있다(기체가 씬에 서 있다, GarrisonZone) — 씬에서 적는다.
    // 확보 지역 = 탄 기체만(세워 둔 것은 출격 때 격납고에 적혔다). 켜면 주둔지에 선다.
    private static List<MechaRecord> CaptureParked()
    {
        List<MechaRecord> parked = new();
        if (SceneFlow.IsInCapturedRegion)
        {
            Player local = PlayerPilot.LocalMecha;
            if (local != null && !local.IsDead && !local.IsRemoteView) parked.Add(MechaRecord.Capture(local));
            return parked;
        }
        if (!SceneFlow.IsInGarrison) return parked;

        foreach (Player mecha in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsDead && !mecha.IsRemoteView) parked.Add(MechaRecord.Capture(mecha));
        return parked;
    }

    /// <summary>로컬 플레이어의 프로필 한 벌 — 주둔지면 씬에 선 기체까지(<see cref="SaveGarrison"/>와 같은 모양). 협동 참가 때 호스트로 보낸다.</summary>
    public static ProfileSnapshot CaptureLocalProfile()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        return ProfileSnapshot.Capture(pilot != null ? pilot.Profile : null, CaptureParked());
    }

    private static void ClearProfile(PlayerProfile profile)
    {
        profile.Storage.Clear();
        profile.Hangar.Clear();
        profile.Sortie = null;
        profile.LastResult = null;
        profile.DepartureCargo.Clear();
        profile.SupportPicks.Clear();
        profile.SupportLoaded.Clear();
        profile.Tutorial.Reset(); // 읽으면 파일 것, 새 게임이면 구성이 다시 켠다(GarrisonBootstrap)
    }

    /// <summary>
    /// 출격 직전 — <see cref="PlayerPilot.LeaveScene"/>가 세워 둔 기체를 격납고에 적고 출격 기체를 <see cref="PlayerProfile.Sortie"/>로 뺀 뒤.
    /// 출격 기체는 담지 않는다 — 필드에서 끄고 켜면 그 기체는 없다(파괴 처리, 2026-12-18 결정).
    /// </summary>
    public static void SaveBeforeSortie()
    {
        if (!Enabled || !SessionOpen) return;

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return;

        BaseState.Current.SettleAllMiners();
        BaseState.Current.SettleBelts();

        MechaRecord sortie = pilot.Profile.Sortie;
        string name = MechaName(sortie);

        if (ProfileService.IsGuest || ReloadPending)
        {
            // 게스트(또는 나왔는데 아직 안 읽음) — 개인 것만, 출격 표시와 함께. 필드에서 끄면 출격 기체 손실 규칙 그대로
            s_guestQueued = null;
            WriteGuestSplice(ProfileSnapshot.Capture(pilot.Profile, null), sortie != null, name, rotate: false);
            return;
        }

        Write(BaseState.Current.Capture(pilot.Profile, null), inSortie: sortie != null, sortieName: name);
    }

    /// <param name="guest">게스트 끼우기 — 직전 파일(참가 전 것)을 밀어내지 않고 본 파일만 바꾸고, "저장됨"을 안 띄운다.</param>
    private static void Write(BaseSnapshot data, bool inSortie, string sortieName, bool guest = false)
    {
        SaveFile file = new()
        {
            version = Version,
            savedMs = data.savedMs,
            skippedMs = WorldClock.SkippedMs,
            inSortie = inSortie,
            sortieName = sortieName,
            data = data,
        };

        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(PathTemp, JsonUtility.ToJson(file));

            // 바꿔치기 — 쓰다 꺼져도 본 파일이나 직전 파일 하나는 산다.
            if (guest && File.Exists(PathMain))
            {
                File.Replace(PathTemp, PathMain, null);
                return;
            }
            if (File.Exists(PathMain))
            {
                if (File.Exists(PathPrev)) File.Delete(PathPrev);
                File.Move(PathMain, PathPrev);
            }

            File.Move(PathTemp, PathMain);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Toast.Warn(Localization.Get("ui.save.failed", "저장하지 못했습니다"));
            return;
        }

        OnSavedEvent?.Invoke();
    }

    private static void HandleQuitting()
    {
        s_quitting = true;

        // 적 지역 필드에서 끄면 쓰지 않는다 — 출격 직전 저장이 남아 있다. 확보 지역은 저장한다(기체 안 잃음).
        if (!Enabled || !SceneFlow.IsInBase || SceneFlow.IsLoading) return;

        if (ProfileService.IsGuest)
        {
            // 넷 정리를 기다리지 않는다 — 그때는 씬 오브젝트가 없을 수 있다
            s_guestQueued = GuestFinalProfile();
            FlushGuest(force: true);
            return;
        }
        SaveLeavingSession(); // 다시 읽기 전이면 안 쓴다
    }

    #endregion

    #region 게스트 (협동 참가)

    // 게스트 저장 = 자기 파일의 개인 부분만 갈아 끼운다(BaseSnapshot.PutProfile). 기지 부분은 참가 시점 그대로, 직전 파일 = 참가 전 것.
    private const float GuestWriteSeconds = 3f;

    private static ProfileSnapshot s_guestQueued;  // 쓸 것(모아서 GuestWriteSeconds마다)
    private static float s_guestNextWrite;
    private static bool s_quitting;
    private static bool s_reloadNext;              // 다음 프레임에 자기 주둔지를 읽는다 — 넷 정리(끄는 중일 수 있다) 안에서 씬을 열지 않게

    private static void ResetGuest()
    {
        ReloadPending = false;
        s_guestQueued = null;
        s_guestNextWrite = 0f;
        s_reloadNext = false;
    }

    /// <summary>
    /// 참가 직전 — 참가 시점 저장을 쓰고(습격 중이면 개인 것만 끼움) 호스트로 보낼 프로필을 담는다.
    /// 자기 기지 수리 시설에 든 기체는 빼고 보낸다(집에 남는다 — <see cref="BaseSnapshot.PutProfile"/>).
    /// </summary>
    public static ProfileSnapshot BeginGuestSave()
    {
        ResetGuest();
        if (Enabled && SessionOpen && SceneFlow.IsInGarrison && !SceneFlow.IsLoading && PlayerPilot.Local != null)
        {
            if (RaidDirector.IsUnderAttack) WriteGuestSplice(CaptureLocalProfile(), false, null, rotate: true);
            else SaveGarrison();
        }

        ProfileSnapshot mine = CaptureLocalProfile();
        HashSet<uint> cores = new();
        foreach (RepairJob job in BaseState.Current.Repairs.Values)
            if (job.coreInstanceId != 0) cores.Add(job.coreInstanceId);
        mine.RemoveMechasHolding(cores);
        return mine;
    }

    /// <summary>게스트 — 호스트 사본을 런타임에 입혔다(<see cref="ProfileService.ReceiveFromHost"/>). 손에 든 것을 모아 쓴다.</summary>
    public static void QueueGuestProfile()
    {
        if (!ProfileService.IsGuest || !SceneFlow.IsInGarrison || SceneFlow.IsLoading || PlayerPilot.Local == null) return;
        s_guestQueued = CaptureLocalProfile();
    }

    /// <summary>
    /// 모아 둔 게스트 끼우기를 쓴다 — <see cref="GuestWriteSeconds"/>에 한 번. <see cref="SaveDriver"/>가 매 프레임.
    /// 세션을 나온 다음 프레임이면 자기 주둔지를 읽는다(끼우기는 나올 때 이미 함).
    /// </summary>
    public static void FlushGuest(bool force = false)
    {
        if (s_reloadNext && !force)
        {
            s_reloadNext = false;
            if (ReloadPending && !ProfileService.IsGuest && !s_quitting && Application.isPlaying
                && Enabled && SessionOpen && SceneFlow.IsInGarrison && !SceneFlow.IsLoading)
                ReloadOwnGarrison();
            return; // 못 읽었으면 ReloadPending 그대로 — 주둔지 첫 저장 자리에서 ResumeAfterGuest
        }

        if (s_guestQueued == null) return;
        if (!force && Time.unscaledTime < s_guestNextWrite) return;

        ProfileSnapshot profile = s_guestQueued;
        s_guestQueued = null;
        s_guestNextWrite = Time.unscaledTime + GuestWriteSeconds;
        WriteGuestSplice(profile, false, null, rotate: false);
    }

    // 나갈 때 파일에 남길 개인 것 — 손에 든 것(주둔지). 필드면 없음(돌아와서 ResumeAfterGuest).
    private static ProfileSnapshot GuestFinalProfile()
    {
        if (!SceneFlow.IsInGarrison || SceneFlow.IsLoading || PlayerPilot.Local == null) return null;
        return CaptureLocalProfile();
    }

    /// <summary>
    /// 게스트가 세션을 나왔다(까닭 무관). 개인 것을 파일에 끼우고 자기 주둔지를 다시 읽는다.
    /// 주둔지 밖이면 미룬다 — 돌아오면 들고 온 것(출격 결과)을 끼운 뒤 읽는다(<see cref="ResumeAfterGuest"/>).
    /// 끄는 중·플레이 끝이면 씬을 열지 않는다.
    /// </summary>
    public static void EndGuestSave(ProfileService.LeaveMode mode)
    {
        if (mode == ProfileService.LeaveMode.Discard)
        {
            ResetGuest(); // 새 게임이 파일을 치운다
            return;
        }

        ProfileSnapshot final = Application.isPlaying && Enabled && SessionOpen ? GuestFinalProfile() : null;
        s_guestQueued = null;
        if (final != null) WriteGuestSplice(final, false, null, rotate: false);

        // 남은 평소 저장을 막는다 — 타이틀(CloseSession)·다시 읽기가 푼다
        ReloadPending = true;
        if (mode == ProfileService.LeaveMode.Keep || s_quitting || !Application.isPlaying) return;
        if (!SceneFlow.IsInGarrison || SceneFlow.IsLoading) return; // 돌아오면 SaveDriver → ResumeAfterGuest

        s_reloadNext = true; // 끊기 처리 안이다(끄는 중일 수도) — 다음 프레임에
    }

    /// <summary>필드에서 세션을 나왔다가 주둔지로 돌아왔다 — 들고 온 것을 끼우고 다시 읽는다. <see cref="SaveDriver"/>가 주둔지 첫 저장 자리에서.</summary>
    public static void ResumeAfterGuest()
    {
        if (!ReloadPending || s_reloadNext || ProfileService.IsGuest || s_quitting || !Application.isPlaying) return;
        if (!Enabled || !SessionOpen || !SceneFlow.IsInGarrison || SceneFlow.IsLoading) return;

        if (PlayerPilot.Local != null) WriteGuestSplice(CaptureLocalProfile(), false, null, rotate: false);
        ReloadOwnGarrison();
    }

    // 게스트 끼우기 — 파일(본 → 직전)을 읽어 개인 부분만 바꿔 쓴다. 못 읽으면 쓰지 않는다(경고).
    private static void WriteGuestSplice(ProfileSnapshot profile, bool inSortie, string sortieName, bool rotate)
    {
        if (!Enabled || !SessionOpen || profile == null) return;

        SaveFile file = TryRead(PathMain) ?? TryRead(PathPrev);
        if (file == null || file.data == null || file.version != Version)
        {
            Debug.LogWarning("[SaveSystem] 게스트 프로필 — 자기 저장을 못 읽어 쓰지 않았다.");
            return;
        }

        file.data.PutProfile(profile);
        Write(file.data, inSortie, inSortie ? sortieName : null, guest: !rotate);
    }

    // 자기 저장을 다시 읽어 주둔지를 연다. 조종권은 남기고 프로필만 비웠다가 파일 것으로 채운다(새 게임과 같은 길).
    private static void ReloadOwnGarrison()
    {
        ReloadPending = true;
        SceneFlow.ReloadGarrison(() =>
        {
            // 필드에서 끊겨 돌아온 판의 결과 — 다시 읽은 뒤에도 결과 화면이 뜨게. 개체는 새 번호로 읽히니 떼어 낸다(이름·개수만).
            // "새것" 점도 옛 번호를 가리킨다 — 다 지우고, 개체 없는 얻은 것만 다시 찍는다(아이템 Id 키라 번호와 무관).
            RunResult result = PlayerPilot.Local != null ? PlayerPilot.Local.Profile.LastResult : null;
            List<HighlightKey> remark = null;
            if (result != null)
            {
                Highlight.ClearAll(HighlightType.NewItem);
                if (result.Extracted)
                    for (int i = 0; i < result.Gained.Count; i++)
                        if (result.Gained[i].instanceId == 0) (remark ??= new()).Add(HighlightKey.ForItem(result.Gained[i]));
                result.DetachInstances();
            }

            BaseState.ResetForNewGame();
            for (int i = 0; i < PlayerPilot.All.Count; i++) ClearProfile(PlayerPilot.All[i].Profile);
            ItemInstanceRegistry.Clear();
            ResetGuest();

            if (TryLoad())
            {
                if (PlayerPilot.Local != null) BaseState.ApplyPendingPersonal(PlayerPilot.Local.Profile);
            }
            else
            {
                Debug.LogError("[SaveSystem] 다시 읽기 실패 — 빈 주둔지로 연다.");
                GarrisonBootstrap.AllowAgain();
                Continued = false;
            }

            if (result != null && PlayerPilot.Local != null) PlayerPilot.Local.Profile.LastResult = result;
            if (remark != null) for (int i = 0; i < remark.Count; i++) Highlight.Mark(HighlightType.NewItem, remark[i]);
            SessionOpen = true;
        });
    }

    #endregion

    #region 새 게임

    /// <summary>
    /// 새 게임 — 지금 저장을 직전 파일로 옮기고, 기지·개인 것·아이템 개체를 비운 뒤 주둔지를 다시 연다 → 시작 구성이 입혀진다.
    /// 어느 씬에서든 부를 수 있다(타이틀·일시정지). 이 실행은 이제부터 저장한다.
    /// </summary>
    public static void NewGame()
    {
        if (SceneFlow.IsLoading) return;

        s_notices.Clear(); // 지난 저장을 읽으며 모은 알림(자리 비움 등)은 새 게임과 상관없다
        StartNew();
    }

    private static void StartNew()
    {
        // 주둔지를 못 열면 파일도 건드리지 않는다 — 지난 판만 치우고 멈추는 일이 없게.
        if (SceneFlow.IsLoading || !Application.CanStreamedLevelBeLoaded(SceneFlow.GarrisonScene))
        {
            Debug.LogError($"[Save] 새 게임 — {SceneFlow.GarrisonScene}을 열 수 없어 저장을 건드리지 않았다.");
            return;
        }

        // 협동 중이면 먼저 끊는다 — 호스트는 게스트 개체를, 게스트는 끼우기를 정리(레지스트리를 비우기 전에)
        ProfileService.RequestLeave(ProfileService.LeaveMode.Discard);

        // 지난 판은 켤 때 읽지 않는 이름으로 치운다 — 직전 파일로 옮기면 첫 저장 전에 꺼졌을 때 지난 판이 이어 하기로 돌아온다.
        // 치운 판 = 읽히는 것 중 최신(본 → 직전). 둘 다 깨졌으면 있던 치운 판을 덮지 않는다.
        // 순서: 본 파일은 맨 끝에 옮기거나 지운다 — 사이에 꺼져도 본 파일이 남아 지난 판을 이어 한다.
        // 옛 버전 백업에 실패한 실행은 파일을 건드리지 않는다(s_versionBackupFailed).
        if (!s_versionBackupFailed)
        try
        {
            if (TryRead(PathMain) != null)
            {
                if (File.Exists(PathPrev)) File.Delete(PathPrev);
                if (File.Exists(PathDiscarded)) File.Delete(PathDiscarded);
                File.Move(PathMain, PathDiscarded);
            }
            else if (TryRead(PathPrev) != null)
            {
                // 본 파일은 깨졌다 — 먼저 지운다. 사이에 꺼져도 "깨짐 → 직전으로" 알림 없이 직전 파일로 이어 한다.
                if (File.Exists(PathMain)) File.Delete(PathMain);
                if (File.Exists(PathDiscarded)) File.Delete(PathDiscarded);
                File.Move(PathPrev, PathDiscarded);
            }
            else
            {
                if (File.Exists(PathPrev)) File.Delete(PathPrev);
                if (File.Exists(PathMain))
                {
                    if (File.Exists(PathDiscarded)) File.Delete(PathMain);
                    else File.Move(PathMain, PathDiscarded); // 살펴볼 거리로만
                }
            }
        }
        catch (Exception e) { Debug.LogException(e); }

        SceneFlow.ReloadGarrison(() =>
        {
            BaseState.ResetForNewGame();

            for (int i = 0; i < PlayerPilot.All.Count; i++)
            {
                ClearProfile(PlayerPilot.All[i].Profile);
            }

            ItemInstanceRegistry.Clear();
            GarrisonBootstrap.AllowAgain();

            Enabled = !s_versionBackupFailed;
            Continued = false;
            SessionOpen = true;
            ResetGuest();
        });
    }

    #endregion
}
