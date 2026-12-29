using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵에 찍은 자리의 적(<see cref="MapDataSO.Enemies"/>). 다가가면 나오고, 멀어지면 멈춘다(끈다). 처치한 적은 그 판에 다시 안 나온다.
/// 찍어내는 일은 <see cref="EnemyManager.SpawnGroup"/>.
///
/// 거리는 <b>가장 가까운 기체</b> 기준(멀티) + <b>로컬 화면 상자</b>(<see cref="CameraViewBounds"/>, 돌아간 화면을 감싸는 상자 + 여유) — 어느 쪽에든 들면 나온다/깬다, 둘 다 벗어나야 멈춘다.
/// 멈춤 거리·여유가 깨는 쪽보다 넓다 — 경계에서 켜졌다 꺼졌다 하지 않게.
/// 확보 지역(<see cref="SceneFlow.IsInCapturedRegion"/>)이면 거점 둘레·보스 자리를 빼고 떠도는 자리를 반만(<see cref="Rebuild"/>, 맵을 깔 때·Start에 정해진다).
/// </summary>
public class FieldEnemySpawner : MonoBehaviour
{
    [SerializeField] private FieldMap _map;
    [SerializeField] private EnemyManager _enemies;

    [Tooltip("이 안에 들어오면 나온다. 화면 모서리(약 29)보다 멀어야 눈앞에서 생기지 않는다.")]
    [SerializeField, Min(1f)] private float _wakeDistance = 32f;

    [Tooltip("적이 이보다 멀어지면 멈춘다.")]
    [SerializeField, Min(1f)] private float _sleepDistance = 44f;

    [Tooltip("화면(돌아간 화면을 감싸는 상자)에서 이만큼 밖이면 나온다. 화면 안에서 생기지 않게 깨는 거리와 함께 본다.")]
    [SerializeField, Min(0f)] private float _wakeViewMargin = 4f;

    [Tooltip("화면 상자에서 이만큼 밖이어야 멈춘다. 화면 안·근처의 적은 기체 거리와 상관없이 끄지 않는다(줌·앞보기·회전).")]
    [SerializeField, Min(0f)] private float _sleepViewMargin = 10f;

    [SerializeField, Min(0.05f)] private float _checkInterval = 0.25f;

    private sealed class Site
    {
        public MapDataSO.EnemySpot spot;
        public int mapIndex; // MapDataSO.Enemies 안의 번호 — 협동 진행 전송은 이 번호로(확보 지역은 빠진 자리가 있어 목록 번호가 다르다)
        public bool spawned;
        public int spawnedCount; // 실제로 나온 수 — 하이브 경계로 위협이 올라 나온 자리는 맵 위협 기준보다 많다
        public readonly List<Enemy> members = new();
    }

    private readonly List<Site> _sites = new();
    private float _nextCheck;

    // 잠재움 — 이 원 안의 자리는 안 나오고, 이미 나온 무리는 꺼 둔다(첫 출격 훈련 자리, TutorialFieldSession).
    private bool _hold;
    private Vector2 _holdCenter;
    private float _holdRadius;

    public int SiteCount => _sites.Count;

    /// <summary>잠재움 원 안이라 안 나오거나 꺼 둔 자리 수(검사 기준).</summary>
    public int HeldSiteCount { get; private set; }

    /// <summary>
    /// 이 원 안의 자리를 잠재운다 — 안 나오고, 이미 나온 무리는 꺼 둔다. <see cref="ReleaseHold"/>로 풀면 다음 검사부터 평소대로(가까우면 나옴·깨어남).
    /// 처치 기록·위치는 그대로 남는다.
    /// </summary>
    public void SetHold(Vector2 center, float radius)
    {
        _hold = true;
        _holdCenter = center;
        _holdRadius = radius;
        _nextCheck = 0f;
    }

    public void ReleaseHold()
    {
        if (!_hold) return;
        _hold = false;
        HeldSiteCount = 0;
        _nextCheck = 0f;
    }

    private bool IsHeld(Site site)
        => _hold && Vector2.Distance(_map.Grid.CellCenter(site.spot.cell), _holdCenter) <= _holdRadius;

    public int SpawnedCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _sites.Count; i++) if (_sites[i].spawned) n++;
            return n;
        }
    }

    private void Start()
    {
        if (_map == null) return;

        _map.OnLoadedEvent += Rebuild;
        Rebuild();
    }

    private void OnDestroy()
    {
        if (_map != null) _map.OnLoadedEvent -= Rebuild;
    }

    private void Rebuild()
    {
        // 맵 교체(치트)에서는 관리자가 치우지 않는다. 새 판에서는 이미 비어 있다.
        for (int i = 0; i < _sites.Count; i++)
        for (int k = 0; k < _sites[i].members.Count; k++)
            if (_sites[i].members[k] != null) Destroy(_sites[i].members[k].gameObject);

        _sites.Clear();
        if (_map.Grid == null) return;

        // 확보 지역 — 보스 자리는 빼고, 거점 둘레 자리는 이미 정리된 자리로 둔다(안 나옴·거점 파괴 의뢰는 끝난 것으로),
        // 남은 떠도는 자리는 둘에 하나(맵 순서 짝수 번째 — 시드 없이 같은 결과).
        bool captured = SceneFlow.IsInCapturedRegion;
        int roaming = 0;
        CapturedSkipped = 0;
        PreClearedCount = 0;
        for (int i = 0; i < _map.Data.Enemies.Count; i++)
        {
            MapDataSO.EnemySpot spot = _map.Data.Enemies[i];
            if (captured && NearStronghold(spot.cell))
            {
                _sites.Add(new Site { spot = spot, mapIndex = i, spawned = true }); // 나온 셈, 산 것 없음 = 정리됨
                PreClearedCount++;
                continue;
            }
            if (captured && (spot.boss || roaming++ % 2 == 1))
            {
                CapturedSkipped++;
                continue;
            }
            _sites.Add(new Site { spot = spot, mapIndex = i });
        }
    }

    /// <summary>확보 지역이라 뺀 자리 수(확인용).</summary>
    public int CapturedSkipped { get; private set; }

    /// <summary>확보 지역이라 처음부터 정리된 자리 수(거점 둘레).</summary>
    public int PreClearedCount { get; private set; }

    /// <summary>목록 번호 → 맵 자리 번호(<see cref="MapDataSO.Enemies"/>). 협동 진행 전송용.</summary>
    public int MapIndexOf(int index) => index >= 0 && index < _sites.Count ? _sites[index].mapIndex : -1;

    /// <summary>적 거점 반경(칸) — <see cref="ContractTracker"/> 기본값과 같다. 확보 지역에서 이 안의 자리는 안 나온다(거점 파괴 상태 유지).</summary>
    public const int StrongholdRadius = 8;

    private bool NearStronghold(Vector2Int cell)
    {
        IReadOnlyList<Vector2Int> strongholds = _map.Data.Strongholds;
        for (int i = 0; i < strongholds.Count; i++)
            if ((strongholds[i] - cell).sqrMagnitude <= StrongholdRadius * StrongholdRadius) return true;
        return false;
    }

    private void Update()
    {
        if (Time.time < _nextCheck || _map == null || _map.Grid == null) return;
        _nextCheck = Time.time + _checkInterval;

        // 합류 게스트 — 적은 호스트 것(거울)이라 자리를 깨우지도 세지도 않는다. 깨우면 빈 무리가 '다 잡음'으로 읽힌다.
        if (NetWorldTransport.IsJoined) return;

        // 로컬 화면 — 기체 거리 원만으로 끄면 넓게 보는 중(줌·앞보기)이나 돌아간 화면 모서리에서 보이는 채로 꺼진다.
        bool hasView = CameraViewBounds.TryGet(Camera.main, _wakeViewMargin, out Rect wakeView);
        CameraViewBounds.TryGet(Camera.main, _sleepViewMargin, out Rect sleepView);

        int held = 0;
        for (int i = 0; i < _sites.Count; i++)
        {
            Site site = _sites[i];
            bool isHeld = IsHeld(site);
            if (isHeld) held++;

            if (!site.spawned)
            {
                Vector2 at = _map.Grid.CellCenter(site.spot.cell);
                if (!isHeld && (NearestMecha(at) <= _wakeDistance || (hasView && wakeView.Contains(at)))) Spawn(site);
                continue;
            }

            for (int k = site.members.Count - 1; k >= 0; k--)
            {
                Enemy enemy = site.members[k];
                if (enemy == null) { site.members.RemoveAt(k); continue; }
                if (enemy.IsDead) continue;

                bool active = enemy.gameObject.activeSelf;
                if (isHeld)
                {
                    if (active) enemy.gameObject.SetActive(false);
                    continue;
                }

                Vector2 pos = enemy.transform.position;
                float distance = NearestMecha(pos);
                if (active && distance > _sleepDistance && !(hasView && sleepView.Contains(pos))) enemy.gameObject.SetActive(false);
                else if (!active && (distance <= _wakeDistance || (hasView && wakeView.Contains(pos)))) enemy.gameObject.SetActive(true);
            }
        }
        HeldSiteCount = held;
    }

    /// <summary>
    /// 이 칸 가까운(<paramref name="radius"/> 칸) 적 자리가 다 나왔고 살아 있는 것이 없는가 — 의뢰의 적 거점 파괴.
    /// 가까운 자리가 하나도 없으면 false(맵·의뢰 자리 오류 — 끝낼 수 없게 둔다).
    /// </summary>
    public bool IsCleared(Vector2Int cell, int radius)
    {
        bool any = false;
        int sqr = radius * radius;

        for (int i = 0; i < _sites.Count; i++)
        {
            Site site = _sites[i];
            if ((site.spot.cell - cell).sqrMagnitude > sqr) continue;

            any = true;
            // 합류 게스트 — 자리를 깨우지 않으니 호스트가 알린 것으로(호스트 판 기준).
            if (NetWorldTransport.IsJoined ? !NetWorldTransport.HostSiteCleared(site.mapIndex) : !IsSiteCleared(i)) return false;
        }

        return any;
    }

    /// <summary>그 자리가 다 나왔고 살아 있는 것이 없다(이 컴퓨터 기준). 협동 의뢰 진행 전송.</summary>
    public bool IsSiteCleared(int index)
    {
        if (index < 0 || index >= _sites.Count) return false;
        Site site = _sites[index];
        if (!site.spawned) return false;
        for (int k = 0; k < site.members.Count; k++)
            if (site.members[k] != null && !site.members[k].IsDead) return false;
        return true;
    }

    /// <summary>이번 판 맵 전체 적 수 — 의뢰 처치 비율의 분모. 나온 자리는 실제 수, 안 나온 자리는 지금 위협(하이브 경계 반영) 기준.</summary>
    public int TotalEnemies
    {
        get
        {
            // Spawn과 같은 위협 — 맵 위협이면 경계가 오른 뒤 분모가 작게 잡혀 처치율 의뢰가 일찍 닫힌다.
            int threat = _map != null ? HiveAlert.ThreatFor(_map) : RegionThreat.Min;
            int n = 0;
            for (int i = 0; i < _sites.Count; i++)
                n += _sites[i].spawned ? _sites[i].spawnedCount : _sites[i].spot.CountAt(threat);
            return n;
        }
    }

    /// <summary>자리를 전부 깨운다(치트). 먼 것은 다음 검사에서 멈춘다.</summary>
    public void SpawnAll()
    {
        if (NetWorldTransport.IsJoined) return;
        for (int i = 0; i < _sites.Count; i++)
            if (!_sites[i].spawned) Spawn(_sites[i]);
    }

    private void Spawn(Site site)
    {
        site.spawned = true;
        if (_enemies == null) return;

        int before = site.members.Count;
        SpawnMembers(site);
        site.spawnedCount = site.members.Count - before;
    }

    private void SpawnMembers(Site site)
    {
        // 하이브 경계가 오르면 새로 깨는 자리도 위협이 오른다(이미 나온 무리는 그대로).
        int threat = HiveAlert.ThreatFor(_map);
        Vector2 at = _map.Grid.CellCenter(site.spot.cell);
        if (site.spot.squad != null)
        {
            _enemies.SpawnSquad(site.spot.squad, at, site.members, threat, _map.Data, site.spot.cell);
            return;
        }

        if (site.spot.unit == null) return;
        if (site.spot.boss)
        {
            Enemy boss = _enemies.SpawnAt(site.spot.unit, at, threat);
            if (boss != null) site.members.Add(boss);
            return;
        }

        _enemies.SpawnGroup(site.spot.unit, _map.Grid.CellCenter(site.spot.cell), RegionThreat.EnemyCount(site.spot.count, threat), site.members, threat);
    }

    private static float NearestMecha(Vector2 at)
    {
        // 로컬 기체 + (호스트) 같은 판 게스트 기체. 혼자면 로컬 하나.
        float best = float.PositiveInfinity;
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha != null) best = Vector2.Distance(mecha.transform.position, at);

        IReadOnlyList<NetMechaView> views = NetMechaView.All;
        for (int i = 0; i < views.Count; i++)
        {
            NetMechaView view = views[i];
            if (view == null || view.Mecha == null || !NetWorldTransport.HostSharesWith(view.Owner)) continue;
            float d = Vector2.Distance(view.Mecha.transform.position, at);
            if (d < best) best = d;
        }
        return best;
    }
}
