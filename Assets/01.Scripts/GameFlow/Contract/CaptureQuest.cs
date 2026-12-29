using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 확보 의뢰(<see cref="ContractObjectiveType.Capture"/>) 한 판의 진행 — <see cref="ContractTracker"/>가 의뢰를 받은 지역에서 만든다.
///
/// | 단계 | 무엇 | 다음 |
/// |---|---|---|
/// | <see cref="CapturePhase.Strongholds"/> | 거점 전부 파괴(추적기가 알려 줌) | 핵심 자리에 상호작용이 생긴다 |
/// | <see cref="CapturePhase.Ready"/> | 핵심 자리 E — 비용은 기체 적재함에서 | 터를 만들고(<see cref="SiteState.Pending"/>) 거점 핵심을 세운다 |
/// | <see cref="CapturePhase.Defending"/> | <see cref="DefendSeconds"/>초 버틴다, 물결 <see cref="WaveCount"/>. 하이브 경계 시계는 멈춘다(<see cref="HoldsClock"/>) | 성공 = 확보, 핵심이 부서지면 실패 |
/// | <see cref="CapturePhase.Done"/> | 터가 기지가 된다(Pending 해제 → 탈출구 다시 열림·저장) | — |
/// | <see cref="CapturePhase.Failed"/> | 핵심은 부서진 채, 판은 계속. 터는 떠날 때 버린다(<see cref="SceneFlow"/>) | 다음 판에 다시 |
///
/// 방어 시간은 판 안의 연출 시계(float) — 저장·동기화하지 않는다(방어 중 저장은 터를 빼고 적는다).
/// TODO(협동 C-8): 호스트만 돈다. 게스트에게 단계·남은 시간을 보내야 한다.
/// </summary>
public class CaptureQuest : MonoBehaviour, IInteractable, IEnemyDirector
{
    public const int CoreDataId = 14; // Building_StrongholdCore
    public const float DefendSeconds = 90f;
    public const int WaveCount = 2;
    private static readonly int[] s_waveSize = { 6, 9 };
    private const float Reach = 4f;
    private const float ThreatRange = 10f; // 이보다 가까운 기체·포탑은 먼저 쏜다

    public static CaptureQuest Current { get; private set; }

    /// <summary>핵심을 놓고 방어 중 — 하이브 경계 시계가 멈춘다.</summary>
    public static bool HoldsClock => Current != null && Current.Phase == CapturePhase.Defending;

    public CapturePhase Phase { get; private set; } = CapturePhase.Strongholds;
    public ContractDataSO Contract { get; private set; }
    public Vector2 CoreSite { get; private set; }

    /// <summary>잃은 지역 되찾기(C-6) — 의뢰는 이미 끝났다(끝내도 완료가 없다). 핵심을 놓으면 폐허가 부서진 건물로 돌아온다.</summary>
    public bool Recapture { get; private set; }

    /// <summary>버틴 시간(초, 내림). 의뢰 진행 표시.</summary>
    public int HeldSeconds => Mathf.FloorToInt(_held);

    private float _held;
    private int _wavesSent;
    private int _coreId;
    private readonly List<Enemy> _attackers = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    public static CaptureQuest Create(Transform parent, ContractDataSO contract, Vector2 coreSite, bool recapture = false)
    {
        GameObject go = new("CaptureQuest");
        go.transform.SetParent(parent, false);
        go.transform.position = coreSite;
        CaptureQuest quest = go.AddComponent<CaptureQuest>();
        quest.Contract = contract;
        quest.CoreSite = coreSite;
        quest.Recapture = recapture;
        return quest;
    }

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        InteractableRegistry.Unregister(this);
        if (Current == this) Current = null;
    }

    /// <summary>추적기가 매 검사마다 — 거점이 다 부서졌나.</summary>
    public void SetStrongholdsCleared(bool cleared)
    {
        if (Phase == CapturePhase.Strongholds && cleared)
        {
            Phase = CapturePhase.Ready;
            InteractableRegistry.Register(this);
            Toast.Show(Localization.Get("contract.capture.ready", "거점 전부 파괴 — 핵심 자리에 거점 핵심을 세울 수 있습니다"));
        }
    }

    #region 설치

    public Vector2 InteractPosition => CoreSite;

    public string InteractLabel
        => Localization.Format("contract.capture.place", "거점 핵심 설치 ({0})", CostText());

    public bool CanInteract(Agent who) => Phase == CapturePhase.Ready && who != null && who == PlayerPilot.LocalMecha;

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;

        BuildingDataSO core = CoreData;
        Inventory cargo = CargoOf(who);
        BuildingDataSO.Level first = core != null ? core.GetLevel(1) : null;
        if (first == null || cargo == null) return;

        CostWallet wallet = CostWallet.Single(cargo);
        if (!wallet.CanAfford(first.cost))
        {
            Toast.Warn(Localization.Format("contract.capture.cost", "적재함에 재료가 모자랍니다 — {0}", CostText()));
            return;
        }

        if (!Place(core, out string reason))
        {
            Toast.Warn(reason);
            return;
        }

        wallet.TryPay(first.cost);
    }

    /// <summary>터를 만들고(퀘스트 중) 핵심을 세워 방어를 시작한다. 비용은 부르는 쪽(검증·치트는 공짜).</summary>
    public bool Place(BuildingDataSO core, out string reason)
    {
        reason = Localization.Get("contract.capture.noSite", "여기에는 핵심을 세울 수 없습니다");
        FieldSiteHost host = FieldSiteHost.Current;
        if (core == null || host == null) return false;
        if (!HasRoomFor(core.Size)) return false; // 켜기 전에 — 실패하면 터·벽이 그대로
        bool wasEnabled = host.IsEnabled;
        if (FieldRuins.Current != null) FieldRuins.Current.ClearWalls(); // 폐허 벽 — 격자가 땅을 읽기 전에 걷는다
        if (!host.Enable(pending: true))
        {
            if (FieldRuins.Current != null) FieldRuins.Current.Apply();
            return false;
        }

        BaseBuilder builder = BaseBuilder.Current;
        string why = null;
        if (builder == null || !builder.AddBuilt(core, CoreSite, 1, out why))
        {
            // 땅은 됐는데 격자(건물·남은 블록)가 막았다 — 켠 것을 되돌린다
            if (!wasEnabled) host.Abort();
            if (FieldRuins.Current != null) FieldRuins.Current.Apply();
            if (!string.IsNullOrEmpty(why)) reason = why;
            return false;
        }
        int restored = FieldRuins.RestoreBuildings(builder); // 핵심 다음에 — 핵심 자리를 막지 않게

        _coreId = 0;
        List<BuildingRecord> built = BaseState.Current.Buildings;
        for (int i = 0; i < built.Count; i++)
            if (built[i].dataId == CoreDataId) _coreId = built[i].id;
        Phase = CapturePhase.Defending;
        _held = 0f;
        _wavesSent = 0;
        InteractableRegistry.Unregister(this);
        Toast.Show(Localization.Format("contract.capture.defend", "거점 핵심 설치 — {0}초 동안 지키십시오", (int)DefendSeconds));
        if (restored > 0) Toast.Show(Localization.Format("contract.capture.ruins", "폐허 {0}곳이 부서진 건물로 돌아왔습니다 — 확보하면 드론이 싸게 고칩니다", restored));
        return true;
    }

    private const int CoreSearchRings = 16; // BaseBuilder.AddBuilt와 같은 범위

    // 맵 땅만으로 본 핵심 자리 — CoreSite 둘레 CoreSearchRings 안에 size×size가 다 바닥(폐허 벽은 걷을 것이라 바닥)인 곳이 있나.
    private bool HasRoomFor(int size)
    {
        MapGrid grid = FieldMap.Current != null ? FieldMap.Current.Grid : null;
        if (grid == null) return true; // 맵 없음(테스트) — 격자가 판정한다
        size = Mathf.Max(1, size);
        FieldRuins ruins = FieldRuins.Current;

        Vector2 local = CoreSite - grid.Origin - Vector2.one * (size * 0.5f);
        Vector2Int origin = new(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.y));
        for (int ring = 0; ring < CoreSearchRings; ring++)
        for (int dx = -ring; dx <= ring; dx++)
        for (int dy = -ring; dy <= ring; dy++)
        {
            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
            Vector2Int cell = origin + new Vector2Int(dx, dy);
            bool ok = true;
            for (int y = 0; y < size && ok; y++)
            for (int x = 0; x < size && ok; x++)
            {
                Vector2Int c = cell + new Vector2Int(x, y);
                if (c.x < 0 || c.y < 0 || c.x >= grid.Width || c.y >= grid.Height) { ok = false; break; }
                TerrainType t = grid.Get(c);
                if (t.IsWall() && (ruins == null || !ruins.IsRuinWall(c))) ok = false;
                else if (t == TerrainType.Chasm || t == TerrainType.Block) ok = false;
            }
            if (ok) return true;
        }
        return false;
    }

    private static BuildingDataSO CoreData
    {
        get
        {
            BaseBuilder builder = FieldSiteHost.Current != null ? FieldSiteHost.Current.Builder : BaseBuilder.Current;
            return builder != null ? builder.FindData(CoreDataId) : null;
        }
    }

    private static Inventory CargoOf(Agent who)
    {
        InventoryController inv = who != null ? who.GetCompo<InventoryController>() : null;
        return inv != null ? inv.Inventory : null;
    }

    private static string CostText()
    {
        BuildingDataSO core = CoreData;
        BuildingDataSO.Level first = core != null ? core.GetLevel(1) : null;
        if (first == null) return string.Empty;

        StringBuilder sb = new();
        for (int i = 0; i < first.cost.Count; i++)
        {
            ItemAmount a = first.cost[i];
            if (!a.IsValid) continue;
            if (sb.Length > 0) sb.Append(" · ");
            sb.Append(a.item.DisplayName).Append(' ').Append(a.count);
        }
        return sb.ToString();
    }

    #endregion

    #region 방어

    private void Update()
    {
        if (Phase != CapturePhase.Defending) return;

        BuildingRecord core = BaseState.Current.Find(_coreId);
        if (core == null || core.IsBroken)
        {
            Fail();
            return;
        }

        // 물결 = 0초·절반에(2개). 둘레 고리에서 — 핵심을 노린다.
        float waveAt = _wavesSent * DefendSeconds / WaveCount;
        if (_wavesSent < WaveCount && _held >= waveAt)
        {
            HiveAlert hive = HiveAlert.Current;
            int size = s_waveSize[Mathf.Min(_wavesSent, s_waveSize.Length - 1)];
            if (hive != null) hive.SpawnAround(CoreSite, size, HiveAlert.ThreatFor(FieldMap.Current), this, _attackers);
            _wavesSent++;
            Toast.Warn(Localization.Format("contract.capture.wave", "적 물결 {0}/{1}", _wavesSent, WaveCount));
        }

        _held += Time.deltaTime;
        if (_held >= DefendSeconds) Succeed();
    }

    private void Succeed()
    {
        Phase = CapturePhase.Done;
        _held = DefendSeconds;

        SiteState site = BaseState.Current.ActiveSite;
        if (!site.IsGarrison) site.Pending = false;
        if (ResourceFieldGenerator.Field != null) ResourceFieldGenerator.Field.BindSite(); // 이제 기지 — 맵 광석을 터로

        // 남은 공격대는 하이브 경계 증원 규칙으로(가장 가까운 기체를 쫓는다).
        for (int i = 0; i < _attackers.Count; i++)
        {
            EnemyAIController ai = _attackers[i] != null ? _attackers[i].GetCompo<EnemyAIController>() : null;
            if (ai != null && HiveAlert.Current != null) ai.SetDirector(HiveAlert.Current);
        }
        _attackers.Clear();

        string name = FieldMap.Current != null && FieldMap.Current.Region != null ? FieldMap.Current.Region.DisplayName : string.Empty;
        Toast.Show(Localization.Format("contract.capture.done", "지역 확보 — {0}", name));

        // 폐허는 이제 이 터의 건물 — 상자에 남은 것은 창고로, 기록은 지운다.
        // 창고가 차 남으면 상자와 기록(건물 없이 남은 것만)을 둔다 — 터가 있으니 다시 폐허로 읽히지 않는다(HasSite).
        RuinsRecord ruins = site.IsGarrison ? null : BaseState.Current.Regions.FindRuins(site.RegionId);
        if (ruins != null)
        {
            bool all = FieldRuins.Current == null || FieldRuins.Current.AbsorbCrate(site.Storage);
            if (all) BaseState.Current.Regions.RemoveRuins(site.RegionId);
            else ruins.pieces.Clear();
        }
        if (Recapture) SaveSystem.SaveGarrison(); // 의뢰 완료가 없어 따로 적는다
    }

    private void Fail()
    {
        Phase = CapturePhase.Failed;
        Toast.Warn(Localization.Get("contract.capture.failed", "거점 핵심이 부서졌습니다 — 확보 실패"));
        for (int i = 0; i < _attackers.Count; i++)
        {
            EnemyAIController ai = _attackers[i] != null ? _attackers[i].GetCompo<EnemyAIController>() : null;
            if (ai != null && HiveAlert.Current != null) ai.SetDirector(HiveAlert.Current);
        }
        _attackers.Clear();
    }

    #endregion

    #region IEnemyDirector — 가까운 위협 먼저, 없으면 핵심

    public TargetBase PickTarget(EnemyAIController ai)
    {
        Vector2 from = ai.transform.position;
        TargetBase threat = RaidDirector.Nearest(ai, from, Mathf.Max(ai.AttackRange, ThreatRange), turretsOnly: false);
        if (threat != null) return threat;

        Building building = BaseBuilder.Current != null ? BaseBuilder.Current.FindSpawned(_coreId) : null;
        TargetBase core = building != null && building.Body != null ? building.Body.Target : null;
        return core != null && core.IsTargetable ? core : null;
    }

    public Vector2 MarchDirection(EnemyAIController ai)
        => ai.HasTarget ? ai.PathDirection : (CoreSite - (Vector2)ai.transform.position).normalized;

    #endregion
}

public enum CapturePhase
{
    Strongholds = 0,
    Ready = 1,
    Defending = 2,
    Done = 3,
    Failed = 4,
}
