using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 출격 지도의 3D 행성. 월드 먼 곳(<see cref="WorldOrigin"/>)에 행성 + 전용 카메라를 두고 <see cref="Texture"/>(RenderTexture)로 찍는다 — UI는 RawImage로 보여준다.
/// 새 레이어 없이 거리로 떼어 놓는다(카메라 원거리 클립 안에는 행성만). 면은 <see cref="PlanetGeometry"/>, 지역 배정은 <see cref="PlanetRegionLayout"/>.
/// 칠: 열린 지역 = 지역 색, 잠긴 지역 = 회색 기운, 고른 지역 = 밝게 + 굵은 경계. 경계선은 지역 안쪽 가장자리를 따라 띠(면)로 깐다.
/// 조작: <see cref="Drag"/>(돌리기), <see cref="Focus"/>(지역을 앞으로), <see cref="Pick"/>(뷰포트 점 → 지역). 손대지 않으면 천천히 돈다. 연출 전용 float.
/// </summary>
public class PlanetView : MonoBehaviour
{
    public static readonly Vector3 WorldOrigin = new(10000f, 10000f, 0f);

    private const int Subdivisions = 3;
    private const float CameraDistance = 4.2f;
    private const float OutlineLift = 1.004f;
    private const float OutlineWidth = 0.022f;
    private const float SelectedOutlineWidth = 0.04f;
    private const float IdleSpinDegPerSec = 4f;
    private const float FocusLerp = 6f;
    private const float DragDegPerPixel = 0.25f;

    private static readonly Color OceanColor = new(0.16f, 0.2f, 0.26f);
    private static readonly Color LockedTint = new(0.36f, 0.37f, 0.4f);
    private static readonly Color LockedOutline = new(0.55f, 0.56f, 0.6f);
    private static readonly Color SelectedOutline = new(1f, 0.92f, 0.55f);

    private static PlanetGeometry s_geometry;

    private Transform _planet;
    private Camera _camera;
    private Mesh _mesh;
    private RenderTexture _texture;
    private IReadOnlyList<RegionDataSO> _regions;
    private int[] _owner;
    private RegionDataSO _selected;

    private Quaternion? _focusTarget;
    private float _idleBlock;

    public RenderTexture Texture => _texture;

    public static PlanetView Create(Material material, int textureSize)
    {
        GameObject root = new("PlanetView");
        root.transform.position = WorldOrigin;
        PlanetView view = root.AddComponent<PlanetView>();
        view.Setup(material, textureSize);
        return view;
    }

    private void Setup(Material material, int textureSize)
    {
        s_geometry ??= new PlanetGeometry(Subdivisions);

        RegionDatabaseSO database = RegionDatabaseSO.Instance;
        _regions = database != null ? database.Regions : System.Array.Empty<RegionDataSO>();
        _owner = PlanetRegionLayout.Build(s_geometry, _regions, database != null ? database.ShapeSeed : 0);

        GameObject planet = new("Planet");
        _planet = planet.transform;
        _planet.SetParent(transform, false);
        _planet.localRotation = Quaternion.Euler(-15f, 0f, 0f);
        _mesh = new Mesh { name = "Planet" };
        planet.AddComponent<MeshFilter>().sharedMesh = _mesh;
        MeshRenderer meshRenderer = planet.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        // sRGB — 선형 색 공간에서 선형 RT를 UI에 그대로 깔면 색이 바랜다.
        _texture = new RenderTexture(textureSize, textureSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "PlanetView", antiAliasing = 4 };

        GameObject cam = new("PlanetCamera");
        cam.transform.SetParent(transform, false);
        cam.transform.localPosition = new Vector3(0f, 0f, -CameraDistance);
        _camera = cam.AddComponent<Camera>();
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _camera.fieldOfView = 30f;
        _camera.nearClipPlane = CameraDistance - 1.5f;
        _camera.farClipPlane = CameraDistance + 1.5f;
        _camera.targetTexture = _texture;
        _camera.depth = -100;

        Rebuild();
    }

    private void OnDestroy()
    {
        if (_camera != null) _camera.targetTexture = null;
        if (_texture != null) { _texture.Release(); Destroy(_texture); }
        if (_mesh != null) Destroy(_mesh);
    }

    /// <summary>카메라를 켜고 끈다 — 창이 닫혀 있으면 찍지 않는다.</summary>
    public void SetVisible(bool visible) => gameObject.SetActive(visible);

    public void Select(RegionDataSO region)
    {
        if (_selected == region) return;
        _selected = region;
        Rebuild();
    }

    /// <summary>지역 중심이 카메라 쪽(-Z)으로 오게 돌린다.</summary>
    public void Focus(RegionDataSO region)
    {
        if (region == null) return;
        // 행성 로컬 방향 d를 월드 -Z로: rot * d = -Z. 위쪽이 기울지 않게 LookRotation으로 북을 위로.
        Vector3 d = region.Direction;
        Quaternion toFront = Quaternion.LookRotation(-d, Vector3.up);
        _focusTarget = Quaternion.Inverse(toFront);
        _idleBlock = 4f;
    }

    /// <summary>화면 픽셀 이동량만큼 돌린다(가로 = 세로축, 세로 = 가로축).</summary>
    public void Drag(Vector2 deltaPixels)
    {
        _focusTarget = null;
        _idleBlock = 3f;
        _planet.rotation = Quaternion.AngleAxis(-deltaPixels.x * DragDegPerPixel, Vector3.up)
                         * Quaternion.AngleAxis(deltaPixels.y * DragDegPerPixel, Vector3.right)
                         * _planet.rotation;
    }

    /// <summary>뷰포트 점(0~1) 아래의 지역. 행성 밖이거나 지역 없는 면이면 null.</summary>
    public RegionDataSO Pick(Vector2 viewport)
    {
        if (_camera == null) return null;

        Ray ray = _camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
        Vector3 oc = ray.origin - _planet.position;
        float b = Vector3.Dot(oc, ray.direction);
        float c = oc.sqrMagnitude - 1f;
        float disc = b * b - c;
        if (disc < 0f) return null;

        Vector3 hit = ray.origin + ray.direction * (-b - Mathf.Sqrt(disc));
        Vector3 local = _planet.InverseTransformDirection((hit - _planet.position).normalized);
        int owner = _owner[s_geometry.NearestFace(local)];
        return owner >= 0 ? _regions[owner] : null;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (_focusTarget.HasValue)
        {
            _planet.rotation = Quaternion.Slerp(_planet.rotation, _focusTarget.Value, 1f - Mathf.Exp(-FocusLerp * dt));
            if (Quaternion.Angle(_planet.rotation, _focusTarget.Value) < 0.1f) _focusTarget = null;
            return;
        }

        if (_idleBlock > 0f) { _idleBlock -= dt; return; }
        _planet.rotation = Quaternion.AngleAxis(-IdleSpinDegPerSec * dt, Vector3.up) * _planet.rotation;
    }

    // ── 메시 ──

    private readonly List<Vector3> _verts = new();
    private readonly List<Vector3> _normals = new();
    private readonly List<Color> _colors = new();
    private readonly List<int> _faceTris = new();

    private void Rebuild()
    {
        PlanetGeometry g = s_geometry;
        _verts.Clear(); _normals.Clear(); _colors.Clear(); _faceTris.Clear();

        for (int f = 0; f < g.FaceCount; f++)
        {
            Color color = FaceColor(f);
            Vector3 n = g.FaceCenters[f];
            for (int k = 0; k < 3; k++)
            {
                _faceTris.Add(_verts.Count);
                _verts.Add(g.Vertices[g.Triangles[f * 3 + k]]);
                _normals.Add(n);
                _colors.Add(color);
            }
        }

        for (int f = 0; f < g.FaceCount; f++)
        {
            int r = _owner[f];
            if (r < 0) continue;

            for (int k = 0; k < 3; k++)
            {
                if (_owner[g.Neighbors[f * 3 + k]] == r) continue;
                AddOutline(f, k, r);
            }
        }

        // 정점색은 색 공간 변환을 거치지 않는다 — 선형 프로젝트면 sRGB로 적은 색을 직접 풀어야 바래지 않는다.
        if (QualitySettings.activeColorSpace == ColorSpace.Linear)
            for (int i = 0; i < _colors.Count; i++) _colors[i] = _colors[i].linear;

        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetNormals(_normals);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_faceTris, 0);
        _mesh.RecalculateBounds();
    }

    // 면 f의 변 k를 따라 지역 안쪽으로 띠를 깐다. 띠 두 삼각형 모두 바깥을 향하게 감김을 맞춘다.
    private void AddOutline(int face, int edge, int region)
    {
        PlanetGeometry g = s_geometry;
        Vector3 a = g.Vertices[g.Triangles[face * 3 + edge]];
        Vector3 b = g.Vertices[g.Triangles[face * 3 + (edge + 1) % 3]];
        Vector3 center = g.FaceCenters[face];

        bool selected = _regions[region] == _selected;
        float width = selected ? SelectedOutlineWidth : OutlineWidth;
        float t = Mathf.Clamp01(width / Mathf.Max(0.0001f, Vector3.Distance(a, center)));

        Vector3 a0 = a * OutlineLift, b0 = b * OutlineLift;
        Vector3 a1 = Vector3.Lerp(a, center, t).normalized * OutlineLift;
        Vector3 b1 = Vector3.Lerp(b, center, t).normalized * OutlineLift;
        Color color = OutlineColor(region, selected);

        AddTri(a0, b0, b1, color);
        AddTri(a0, b1, a1, color);
    }

    private void AddTri(Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 n = (a + b + c).normalized;
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) (b, c) = (c, b);

        _faceTris.Add(_verts.Count); _verts.Add(a); _normals.Add(n); _colors.Add(color);
        _faceTris.Add(_verts.Count); _verts.Add(b); _normals.Add(n); _colors.Add(color);
        _faceTris.Add(_verts.Count); _verts.Add(c); _normals.Add(n); _colors.Add(color);
    }

    private Color FaceColor(int face)
    {
        float jitter = 0.94f + 0.12f * Hash01(face);
        int r = _owner[face];
        if (r < 0) return OceanColor * jitter;

        RegionDataSO region = _regions[r];
        Color baseColor = region.IsOpen ? region.Color : Color.Lerp(LockedTint, region.Color, 0.25f);
        if (region == _selected) baseColor = Color.Lerp(baseColor, Color.white, 0.18f);
        Color color = baseColor * jitter;
        color.a = 1f;
        return color;
    }

    private Color OutlineColor(int region, bool selected)
    {
        if (selected) return SelectedOutline;
        RegionDataSO data = _regions[region];
        return data.IsOpen ? Color.Lerp(data.Color, Color.white, 0.55f) : LockedOutline;
    }

    private static float Hash01(int i)
    {
        uint h = (uint)i * 2654435761u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFF) / 65535f;
    }
}
