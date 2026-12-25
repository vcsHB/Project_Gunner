using System;
using UnityEngine;

/// <summary>
/// 거미 보스 다리 그림 — 엉덩이(<c>Leg_*</c>) → 윗마디 → 아랫마디 → 발. 발은 땅에 박혀 있고 몸이 멀어지면 한 걸음 옮긴다(절차적, 2-본 IK).
/// 루트 Animator로 파츠 경로를 움직이지 않는다(RULES 조립) — 여기서 회전만 놓는다.
///
/// 쉼 자세 = 프리팹에 놓인 자세 그대로(Awake에서 읽음). 엉덩이 회전으로 윗마디를, 아랫마디 회전으로 무릎을 꺾는다. 위치는 건드리지 않는다.
/// 마디 길이는 리그 로컬로 잰다 — 리그 위 조상의 크기가 바뀌어도(찌그러뜨리기 등) IK가 어긋나지 않게. 균일 크기만 가정.
/// 들림 = 아랫마디를 키우고(발은 그 자식이라 같이 밀려난다) IK에 키운 길이를 써서 발 끝이 목표 그대로.
///
/// <b>그림만</b> — 판정(다리 <see cref="BossPart"/>·콜라이더)은 <c>Legs/Leg_i</c>에 따로 있다.
/// 다리는 돌지 않는다(콜라이더와 같은 틀). 몸 껍데기(<c>Head</c>)만 바라보기로 돈다.
///
/// 걸음 — 번갈아 두 무리(짝·홀). 다른 무리가 걷는 중이면 기다린다(너무 멀거나 끌려가면 기다리지 않음).
/// 부서진 다리는 걷지 않고 오그라든 채 끌려온다. 주저앉으면 발이 쉼 자리로 미끄러져 다리가 쭉 펴진다. 걷던 중 부서지거나 주저앉으면 그 걸음은 그 자리에서 멈추고 들림은 천천히 내린다.
/// 죽으면 멈춘다(그 자세로 추락). 꺼질 때(풀 반납) 놓인 자세로 되돌린다.
/// 상태는 그림뿐이라 동기화·저장하지 않는다(멀티에서는 각자 그린다).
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
    [Tooltip("발 쉼 자리 = 엉덩이 + (놓인 발 자리 - 엉덩이) × 이 비율. 1 = 놓인 자세 그대로(쭉 편 다리).")]
    [SerializeField, Range(0.5f, 1f)] private float _restReach = 1f;

    [Header("걸음")]
    [Tooltip("발이 쉼 자리에서 이만큼 벗어나면 옮긴다(유닛).")]
    [SerializeField, Min(0.1f)] private float _stepDistance = 1f;
    [Tooltip("한 걸음 시간(초).")]
    [SerializeField, Min(0.05f)] private float _stepDuration = 0.22f;
    [Tooltip("새 자리를 이동 방향으로 앞당긴다(초 × 속도).")]
    [SerializeField, Min(0f)] private float _stepLead = 0.2f;
    [Tooltip("끌려가는 다리가 이만큼 벗어나면 기다리지 않고 옮긴다(유닛).")]
    [SerializeField, Min(0f)] private float _dragStep = 0.3f;
    [Tooltip("드는 동안 아랫마디가 커진다(탑뷰에서 들림, IK가 키운 길이로 풀어 발 끝은 그대로). 0이면 안 함.")]
    [SerializeField, Range(0f, 0.5f)] private float _liftScale = 0.15f;
    [Tooltip("이만큼 몸이 한 프레임에 옮겨지면 발을 다시 박는다(스폰·순간이동).")]
    [SerializeField, Min(1f)] private float _teleportDistance = 4f;

    [SerializeField] private BossController _boss;

    [Header("부서진 다리")]
    [Tooltip("부서진 다리의 발 자리 = 쉼 자리 비율 × 이 값(오그라듦).")]
    [SerializeField, Range(0.5f, 1f)] private float _brokenCurl = 0.72f;
    [Tooltip("부서진 다리·주저앉은 발이 따라오는 빠르기(1/초).")]
    [SerializeField, Min(0.5f)] private float _follow = 5f;

    private Vector2[] _feet;
    private Vector2[] _stepFrom;
    private Vector2[] _stepTo;
    private float[] _stepT; // <0 = 박혀 있음, 0..1 = 걷는 중
    private Vector2[] _restLocal;   // 놓인 발 자리(리그 로컬)
    private float[] _upperLen;      // 엉덩이 → 무릎(리그 로컬)
    private float[] _lowerLen;      // 무릎 → 발(리그 로컬)
    private float[] _hipOffset;     // 엉덩이 z - 윗마디 방향 각
    private float[] _lowerOffset;   // 아랫마디 z - 아랫마디 방향 각
    private Vector3[] _lowerScale;
    private Quaternion[] _hipRest;
    private Quaternion[] _lowerRest;
    private float[] _lift;          // 지금 들림(0~_liftScale) — 걸음이 끊겨도 튀지 않게 따라간다
    private Rigidbody2D _body;
    private Health _health;
    private Vector2 _lastCenter;
    private bool _planted;

    private void Awake()
    {
        if (_boss == null) _boss = GetComponentInParent<BossController>(true);
        _body = GetComponentInParent<Rigidbody2D>(true);
        _health = GetComponentInParent<Health>(true);
        int n = _legs != null ? _legs.Length : 0;
        _feet = new Vector2[n];
        _stepFrom = new Vector2[n];
        _stepTo = new Vector2[n];
        _stepT = new float[n];
        _restLocal = new Vector2[n];
        _upperLen = new float[n];
        _lowerLen = new float[n];
        _hipOffset = new float[n];
        _lowerOffset = new float[n];
        _lowerScale = new Vector3[n];
        _hipRest = new Quaternion[n];
        _lowerRest = new Quaternion[n];
        _lift = new float[n];
        float toLocal = 1f / Scale;
        for (int i = 0; i < n; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null || leg.foot == null) continue;
            Vector2 hip = leg.hip.position, knee = leg.lower.position, foot = leg.foot.position;
            _restLocal[i] = transform.InverseTransformPoint(foot);
            _upperLen[i] = Mathf.Max(0.01f, (knee - hip).magnitude * toLocal);
            _lowerLen[i] = Mathf.Max(0.01f, (foot - knee).magnitude * toLocal);
            _hipOffset[i] = leg.hip.eulerAngles.z - Angle(knee - hip);
            _lowerOffset[i] = leg.lower.eulerAngles.z - Angle(foot - knee);
            _lowerScale[i] = leg.lower.localScale;
            _hipRest[i] = leg.hip.localRotation;
            _lowerRest[i] = leg.lower.localRotation;
        }
    }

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
            _stepT[i] = -1f;
            _lift[i] = 0f;
        }
        _planted = false;
    }

    // 리그의 월드 크기(균일 가정). 마디 길이 = 로컬 × 이것.
    // 균일이어야 한다 — 주저앉기 찌그러뜨림(BossController._bodyVisual = Head/Visual)은 LegRoot의 조상이 아니다(Root/VisualGroup/LegRoot, 2026-12-26 확인). 몸 그림을 LegRoot 위로 옮기면 y만 줄어 다리가 틀어진다.
    private float Scale => Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));

    private void LateUpdate()
    {
        if (_legs == null || _legs.Length == 0) return;
        if (_health != null && _health.IsDead) return; // 그 자세로 추락

        Vector2 center = transform.position;
        if (!_planted || (center - _lastCenter).sqrMagnitude > _teleportDistance * _teleportDistance) PlantAll();
        _lastCenter = center;

        float dt = Time.deltaTime;
        Vector2 velocity = _body != null ? _body.linearVelocity : Vector2.zero;
        bool collapsed = _boss != null && _boss.IsCollapsed;
        float k = 1f - Mathf.Exp(-_follow * dt);

        for (int i = 0; i < _legs.Length; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null || leg.foot == null) continue;

            bool broken = leg.part != null && leg.part.IsBroken;
            // 걷던 중 부서지거나 주저앉음 — 걸음을 그 자리에서 끊는다(아래 끌려옴·미끄러짐이 이어받음).
            if (_stepT[i] >= 0f && (broken || collapsed)) _stepT[i] = -1f;
            Vector2 home = RestPoint(i, _restReach) + velocity * _stepLead;

            if (_stepT[i] >= 0f)
            {
                _stepT[i] = Mathf.Min(1f, _stepT[i] + dt / _stepDuration);
                float s = Mathf.SmoothStep(0f, 1f, _stepT[i]);
                _feet[i] = Vector2.Lerp(_stepFrom[i], _stepTo[i], s);
                if (_stepT[i] >= 1f) _stepT[i] = -1f;
            }
            else if (broken)
            {
                // 늘어진 다리 — 박지 않고 몸 옆에 오그라든 채 끌려온다(박혀 있으면 몸이 지나가며 다리가 몸을 가로지른다).
                _feet[i] = Vector2.Lerp(_feet[i], RestPoint(i, _restReach * _brokenCurl), k);
            }
            else if (collapsed)
            {
                // 주저앉음 — 몸이 서 있어 걸음이 안 난다. 발을 쉼 자리(쭉 편 다리)로 미끄러뜨린다.
                _feet[i] = Vector2.Lerp(_feet[i], RestPoint(i, 1f), k);
            }
            else
            {
                float off = (home - _feet[i]).magnitude;
                // 쉼 자세가 쭉 편 다리라 뒤쪽 다리는 바로 끌려간다 — 끌려가면 조금만 벗어나도 옮긴다.
                float reach = (_upperLen[i] + _lowerLen[i]) * Scale;
                bool dragged = ((Vector2)leg.hip.position - _feet[i]).magnitude > reach - 0.03f && off > _dragStep;
                bool far = off > _stepDistance * 2f;
                if ((off > _stepDistance || dragged) && (far || !OtherGroupStepping(i)))
                {
                    _stepFrom[i] = _feet[i];
                    _stepTo[i] = home;
                    _stepT[i] = 0f;
                }
            }

            float liftTarget = _stepT[i] >= 0f ? Mathf.Sin(_stepT[i] * Mathf.PI) * _liftScale : 0f;
            _lift[i] = _stepT[i] >= 0f ? liftTarget : Mathf.Lerp(_lift[i], 0f, k);
            Pose(i);
        }
    }

    private Vector2 RestPoint(int i, float ratio)
    {
        Vector2 hip = _legs[i].hip.position;
        Vector2 rest = transform.TransformPoint(_restLocal[i]);
        return hip + (rest - hip) * ratio;
    }

    private bool OtherGroupStepping(int i)
    {
        int group = i & 1;
        for (int k = 0; k < _legs.Length; k++)
            if ((k & 1) != group && _stepT[k] >= 0f) return true;
        return false;
    }

    private void PlantAll()
    {
        for (int i = 0; i < _legs.Length; i++)
        {
            if (_legs[i].hip == null) continue;
            _feet[i] = RestPoint(i, _restReach);
            _stepT[i] = -1f;
        }
        _planted = true;
    }

    // 2-본 IK. 닿지 않으면 발을 끌어온다(쭉 편 다리 뒤쪽·부서진 다리·빠른 이동).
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

        if (d > reach)
        {
            _feet[i] = hip + toFoot.normalized * reach;
            toFoot = _feet[i] - hip;
            d = reach;
        }
        Vector2 dir = d > 1e-4f ? toFoot / d : Vector2.up;
        d = Mathf.Max(d, Mathf.Abs(a - b) + 0.05f);

        float cos = (a * a + d * d - b * b) / (2f * a * d);
        float ang = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * (leg.bend >= 0f ? 1f : -1f);
        Vector2 upperDir = Rotate(dir, ang);
        Vector2 knee = hip + upperDir * a;
        Vector2 lowerDir = _feet[i] - knee;
        lowerDir = lowerDir.sqrMagnitude > 1e-6f ? lowerDir.normalized : dir;

        // 엉덩이를 먼저 돌리면 아랫마디(자식)의 월드 자리가 무릎으로 온다. 그 뒤 아랫마디를 돌린다.
        leg.hip.rotation = Quaternion.Euler(0f, 0f, Angle(upperDir) + _hipOffset[i]);
        leg.lower.rotation = Quaternion.Euler(0f, 0f, Angle(lowerDir) + _lowerOffset[i]);

        leg.lower.localScale = _lowerScale[i] * (1f + lift);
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
    public int SteppingCount
    {
        get
        {
            int c = 0;
            if (_stepT != null) for (int i = 0; i < _stepT.Length; i++) if (_stepT[i] >= 0f) c++;
            return c;
        }
    }
}
