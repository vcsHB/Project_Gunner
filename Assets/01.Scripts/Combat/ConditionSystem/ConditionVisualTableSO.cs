using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 상태이상을 화면에 어떻게 보여줄지. 로직과 표현을 섞지 않기 위해 따로 둔다.
/// </summary>
[CreateAssetMenu(fileName = "ConditionVisualTable", menuName = "SO/Combat/ConditionVisualTable")]
public class ConditionVisualTableSO : ScriptableObject
{
#pragma warning disable CS0649 // 인스펙터에서만 채워진다
    [Serializable]
    private struct Entry
    {
        public ConditionType type;
        public Sprite icon;
        public string displayName;
        public Color tint;
    }
#pragma warning restore CS0649

    [SerializeField] private List<Entry> _entries = new();

    private Dictionary<ConditionType, Entry> _map;

    private void OnEnable() => _map = null;

    private void OnValidate() => _map = null;

    /// <summary>도메인 리로드 꺼짐 — 정적 접근점이 없어 올라온 에셋을 찾아 조회표를 비운다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        ConditionVisualTableSO[] loaded = Resources.FindObjectsOfTypeAll<ConditionVisualTableSO>();
        for (int i = 0; i < loaded.Length; i++) loaded[i]._map = null;
    }

    private Dictionary<ConditionType, Entry> Map
    {
        get
        {
            if (_map != null) return _map;

            _map = new Dictionary<ConditionType, Entry>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].type == ConditionType.None) continue;

                if (!_map.TryAdd(_entries[i].type, _entries[i]))
                    Debug.LogError($"[ConditionVisual] {_entries[i].type}이 중복 등록되었습니다.", this);
            }

            return _map;
        }
    }

    public Sprite GetIcon(ConditionType type) => Map.TryGetValue(type, out Entry entry) ? entry.icon : null;

    /// <summary>표 키 <c>ui.condition.{type}</c>. SO의 displayName은 표에 없을 때의 원문.</summary>
    public string GetDisplayName(ConditionType type)
    {
        string fallback = Map.TryGetValue(type, out Entry entry) && !string.IsNullOrEmpty(entry.displayName)
            ? entry.displayName
            : type.ToString();

        return Localization.Get(LocalizationKey(type), fallback);
    }

    public static string LocalizationKey(ConditionType type) => "ui.condition." + type;

    public Color GetTint(ConditionType type)
        => Map.TryGetValue(type, out Entry entry) && entry.tint.a > 0f ? entry.tint : Color.white;
}
