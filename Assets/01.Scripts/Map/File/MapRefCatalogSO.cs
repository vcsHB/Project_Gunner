using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 파일이 이름 키로 가리키는 것 중 아이템 Id가 없는 것 — 소대 편성·필드 상자. <c>Resources/Map/MapRefCatalog</c> 하나.
/// 키는 맵 파일에 박히므로 바꾸지 않는다(에셋 이름을 바꿔도 키는 그대로). 비어 있으면 에셋 이름으로 채운다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Map/Map Ref Catalog")]
public class MapRefCatalogSO : ScriptableObject
{
    public const string ResourcePath = "Map/MapRefCatalog";

    [Serializable]
    public struct SquadEntry
    {
        public string key;
        public SquadDataSO squad;
    }

    [Serializable]
    public struct CrateEntry
    {
        public string key;
        public FieldCrate crate;
    }

    [SerializeField] private List<SquadEntry> _squads = new();
    [SerializeField] private List<CrateEntry> _crates = new();

    public IReadOnlyList<SquadEntry> Squads => _squads;
    public IReadOnlyList<CrateEntry> Crates => _crates;

    private static MapRefCatalogSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static MapRefCatalogSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<MapRefCatalogSO>(ResourcePath);

    public SquadDataSO FindSquad(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        for (int i = 0; i < _squads.Count; i++)
            if (_squads[i].key == key) return _squads[i].squad;
        return null;
    }

    public FieldCrate FindCrate(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        for (int i = 0; i < _crates.Count; i++)
            if (_crates[i].key == key) return _crates[i].crate;
        return null;
    }

    public string KeyOf(SquadDataSO squad)
    {
        if (squad == null) return null;
        for (int i = 0; i < _squads.Count; i++)
            if (_squads[i].squad == squad) return _squads[i].key;
        return null;
    }

    public string KeyOf(FieldCrate crate)
    {
        if (crate == null) return null;
        for (int i = 0; i < _crates.Count; i++)
            if (_crates[i].crate == crate) return _crates[i].key;
        return null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < _squads.Count; i++)
        {
            SquadEntry e = _squads[i];
            if (string.IsNullOrEmpty(e.key) && e.squad != null) { e.key = e.squad.name; _squads[i] = e; UnityEditor.EditorUtility.SetDirty(this); }
            if (!string.IsNullOrEmpty(e.key) && !seen.Add(e.key)) Debug.LogWarning($"[MapRefCatalog] 소대 키 '{e.key}'가 겹친다", this);
        }

        seen.Clear();
        for (int i = 0; i < _crates.Count; i++)
        {
            CrateEntry e = _crates[i];
            if (string.IsNullOrEmpty(e.key) && e.crate != null) { e.key = e.crate.name; _crates[i] = e; UnityEditor.EditorUtility.SetDirty(this); }
            if (!string.IsNullOrEmpty(e.key) && !seen.Add(e.key)) Debug.LogWarning($"[MapRefCatalog] 상자 키 '{e.key}'가 겹친다", this);
        }
    }
#endif
}
