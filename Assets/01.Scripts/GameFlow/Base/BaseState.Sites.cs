using System.Collections.Generic;

// 터 — 주둔지(0)와 확보한 지역(regionId). 터별 상태는 SiteState, 기존 멤버는 ActiveSite로 넘긴다.
public sealed partial class BaseState
{
    private readonly Dictionary<int, SiteState> _sites = new() { [SiteState.GarrisonId] = new SiteState(SiteState.GarrisonId) };

    /// <summary>터 전부(키 = regionId, 주둔지 0). 주둔지는 늘 있다.</summary>
    public IReadOnlyDictionary<int, SiteState> Sites => _sites;

    /// <summary>지금 켜진 터 — 기존 멤버(<see cref="Buildings"/>·<see cref="Storage"/>…)가 가리키는 곳. 처음은 주둔지.</summary>
    public SiteState ActiveSite { get; private set; }

    public int ActiveSiteId => ActiveSite.RegionId;

    public SiteState Garrison => _sites[SiteState.GarrisonId];

    public SiteState FindSite(int regionId) => _sites.TryGetValue(regionId, out SiteState site) ? site : null;

    public bool HasSite(int regionId) => _sites.ContainsKey(regionId);

    /// <summary>그 터의 시드 — 주둔지는 <see cref="Seed"/>, 지역은 regionId로 섞은 값(광맥 배치용).</summary>
    public int SiteSeed(int regionId) => regionId == SiteState.GarrisonId ? Seed : unchecked(Seed ^ (regionId * (int)0x9E3779B1));

    /// <summary>터를 만든다(이미 있으면 그것). 켜지는 않는다.</summary>
    public SiteState AddSite(int regionId)
    {
        if (_sites.TryGetValue(regionId, out SiteState site)) return site;

        site = new SiteState(regionId);
        _sites[regionId] = site;
        return site;
    }

    /// <summary>
    /// 터를 지운다(상실). 주둔지·켜진 터는 못 지운다.
    /// 그 터 수리 시설에 걸린 기체는 수리만 거둔다(기체는 격납고에 그대로, 내구도는 건 때 그대로 — 재료는 잃는다).
    /// 그 터 칸(창고·출력·제작 대기·벨트·작업장)이 쥔 아이템 개체는 레지스트리에서 놓는다.
    /// </summary>
    public bool RemoveSite(int regionId)
    {
        if (regionId == SiteState.GarrisonId || ActiveSite.RegionId == regionId) return false;
        if (!_sites.TryGetValue(regionId, out SiteState site)) return false;

        site.Repairs.Clear(); // 꺼진 터라 타이머는 없다
        HashSet<uint> ids = new();
        CaptureSite(site).CollectIds(ids);
        foreach (uint id in ids) ItemInstanceRegistry.Release(id);

        return _sites.Remove(regionId);
    }

    /// <summary>터 전부에서 그 건물의 가장 높은 레벨(멀쩡한 것만) — 전역 기능(연구)용.</summary>
    public int HighestLevelAnySite(int dataId)
    {
        int best = 0;
        foreach (SiteState site in _sites.Values)
            for (int i = 0; i < site.Buildings.Count; i++)
            {
                BuildingRecord b = site.Buildings[i];
                if (b.dataId == dataId && b.IsOperational && b.level > best) best = b.level;
            }
        return best;
    }

    /// <summary>
    /// 켜진 터를 바꾼다 — 지금 터의 공사·수리·제작 타이머를 거두고 새 터의 것을 건다(끝 시각이 지난 것은 다음 프레임에, 불러오기와 같다).
    /// 연구는 전역이라 그대로. 없는 터면 false. 씬을 바꾸기 전에 부른다.
    /// </summary>
    public bool SetActiveSite(int regionId)
    {
        if (!_sites.TryGetValue(regionId, out SiteState site)) return false;
        if (site == ActiveSite) return true;

        CancelSiteTimers();
        ActiveSite = site;
        ResumeSiteTimers();
        return true;
    }

    /// <summary>켜진 터의 타이머를 거둔다(연구 빼고).</summary>
    private void CancelSiteTimers()
    {
        foreach (TimerHandle h in _timers.Values) WorldClock.Cancel(h);
        _timers.Clear();
        foreach (TimerHandle h in _repairTimers.Values) WorldClock.Cancel(h);
        _repairTimers.Clear();
        foreach (FabricatorState fab in Fabricators.Values) fab.CancelAllTimers();
        foreach (WorkshopState shop in Workshops.Values) shop.CancelAllTimers();
    }
}
