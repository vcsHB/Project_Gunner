using System;
using UnityEngine;

/// <summary>
/// 필드 씬의 확보 지역 기지 — 이 지역 터(<see cref="SiteState"/>)가 있으면 켜고 기지 오브젝트(<see cref="_base"/>: 격자·건설·드론·배치)를 연다.
/// 순서: <see cref="FieldMap"/>(-200, 맵 깔기) → 여기(-150, 터 켜기 + 기지 켜기) → 블록 생성기 Start(맵 광석 + 칸) → <see cref="BaseBuilder"/> Start(건물).
/// 판 도중 확보(치트, 뒤에 C-3 점령)는 <see cref="Enable"/>.
/// 씬을 떠날 때 주둔지 터로 돌리는 건 <see cref="SceneFlow"/>(로드 직전).
/// </summary>
[DefaultExecutionOrder(-150)]
public class FieldSiteHost : MonoBehaviour
{
    [Tooltip("확보한 지역에서만 켜는 기지 — BaseGrid(필드 맵 모드)·BaseBuilder·BuildPlacementController. 씬에서는 꺼 둔다.")]
    [SerializeField] private GameObject _base;

    public static FieldSiteHost Current { get; private set; }

    /// <summary>기지가 켜졌다(씬 시작 또는 판 도중 확보).</summary>
    public static event Action OnEnabledEvent;

    public bool IsEnabled => _base != null && _base.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnEnabledEvent = null;
    }

    private void Awake()
    {
        Current = this;
        if (_base != null && _base.activeSelf) _base.SetActive(false);

        int regionId = RegionId;
        if (regionId == SiteState.GarrisonId || BaseAuthority.IsMirror) return; // 비춤은 C-8 전까지 주둔지만
        if (!BaseState.Current.HasSite(regionId)) return;

        BaseState.Current.SetActiveSite(regionId);
        Open();
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    /// <summary>지금 맵의 지역 Id. 지역이 없으면(대체 맵·시험 출격) 주둔지 Id.</summary>
    public static int RegionId
    {
        get
        {
            FieldMap map = FieldMap.Current;
            return map != null && map.Region != null ? map.Region.Id : SiteState.GarrisonId;
        }
    }

    /// <summary>판 도중 확보 — 터를 만들고 켜고, 블록을 기지 쪽으로 넘긴다. 이미 켜져 있으면 true.</summary>
    public bool Enable()
    {
        if (IsEnabled) return true;

        int regionId = RegionId;
        if (regionId == SiteState.GarrisonId || BaseAuthority.IsMirror || _base == null) return false;

        BaseState.Current.AddSite(regionId);
        BaseState.Current.SetActiveSite(regionId);
        Open();

        // 이미 놓인 맵 광석 — 칸을 잡고 남은 양을 터에 적는다(Start는 이미 지났다).
        if (ResourceFieldGenerator.Field != null) ResourceFieldGenerator.Field.BindSite();
        return true;
    }

    private void Open()
    {
        if (_base == null) return;

        _base.SetActive(true);
        OnEnabledEvent?.Invoke();
    }
}
