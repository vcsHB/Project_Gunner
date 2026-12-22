using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 행성 면 → 지역 배정. 지역 중심(<see cref="RegionDataSO.Direction"/>)의 면에서 시작해 이웃 면으로 번진다 — 매 걸음 각 지역이
/// 자기 가장자리 중 아무 면 하나를 시드 난수로 집어 차지하므로 모양이 비정형이 된다. 면 예산 = 크기 × <see cref="FacesPerSize"/>.
/// 같은 시드(<see cref="RegionDatabaseSO.ShapeSeed"/>)면 늘 같은 모양 — 연출 전용이라 저장하지 않는다.
/// </summary>
public static class PlanetRegionLayout
{
    public const int FacesPerSize = 55;

    /// <summary>면마다 지역 목록의 인덱스, 없으면 -1.</summary>
    public static int[] Build(PlanetGeometry geometry, IReadOnlyList<RegionDataSO> regions, int seed)
    {
        int faces = geometry.FaceCount;
        int[] owner = new int[faces];
        for (int f = 0; f < faces; f++) owner[f] = -1;
        if (regions == null || regions.Count == 0) return owner;

        SeededRandomSource random = new(seed);
        List<int>[] frontier = new List<int>[regions.Count];
        int[] budget = new int[regions.Count];

        for (int r = 0; r < regions.Count; r++)
        {
            frontier[r] = new List<int>();
            if (regions[r] == null) continue;

            int start = geometry.NearestFace(regions[r].Direction);
            if (owner[start] != -1) continue;

            owner[start] = r;
            budget[r] = Mathf.Max(1, Mathf.RoundToInt(regions[r].Size * FacesPerSize)) - 1;
            PushNeighbors(geometry, start, frontier[r]);
        }

        for (bool grew = true; grew;)
        {
            grew = false;
            for (int r = 0; r < regions.Count; r++)
            {
                List<int> edge = frontier[r];
                while (budget[r] > 0 && edge.Count > 0)
                {
                    int pick = random.Range(0, edge.Count);
                    int face = edge[pick];
                    edge[pick] = edge[^1];
                    edge.RemoveAt(edge.Count - 1);

                    if (owner[face] != -1) continue;

                    // 다른 지역과 바로 맞닿지 않게 한 칸 띄운다 — 경계선이 겹쳐 보이지 않게.
                    if (TouchesOther(geometry, owner, face, r)) continue;

                    owner[face] = r;
                    budget[r]--;
                    PushNeighbors(geometry, face, edge);
                    grew = true;
                    break;
                }
            }
        }

        FillPinholes(geometry, owner);
        return owner;
    }

    private static void PushNeighbors(PlanetGeometry geometry, int face, List<int> into)
    {
        for (int k = 0; k < 3; k++) into.Add(geometry.Neighbors[face * 3 + k]);
    }

    private static bool TouchesOther(PlanetGeometry geometry, int[] owner, int face, int region)
    {
        for (int k = 0; k < 3; k++)
        {
            int o = owner[geometry.Neighbors[face * 3 + k]];
            if (o != -1 && o != region) return true;
        }
        return false;
    }

    // 세 이웃 중 둘 이상이 같은 지역인 빈 면은 그 지역으로 — 바늘구멍·톱니를 줄인다.
    private static void FillPinholes(PlanetGeometry geometry, int[] owner)
    {
        for (int pass = 0; pass < 2; pass++)
        for (int f = 0; f < owner.Length; f++)
        {
            if (owner[f] != -1) continue;

            int a = owner[geometry.Neighbors[f * 3]], b = owner[geometry.Neighbors[f * 3 + 1]], c = owner[geometry.Neighbors[f * 3 + 2]];
            if (a != -1 && (a == b || a == c)) owner[f] = a;
            else if (b != -1 && b == c) owner[f] = b;
        }
    }
}
