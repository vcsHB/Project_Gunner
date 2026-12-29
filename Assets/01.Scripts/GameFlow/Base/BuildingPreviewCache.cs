using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 건물 대표 그림 캐시 — 건설 창·놓기 미리보기가 매 그리기마다 프리팹을 훑지 않게. SO에 런타임 상태를 두지 않으려 밖에 둔다.
/// 슬롯 그림은 플레이 중 안 바뀐다(창 Tools/Art Slots에서 바꾸면 다음 플레이).
/// </summary>
public static class BuildingPreviewCache
{
    private struct Entry
    {
        public Sprite sprite;
        public Color color;
    }

    private static readonly Dictionary<BuildingDataSO, Entry> s_preview = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_preview.Clear();

    /// <summary>놓기 미리보기 그림(<see cref="BuildingDataSO.PreviewSprite"/>). 없으면 null.</summary>
    public static Sprite Preview(BuildingDataSO data, out Color color)
    {
        color = Color.white;
        if (data == null) return null;

        if (!s_preview.TryGetValue(data, out Entry e))
        {
            e.sprite = data.PreviewSprite(out e.color);
            s_preview[data] = e;
        }

        color = e.color;
        return e.sprite;
    }

    /// <summary>건설 창 칸 그림 — 붙인 아이콘, 없으면 미리보기 그림.</summary>
    public static Sprite Icon(BuildingDataSO data, out Color color)
    {
        if (data != null && data.Icon != null) { color = Color.white; return data.Icon; }
        return Preview(data, out color);
    }
}
