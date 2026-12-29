using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 필드에서 받은 의뢰의 진행을 본다. 필드 씬에 하나(FieldMap 옆). 이 판의 지역(<see cref="FieldMap.Region"/>)과 같은 지역 의뢰만.
/// 목표를 채운 순간 끝낸다(<see cref="ContractService.Complete"/>). 탈출이 필요한 것은 <see cref="ActiveContract.met"/>만 세우고 판 끝(<see cref="ContractService.EndRun"/>)에서.
/// 거점·통신 자리 = 의뢰 SO의 칸, 비면 맵 표시(<see cref="MapDataSO.Strongholds"/>·<see cref="MapDataSO.Interacts"/>).
/// </summary>
public class ContractTracker : MonoBehaviour
{
    [SerializeField] private FieldMap _map;
    [SerializeField] private FieldEnemySpawner _spawner;
    [SerializeField] private ContractUplink _uplinkPrefab;

    [Tooltip("거점 자리에서 이 칸 안의 적 자리를 그 거점으로 본다.")]
    [SerializeField, Min(1)] private int _strongholdRadius = 8;

    [SerializeField, Min(0.1f)] private float _checkInterval = 0.5f;

    private sealed class Track
    {
        public ContractDataSO contract;
        public readonly List<Vector2Int> points = new();
        public readonly List<ContractUplink> uplinks = new();
        public CaptureQuest capture; // 확보 의뢰만
        public bool recapture;       // 잃은 지역 되찾기 — 받은 의뢰가 아니다(완료 없음)
    }

    private readonly List<Track> _tracks = new();
    private readonly HashSet<LootContainer> _searched = new();
    private int _kills;
    private float _nextCheck;
    private readonly FieldRunScan _scan = new();

    /// <summary>이 판에 훑은 칸(잡일 탐사 의뢰). 맵 교체에서 0.</summary>
    public FieldRunScan RunScan => _scan;

    /// <summary>필드의 것(씬에 하나). 협동 호스트가 처치 수·거점을 게스트에게 알린다.</summary>
    public static ContractTracker Current { get; private set; }

    /// <summary>이 판 처치 비율 ‰(맵 적만 — 증원·소환 제외, 분모 <see cref="FieldEnemySpawner.TotalEnemies"/>). 적이 없는 맵이면 1000.</summary>
    public int KillPermille
    {
        get
        {
            int total = _spawner != null ? _spawner.TotalEnemies : 0;
            return total <= 0 ? 1000 : Mathf.Min(1000, _kills * 1000 / total);
        }
    }

    public FieldEnemySpawner Spawner => _spawner;

    /// <summary>이 판에 다 뒤진 보관함 수(로컬 기체). "뒤지기" 의뢰.</summary>
    public int SearchedCount => _searched.Count;

    /// <summary>
    /// 목표 줄·화살표에 쓸 것 — 이 지역에서 보는 의뢰 중 아직 못 채운 것. 가리킬 자리가 있는 것(뒤지기·거점·통신)을
    /// 넓이로 재는 것(탐사·처치율)보다 먼저. 없으면 null.
    /// </summary>
    public ContractDataSO FirstOpen
    {
        get
        {
            ContractState state = ContractService.State;
            if (state == null) return null;
            ContractDataSO fallback = null;
            for (int i = 0; i < _tracks.Count; i++)
            {
                ActiveContract a = state.Find(_tracks[i].contract.Id);
                if (a == null || a.met) continue;
                ContractObjectiveType o = _tracks[i].contract.Objective;
                if (o != ContractObjectiveType.Explore && o != ContractObjectiveType.KillRatio) return _tracks[i].contract;
                if (fallback == null) fallback = _tracks[i].contract;
            }
            return fallback;
        }
    }

    /// <summary>이 지역에서 보는 의뢰 중 채웠고 탈출만 남은 것이 있나.</summary>
    public bool AnyAwaitingExtraction
    {
        get
        {
            ContractState state = ContractService.State;
            if (state == null) return false;
            for (int i = 0; i < _tracks.Count; i++)
            {
                ActiveContract a = state.Find(_tracks[i].contract.Id);
                if (a != null && a.met) return true;
            }
            return false;
        }
    }

    private void Awake() => Current = this;

    private void Start()
    {
        ContractService.BeginRun();
        Enemy.OnAnyDeadEvent += HandleEnemyDead;
        LootContainer.OnAnySearchedEvent += HandleSearched;
        if (_map == null) return;

        _map.OnLoadedEvent += Setup;
        Setup();
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        Enemy.OnAnyDeadEvent -= HandleEnemyDead;
        LootContainer.OnAnySearchedEvent -= HandleSearched;
        if (_map != null) _map.OnLoadedEvent -= Setup;
        FieldGuide.Clear(this);
    }

    // TODO(협동): 조종사마다 따로 센다 — 지금은 로컬 기체가 다 뒤진 것만.
    private void HandleSearched(LootContainer container, Agent viewer)
    {
        if (container == null || viewer == null || viewer != PlayerPilot.LocalMecha) return;
        _searched.Add(container);
    }

    // 처치율은 맵 적 기준 — 하이브 경계 증원·보스가 부른 적은 안 센다(분모 TotalEnemies에도 없다).
    private void HandleEnemyDead(Enemy enemy)
    {
        if (enemy != null && !enemy.CountsForContracts) return;
        if (HiveAlert.Current != null && HiveAlert.Current.IsReinforcement(enemy)) return;
        _kills++;
    }

    private void Setup()
    {
        for (int i = 0; i < _tracks.Count; i++)
        for (int k = 0; k < _tracks[i].uplinks.Count; k++)
            if (_tracks[i].uplinks[k] != null) Destroy(_tracks[i].uplinks[k].gameObject);
        for (int i = 0; i < _tracks.Count; i++)
            if (_tracks[i].capture != null) Destroy(_tracks[i].capture.gameObject);
        _tracks.Clear();
        _searched.Clear();
        _kills = 0;
        _scan.Reset(_map);

        ContractState state = ContractService.State;
        RegionDataSO region = _map.Region;
        if (state == null || region == null || _map.Grid == null) return;

        for (int i = 0; i < state.active.Count; i++)
        {
            ActiveContract a = state.active[i];
            ContractDataSO c = ContractDatabaseSO.Find(a.contractId);
            if (c == null || a.regionId != region.Id) continue;

            Track track = new() { contract = c };
            IReadOnlyList<Vector2Int> source = c.Points.Count > 0 ? c.Points
                : c.Objective is ContractObjectiveType.DestroyStrongholds or ContractObjectiveType.Capture ? _map.Data.Strongholds
                : c.Objective == ContractObjectiveType.Interact ? _map.Data.Interacts
                : null;
            if (source != null) track.points.AddRange(source);

            if (c.Objective == ContractObjectiveType.Interact && _uplinkPrefab != null)
                for (int k = 0; k < track.points.Count; k++)
                    track.uplinks.Add(Instantiate(_uplinkPrefab, _map.Grid.CellCenter(track.points[k]), Quaternion.identity, transform));

            // 확보 — 이미 확보한 지역이면 할 일이 없다(완료는 확보한 판에 났다).
            if (c.Objective == ContractObjectiveType.Capture)
            {
                if (BaseState.Current.HasSite(region.Id) || !StartCapture(track, recapture: false)) continue;
            }

            _tracks.Add(track);
        }

        // 잃은 지역(폐허, C-6) — 확보 의뢰는 이미 끝났다. 그 지역 확보 의뢰의 자리로 같은 퀘스트를 의뢰 없이.
        bool hasCapture = false;
        for (int i = 0; i < _tracks.Count; i++) hasCapture |= _tracks[i].capture != null;
        if (!hasCapture && !BaseState.Current.HasSite(region.Id) && BaseState.Current.Regions.FindRuins(region.Id) != null)
        {
            ContractDataSO c = CaptureContractOf(region.Id);
            Track track = c != null ? new Track { contract = c, recapture = true } : null;
            if (track != null)
            {
                track.points.AddRange(c.Points.Count > 0 ? c.Points : _map.Data.Strongholds);
                if (StartCapture(track, recapture: true))
                {
                    _tracks.Add(track);
                    Toast.Show(Localization.Get("contract.capture.recapture", "폐허 — 거점을 다시 정리하고 핵심을 세우면 되찾습니다"));
                }
            }
        }
    }

    // 핵심 자리 = 표식 → 맵 거점 → 의뢰 첫 칸.
    private bool StartCapture(Track track, bool recapture)
    {
        if (BaseAuthority.IsMirror || NetWorldTransport.IsJoined) return false; // 확보·재확보는 호스트만(C-8) — 터는 호스트가 만들고 비춤으로 온다
        Vector2Int core;
        if (!_map.Data.TryGetCoreSite(out core))
        {
            if (track.points.Count == 0) return false;
            core = track.points[0];
        }
        track.capture = CaptureQuest.Create(transform, track.contract, _map.Grid.CellCenter(core), recapture);
        return true;
    }

    private static ContractDataSO CaptureContractOf(int regionId)
    {
        ContractDatabaseSO db = ContractDatabaseSO.Instance;
        if (db == null) return null;
        for (int i = 0; i < db.Contracts.Count; i++)
        {
            ContractDataSO c = db.Contracts[i];
            if (c != null && c.Objective == ContractObjectiveType.Capture && c.RegionId == regionId) return c;
        }
        return null;
    }

    private void Update()
    {
        // TODO(협동): 조종사마다 따로 센다.
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha != null && !mecha.IsDead) _scan.Scan(mecha.transform.position);

        if (Time.time < _nextCheck) return;
        _nextCheck = Time.time + _checkInterval;

        ContractState state = ContractService.State;
        if (state == null || _tracks.Count == 0) { FieldGuide.Clear(this); return; }

        for (int i = _tracks.Count - 1; i >= 0; i--)
        {
            Track track = _tracks[i];
            if (track.recapture)
            {
                Measure(track, out bool retaken);
                if (retaken) _tracks.RemoveAt(i);
                continue;
            }

            ActiveContract a = state.Find(track.contract.Id);
            if (a == null) { _tracks.RemoveAt(i); continue; } // 끝났거나 분기로 닫혔다
            if (a.met) continue;

            a.progress = Measure(track, out bool met);
            if (!met) continue;

            if (track.contract.RequiresExtraction)
            {
                a.met = true;
                Toast.Show(Localization.Format("contract.met.toast", "의뢰 목표 달성 — 탈출하면 완료: {0}", track.contract.DisplayName));
                continue;
            }

            ContractService.Complete(track.contract);
            _tracks.RemoveAt(i);
        }

        UpdateGuide(state, mecha);
    }

    /// <summary>안내 화살표 — 못 채운 첫 의뢰의 가장 가까운 남은 자리(거점·통신·안 뒤진 보관함). 탐사·처치율은 자리가 없다.</summary>
    private void UpdateGuide(ContractState state, Player mecha)
    {
        ContractDataSO open = FirstOpen;
        Track track = null;
        for (int i = 0; i < _tracks.Count; i++)
            if (_tracks[i].contract == open && !_tracks[i].recapture) track = _tracks[i];
        if (track == null) // 받은 의뢰가 다 끝났으면 되찾기
            for (int i = 0; i < _tracks.Count && track == null; i++)
                if (_tracks[i].recapture) { track = _tracks[i]; open = track.contract; }

        if (track == null || mecha == null || _map.Grid == null) { FieldGuide.Clear(this); return; }

        Vector2 from = mecha.transform.position;
        Vector2 best = Vector2.zero;
        float bestSqr = float.MaxValue;
        System.Action<Vector2> consider = p =>
        {
            float d = (p - from).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = p; }
        };

        switch (open.Objective)
        {
            case ContractObjectiveType.DestroyStrongholds:
                for (int k = 0; k < track.points.Count; k++)
                    if (_spawner == null || !_spawner.IsCleared(track.points[k], _strongholdRadius)) consider(_map.Grid.CellCenter(track.points[k]));
                break;
            case ContractObjectiveType.Capture:
                if (track.capture == null) break;
                if (track.capture.Phase == CapturePhase.Strongholds)
                {
                    for (int k = 0; k < track.points.Count; k++)
                        if (_spawner == null || !_spawner.IsCleared(track.points[k], _strongholdRadius)) consider(_map.Grid.CellCenter(track.points[k]));
                }
                else if (track.capture.Phase is CapturePhase.Ready or CapturePhase.Defending) consider(track.capture.CoreSite);
                break;
            case ContractObjectiveType.Interact:
                for (int k = 0; k < track.uplinks.Count; k++)
                    if (track.uplinks[k] != null && !track.uplinks[k].Linked) consider(track.uplinks[k].transform.position);
                break;
            case ContractObjectiveType.Salvage:
                IReadOnlyList<LootContainer> all = LootContainer.All;
                for (int k = 0; k < all.Count; k++)
                {
                    LootContainer c = all[k];
                    if (c == null || _searched.Contains(c) || !c.CanInteract(mecha)) continue;
                    consider(c.transform.position);
                }
                break;
        }

        if (bestSqr < float.MaxValue) FieldGuide.Set(this, best, GuideTargetType.Objective);
        else FieldGuide.Clear(this);
    }

    private int Measure(Track track, out bool met)
    {
        ContractDataSO c = track.contract;
        int amount = c.Amount;

        switch (c.Objective)
        {
            case ContractObjectiveType.Explore:
            {
                // 잡일은 이 판에 훑은 만큼(완료마다 새로 탐사), 메인·분기는 누적 탐사도.
                int permille = c.Kind == ContractKindType.Misc
                    ? _scan.Permille
                    : BaseState.Current.Regions.ExplorePermille(_map.Region.Id);
                met = permille >= amount;
                return permille;
            }
            case ContractObjectiveType.KillRatio:
            {
                // 합류 게스트 — 적은 호스트 것(거울)이라 호스트 판의 처치 비율을 쓴다. 아직 못 받았으면 0.
                if (NetWorldTransport.IsJoined)
                {
                    int shared = NetWorldTransport.HostKillPermille;
                    met = shared >= 0 && shared >= amount;
                    return Mathf.Max(0, shared);
                }

                int permille = KillPermille;
                met = permille >= amount;
                return permille;
            }
            case ContractObjectiveType.DestroyStrongholds:
            {
                int done = 0;
                for (int k = 0; k < track.points.Count; k++)
                    if (_spawner != null && _spawner.IsCleared(track.points[k], _strongholdRadius)) done++;
                met = track.points.Count > 0 && done >= Target(amount, track.points.Count);
                return done;
            }
            case ContractObjectiveType.Interact:
            {
                int done = 0;
                for (int k = 0; k < track.uplinks.Count; k++)
                    if (track.uplinks[k] != null && track.uplinks[k].Linked) done++;
                met = track.uplinks.Count > 0 && done >= Target(amount, track.uplinks.Count);
                return done;
            }
            case ContractObjectiveType.Capture:
            {
                CaptureQuest quest = track.capture;
                met = quest != null && quest.Phase == CapturePhase.Done;
                if (quest == null) return 0;
                if (quest.Phase == CapturePhase.Strongholds)
                {
                    int cleared = 0;
                    for (int k = 0; k < track.points.Count; k++)
                        if (_spawner != null && _spawner.IsCleared(track.points[k], _strongholdRadius)) cleared++;
                    quest.SetStrongholdsCleared(cleared >= track.points.Count);
                }
                return quest.HeldSeconds;
            }
            case ContractObjectiveType.Salvage:
            {
                int done = _searched.Count;
                met = done >= Mathf.Max(1, amount);
                return done;
            }
            default:
                met = false;
                return 0;
        }
    }

    private static int Target(int amount, int points) => amount > 0 ? Mathf.Min(amount, points) : points;
}
