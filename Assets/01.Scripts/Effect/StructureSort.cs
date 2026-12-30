using UnityEngine;

/// <summary>
/// 땅에 선 물체(건물·광석·상자·전초기지·의뢰 중계기) 정렬 — 정렬 레이어 <c>Object</c>의 맨 아래 대역(<see cref="BaseOrder"/> 근처), 순서 = <b>발자국 아래 끝</b>이 낮을수록 앞(V-2a).
/// 새 정렬 레이어를 안 만든 까닭: 2D 조명은 레이어 목록을 따로 들고 있어 새 레이어가 씬 조명에 다 빠진다(까맣게 나옴). Object는 이미 비춘다.
/// 대역이 아주 낮아 여기 안 넣은 Object 것(떨어진 아이템·지원 연출·놓기 미리보기, 순서 -2~500)은 늘 벽 윗면·건물 위.
/// 두께 셰이더가 윗면을 두께만큼 위로 올리니(<c>_Lift</c>) 아래 물체의 윗면이 위 물체의 옆면·발자국 아래 띠를 덮어야 한다.
/// 발자국끼리 안 겹치면 "아래 끝이 낮은 쪽이 앞"이 늘 맞다(크기가 달라도).
///
/// 바꾸는 렌더러 = 땅 레이어(Background·Object)에 있던 것만. 포탑 머리(Unit)·드론(Effect_Front) 등은 그대로.
/// 같은 물체 안 순서(0~3): Background 것이 먼저(원래 순서 차이), Object 것이 그 뒤(원래 순서 차이). 넘치면 3으로 누르고 경고.
/// 이미 대역에 든 물체는 대역 안 순서 차이를 그대로 → 다시 불러도 같은 값(멱등).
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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_layerId = 0;
        s_background = 0;
        s_lifts.Clear();
    }

    public static int OrderFor(float bottomY) => BaseOrder + Mathf.Clamp(-Mathf.RoundToInt(bottomY * OrdersPerUnit), -Limit, Limit);

    /// <summary>윗면의 화면상 자리 — 뷰 위쪽으로 <paramref name="lift"/>만큼. 판정 자리는 그대로 두고 연출(빔 끝)만 옮길 때.</summary>
    public static Vector3 Lifted(Vector3 point, float lift)
    {
        if (lift <= 0f) return point;
        Camera cam = Camera.main;
        Vector3 up = cam != null ? cam.transform.up : Vector3.up;
        up.z = 0f;
        if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
        return point + up.normalized * lift;
    }

    private static readonly System.Collections.Generic.Dictionary<int, float> s_lifts = new();
    private static readonly int LiftId = Shader.PropertyToID("_Lift");
    private static readonly int ThicknessId = Shader.PropertyToID("_Thickness");

    /// <summary>물체 렌더러 재질 중 가장 큰 올림(셰이더와 같은 규칙: <c>_Lift</c> &lt; 0이면 <c>_Thickness</c>). 꺼진 렌더러도 본다(공사 그림). 물체별로 한 번 재고 기억한다.</summary>
    public static float LiftOf(GameObject root)
    {
        if (root == null) return 0f;
        int key = root.GetInstanceID();
        if (s_lifts.TryGetValue(key, out float cached)) return cached;

        float lift = 0f;
        foreach (SpriteRenderer r in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            Material m = r.sharedMaterial;
            if (m == null || !m.HasProperty(LiftId)) continue;
            float l = m.GetFloat(LiftId);
            if (l < 0f) l = m.HasProperty(ThicknessId) ? m.GetFloat(ThicknessId) : 0f;
            lift = Mathf.Max(lift, l);
        }

        s_lifts[key] = lift;
        return lift;
    }

    /// <summary>한 변 <paramref name="footprint"/>(월드) 정사각 발자국, 가운데 <paramref name="center"/>.</summary>
    public static void ApplyFootprint(GameObject root, Vector3 center, float footprint) => Apply(root, center.y - footprint * 0.5f);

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
        int minAll = int.MaxValue, minBg = int.MaxValue, maxBg = int.MinValue, minObj = int.MaxValue;
        bool applied = false;
        foreach (SpriteRenderer r in all)
        {
            if (!IsGround(r)) continue;
            int o = r.sortingOrder;
            minAll = Mathf.Min(minAll, o);
            if (r.sortingLayerID == s_background) { minBg = Mathf.Min(minBg, o); maxBg = Mathf.Max(maxBg, o); }
            else
            {
                minObj = Mathf.Min(minObj, o);
                if (o <= BaseOrder + Limit + OrdersPerUnit) applied = true; // 이미 대역 — 손으로 둔 순서(-2~500)는 여기 안 든다
            }
        }
        if (minAll == int.MaxValue) return;

        int objOffset = minBg == int.MaxValue ? 0 : maxBg - minBg + 1;
        int order = OrderFor(bottomY);
        bool squashed = false;
        foreach (SpriteRenderer r in all)
        {
            if (!IsGround(r)) continue;
            int local = applied ? r.sortingOrder - minAll
                : r.sortingLayerID == s_background ? r.sortingOrder - minBg
                : objOffset + r.sortingOrder - minObj;
            if (local > OrdersPerUnit - 1) squashed = true;
            r.sortingLayerID = s_layerId;
            r.sortingOrder = order + Mathf.Clamp(local, 0, OrdersPerUnit - 1);
        }

        if (squashed) Debug.LogWarning($"[StructureSort] {root.name}: 물체 안 순서가 {OrdersPerUnit}칸을 넘어 눌렸다 — 프리팹 순서 차이를 줄일 것");
    }

    private static bool IsGround(SpriteRenderer r)
    {
        int id = r.sortingLayerID;
        return id == s_background || id == s_layerId;
    }
}
