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
/// 부서진 다리(E-3)는 <b>떨어져 나간다</b> — 그림을 숨기고 어두운 복제본(<see cref="PartDebris"/>)을 다리 방향으로 튕겨 바닥에 남긴다(늦은 합류 맞춤이면 숨기기만).
/// 남은 다리로 걸음을 다시 짠다: 이웃을 산 다리끼리 다시 잇고, 한쪽 마지막 디딘 발은 들지 않고(그쪽 다리가 하나뿐이면 예외), 같은 쪽을 잃은 다리는 걸음이 길고 느리다(절뚝임).
/// 추진 = 디딘 다리 수·쪽마다 디딤에서 → <see cref="EnemyMoveController.GaitScale"/>. 속도는 이 결과로 떨어진다(다리마다 감속 수치 없음). 한쪽을 다 잃으면 끌며 기어간다.
/// 몸 처짐 = 잃은 다리·들린 다리 쪽으로 늘어지는 용수철(흔들림) — 리그(엉덩이 포함)와 <see cref="_sagBodies"/>만 옮긴다. 판정(콜라이더·포구)은 안 옮긴다.
/// 걸음 판단(쉼 자리·닿는 길이)은 처짐 없는 틀(<see cref="_frame"/>, 리그 부모) 기준 — 처짐이 판단에 되먹지 않게.
/// 주저앉으면 발이 쉼 자리로 미끄러진다. 걷던 중 부서지거나 주저앉으면 걸음을 끊고 들림은 천천히 내린다.
/// 죽으면 멈춘다(그 자세로 추락). 꺼질 때(풀 반납) 놓인 자세로 되돌린다.
/// 그림 상태는 동기화·저장 안 함 — 게스트는 부위 비트로 같은 다리를 떼고 같은 규칙으로 걷는다. 추진은 호스트 몸에만 의미(게스트는 자리를 받음). 무작위 없음.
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

    [Tooltip("주저앉은 발이 따라오는 빠르기(1/초).")]
    [SerializeField, Min(0.5f)] private float _follow = 5f;

    [Header("다리 잃음 — 잔해")]
    [SerializeField] private Color _debrisTint = new(0.3f, 0.28f, 0.27f, 1f);
    [Tooltip("떨어진 다리가 다리 방향으로 튕기는 속도(유닛/초).")]
    [SerializeField, Min(0f)] private float _debrisSpeed = 2.4f;
    [Tooltip("떨어진 다리 회전(도/초). 방향은 무릎 꺾임 반대.")]
    [SerializeField, Min(0f)] private float _debrisSpin = 140f;
    [Tooltip("바닥에 남는 시간(초). 마지막 40% 동안 흐려진다.")]
    [SerializeField, Min(1f)] private float _debrisLifetime = 90f;

    [Header("다리 잃음 — 걸음")]
    [Tooltip("같은 쪽에서 잃은 다리 하나마다 걸음 시간 +, 걸음 문턱 + 절반(절뚝임).")]
    [SerializeField, Range(0f, 1f)] private float _hobble = 0.4f;
    [Tooltip("추진 = 디딘 다리 수 p → 0.2 + 이 값 × p (최대 1). 성한 거미는 늘 셋 이상 디뎌 1.")]
    [SerializeField, Range(0.1f, 0.5f)] private float _drivePerPlanted = 0.27f;
    [Tooltip("다리가 남은 쪽에 디딘 발이 하나도 없을 때 추진.")]
    [SerializeField, Range(0f, 1f)] private float _noFootDrive = 0.35f;
    [Tooltip("한쪽 다리를 다 잃었을 때 추진 상한(배를 끌며 기어감).")]
    [SerializeField, Range(0f, 1f)] private float _crawlDrive = 0.5f;
    [Tooltip("잃은 다리가 있는 쪽 다리가 들려 있으면 추진 - 잃은 다리 수 × 이 값.")]
    [SerializeField, Range(0f, 0.5f)] private float _weakLiftPenalty = 0.15f;

    [Header("다리 잃음 — 처짐")]
    [Tooltip("몸 그림(리그와 같이 처짐). Base/Visual·Head/Visual. 판정·포구는 넣지 않는다.")]
    [SerializeField] private Transform[] _sagBodies;
    [Tooltip("잃은 다리 하나마다 그쪽으로 처짐(유닛).")]
    [SerializeField, Range(0f, 0.5f)] private float _sagPerLostLeg = 0.13f;
    [Tooltip("잃은 다리가 있는 쪽 다리가 들릴 때 더 처짐(유닛, × 잃은 수 × 들림).")]
    [SerializeField, Range(0f, 0.5f)] private float _sagLifted = 0.5f;
    [SerializeField, Range(0f, 1f)] private float _sagMax = 0.42f;
    [Tooltip("처짐 용수철 — 세기(1/초²)·감쇠(1/초). 감쇠가 작으면 휘청인다.")]
    [SerializeField, Min(1f)] private float _sagStiffness = 55f;
    [SerializeField, Min(0f)] private float _sagDamping = 6f;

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
    private Vector2[] _hipFrame;    // 엉덩이(틀 로컬, 처짐 없음)
    private bool[] _detached;       // 떨어져 나감 — 그림 숨김, 걸음에서 빠짐
    private int[] _lostSide;        // 같은 쪽에서 잃은 다리 수
    private int _alive;
    private Transform _frame;       // 처짐 없는 틀(리그 부모)
    private Vector3 _rigRest;
    private Vector3[] _sagRest;
    private Vector2 _sag, _sagVelocity; // 틀 로컬
    private float _drive = 1f;
    private bool _driveSnap = true;
    private readonly System.Collections.Generic.List<SpriteRenderer> _hidden = new(); // Detach가 끈 그림 — OnDisable이 이것만 켠다
    private EnemyMoveController _move;
    private Health _health;
    private Vector2 _lastCenter;
    private Vector2 _velocity;      // 몸 속도(위치 차로, 부드럽게) — 물리·트랜스폼 이동 어느 쪽이든
    private float _idleTime;
    private bool _planted;

    private void Awake()
    {
        if (_boss == null) _boss = GetComponentInParent<BossController>(true);
        _health = GetComponentInParent<Health>(true);
        Agent owner = GetComponentInParent<Agent>(true);
        _move = owner != null ? owner.GetComponentInChildren<EnemyMoveController>(true) : null;
        _frame = transform.parent != null ? transform.parent : transform;
        _rigRest = transform.localPosition;
        int bodies = _sagBodies != null ? _sagBodies.Length : 0;
        _sagRest = new Vector3[bodies];
        for (int j = 0; j < bodies; j++) if (_sagBodies[j] != null) _sagRest[j] = _sagBodies[j].localPosition;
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
        _hipFrame = new Vector2[n];
        _detached = new bool[n];
        _lostSide = new int[n];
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
            _hipFrame[i] = _frame.InverseTransformPoint(hip);
            _restLocal[i] = _frame.InverseTransformPoint(foot);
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
        _hipLocal = hipLocal;
        RebuildGait();

        for (int i = 0; i < n; i++)
            if (_legs[i].part != null) _legs[i].part.OnBrokenEvent += HandleLegBroken;
    }

    private Vector2[] _hipLocal;

    private void OnDestroy()
    {
        if (_legs == null) return;
        for (int i = 0; i < _legs.Length; i++)
            if (_legs[i].part != null) _legs[i].part.OnBrokenEvent -= HandleLegBroken;
    }

    /// <summary>이 다리 부위가 이 리그 것인가(보스가 감속 수치를 걸지 않게).</summary>
    public bool Owns(BossPart part)
    {
        if (part == null || _legs == null) return false;
        for (int i = 0; i < _legs.Length; i++) if (_legs[i].part == part) return true;
        return false;
    }

    private void HandleLegBroken(BossPart part)
    {
        for (int i = 0; i < _legs.Length; i++)
            if (_legs[i].part == part && !_detached[i]) Detach(i, _boss == null || !_boss.IsBreakingQuietly);
    }

    // 다리를 떼어 낸다 — 그림 숨김(+ 연출이면 잔해), 걸음에서 뺀 뒤 남은 다리로 다시 짠다.
    private void Detach(int i, bool debris)
    {
        Leg leg = _legs[i];
        _detached[i] = true;
        _stepT[i] = -1f;
        _lift[i] = 0f;
        if (leg.hip != null)
        {
            var renderers = leg.hip.GetComponentsInChildren<SpriteRenderer>(false);
            if (debris && renderers.Length > 0 && isActiveAndEnabled)
            {
                // 판 잔해 부모 밑(새 판에 지워진다). 색은 부서짐 색 말고 원색 기준으로 한 번만 어둡게.
                var piece = PartDebris.Create("SpiderLegDebris", leg.hip.position, Quaternion.identity);
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (!PartBreakFeedback.IsBodyPiece(renderers[r])) continue;
                    Color original = leg.part != null ? leg.part.OriginalColor(renderers[r]) : renderers[r].color;
                    PartBreakFeedback.CopyInto(piece.transform, renderers[r], _debrisTint, original);
                }
                Vector2 dir = (_feet != null ? _feet[i] : (Vector2)leg.foot.position) - (Vector2)leg.hip.position;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.up;
                piece.AddComponent<PartDebris>().Launch(dir * _debrisSpeed + _velocity * 0.5f, _debrisSpin * (leg.bend >= 0f ? -1f : 1f), _debrisLifetime);
            }
            // 켜져 있던 것만 끄고 적어 둔다 — 되돌릴 때 원래 꺼져 있던 그림까지 켜지 않게.
            for (int r = 0; r < renderers.Length; r++)
            {
                if (!renderers[r].enabled) continue;
                renderers[r].enabled = false;
                _hidden.Add(renderers[r]);
            }
        }
        RebuildGait();
    }

    // 산 다리 수·쪽마다 잃은 수·이웃을 다시.
    private void RebuildGait()
    {
        int n = _legs.Length;
        _alive = 0;
        for (int i = 0; i < n; i++)
        {
            _lostSide[i] = 0;
            if (!Lost(i)) _alive++;
        }
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
                if (k != i && Lost(k) && Side(_hipLocal[k]) == Side(_hipLocal[i])) _lostSide[i]++;
        BuildNeighbors(_hipLocal);
    }

    // 이웃 = 같은 쪽(x 부호)에서 y 순서로 바로 앞뒤 + 맞은편 같은 순번. 6다리면 RF·RB·LM / RM·LB·LF 두 무리가 된다.
    // 떨어진 다리는 빼고 순번을 다시 매긴다 — 가운데를 잃으면 앞뒤가 서로 이웃이 된다.
    private void BuildNeighbors(Vector2[] hipLocal)
    {
        int n = hipLocal.Length;
        var rank = new int[n];
        for (int i = 0; i < n; i++)
        {
            _neighbors[i] = 0;
            for (int k = 0; k < n; k++)
                if (k != i && !Lost(k) && Side(hipLocal[k]) == Side(hipLocal[i]) && (hipLocal[k].y > hipLocal[i].y || (hipLocal[k].y == hipLocal[i].y && k < i)))
                    rank[i]++;
        }
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
            {
                if (k == i || Lost(i) || Lost(k)) continue;
                bool sameSide = Side(hipLocal[k]) == Side(hipLocal[i]);
                if ((sameSide && Mathf.Abs(rank[k] - rank[i]) == 1) || (!sameSide && rank[k] == rank[i]))
                    _neighbors[i] |= 1 << k;
            }
    }

    private static int Side(Vector2 v) => v.x >= 0f ? 1 : -1;

    private void OnEnable()
    {
        _planted = false;
        _driveSnap = true; // 첫 고정 틱에 그 자리 값으로(반납 뒤 다시 나온 판이 꺼질 때의 하한에서 천천히 오르지 않게)
        // 첫 고정 틱 전에 이동이 먼저 돌아도 지금 다리 상태의 값으로(꺼질 때 남긴 하한이 아니라).
        if (_move != null && _stepT != null && _legs != null) _move.GaitScale = _drive = DriveTarget(_boss != null && _boss.IsCollapsed, true);
    }

    // 풀 반납·끄기 — 놓인 자세로. 다음 켜짐에 발을 다시 박는다.
    private void OnDisable()
    {
        if (_legs == null || _hipRest == null) return;
        // 꺼진 동안 추진 — 잃은 다리는 그대로 친다(남은 다리가 다 디딘 셈). 1로 돌리면 다리 잃은 거미가 리그를 끄는 동안 제 속도로 달린다.
        float floor = DriveTarget(false, true);
        foreach (var r in _hidden) if (r != null) r.enabled = true;
        _hidden.Clear();
        for (int i = 0; i < _legs.Length && i < _hipRest.Length; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null) continue;
            leg.hip.localRotation = _hipRest[i];
            leg.lower.localRotation = _lowerRest[i];
            leg.lower.localScale = _lowerScale[i];
            if (leg.foot != null) leg.foot.localRotation = _footRestLocal[i];
            _detached[i] = false;
            _stepT[i] = -1f;
            _lift[i] = 0f;
        }
        RebuildGait();
        _sag = _sagVelocity = Vector2.zero;
        ApplySag();
        _drive = floor;
        if (_move != null) _move.GaitScale = floor;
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

        Vector2 center = _frame.position;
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
        int maxLifted = Mathf.Min(_maxLifted, Mathf.Max(1, _alive / 2));

        for (int i = 0; i < _legs.Length; i++)
        {
            Leg leg = _legs[i];
            if (leg.hip == null || leg.lower == null || leg.foot == null) continue;

            // 부위 비트로만 부서진 경우(이벤트 전 켜짐 등)도 같은 다리를 뗀다.
            if (!_detached[i] && leg.part != null && leg.part.IsBroken) Detach(i, false);
            if (_detached[i]) continue;

            // 걷던 중 주저앉음 — 걸음을 그 자리에서 끊는다(아래 미끄러짐이 이어받음).
            if (_stepT[i] >= 0f && collapsed) EndStep(i, rigZ);
            float hobble = 1f + _hobble * _lostSide[i];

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
                float hipDist = (HipPoint(i) - _feet[i]).magnitude;
                float span = reach - inner;
                bool strained = hipDist > inner + span * _reachLimit || hipDist < inner + span * (1f - _reachLimit);
                bool nearLimit = hipDist > inner + span * _reachSoft || hipDist < inner + span * (1f - _reachSoft);
                bool turned = Mathf.Abs(Mathf.DeltaAngle(_plantRot[i], rigZ)) > _turnAngle;
                bool wants = strained || nearLimit || turned || off > threshold * (1f + 0.5f * (hobble - 1f)) || (settle && off > _settleDistance);
                if (wants && LiftedCount() < maxLifted && (strained || !NeighborLifted(i)) && !LastFootOnSide(i))
                {
                    _stepFrom[i] = _feet[i];
                    _footFrom[i] = _footAngle[i];
                    _stepLen[i] = duration * hobble;
                    _stepT[i] = 0f;
#if UNITY_EDITOR
                    if (strained) DebugStrained++;
#endif
                }
            }

            _lift[i] = _stepT[i] >= 0f ? Mathf.Sin(_stepT[i] * Mathf.PI) * _liftScale : Mathf.Lerp(_lift[i], 0f, k);
        }

        UpdateSag(dt);
        for (int i = 0; i < _legs.Length; i++)
            if (!_detached[i] && _legs[i].hip != null && _legs[i].lower != null && _legs[i].foot != null) Pose(i);
#if UNITY_EDITOR
        Track();
#endif
    }

    // 한쪽에 남은 디딘 발이 이것뿐인가(그쪽 다리가 둘 이상 남았을 때만 막는다 — 하나뿐이면 들어야 걷는다).
    private bool LastFootOnSide(int i)
    {
        int side = Side(_hipLocal[i]), alive = 0, planted = 0;
        for (int k = 0; k < _legs.Length; k++)
        {
            if (Lost(k) || Side(_hipLocal[k]) != side) continue;
            alive++;
            if (k != i && _stepT[k] < 0f) planted++;
        }
        return alive > 1 && planted == 0;
    }

    // 추진은 고정 틱에서 — 이동(EnemyMoveController.FixedUpdate)이 쓰는 값이라 프레임레이트와 무관하게 같은 비율로 따라간다.
    // 디딤 상태(_stepT)는 그림 쪽(LateUpdate)이 움직이고, 여기는 그 표본만 센다.
    private void FixedUpdate()
    {
        if (_stepT == null || _legs.Length == 0) return;
        if (_health != null && _health.IsDead) return;
        TickDrive(Time.fixedDeltaTime);
    }

    /// <summary>추진 한 고정 틱(확인용으로도 직접 부른다).</summary>
    public void TickDrive(float dt)
    {
        float target = DriveTarget(_boss != null && _boss.IsCollapsed, false);
        if (_driveSnap) { _drive = target; _driveSnap = false; }
        else
        {
            // 떨어질 땐 빠르게, 오를 땐 천천히(휘청이며 밀고 나감).
            float rate = target < _drive ? 14f : 4f;
            _drive = Mathf.Lerp(_drive, target, 1f - Mathf.Exp(-rate * dt));
        }
        if (_move != null) _move.GaitScale = _drive;
    }

    // 추진 목표 — 디딘 다리 수와 쪽마다의 디딤에서. 부서졌는데 아직 안 뗀 다리(켜지기 전 등)도 잃은 것으로 센다(Lost — 걸음·처짐·이웃도 같은 규칙).
    // allPlanted = 남은 다리가 다 디딘 셈(리그가 꺼진 동안의 하한).
    private float DriveTarget(bool collapsed, bool allPlanted)
    {
        if (collapsed) return 1f;
        int alive = 0, planted = 0;
        int aliveR = 0, aliveL = 0, plantedR = 0, plantedL = 0, liftedWeakR = 0, liftedWeakL = 0;
        for (int i = 0; i < _legs.Length; i++)
        {
            if (Lost(i)) continue;
            alive++;
            bool right = Side(_hipLocal[i]) > 0;
            bool down = allPlanted || _stepT[i] < 0f;
            if (down) planted++;
            if (right) { aliveR++; if (down) plantedR++; else liftedWeakR = Mathf.Max(liftedWeakR, _lostSide[i]); }
            else { aliveL++; if (down) plantedL++; else liftedWeakL = Mathf.Max(liftedWeakL, _lostSide[i]); }
        }
        if (alive == _legs.Length) return 1f;
        float target = Mathf.Min(1f, 0.2f + _drivePerPlanted * planted);
        target = Mathf.Min(target, SideDrive(aliveR, plantedR, liftedWeakR));
        return Mathf.Min(target, SideDrive(aliveL, plantedL, liftedWeakL));
    }

    private bool Lost(int i) => _detached[i] || _legs[i].hip == null || (_legs[i].part != null && _legs[i].part.IsBroken);

    private float SideDrive(int alive, int planted, int liftedWeak)
    {
        if (alive == 0) return _crawlDrive;
        if (planted == 0) return _noFootDrive;
        return 1f - _weakLiftPenalty * liftedWeak;
    }

    // 처짐 — 잃은 다리 쪽 + 약한 쪽 들린 다리 쪽으로 늘어지는 용수철.
    private void UpdateSag(float dt)
    {
        Vector2 target = Vector2.zero;
        for (int i = 0; i < _legs.Length; i++)
        {
            if (_legs[i].hip == null) continue;
            Vector2 dir = _hipLocal[i].sqrMagnitude > 1e-6f ? _hipLocal[i].normalized : Vector2.zero;
            if (Lost(i)) target += dir * _sagPerLostLeg;
            else if (_lostSide[i] > 0 && _liftScale > 0f) target += dir * (_sagLifted * _sagPerLostLeg * _lostSide[i] * (_lift[i] / _liftScale));
        }
        target = Vector2.ClampMagnitude(target, _sagMax);
        float h = Mathf.Min(dt, 0.05f);
        _sagVelocity += (_sagStiffness * (target - _sag) - _sagDamping * _sagVelocity) * h;
        _sag += _sagVelocity * h;
        _sag = Vector2.ClampMagnitude(_sag, _sagMax * 1.3f);
        ApplySag();
    }

    // 쓰는 대상이 뜨기(UnitHoverFeedback._liftTargets = Base·Head)와 겹치지 않는다 — LegRoot와 그 자식 그림(Base/Visual·Head/Visual).
    // 자식은 부모(뜨기가 막 옮긴 Base·Head) 기준 쉼 자리 + 처짐이라 뜨기 위에 더해진다. 대상을 Base·Head로 바꾸면 서로 덮어쓴다.
    private void ApplySag()
    {
        if (_frame == transform) return;
        transform.localPosition = _rigRest + (Vector3)_sag;
        if (_sagBodies == null) return;
        Vector3 world = _frame.TransformVector(_sag);
        for (int j = 0; j < _sagBodies.Length; j++)
        {
            Transform t = _sagBodies[j];
            if (t == null || t.parent == null) continue;
            t.position = t.parent.TransformPoint(_sagRest[j]) + world;
        }
    }

    /// <summary>처짐 없는 엉덩이 자리(월드) — 걸음 판단용.</summary>
    private Vector2 HipPoint(int i) => _frame.TransformPoint(_hipFrame[i]);

    private void EndStep(int i, float rigZ)
    {
        _stepT[i] = -1f;
        _plantRot[i] = rigZ;
    }

    private Vector2 RestPoint(int i, float ratio)
    {
        Vector2 hip = HipPoint(i);
        Vector2 rest = _frame.TransformPoint(_restLocal[i]);
        return hip + (rest - hip) * ratio;
    }

    // 발 그림 각 = 몸 방향 + 놓인 각 + (지금 다리 방향 - 놓인 다리 방향)을 ±_footSwing로 자름.
    private float FootAngleAt(int i, Vector2 foot, float rigZ)
    {
        Vector2 hip = HipPoint(i);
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
            if (_legs[i].hip == null || _detached[i]) continue;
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

    /// <summary>지금 추진(확인용).</summary>
    public float Drive => _drive;

    /// <summary>지금 처짐(틀 로컬, 확인용).</summary>
    public Vector2 Sag => _sag;

    /// <summary>떨어져 나간 다리인가(확인용).</summary>
    public bool IsDetached(int i) => _detached != null && i >= 0 && i < _detached.Length && _detached[i];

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
            if (_legs[i].foot == null || _detached[i]) continue;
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
