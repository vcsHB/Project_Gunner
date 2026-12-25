using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>아트 슬롯 분류(창 필터). 에디터 전용 — 값은 카탈로그 에셋에 int로 저장되므로 뒤에만 추가.</summary>
public enum ArtSlotCategory
{
    Unit = 0,
    Boss = 1,
    Weapon = 2,
    Icon = 3,
    Building = 4,
    FX = 5,
    UI = 6,
    Prologue = 7,
    MapTile = 8,
}

/// <summary>그림 상태 — 표(<see cref="ArtSlotTableSO"/>)에 이은 스프라이트가 있으면 완료(폴더 무관), 없고 임시 그림이 있으면 임시, 둘 다 없으면 빈칸.</summary>
public enum ArtSlotStatus { Empty, Temp, Done }

/// <summary>
/// 아트 슬롯 카탈로그 — 그려야 할 그림의 원본 목록(에디터 전용, 빌드에 안 들어감). 창 = <c>Tools/Art Slots</c>(<see cref="ArtSlotWindow"/>).
/// 런타임 표(<see cref="ArtSlotTableSO"/>)의 줄은 <see cref="ArtSlotImporter.Sync"/>가 여기 슬롯 이름으로 만든다. 새 슬롯은 여기에 더한다.
/// </summary>
public class ArtSlotCatalogSO : ScriptableObject
{
    public const string AssetPath = "Assets/08.SO/Editor/ArtSlotCatalog.asset";

    [Serializable]
    public class Entry
    {
        [Tooltip("슬롯 이름. 바꾸면 런타임 표·ArtSlotSprite._slot도 같이. Art 폴더 대체 파일 이름 = <슬롯>.png.")]
        public string slot;
        public ArtSlotCategory category;
        [Tooltip("쓰는 곳.")]
        [TextArea(1, 3)] public string usedBy;
        [Tooltip("필요한 크기(px, 한 장 기준). 0이면 미정.")]
        public Vector2Int sizePx;
        [Tooltip("애니메이션 프레임 수. 0·1 = 한 장.")]
        public int frames;
        [Tooltip("방향 수. 0·1 = 한 방향(돌려 쓰거나 고정).")]
        public int directions;
        [Tooltip("켜짐 = 넣는 순간 게임에서 바뀐다. 꺼짐 = 그림이 오면 쓰는 곳을 이어야 한다.")]
        public bool linked;
        [Tooltip("지금 쓰는 임시 그림(미리보기용). 없으면 비움.")]
        public Sprite placeholder;
        [Tooltip("임시 그림 설명(스프라이트가 아닌 임시 — 색 판·막대 등). 있으면 상태 = 임시.")]
        public string placeholderNote;
        [TextArea(1, 3)] public string notes;
    }

    [SerializeField] private List<Entry> _entries = new();

    public List<Entry> Entries => _entries;

    public static ArtSlotCatalogSO Load() => AssetDatabase.LoadAssetAtPath<ArtSlotCatalogSO>(AssetPath);

    public Entry FindEntry(string slot)
    {
        if (string.IsNullOrEmpty(slot)) return null;
        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i] != null && _entries[i].slot == slot) return _entries[i];
        return null;
    }

    public static string ArtPath(string slot) => ArtSlotTableSO.ArtFolder + "/" + slot + ".png";

    public static ArtSlotStatus StatusOf(Entry e)
    {
        if (ArtSlotTableSO.GetArt(e.slot) != null) return ArtSlotStatus.Done;
        if (e.placeholder != null || !string.IsNullOrEmpty(e.placeholderNote)) return ArtSlotStatus.Temp;
        return ArtSlotStatus.Empty;
    }

    public static string StatusLabel(ArtSlotStatus s) => s switch
    {
        ArtSlotStatus.Done => "완료",
        ArtSlotStatus.Temp => "임시",
        _ => "빈칸",
    };

    public static string SizeLabel(Entry e)
    {
        string size = e.sizePx.x > 0 && e.sizePx.y > 0 ? $"{e.sizePx.x}×{e.sizePx.y}px" : "크기 미정";
        if (e.frames > 1) size += $" · {e.frames}프레임";
        if (e.directions > 1) size += $" · {e.directions}방향";
        return size;
    }
}
