using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 채굴 파티클 — 종류별 <b>공유</b> <see cref="ParticleSystem"/> 하나에 <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams, int)"/>로 쏜다.
/// 건물마다 파티클 컴포넌트를 두지 않는다(채굴기 수와 무관하게 그리기 한 번씩).
///
/// | 종류 | 언제 | 어디서 |
/// |---|---|---|
/// | 먼지 <see cref="_dust"/> | 일하는 채굴기(<see cref="AutoMiner.BeamTarget"/>)마다 <see cref="_dustInterval"/>에 한 번 | 캐는 블록 가장자리 → 채굴기 쪽 |
/// | 조각 <see cref="_chunk"/> | 블록이 줄 때(<see cref="BaseState.OnNodeChangedEvent"/> — 협동 손님도 같은 이벤트) | 블록 가운데, 사방 |
///
/// 화면(+<see cref="_viewMargin"/>) 밖은 안 쏜다. 모든 종류 합쳐 1초에 <see cref="_maxEmitsPerSecond"/>번까지(Emit 호출 수) — 넘으면 버린다.
/// 하나뿐(플레이어별 아님). 첫 채굴기가 켜지거나 블록이 처음 줄 때 <c>Resources/World/MiningParticles</c>에서 만들고 씬을 넘어 산다.
/// 연출 난수라 <see cref="Random"/>을 쓴다(RULES 연출 예외).
/// </summary>
public class MiningParticles : MonoBehaviour
{
    private const string ResourcePath = "World/MiningParticles";

#pragma warning disable CS0649
    [Tooltip("먼지 — 캐는 동안 계속. 월드 공간, 방출 모듈은 꺼 둔다(Emit으로만).")]
    [SerializeField] private ParticleSystem _dust;

    [Tooltip("조각 — 블록에서 하나를 캘 때마다 터진다.")]
    [SerializeField] private ParticleSystem _chunk;
#pragma warning restore CS0649

    [Tooltip("일하는 채굴기 하나가 먼지를 쏘는 간격(초).")]
    [SerializeField, Min(0.05f)] private float _dustInterval = 0.3f;

    [SerializeField, Min(1)] private int _dustCount = 2;
    [SerializeField] private Vector2 _dustSpeed = new(0.5f, 1.2f);

    [Tooltip("채굴기 쪽에서 벌어지는 각(도, 한쪽).")]
    [SerializeField, Range(0f, 180f)] private float _dustSpread = 40f;

    [Tooltip("먼지를 광석 색에서 흰색 쪽으로 얼마나(0~1). 어두운 광석이 바닥에 묻히지 않게.")]
    [SerializeField, Range(0f, 1f)] private float _dustLighten = 0.35f;

    [SerializeField, Min(1)] private int _chunkCount = 5;
    [SerializeField] private Vector2 _chunkSpeed = new(1.2f, 2.6f);

    [Tooltip("모든 종류 합쳐 1초에 Emit을 부르는 최대 횟수. 큰 기지·씬에 막 들어와 한꺼번에 거둘 때 막는다.")]
    [SerializeField, Min(1)] private int _maxEmitsPerSecond = 30;

    [Tooltip("화면 상자 바깥 여유(유닛). 이 밖의 건물은 안 쏜다.")]
    [SerializeField, Min(0f)] private float _viewMargin = 2f;

    private static MiningParticles s_instance;
    private static bool s_missing;

    private ParticleSystem.EmitParams _params;
    private float _windowStart;
    private int _emitsInWindow;
    private float _nextDust;
    private int _cursor;

    /// <summary>지금 1초 창에서 부른 Emit 수(확인용).</summary>
    public int EmitsInWindow => _emitsInWindow;

    /// <summary>쏜 것·화면 밖이라 안 쏜 것·상한에 걸려 버린 것(확인용, 누적).</summary>
    public int Emitted { get; private set; }
    public int SkippedOffscreen { get; private set; }
    public int SkippedCap { get; private set; }

    public int MaxEmitsPerSecond => _maxEmitsPerSecond;
    public int LiveParticles => (_dust != null ? _dust.particleCount : 0) + (_chunk != null ? _chunk.particleCount : 0);

    public static MiningParticles Instance => s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_instance = null;
        s_missing = false;
        s_lastRemaining.Clear();
    }

    // 씬 로드 전 — 씬의 채굴기 OnEnable보다 먼저 걸어야 한다. BaseState·AutoMiner 이벤트는 SubsystemRegistration에서 비워진 뒤다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        AutoMiner.OnEnabledEvent += HandleMinerEnabled;
        BaseState.OnNodeChangedEvent += HandleNodeChanged;

        // SceneManager 이벤트는 플레이마다 비워지지 않는다(도메인 리로드 꺼짐) — 빼고 건다.
        SceneManager.sceneUnloaded -= HandleSceneUnloaded;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private static void HandleMinerEnabled(AutoMiner miner) => Ensure();

    // 지난 씬 자리에 남은 파티클을 지운다.
    private static void HandleSceneUnloaded(Scene scene)
    {
        s_lastRemaining.Clear();
        if (s_instance != null) s_instance.ClearAll();
    }

    private static MiningParticles Ensure()
    {
        if (s_instance != null || s_missing) return s_instance;

        MiningParticles prefab = Resources.Load<MiningParticles>(ResourcePath);
        if (prefab == null)
        {
            s_missing = true;
            Debug.LogWarning($"[MiningParticles] Resources/{ResourcePath} 없음 — 채굴 파티클 끔.");
            return null;
        }

        s_instance = Instantiate(prefab);
        s_instance.name = prefab.name;
        DontDestroyOnLoad(s_instance.gameObject);
        return s_instance;
    }

    // 블록별 마지막으로 본 남은 양 — 줄었을 때만 조각을 쏜다(새 판 리셋은 늘고, 손님 첫 스냅숏은 처음 보는 값).
    // 처음 보는 블록: 호스트·혼자면 씬 블록의 남은 양(이 핸들러가 블록 갱신보다 먼저 걸린다 — Hook이 BeforeSceneLoad), 손님이면 기준만 적는다.
    private static readonly System.Collections.Generic.Dictionary<int, int> s_lastRemaining = new();

    private static void HandleNodeChanged(int nodeIndex, int remaining)
    {
        ResourceFieldGenerator field = ResourceFieldGenerator.Base;
        if (field == null || !field.TryGetNode(nodeIndex, out ResourceNode node) || node == null) return;

        if (!s_lastRemaining.TryGetValue(nodeIndex, out int prev))
            prev = NetWorldTransport.IsGuest ? remaining : node.Remaining;
        s_lastRemaining[nodeIndex] = remaining;
        if (remaining >= prev) return;

        MiningParticles fx = Ensure();
        if (fx != null) fx.EmitChunks(node.transform.position, node.Color, remaining <= 0 ? 2 : 1);
    }

    private void Awake()
    {
        _params = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        _nextDust = Time.time;
    }

    // 게임 시간 — 일시정지(timeScale 0)에는 파티클도 멈춰(Scaled 시뮬레이션) 쏘면 쌓이기만 한다. 채굴기는 BeamTarget을 쥔 채라 여기서 막는다.
    // 공사 멈춤(IsWorkPaused)은 채굴기를 세우지 않는다 — 안 본다.
    private void Update()
    {
        if (Time.timeScale <= 0f) return;
        float now = Time.time;
        if (now < _nextDust) return;
        _nextDust = now + _dustInterval;

        var miners = AutoMiner.Active;
        int count = miners.Count;
        if (count == 0 || _dust == null) return;
        if (!CameraViewBounds.TryGet(Camera.main, _viewMargin, out Rect view)) return;

        // 상한에 걸릴 때 늘 같은 채굴기만 쏘지 않게 시작을 돌린다.
        _cursor = (_cursor + 1) % count;
        for (int k = 0; k < count; k++)
        {
            AutoMiner miner = miners[(_cursor + k) % count];
            if (miner == null) continue;

            ResourceNode node = miner.BeamTarget;
            if (node == null) continue;

            Vector2 from = node.transform.position;
            Vector2 to = miner.WorkPosition;
            if (!view.Contains(from) && !view.Contains(to))
            {
                SkippedOffscreen++;
                continue;
            }

            if (!TakeEmit()) return;

            Vector2 dir = to - from;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.up;
            Vector2 at = from + dir * (node.transform.lossyScale.x * 0.5f);

            for (int i = 0; i < _dustCount; i++)
            {
                float angle = Random.Range(-_dustSpread, _dustSpread);
                Vector2 v = Rotate(dir, angle) * Random.Range(_dustSpeed.x, _dustSpeed.y);
                Emit(_dust, at, v, Tint(Color.Lerp(node.Color, Color.white, _dustLighten), 0.15f));
            }
        }
    }

    private void EmitChunks(Vector2 at, Color color, int scale)
    {
        if (_chunk == null || Time.timeScale <= 0f) return;
        if (!CameraViewBounds.TryGet(Camera.main, _viewMargin, out Rect view) || !view.Contains(at))
        {
            SkippedOffscreen++;
            return;
        }

        if (!TakeEmit()) return;

        int n = _chunkCount * scale;
        for (int i = 0; i < n; i++)
        {
            Vector2 v = Rotate(Vector2.right, Random.Range(0f, 360f)) * Random.Range(_chunkSpeed.x, _chunkSpeed.y);
            Emit(_chunk, at + v * 0.08f, v, Tint(color, 0.25f));
        }
    }

    // 1초 창 — 창 안에서 상한까지만.
    private bool TakeEmit()
    {
        float now = Time.time;
        if (now - _windowStart >= 1f)
        {
            _windowStart = now;
            _emitsInWindow = 0;
        }

        if (_emitsInWindow >= _maxEmitsPerSecond)
        {
            SkippedCap++;
            return false;
        }

        _emitsInWindow++;
        Emitted++;
        return true;
    }

    private void Emit(ParticleSystem system, Vector2 at, Vector2 velocity, Color color)
    {
        _params.position = new Vector3(at.x, at.y, 0f);
        _params.velocity = new Vector3(velocity.x, velocity.y, 0f);
        _params.startColor = color;
        system.Emit(_params, 1);
    }

    private void ClearAll()
    {
        if (_dust != null) _dust.Clear();
        if (_chunk != null) _chunk.Clear();
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r);
        float s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    // 광석 색을 조금씩 흔든다(밝기만) — 같은 색 덩어리로 보이지 않게.
    private static Color Tint(Color c, float jitter)
    {
        float k = 1f + Random.Range(-jitter, jitter);
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);
    }
}
