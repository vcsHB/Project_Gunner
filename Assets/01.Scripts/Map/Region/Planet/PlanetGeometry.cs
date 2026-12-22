using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 출격 지도 행성의 뼈대 — 정이십면체를 <c>subdivisions</c>번 쪼갠 단위 구. 면 중심·이웃(변 공유) 표를 들고 있다.
/// 면 수 = 20·4^n (n=3 → 1280). 지역 모양(<see cref="PlanetRegionLayout"/>)·메시(<see cref="PlanetView"/>)·피킹이 이것 하나를 쓴다. 연출 전용 float.
/// </summary>
public class PlanetGeometry
{
    public readonly List<Vector3> Vertices = new();
    /// <summary>면마다 정점 인덱스 3개. Cross(b-a, c-a)가 바깥을 향한다(유니티 앞면).</summary>
    public readonly List<int> Triangles = new();
    public Vector3[] FaceCenters { get; private set; }
    /// <summary>면 f의 변 k(정점 k → k+1) 건너편 면 = Neighbors[f*3+k].</summary>
    public int[] Neighbors { get; private set; }

    public int FaceCount => Triangles.Count / 3;

    public PlanetGeometry(int subdivisions)
    {
        BuildIcosahedron();
        for (int i = 0; i < subdivisions; i++) Subdivide();
        BuildFaceData();
    }

    public int NearestFace(Vector3 direction)
    {
        int best = 0;
        float bestDot = float.MinValue;
        for (int f = 0; f < FaceCenters.Length; f++)
        {
            float d = Vector3.Dot(FaceCenters[f], direction);
            if (d > bestDot) { bestDot = d; best = f; }
        }
        return best;
    }

    private void BuildIcosahedron()
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] v =
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        foreach (Vector3 p in v) Vertices.Add(p.normalized);

        int[] f =
        {
            0, 11, 5,  0, 5, 1,  0, 1, 7,  0, 7, 10,  0, 10, 11,
            1, 5, 9,  5, 11, 4,  11, 10, 2,  10, 7, 6,  7, 1, 8,
            3, 9, 4,  3, 4, 2,  3, 2, 6,  3, 6, 8,  3, 8, 9,
            4, 9, 5,  2, 4, 11,  6, 2, 10,  8, 6, 7,  9, 8, 1,
        };
        // 앞면 = Cross(b-a, c-a)가 바깥(유니티 RecalculateNormals와 같은 규칙). 표의 감김 방향을 믿지 않고 면마다 맞춘다.
        // 쪼갤 때(Subdivide) 감김이 이어지므로 여기서 한 번이면 된다.
        for (int i = 0; i < f.Length; i += 3)
        {
            Vector3 a = Vertices[f[i]], b = Vertices[f[i + 1]], c = Vertices[f[i + 2]];
            bool outward = Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) > 0f;
            Triangles.Add(f[i]);
            Triangles.Add(outward ? f[i + 1] : f[i + 2]);
            Triangles.Add(outward ? f[i + 2] : f[i + 1]);
        }
    }

    private void Subdivide()
    {
        Dictionary<long, int> midpoints = new();
        List<int> next = new(Triangles.Count * 4);

        for (int i = 0; i < Triangles.Count; i += 3)
        {
            int a = Triangles[i], b = Triangles[i + 1], c = Triangles[i + 2];
            int ab = Midpoint(a, b, midpoints), bc = Midpoint(b, c, midpoints), ca = Midpoint(c, a, midpoints);
            next.Add(a); next.Add(ab); next.Add(ca);
            next.Add(b); next.Add(bc); next.Add(ab);
            next.Add(c); next.Add(ca); next.Add(bc);
            next.Add(ab); next.Add(bc); next.Add(ca);
        }

        Triangles.Clear();
        Triangles.AddRange(next);
    }

    private int Midpoint(int a, int b, Dictionary<long, int> cache)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (cache.TryGetValue(key, out int index)) return index;

        Vertices.Add(((Vertices[a] + Vertices[b]) * 0.5f).normalized);
        index = Vertices.Count - 1;
        cache[key] = index;
        return index;
    }

    private void BuildFaceData()
    {
        int faces = FaceCount;
        FaceCenters = new Vector3[faces];
        Neighbors = new int[faces * 3];

        Dictionary<long, int> edgeOwner = new();
        for (int f = 0; f < faces; f++)
        {
            int a = Triangles[f * 3], b = Triangles[f * 3 + 1], c = Triangles[f * 3 + 2];
            FaceCenters[f] = ((Vertices[a] + Vertices[b] + Vertices[c]) / 3f).normalized;

            for (int k = 0; k < 3; k++)
            {
                int p = Triangles[f * 3 + k], q = Triangles[f * 3 + (k + 1) % 3];
                long key = p < q ? ((long)p << 32) | (uint)q : ((long)q << 32) | (uint)p;
                if (edgeOwner.TryGetValue(key, out int other))
                {
                    int otherFace = other / 3;
                    Neighbors[f * 3 + k] = otherFace;
                    Neighbors[other] = f;
                }
                else
                {
                    edgeOwner[key] = f * 3 + k;
                }
            }
        }
    }
}
