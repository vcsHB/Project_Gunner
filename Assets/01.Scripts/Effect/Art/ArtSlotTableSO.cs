using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 아트 슬롯 표 — 슬롯 이름 → 그린 그림. <c>Resources/ArtSlotTable</c> 하나.
/// 그림은 <c>Assets/02.Sprites/Art/&lt;슬롯 이름&gt;.png</c>로 넣으면 <c>ArtSlotImporter</c>가 <see cref="Entry.art"/>를 채운다(손으로 넣지 않는다).
/// 비어 있으면 쓰는 곳은 지금 임시 그림을 그대로 쓴다(<see cref="ArtSlotSprite"/>). 목록·상태 = docs/ART.md.
/// </summary>
[CreateAssetMenu(menuName = "SO/Effect/Art Slot Table")]
public class ArtSlotTableSO : ScriptableObject
{
    public const string ResourcePath = "ArtSlotTable";

    /// <summary>슬롯 그림 폴더. 이 아래 파일 이름(확장자 뺀) = 슬롯 이름.</summary>
    public const string ArtFolder = "Assets/02.Sprites/Art";

    /// <summary>슬롯 그림의 PPU. 지금 스프라이트·타일과 같은 16. 픽셀 기준은 아직 미정(BACKLOG).</summary>
    public const int PixelsPerUnit = 16;

    [Serializable]
    public class Entry
    {
        public string slot;
        [Tooltip("쓰는 곳(메모).")]
        public string usedBy;
        [Tooltip("지금 임시 그림(메모). 쓰는 곳에 이미 걸려 있다.")]
        public Sprite placeholder;
        [Tooltip("그린 그림. ArtSlotImporter가 채운다.")]
        public Sprite art;
    }

    [SerializeField] private List<Entry> _entries = new();

    public List<Entry> Entries => _entries;

    private static ArtSlotTableSO s_instance;

    public static ArtSlotTableSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<ArtSlotTableSO>(ResourcePath);

    public Entry FindEntry(string slot)
    {
        if (string.IsNullOrEmpty(slot)) return null;
        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i] != null && _entries[i].slot == slot) return _entries[i];
        return null;
    }

    /// <summary>슬롯에 그린 그림. 없으면 null(쓰는 곳은 임시 그림 유지).</summary>
    public static Sprite GetArt(string slot)
    {
        ArtSlotTableSO table = Instance;
        if (table == null) return null;
        Entry e = table.FindEntry(slot);
        return e != null ? e.art : null;
    }
}
