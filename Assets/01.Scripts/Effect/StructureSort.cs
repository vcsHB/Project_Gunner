using UnityEngine;

/// <summary>
/// 땅에 선 물체(건물·광석) 정렬 — 정렬 레이어 <c>Object</c>의 맨 아래 대역(<see cref="BaseOrder"/> 근처), 순서 = <b>발자국 아래 끝</b>이 낮을수록 앞(V-2a).
/// 새 정렬 레이어를 안 만든 까닭: 2D 조명은 레이어 목록을 따로 들고 있어 새 레이어가 씬 조명에 다 빠진다(까맣게 나옴). Object는 이미 비춘다.
/// 대역이 아주 낮아 Object의 다른 것(상자·전초기지·놓기 미리보기, 순서 -2~500)은 늘 건물 위.
/// 두께 셰이더가 윗면을 두께만큼 위로 올리니(<c>_Lift</c>) 아래 물체의 윗면이 위 물체의 옆면·발자국 아래 띠를 덮어야 한다.
/// 발자국끼리 안 겹치면 "아래 끝이 낮은 쪽이 앞"이 늘 맞다(크기가 달라도).
///
/// 바꾸는 렌더러 = 땅 레이어(Background·Object)에 있던 것만. 포탑 머리(Unit)·드론(Effect_Front) 등은 그대로.
/// 같은 물체 안 순서는 원래 순서 차이(가장 낮은 것 = 0)로 남긴다 → 다시 불러도 같은 값(멱등).
/// </summary>
public static class StructureSort
{
    public const string LayerName = "Object";
    public const int BaseOrder = -20000;

    // 1유닛에 순서 4칸 — 물체 안 순서(0~3)가 이웃 줄과 안 섞인다.
    private const int OrdersPerUnit = 4;
    private const int Limit = 10000;

    private static int s_layerId;
    private static int s_background;

    public static int OrderFor(float bottomY) => BaseOrder + Mathf.Clamp(-Mathf.RoundToInt(bottomY * OrdersPerUnit), -Limit, Limit);

    public static void Apply(GameObject root, float bottomY)
    {
        if (root == null) return;
        if (s_layerId == 0)
        {
            s_layerId = SortingLayer.NameToID(LayerName);
            s_background = SortingLayer.NameToID("Background");
        }
        if (!SortingLayer.IsValid(s_layerId)) return;

        SpriteRenderer[] all = root.GetComponentsInChildren<SpriteRenderer>(true);
        int min = int.MaxValue;
        foreach (SpriteRenderer r in all)
            if (IsGround(r)) min = Mathf.Min(min, r.sortingOrder);
        if (min == int.MaxValue) return;

        int order = OrderFor(bottomY);
        foreach (SpriteRenderer r in all)
        {
            if (!IsGround(r)) continue;
            int local = Mathf.Clamp(r.sortingOrder - min, 0, OrdersPerUnit - 1);
            r.sortingLayerID = s_layerId;
            r.sortingOrder = order + local;
        }
    }

    private static bool IsGround(SpriteRenderer r)
    {
        int id = r.sortingLayerID;
        return id == s_background || id == s_layerId;
    }
}
