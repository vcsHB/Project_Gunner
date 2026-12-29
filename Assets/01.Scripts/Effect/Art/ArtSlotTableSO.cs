using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 아트 슬롯 표 — 슬롯 이름 → 그린 그림. <c>Resources/ArtSlotTable</c> 하나.
/// <see cref="Entry.art"/> = 창(Tools/Art Slots)에서 이은 스프라이트 참조(어느 폴더든, 파일 복사 없음). 비었으면 <c>ArtSlotImporter</c>가 <c>Assets/02.Sprites/Art/&lt;슬롯 이름&gt;.png</c>로 채운다(PixelLab 출력).
/// 비어 있으면 쓰는 곳은 지금 임시 그림을 그대로 쓴다(<see cref="ArtSlotSprite"/>).
/// 슬롯 목록·메타(쓰는 곳·크기·분류)는 에디터 전용 <c>ArtSlotCatalogSO</c>가 원본 — 이 표의 줄은 Sync가 거기서 만든다(손으로 더하지 않는다). 창 = Tools/Art Slots.
/// </summary>
[CreateAssetMenu(menuName = "SO/Effect/Art Slot Table")]
public class ArtSlotTableSO : ScriptableObject
{
    public const string ResourcePath = "ArtSlotTable";

    /// <summary>대체 슬롯 그림 폴더(PixelLab 출력). 이 아래 파일 이름(확장자 뺀) = 슬롯 이름. 이은 그림은 이 폴더 밖이어도 된다.</summary>
    public const string ArtFolder = "Assets/02.Sprites/Art";

    /// <summary>슬롯 그림의 PPU. 지금 스프라이트·타일과 같은 16. 픽셀 기준은 아직 미정(BACKLOG).</summary>
    public const int PixelsPerUnit = 16;

    [Serializable]
    public class Entry
    {
        public string slot;
        [Tooltip("그린 그림. Tools/Art Slots 창에서 잇는다(비었으면 Art/<슬롯>.png로 채움).")]
        public Sprite art;
    }

    [SerializeField] private List<Entry> _entries = new();

    public List<Entry> Entries => _entries;

    private static ArtSlotTableSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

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
