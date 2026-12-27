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
    }

    private readonly List<Track> _tracks = new();
    private int _kills;
    private float _nextCheck;
    private readonly FieldRunScan _scan = new();

    /// <summary>이 판에 훑은 칸(잡일 탐사 의뢰). 맵 교체에서 0.</summary>
    public FieldRunScan RunScan => _scan;

    private void Start()
    {
        ContractService.BeginRun();
        Enemy.OnAnyDeadEvent += HandleEnemyDead;
        if (_map == null) return;

        _map.OnLoadedEvent += Setup;
        Setup();
    }

    private void OnDestroy()
    {
        Enemy.OnAnyDeadEvent -= HandleEnemyDead;
        if (_map != null) _map.OnLoadedEvent -= Setup;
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
        _tracks.Clear();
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
                : c.Objective == ContractObjectiveType.DestroyStrongholds ? _map.Data.Strongholds
                : c.Objective == ContractObjectiveType.Interact ? _map.Data.Interacts
                : null;
            if (source != null) track.points.AddRange(source);

            if (c.Objective == ContractObjectiveType.Interact && _uplinkPrefab != null)
                for (int k = 0; k < track.points.Count; k++)
                    track.uplinks.Add(Instantiate(_uplinkPrefab, _map.Grid.CellCenter(track.points[k]), Quaternion.identity, transform));

            _tracks.Add(track);
        }
    }

    private void Update()
    {
        // TODO(협동): 조종사마다 따로 센다.
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha != null && !mecha.IsDead) _scan.Scan(mecha.transform.position);

        if (Time.time < _nextCheck || _tracks.Count == 0) return;
        _nextCheck = Time.time + _checkInterval;

        ContractState state = ContractService.State;
        if (state == null) return;

        for (int i = _tracks.Count - 1; i >= 0; i--)
        {
            Track track = _tracks[i];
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
    }

    private int Measure(Track track, out bool met)
    {
        ContractDataSO c = track.contract;
        int amount = c.Amount;

        // 합류 게스트 — 적은 호스트 것이라 이쪽 스포너가 세지 않는다. 적 기반 목표는 진행하지 않는다(호스트 진행 공유는 D-7c).
        if (NetWorldTransport.IsJoined
            && (c.Objective == ContractObjectiveType.KillRatio || c.Objective == ContractObjectiveType.DestroyStrongholds))
        {
            met = false;
            return 0;
        }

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
                int total = _spawner != null ? _spawner.TotalEnemies : 0;
                int permille = total <= 0 ? 1000 : Mathf.Min(1000, _kills * 1000 / total);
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
            default:
                met = false;
                return 0;
        }
    }

    private static int Target(int amount, int points) => amount > 0 ? Mathf.Min(amount, points) : points;
}
