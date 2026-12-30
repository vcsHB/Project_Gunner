using UnityEngine;

/// <summary>
/// 건설 드론 — <b>표현</b>. 상태의 드론(<see cref="BaseState.Drones"/>)을 그대로 따라 그린다.
/// 떠난 시각 ~ 도착 시각 동안 직선으로 날고, 도착하면 건물 위를 돌며 부채꼴 광선으로 건물을 가로·세로로 쓴다(U-3). 쉬면 그 자리에 떠 있다.
/// 시간은 상태가 정한다(비행 포함, 꺼진 동안과 같은 식) — 그림이 앞서거나 늦지 않는다. 궤도 진입 같은 튐은 부드럽게 따라간다.
/// </summary>
public class ConstructionDrone : MonoBehaviour
{
    [Tooltip("일하는 건물 위에서 도는 반지름.")]
    [SerializeField, Min(0f)] private float _orbitRadius = 1.2f;

    [SerializeField, Min(0f)] private float _orbitSpeed = 1.4f;

    [Tooltip("그림이 목표 자리를 따라가는 빠르기(클수록 바로).")]
    [SerializeField, Min(1f)] private float _follow = 14f;

    [SerializeField] private float _bobAmplitude = 0.08f;

    [Tooltip("몸을 돌리는 빠르기(클수록 바로). 그림 앞 = +Y. 일할 때 = 건물 가운데, 날 때 = 가는 쪽.")]
    [SerializeField, Min(1f)] private float _turn = 10f;

    [Header("광선 (U-3)")]
    [Tooltip("부채꼴 광선 재질 — 모든 드론이 같이 쓴다(Gunner/BeamFan, 가산).")]
    [SerializeField] private Material _beamMaterial;

    [Tooltip("끝 선이 건물을 한 번 가로지르는 초. 위로 → 아래로 → 오른쪽으로 → 왼쪽으로 반복.")]
    [SerializeField, Min(0.1f)] private float _sweepSeconds = 0.8f;

    [Tooltip("끝 선 길이 = 건물 크기 × 이 값.")]
    [SerializeField, Min(0.1f)] private float _beamSpread = 1f;

    private MeshRenderer _beam;
    private Transform _beamTransform;
    private Mesh _beamMesh;
    private readonly Vector3[] _beamVerts = new Vector3[3];
    private readonly Color[] _beamColors = { Color.white, Color.white, Color.white };
    private BaseBuilder _builder;
    private int _index;
    private float _phase;
    private float _orbitTime; // 공사 멈춤(P) 중엔 안 흐른다 — 궤도가 그 자리에 선다

    private static bool s_warnedNoBeam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_warnedNoBeam = false;

    private void Awake()
    {
        if (_beamMaterial == null && !s_warnedNoBeam)
        {
            s_warnedNoBeam = true;
            Debug.LogWarning($"[ConstructionDrone] {name}: _beamMaterial 없음 — 공사 광선이 안 보인다.", this);
        }

        // 드론마다 꼭짓점 3개짜리 메시 하나(꼭짓점 = 드론, 끝 = 건물 위 쓸기 선). 재질은 공유.
        var go = new GameObject("Beam");
        _beamTransform = go.transform;
        _beamTransform.SetParent(transform, false);

        _beamMesh = new Mesh { name = "DroneBeam" };
        _beamMesh.MarkDynamic();
        _beamMesh.vertices = _beamVerts;
        _beamMesh.uv = new[] { new Vector2(0.5f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        _beamMesh.colors = _beamColors;
        _beamMesh.triangles = new[] { 0, 1, 2 };
        go.AddComponent<MeshFilter>().sharedMesh = _beamMesh;

        _beam = go.AddComponent<MeshRenderer>();
        _beam.sharedMaterial = _beamMaterial;
        _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _beam.receiveShadows = false;
        SpriteRenderer body = GetComponentInChildren<SpriteRenderer>(true);
        if (body != null)
        {
            _beam.sortingLayerID = body.sortingLayerID;
            _beam.sortingOrder = body.sortingOrder - 1; // 드론 몸 밑
        }
        _beam.enabled = false;
    }

    private void OnDestroy()
    {
        if (_beamMesh != null) Destroy(_beamMesh);
    }

    /// <summary>상태 드론 번호와 떠도는 위상(드론끼리 겹치지 않게). 연출 값이라 판정 난수를 쓰지 않는다.</summary>
    public void Setup(BaseBuilder builder, int index, float phase)
    {
        _builder = builder;
        _index = index;
        _phase = phase;
        Snap();
    }

    /// <summary>따라가지 않고 지금 자리로(씬을 다시 열었을 때).</summary>
    public void Snap()
    {
        if (!TryDestination(out Vector3 destination, out Building working, out Vector3 face)) return;
        transform.position = destination;
        if (TryFacing(face, working, out Quaternion look)) transform.rotation = look;
    }

    private void Update()
    {
        if (BaseState.Current != null && !BaseState.Current.IsWorkPaused) _orbitTime += Time.deltaTime;

        if (!TryDestination(out Vector3 destination, out Building working, out Vector3 face))
        {
            _beam.enabled = false;
            return;
        }

        transform.position = Vector3.Lerp(transform.position, destination, 1f - Mathf.Exp(-_follow * Time.deltaTime));
        if (TryFacing(face, working, out Quaternion look))
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-_turn * Time.deltaTime));
        UpdateBeam(working);
    }

    // 볼 방향 — 일하는 건물이 있으면 그 가운데(루트 = 칸 가운데), 아니면 face(나는 방향, 0이면 안 돌림).
    private bool TryFacing(Vector3 face, Building working, out Quaternion look)
    {
        look = transform.rotation;
        Vector2 dir = working != null ? (Vector2)(working.transform.position - transform.position) : (Vector2)face;
        if (dir.sqrMagnitude < 0.0001f) return false;
        look = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        return true;
    }

    private bool TryDestination(out Vector3 destination, out Building working, out Vector3 face)
    {
        destination = transform.position;
        working = null;
        face = Vector3.zero;

        BaseState state = BaseState.Current;
        if (_builder == null || state == null || _index >= state.Drones.Count) return false;

        DroneState drone = state.Drones[_index];
        long now = BaseState.WorkNowMs; // 일시정지 중엔 날던 자리에 선다
        Vector3 bob = new(0f, Mathf.Sin(Time.time * 3f + _phase) * _bobAmplitude, 0f);
        Vector3 at = _builder.HalfCellToWorld(drone.x, drone.y);

        if (drone.IsBusy && now < drone.arriveMs)
        {
            Vector3 from = _builder.HalfCellToWorld(drone.fromX, drone.fromY);
            float t = drone.arriveMs > drone.departMs ? Mathf.Clamp01((float)(now - drone.departMs) / (drone.arriveMs - drone.departMs)) : 1f;
            destination = Vector3.Lerp(from, at, t) + bob;
            face = at - from;
            return true;
        }

        if (drone.IsBusy)
        {
            working = _builder.FindSpawned(drone.jobId);
            if (working != null) at = working.WorkPoint.position;

            float a = _orbitTime * _orbitSpeed + _phase;
            destination = at + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * _orbitRadius + bob;
            return true;
        }

        destination = at + new Vector3(Mathf.Cos(_phase), Mathf.Sin(_phase), 0f) * 0.6f + bob;
        return true;
    }

    /// <summary>광선이 켜져 있다(확인용).</summary>
    public bool IsBeamOn => _beam != null && _beam.enabled;

    // 끝 선 = 건물 발자국을 가로지르는 선분. 가로 선이 위로·아래로, 세로 선이 오른쪽으로·왼쪽으로 차례로 쓴다.
    // 시간은 _orbitTime(공사 멈춤 중 안 흐름) — 연출 값.
    private void UpdateBeam(Building working)
    {
        bool on = working != null && working.IsWorking && !BaseState.Current.IsWorkPaused && _beamMaterial != null;

        _beam.enabled = on;
        if (!on) return;

        float half = (working.Record != null ? working.Record.size : 1) * 0.5f;
        float reach = half * _beamSpread;
        Vector3 center = StructureSort.Lifted(working.transform.position, StructureSort.LiftOf(working.gameObject)); // 공사 그림 윗면(V-2a)

        float phase = _orbitTime / _sweepSeconds + _phase;
        int pass = Mathf.FloorToInt(phase) & 3;
        float s = phase - Mathf.Floor(phase);
        float along = Mathf.Lerp(-half, half, (pass & 1) == 0 ? s : 1f - s) * 0.9f;

        Vector3 a, b;
        if (pass < 2) { a = center + new Vector3(-reach, along, 0f); b = center + new Vector3(reach, along, 0f); }
        else { a = center + new Vector3(along, -reach, 0f); b = center + new Vector3(along, reach, 0f); }

        _beamVerts[0] = _beamTransform.InverseTransformPoint(transform.position);
        _beamVerts[1] = _beamTransform.InverseTransformPoint(a);
        _beamVerts[2] = _beamTransform.InverseTransformPoint(b);

        // 깜빡임 — 시간 기반 연출.
        float alpha = 0.8f + Mathf.Abs(Mathf.Sin(Time.time * 25f + _phase)) * 0.2f;
        for (int i = 0; i < 3; i++) _beamColors[i] = new Color(1f, 1f, 1f, alpha);

        _beamMesh.vertices = _beamVerts;
        _beamMesh.colors = _beamColors;
        _beamMesh.RecalculateBounds();
    }
}
