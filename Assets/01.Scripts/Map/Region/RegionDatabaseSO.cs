using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 행성의 지역 전부. <c>Resources/Map/RegionDatabase</c> 하나. 순서 = 목록에 보이는 순서.
/// </summary>
[CreateAssetMenu(menuName = "SO/Map/Region Database")]
public class RegionDatabaseSO : ScriptableObject
{
    public const string ResourcePath = "Map/RegionDatabase";

    [SerializeField] private List<RegionDataSO> _regions = new();

    [Tooltip("행성 지역 모양을 굴리는 시드. 게임마다 바뀌지 않는다(지도가 늘 같은 모양).")]
    [SerializeField] private int _shapeSeed = 7;

    public IReadOnlyList<RegionDataSO> Regions => _regions;
    public int ShapeSeed => _shapeSeed;

    private static RegionDatabaseSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static RegionDatabaseSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<RegionDatabaseSO>(ResourcePath);

    public static RegionDataSO Find(int id)
    {
        RegionDatabaseSO db = Instance;
        if (db == null || id <= 0) return null;

        for (int i = 0; i < db._regions.Count; i++)
            if (db._regions[i] != null && db._regions[i].Id == id) return db._regions[i];
        return null;
    }

    /// <summary>처음 열린 지역. 고른 것이 없을 때의 기본 목적지.</summary>
    public static RegionDataSO FirstOpen()
    {
        RegionDatabaseSO db = Instance;
        if (db == null) return null;

        for (int i = 0; i < db._regions.Count; i++)
            if (db._regions[i] != null && db._regions[i].IsOpen) return db._regions[i];
        return null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        HashSet<int> seen = new();
        foreach (RegionDataSO r in _regions)
            if (r != null && !seen.Add(r.Id)) Debug.LogWarning($"[RegionDatabase] 지역 Id {r.Id}가 겹칩니다 ({r.name}).", this);
    }
#endif
}
