using System;
using UnityEngine;

/// <summary>
/// 거미 보스 다리 그림 — 엉덩이(<c>Leg_*</c>) → 윗마디 → 아랫마디 → 발. 절차적 2-본 IK + 박힌 발 걸음.
/// 루트 Animator로 파츠 경로를 움직이지 않는다(RULES 조립) — 여기서 회전·크기만 놓는다.
///
/// 쉼 자세 = 프리팹에 놓인 자세(Awake에서 읽음). 엉덩이 회전 = 윗마디 방향, 아랫마디 회전 = 무릎. 위치는 건드리지 않는다.
/// 마디 길이는 리그 로컬 — 조상 크기가 바뀌어도 IK가 안 어긋난다. 균일 크기만 가정.
///
/// 발 — 월드 자리에 박혀 몸이 움직여도 그대로. 드는 조건: 집(쉼 자리, 몸 기준)에서 걸음 문턱 이상 / 박은 뒤 몸이 회전 문턱 이상 돎 /
/// 엉덩이에서 닿는 길이 한계 근처(늘이지 않고 걸음 강제) / 멈춰 있는데 집에서 조금 벗어난 채 잠깐 지남(정리 걸음).
/// 걸음 = 집 + 이동 방향 × (문턱 × 앞당김)으로, 목표는 걷는 동안 몸을 따라 갱신. 수평은 부드럽게, 들림은 sin.
/// 들림 = 아랫마디를 키우고(발은 그 자식이라 같이 커진다) IK에 키운 길이를 써서 발 끝은 목표 그대로.
/// 발 그림 회전 = 몸 방향 + 놓인 각 ± <see cref="_footSwing"/>. 박혀 있는 동안 고정, 걷는 동안 새 각으로 돈다.
///
/// 조율 — 이웃(같은 쪽 앞뒤, 맞은편 같은 줄)이 들려 있으면 못 든다 → 삼각 보행(RF·RB·LM / RM·LB·LF)이 저절로.
/// 동시에 <see cref="_maxLifted"/>개까지. 닿는 길이 한계 걸음은 이웃 규칙을 건너뛴다(개수 한도는 지킴).
/// 문턱·걸음 시간은 몸 속도에 따라 <see cref="_speedRef"/>까지 보간 — 빠르면 짧고 넓게.
///
/// <b>그림만</b> — 판정(다리 <see cref="BossPart"/>·콜라이더)은 <c>Legs/Leg_i</c>에 따로. 다리 틀은 돌지 않는다. 몸 껍데기(<c>Head</c>)만 돈다.
/// 부서진 다리는 걷지 않고 오그라든 채 끌려온다. 주저앉으면 발이 쉼 자리로 미끄러진다. 걷던 중 부서지거나 주저앉으면 걸음을 끊고 들림은 천천히 내린다.
/// 죽으면 멈춘다(그 자세로 추락). 꺼질 때(풀 반납) 놓인 자세로 되돌린다.
/// 상태는 그림뿐이라 동기화·저장 안 함(멀티에서 각자 그림). 무작위 없음.
/// </summary>
public class SpiderLegRig : MonoBehaviour
{
    [Serializable]
    public struct Leg
    {
        [Tooltip("엉덩이 — 돌려서 윗마디 방향을 잡는다. 자리는 그대로.")]
        public Transform hip;

        [Tooltip("아랫마디 — 돌려서 무릎을 꺾는다(윗마디 끝에 붙은 자식).")]
        public Transform lower;

        [Tooltip("발 — 아랫마디 끝(IK 목표).")]
        public Transform foot;

        [Tooltip("무릎이 꺾이는 쪽. +1 = 엉덩이→발 방향에서 반시계, -1 = 시계.")]
        public float bend;

        [Tooltip("부서지면 걷지 않는다. 비우면 늘 걷는다.")]
        public BossPart part;
    }

    [SerializeField] private Leg[] _legs;

    [Header("쉼 자리")]
    [Tooltip("발 쉼 자리 = 엉덩이 + (놓인 발 자리 - 엉덩이) × 이 비율. 1 = 놓인 자세 그대로(쭉 편 다리). 1보다 작아야 무릎에 여유가 생겨 발이 박힌 채 몸이 움직일 수 있다.")]
    [SerializeField, Range(0.5f, 1f)] private float _restReach = 0.77f;

    [Header("걸음")]
    [Tooltip("느릴 때 걸음 문턱 — 발이 집에서 이만큼 벗어나면 든다(유닛).")]
    [SerializeField, Min(0.1f)] private float _stepDistance = 0.4f;
    [Tooltip("빠를 때(속도 ≥ 기준) 걸음 문턱(유닛).")]
    [SerializeField, Min(0.1f)] private float _stepDistanceFast = 0.65f;
    [Tooltip("느릴 때 한 걸음 시간(초).")]
    [SerializeField, Min(0.05f)] private float _stepDuration = 0.28f;
    [Tooltip("빠를 때 한 걸음 시간(초).")]
    [SerializeField, Min(0.05f)] private float _stepDurationFast = 0.15f;
    [Tooltip("이 속도에서 '빠를 때' 값(유닛/초).")]
    [SerializeField, Min(0.1f)] private float _speedRef = 3.5f;
    [Tooltip("새 자리를 집에서 이동 방향으로 문턱 × 이 비율만큼 앞에 둔다.")]
    [SerializeField, Range(0f, 1f)] private float _stepAhead = 0.7f;
    [Tooltip("박은 뒤 몸이 이만큼 돌면 든다(도).")]
    [SerializeField, Range(5f, 90f)] private float _turnAngle = 20f;
    [Tooltip("엉덩이→발 거리가 닿는 범위(안쪽 한계 = 마디 길이 차 ~ 바깥 = 합)의 이 비율 밖이면 든다(이웃 규칙은 지킴).")]
    [SerializeField, Range(0.5f, 1f)] private float _reachSoft = 0.85f;
    [Tooltip("이 비율 밖이면 이웃을 기다리지 않고 든다(늘이지 않게).")]
    [SerializeField, Range(0.5f, 1f)] private float _reachLimit = 0.97f;
    [Tooltip("동시에 들 수 있는 다리 수.")]
    [SerializeField, Min(1)] private int _maxLifted = 3;
    [Tooltip("드는 동안 아랫마디가 커진다(탑뷰에서 들림, IK가 키운 길이로 풀어 발 끝은 그대로). 0이면 안 함.")]
    [SerializeField, Range(0f, 0.5f)] private float _liftScale = 0.15f;
    [Tooltip("이만큼 몸이 한 프레임에 옮겨지면 발을 다시 박는다(스폰·순간이동).")]
    [SerializeField, Min(1f)] private float _teleportDistance = 4f;

    [Header("멈춤 정리")]
    [Tooltip("이 속도 아래면 멈춘 것으로 본다(유닛/초).")]
    [SerializeField, Min(0f)] private float _idleSpeed = 0.2f;
    [Tooltip("멈춘 채 이 시간이 지나면 집에서 벗어난 발을 제자리로(초).")]
    [SerializeField, Min(0f)] private float _settleDelay = 0.25f;
    [Tooltip("이보다 가까우면 정리하지 않는다(유닛).")]
    [SerializeField, Min(0.01f)] private float _settleDistance = 0.12f;

    [Header("발 그림")]
    [Tooltip("발 그림이 몸 방향 + 놓인 각에서 벗어날 수 있는 각(도). 다리 방향을 이만큼만 따라간다.")]
    [SerializeField, Range(0f, 30f)] private float _footSwing = 8f;

    [SerializeField] private BossController _boss;

    [Header("부서진 다리")]
    [Tooltip("부서진 다리의 발 자리 = 쉼 자리 비율 × 이 값(오그라듦).")]
    [SerializeField, Range(0.5f, 1f)] private float _brokenCurl = 0.72f;
    [Tooltip("부서진 다리·주저앉은 발이 따라오는 빠르기(1/초).")]
    [SerializeField, Min(0.5f)] private float _follow = 5f;

    private Vector2[] _feet;
    private Vector2[] _stepFrom;
    private float[] _stepT;         // <0 = 박혀 있음, 0..1 = 걷는 중
    private float[] _stepLen;       // 이 걸음 시간(초) — 든 순간 속도로 정함
    private float[] _plantRot;      // 박을 때 몸 회전(z)
    private float[] _footAngle;     // 발 그림 월드 각(박혀 있는 동안 고정)
    private float[] _footFrom;      // 걸음 시작 때 발 각
    private int[] _neighbors;       // 이웃 비트
    private Vector2[] _restLocal;   // 놓인 발 자리(리그 로컬)
    private float[] _upperLen;      // 엉덩이 → 무릎(리그 로컬)
    private float[] _lowerLen;      // 무릎 → 발(리그 로컬)
    private float[] _hipOffset;     // 엉덩이 z - 윗마디 방향 각
    private float[] _lowerOffset;   // 아랫마디 z - 아랫마디 방향 각
    private float[] _footRest;      // 놓인 발 z - 리그 z
    private float[] _restDir;       // 놓인 엉덩이→발 방향 각 - 리그 z
    private Vector3[] _lowerScale;
    private Quaternion[] _hipRest;
    private Quaternion[] _lowerRest;
    private Quaternion[] _footRestLocal;
    private float[] _lift;          // 지금 들림(0~_liftScale) — 걸음이 끊겨도 튀지 않게 따라간다
    private Health _health;
    private Vector2 _lastCenter;
    private Vector2 _velocity;      // 몸 속도(위치 차로, 부드럽게) — 물리·트랜스폼 이동 어느 쪽이든
    private float _idleTime;
    private bool _planted;

    private void Awake()
    {
        if (_boss == null) _boss = GetComponentInParent<BossController>(true);
        _health = GetComponentInParent<Health>(true);
        int n = _legs != null ? _legs.Length : 0;
        _feet = new Vector2[n];
        _stepFrom = new Vector2[n];
        _stepT = new float[n];
        _stepLen = new float[n];
        _plantRot = new float[n];
        _footAngle = new float[n];
        _footFrom = new float[n];
        _neighbors = new int[n];
        _restLocal = new Vector2[n];
        _upperLen = new float[n];
        _lowerLen = new float[n];
        _hipOffset = new float[n];
        _lowerOffset = new float[n];
        _footRest = new float[n];
        _restDir = new float[n];
        _lowerScale = new Vector3[n];
        _hipRest = new Quaternion[n];
        _lowerRest = new Quaternion[n];
        _footRestLocal = new Quaternion[n];
        _lift = new float[n];
        float toLocal = 1f / Scale;
        float rigZ = transform.eulerAngles.z;
        var hipLocal = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            _stepT[i] = -1f;
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null || leg.foot == null) continue;
            Vector2 hip = leg.hip.position, knee = leg.lower.position, foot = leg.foot.position;
            hipLocal[i] = transform.InverseTransformPoint(hip);
            _restLocal[i] = transform.InverseTransformPoint(foot);
            _upperLen[i] = Mathf.Max(0.01f, (knee - hip).magnitude * toLocal);
            _lowerLen[i] = Mathf.Max(0.01f, (foot - knee).magnitude * toLocal);
            _hipOffset[i] = leg.hip.eulerAngles.z - Angle(knee - hip);
            _lowerOffset[i] = leg.lower.eulerAngles.z - Angle(foot - knee);
            _footRest[i] = leg.foot.eulerAngles.z - rigZ;
            _restDir[i] = Angle(foot - hip) - rigZ;
            _lowerScale[i] = leg.lower.localScale;
            _hipRest[i] = leg.hip.localRotation;
            _lowerRest[i] = leg.lower.localRotation;
            _footRestLocal[i] = leg.foot.localRotation;
        }
        BuildNeighbors(hipLocal);
    }

    // 이웃 = 같은 쪽(x 부호)에서 y 순서로 바로 앞뒤 + 맞은편 같은 순번. 6다리면 RF·RB·LM / RM·LB·LF 두 무리가 된다.
    private void BuildNeighbors(Vector2[] hipLocal)
    {
        int n = hipLocal.Length;
        var rank = new int[n];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
                if (k != i && Side(hipLocal[k]) == Side(hipLocal[i]) && (hipLocal[k].y > hipLocal[i].y || (hipLocal[k].y == hipLocal[i].y && k < i)))
                    rank[i]++;
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
            {
                if (k == i) continue;
                bool sameSide = Side(hipLocal[k]) == Side(hipLocal[i]);
                if ((sameSide && Mathf.Abs(rank[k] - rank[i]) == 1) || (!sameSide && rank[k] == rank[i]))
                    _neighbors[i] |= 1 << k;
            }
    }

    private static int Side(Vector2 v) => v.x >= 0f ? 1 : -1;

    private void OnEnable() => _planted = false;

    // 풀 반납·끄기 — 놓인 자세로. 다음 켜짐에 발을 다시 박는다.
    private void OnDisable()
    {
        if (_legs == null || _hipRest == null) return;
        for (int i = 0; i < _legs.Length && i < _hipRest.Length; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null) continue;
            leg.hip.localRotation = _hipRest[i];
            leg.lower.localRotation = _lowerRest[i];
            leg.lower.localScale = _lowerScale[i];
            if (leg.foot != null) leg.foot.localRotation = _footRestLocal[i];
            _stepT[i] = -1f;
            _lift[i] = 0f;
        }
        _planted = false;
    }

    // 리그의 월드 크기(균일 가정). 마디 길이 = 로컬 × 이것.
    // 균일이어야 한다 — 주저앉기 찌그러뜨림(BossController._bodyVisual = Head/Visual)은 LegRoot의 조상이 아니다(Root/VisualGroup/LegRoot). 몸 그림을 LegRoot 위로 옮기면 y만 줄어 다리가 틀어진다.
    private float Scale => Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));

    private void LateUpdate()
    {
        if (_health != null && _health.IsDead) return; // 그 자세로 추락
        Tick(Time.deltaTime);
    }

    /// <summary>한 프레임 진행(확인용으로도 직접 부른다).</summary>
    public void Tick(float dt)
    {
        if (_legs == null || _legs.Length == 0 || dt <= 0f) return;

        Vector2 center = transform.position;
        if (!_planted || (center - _lastCenter).sqrMagnitude > _teleportDistance * _teleportDistance)
        {
            PlantAll();
            _lastCenter = center;
            _velocity = Vector2.zero;
        }
        _velocity = Vector2.Lerp(_velocity, (center - _lastCenter) / dt, 1f - Mathf.Exp(-12f * dt));
        _lastCenter = center;

        bool collapsed = _boss != null && _boss.IsCollapsed;
        float k = 1f - Mathf.Exp(-_follow * dt);
        float speed = _velocity.magnitude;
        float fast = Mathf.Clamp01(speed / _speedRef);
        float threshold = Mathf.Lerp(_stepDistance, _stepDistanceFast, fast);
        float duration = Mathf.Lerp(_stepDuration, _stepDurationFast, fast);
        // 앞당김은 멈춤 속도 위에서만, 속도에 따라 0 → 전부(멈춤 속도 3배에서). 멈춤 근처 미세 속도로 lead가 꽉 차면
        // 정리 걸음이 집에서 문턱×앞당김 떨어진 곳에 내려 다시 정리 대상 → 무한 걸음(INCIDENTS 거미 다리 멈춤).
        float leadK = Mathf.InverseLerp(_idleSpeed, _idleSpeed * 3f + 0.01f, speed);
        Vector2 lead = leadK > 0f ? _velocity / speed * (threshold * _stepAhead * leadK) : Vector2.zero;
        float rigZ = transform.eulerAngles.z;
        _idleTime = speed < _idleSpeed ? _idleTime + dt : 0f;
        bool settle = _idleTime >= _settleDelay;

        for (int i = 0; i < _legs.Length; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null || leg.foot == null) continue;

            bool broken = leg.part != null && leg.part.IsBroken;
            // 걷던 중 부서지거나 주저앉음 — 걸음을 그 자리에서 끊는다(아래 끌려옴·미끄러짐이 이어받음).
            if (_stepT[i] >= 0f && (broken || collapsed)) EndStep(i, rigZ);

            if (_stepT[i] >= 0f)
            {
                // 목표는 걷는 동안 몸을 따라 갱신 — 몸이 계속 가도 내릴 때 집 앞에 닿는다.
                Vector2 to = RestPoint(i, _restReach) + lead;
                _stepT[i] = Mathf.Min(1f, _stepT[i] + dt / _stepLen[i]);
                float s = Mathf.SmoothStep(0f, 1f, _stepT[i]);
                _feet[i] = Vector2.Lerp(_stepFrom[i], to, s);
                _footAngle[i] = Mathf.LerpAngle(_footFrom[i], FootAngleAt(i, to, rigZ), s);
                if (_stepT[i] >= 1f) EndStep(i, rigZ);
            }
            else if (broken)
            {
                // 늘어진 다리 — 박지 않고 몸 옆에 오그라든 채 끌려온다(박혀 있으면 몸이 지나가며 다리가 몸을 가로지른다).
                _feet[i] = Vector2.Lerp(_feet[i], RestPoint(i, _restReach * _brokenCurl), k);
                _footAngle[i] = Mathf.LerpAngle(_footAngle[i], FootAngleAt(i, _feet[i], rigZ), k);
            }
            else if (collapsed)
            {
                // 주저앉음 — 몸이 서 있어 걸음이 안 난다. 발을 쉼 자리(쭉 편 다리)로 미끄러뜨린다.
                _feet[i] = Vector2.Lerp(_feet[i], RestPoint(i, 1f), k);
                _footAngle[i] = Mathf.LerpAngle(_footAngle[i], FootAngleAt(i, _feet[i], rigZ), k);
            }
            else
            {
                float off = (RestPoint(i, _restReach) - _feet[i]).magnitude;
                // 닿는 길이 밖(늘어남) 또는 안쪽 한계(마디 길이 차) 근처 — 둘 다 IK가 발 끝을 못 맞춘다.
                float reach = (_upperLen[i] + _lowerLen[i]) * Scale;
                float inner = Mathf.Abs(_upperLen[i] - _lowerLen[i]) * Scale;
                float hipDist = ((Vector2)leg.hip.position - _feet[i]).magnitude;
                float span = reach - inner;
                bool strained = hipDist > inner + span * _reachLimit || hipDist < inner + span * (1f - _reachLimit);
                bool nearLimit = hipDist > inner + span * _reachSoft || hipDist < inner + span * (1f - _reachSoft);
                bool turned = Mathf.Abs(Mathf.DeltaAngle(_plantRot[i], rigZ)) > _turnAngle;
                bool wants = strained || nearLimit || turned || off > threshold || (settle && off > _settleDistance);
                if (wants && LiftedCount() < _maxLifted && (strained || !NeighborLifted(i)))
                {
                    _stepFrom[i] = _feet[i];
                    _footFrom[i] = _footAngle[i];
                    _stepLen[i] = duration;
                    _stepT[i] = 0f;
#if UNITY_EDITOR
                    if (strained) DebugStrained++;
#endif
                }
            }

            _lift[i] = _stepT[i] >= 0f ? Mathf.Sin(_stepT[i] * Mathf.PI) * _liftScale : Mathf.Lerp(_lift[i], 0f, k);
            Pose(i);
        }
#if UNITY_EDITOR
        Track();
#endif
    }

    private void EndStep(int i, float rigZ)
    {
        _stepT[i] = -1f;
        _plantRot[i] = rigZ;
    }

    private Vector2 RestPoint(int i, float ratio)
    {
        Vector2 hip = _legs[i].hip.position;
        Vector2 rest = transform.TransformPoint(_restLocal[i]);
        return hip + (rest - hip) * ratio;
    }

    // 발 그림 각 = 몸 방향 + 놓인 각 + (지금 다리 방향 - 놓인 다리 방향)을 ±_footSwing로 자름.
    private float FootAngleAt(int i, Vector2 foot, float rigZ)
    {
        Vector2 hip = _legs[i].hip.position;
        float swing = Mathf.Clamp(Mathf.DeltaAngle(rigZ + _restDir[i], Angle(foot - hip)), -_footSwing, _footSwing);
        return rigZ + _footRest[i] + swing;
    }

    private bool NeighborLifted(int i)
    {
        int mask = _neighbors[i];
        for (int k = 0; k < _stepT.Length; k++)
            if ((mask & (1 << k)) != 0 && _stepT[k] >= 0f) return true;
        return false;
    }

    private int LiftedCount()
    {
        int c = 0;
        for (int i = 0; i < _stepT.Length; i++) if (_stepT[i] >= 0f) c++;
        return c;
    }

    private void PlantAll()
    {
        float rigZ = transform.eulerAngles.z;
        for (int i = 0; i < _legs.Length; i++)
        {
            if (_legs[i].hip == null) continue;
            _feet[i] = RestPoint(i, _restReach);
            _footAngle[i] = FootAngleAt(i, _feet[i], rigZ);
            _plantRot[i] = rigZ;
            _stepT[i] = -1f;
        }
        _idleTime = 0f;
        _planted = true;
    }

    // 2-본 IK. 걸음 강제로 거의 안 생기지만, 닿지 않으면 마지막 수단으로 발을 끌어온다(개수 한도에 막힘·부서진 다리).
    // 들림만큼 아랫마디를 키우고 그 길이로 푼다 — 발(아랫마디 자식)이 키운 만큼 밀려나도 목표에 그대로 닿는다.
    private void Pose(int i)
    {
        Leg leg = _legs[i];
        float scale = Scale;
        float lift = _lift[i];
        float a = _upperLen[i] * scale, b = _lowerLen[i] * (1f + lift) * scale;
        Vector2 hip = leg.hip.position;
        Vector2 toFoot = _feet[i] - hip;
        float reach = a + b;
        float d = toFoot.magnitude;

        Vector2 dir = d > 1e-4f ? toFoot / d : Vector2.up;
        float inner = Mathf.Abs(a - b) + 0.01f;
        if (d > reach || d < inner)
        {
            d = Mathf.Clamp(d, inner, reach);
            _feet[i] = hip + dir * d;
        }

        float cos = (a * a + d * d - b * b) / (2f * a * d);
        float ang = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * (leg.bend >= 0f ? 1f : -1f);
        Vector2 upperDir = Rotate(dir, ang);
        Vector2 knee = hip + upperDir * a;
        Vector2 lowerDir = _feet[i] - knee;
        lowerDir = lowerDir.sqrMagnitude > 1e-6f ? lowerDir.normalized : dir;

        // 엉덩이를 먼저 돌리면 아랫마디(자식)의 월드 자리가 무릎으로 온다. 그 뒤 아랫마디, 마지막에 발 그림.
        leg.hip.rotation = Quaternion.Euler(0f, 0f, Angle(upperDir) + _hipOffset[i]);
        leg.lower.rotation = Quaternion.Euler(0f, 0f, Angle(lowerDir) + _lowerOffset[i]);
        leg.lower.localScale = _lowerScale[i] * (1f + lift);
        leg.foot.rotation = Quaternion.Euler(0f, 0f, _footAngle[i]);
    }

    private static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

    private static Vector2 Rotate(Vector2 v, float rad)
    {
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    /// <summary>발 자리(월드, 확인용).</summary>
    public Vector2 FootOf(int i) => _feet != null && i >= 0 && i < _feet.Length ? _feet[i] : Vector2.zero;

    /// <summary>걷는 중인 다리 수(확인용).</summary>
    public int SteppingCount => _stepT != null ? LiftedCount() : 0;

#if UNITY_EDITOR
    // 확인용 기록 — 보행 규칙이 지켜지는지 값으로 본다(에디터 전용).
    [NonSerialized] public int DebugMaxLifted;
    [NonSerialized] public float DebugMaxPlantedDrift;   // 박힌 발의 프레임 간 월드 이동 최대
    [NonSerialized] public float DebugMaxFootSwing;      // 발 그림 각 - (몸 방향 + 놓인 각) 최대
    [NonSerialized] public float DebugMaxTipError;       // 발 transform과 목표의 거리 최대
    [NonSerialized] public int DebugSteps;
    [NonSerialized] public int DebugStrained;            // 닿는 길이 한계로 강제한 걸음 수
    [NonSerialized] public int DebugNeighborBoth;        // 이웃 둘이 같이 들린 프레임 수
    private Vector2[] _debugLast;
    private bool[] _debugWasPlanted;

    public void DebugReset()
    {
        DebugMaxLifted = 0; DebugMaxPlantedDrift = 0f; DebugMaxFootSwing = 0f; DebugMaxTipError = 0f; DebugSteps = 0; DebugStrained = 0; DebugNeighborBoth = 0;
        _debugLast = null;
    }

    private void Track()
    {
        int n = _legs.Length;
        if (_debugLast == null || _debugLast.Length != n) { _debugLast = new Vector2[n]; _debugWasPlanted = new bool[n]; for (int i = 0; i < n; i++) { _debugLast[i] = _feet[i]; _debugWasPlanted[i] = _stepT[i] < 0f; } }
        DebugMaxLifted = Mathf.Max(DebugMaxLifted, LiftedCount());
        float rigZ = transform.eulerAngles.z;
        bool both = false;
        for (int i = 0; i < n; i++)
        {
            if (_legs[i].foot == null) continue;
            bool planted = _stepT[i] < 0f;
            bool broken = _legs[i].part != null && _legs[i].part.IsBroken;
            if (planted && _debugWasPlanted[i] && !broken) DebugMaxPlantedDrift = Mathf.Max(DebugMaxPlantedDrift, (_feet[i] - _debugLast[i]).magnitude);
            if (!planted && _debugWasPlanted[i]) DebugSteps++;
            if (!planted && NeighborLifted(i)) both = true;
            DebugMaxFootSwing = Mathf.Max(DebugMaxFootSwing, Mathf.Abs(Mathf.DeltaAngle(rigZ + _footRest[i], _legs[i].foot.eulerAngles.z)));
            DebugMaxTipError = Mathf.Max(DebugMaxTipError, ((Vector2)_legs[i].foot.position - _feet[i]).magnitude);
            _debugLast[i] = _feet[i];
            _debugWasPlanted[i] = planted;
        }
        if (both) DebugNeighborBoth++;
    }
#endif
}
