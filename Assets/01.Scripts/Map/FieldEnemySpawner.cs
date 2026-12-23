using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵에 찍은 자리의 적(<see cref="MapDataSO.Enemies"/>). 다가가면 나오고, 멀어지면 멈춘다(끈다). 처치한 적은 그 판에 다시 안 나온다.
/// 찍어내는 일은 <see cref="EnemyManager.SpawnGroup"/>.
///
/// 거리는 <b>가장 가까운 기체</b> 기준(멀티). 멈춤 거리가 깨는 거리보다 넓다 — 경계에서 켜졌다 꺼졌다 하지 않게.
/// </summary>
public class FieldEnemySpawner : MonoBehaviour
{
    [SerializeField] private FieldMap _map;
    [SerializeField] private EnemyManager _enemies;

    [Tooltip("이 안에 들어오면 나온다. 화면 모서리(약 29)보다 멀어야 눈앞에서 생기지 않는다.")]
    [SerializeField, Min(1f)] private float _wakeDistance = 32f;

    [Tooltip("적이 이보다 멀어지면 멈춘다.")]
    [SerializeField, Min(1f)] private float _sleepDistance = 44f;

    [SerializeField, Min(0.05f)] private float _checkInterval = 0.25f;

    private sealed class Site
    {
        public MapDataSO.EnemySpot spot;
        public bool spawned;
        public readonly List<Enemy> members = new();
    }

    private readonly List<Site> _sites = new();
    private float _nextCheck;

    public int SiteCount => _sites.Count;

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

        for (int i = 0; i < _map.Data.Enemies.Count; i++)
            _sites.Add(new Site { spot = _map.Data.Enemies[i] });
    }

    private void Update()
    {
        if (Time.time < _nextCheck || _map == null || _map.Grid == null) return;
        _nextCheck = Time.time + _checkInterval;

        for (int i = 0; i < _sites.Count; i++)
        {
            Site site = _sites[i];
            if (!site.spawned)
            {
                if (NearestMecha(_map.Grid.CellCenter(site.spot.cell)) <= _wakeDistance) Spawn(site);
                continue;
            }

            for (int k = site.members.Count - 1; k >= 0; k--)
            {
                Enemy enemy = site.members[k];
                if (enemy == null) { site.members.RemoveAt(k); continue; }
                if (enemy.IsDead) continue;

                float distance = NearestMecha(enemy.transform.position);
                bool active = enemy.gameObject.activeSelf;
                if (active && distance > _sleepDistance) enemy.gameObject.SetActive(false);
                else if (!active && distance <= _wakeDistance) enemy.gameObject.SetActive(true);
            }
        }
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
            if (!site.spawned) return false;
            for (int k = 0; k < site.members.Count; k++)
                if (site.members[k] != null && !site.members[k].IsDead) return false;
        }

        return any;
    }

    /// <summary>이번 판 맵 전체 적 수(위협 반영) — 의뢰 처치 비율의 분모.</summary>
    public int TotalEnemies
    {
        get
        {
            int threat = _map != null ? _map.Threat : RegionThreat.Min;
            int n = 0;
            for (int i = 0; i < _sites.Count; i++) n += _sites[i].spot.CountAt(threat);
            return n;
        }
    }

    /// <summary>자리를 전부 깨운다(치트). 먼 것은 다음 검사에서 멈춘다.</summary>
    public void SpawnAll()
    {
        for (int i = 0; i < _sites.Count; i++)
            if (!_sites[i].spawned) Spawn(_sites[i]);
    }

    private void Spawn(Site site)
    {
        site.spawned = true;
        if (_enemies == null) return;

        int threat = _map.Threat;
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
        // 지금은 로컬 기체 하나. 멀티에서는 기체 목록을 돈다.
        Player mecha = PlayerPilot.LocalMecha;
        return mecha != null ? Vector2.Distance(mecha.transform.position, at) : float.PositiveInfinity;
    }
}
