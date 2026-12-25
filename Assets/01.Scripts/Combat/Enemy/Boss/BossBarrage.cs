using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보스 포격 — 대상 둘레에 착탄 원을 먼저 그리고(<see cref="_telegraph"/>초) 그 자리에 폭발.
/// <see cref="BossController"/>가 페이즈와 함께 <see cref="Tick"/>을 부른다(주저앉음·죽음엔 안 부름). 무기(<see cref="UnitWeapon"/>)가 아니다 — 탄이 날지 않고 원이 판정.
///
/// - 한 번에 떨어지는 수 = <see cref="_shellsByPhase"/>[페이즈] × 성한 포신 비율(<see cref="_mounts"/>, 올림). 포신이 다 부서지면 안 쏨
/// - 첫 발은 대상 자리 그대로, 나머지는 <see cref="_spread"/> 안 — 자리는 <see cref="GameRandom.World"/>(판정이라)
/// - 폭발 캐스터·원 그림은 보스 밖 루트 오브젝트로 만든다 — 보스 몸 아래에 두면 AI가 근접 캐스터로 집고(<see cref="EnemyAIController"/>), 몸이 돌면 원도 돈다
/// - 이미 그린 원은 주저앉아도 떨어진다(날아가는 중). 죽으면 남은 원은 지운다
/// - <see cref="_alternateMounts"/> — 포신 하나씩 번갈아(선회자). 부서진 쪽 차례는 쉰다. <see cref="_missileSprite"/>가 있으면 원이 차는 동안 탄이 포신에서 곡선으로 난다(연출)
/// </summary>
public class BossBarrage : MonoBehaviour, IAgentComponent
{
    [Tooltip("착탄 폭발 프리팹(CircleCaster + DamageCastEffector). 보스 밖에 하나 만들어 옮겨 가며 쓴다.")]
    [SerializeField] private CircleCaster _blastPrefab;

    [Tooltip("원 그림(채운 원). 바깥 = 범위, 안쪽 = 차오름.")]
    [SerializeField] private Sprite _markerSprite;
    [SerializeField] private Color _outerColor = new(1f, 0.25f, 0.15f, 0.18f);
    [SerializeField] private Color _innerColor = new(1f, 0.35f, 0.15f, 0.45f);
    [SerializeField] private string _sortingLayer = "Object";
    [SerializeField] private int _sortingOrder = -2;

    [Header("포격")]
    [Tooltip("대상이 이 안이면 쏜다(유닛). 시야 안 봄 — 곡사.")]
    [SerializeField, Min(1f)] private float _range = 26f;

    [Tooltip("한 번 쏘고 다음까지(초). 마지막 페이즈엔 보스 쉼 배율이 곱해진다.")]
    [SerializeField, Min(0.5f)] private float _interval = 5f;

    [Tooltip("원이 그려지고 터질 때까지(초) — 피할 틈.")]
    [SerializeField, Min(0.2f)] private float _telegraph = 1.5f;

    [Tooltip("같은 한 번 안에서 발 사이(초). 한꺼번에 터지지 않게.")]
    [SerializeField, Min(0f)] private float _stagger = 0.12f;

    [Tooltip("페이즈별 한 번에 떨어지는 수. 모자라면 마지막 값.")]
    [SerializeField] private int[] _shellsByPhase = { 3, 5, 7 };

    [Tooltip("첫 발 말고 나머지가 대상 둘레 이 반경 안에(유닛).")]
    [SerializeField, Min(0f)] private float _spread = 4.5f;

    [SerializeField, Min(0.3f)] private float _blastRadius = 1.8f;
    [SerializeField, Min(0f)] private float _damage = 70f;
    [SerializeField] private DamageProfile _profile = DamageProfile.Explosive;

    [Tooltip("포신 — 성한 비율만큼 쏜다. 비우면 늘 다.")]
    [SerializeField] private BossPart[] _mounts;

    [Tooltip("쏠 때 섬광·탄 그림이 나는 자리(포신 끝). 비우면 몸. _muzzles[i]는 _mounts[i]의 포신 끝 — 같은 번호끼리 짝, 길이를 맞춘다.")]
    [SerializeField] private Transform[] _muzzles;

    [Tooltip("켜면 한 번에 포신 하나씩 번갈아 쏜다(선회자 좌우 포대). 발 수 = 페이즈 값 그대로, 부서진 포신은 건너뜀. 끄면 성한 비율만큼 한꺼번에.")]
    [SerializeField] private bool _alternateMounts;

    [Tooltip("원이 차는 동안 포신에서 착탄 자리로 곡선을 그리며 나는 탄 그림. 비우면 원만.")]
    [SerializeField] private Sprite _missileSprite;
    [SerializeField] private Vector2 _missileSize = new(0.9f, 0.45f);
    [Tooltip("곡선 높이 = 거리 × 이 값(유닛).")]
    [SerializeField, Min(0f)] private float _missileArc = 0.25f;

    [SerializeField] private PoolType _launchEffect = PoolType.None;
    [SerializeField] private PoolType _impactEffect = PoolType.FX_Explosion_Small;

    /// <summary>원을 그렸다(자리, 반경, 터지기까지 초).</summary>
    public event Action<Vector2, float, float> OnShellMarkedEvent;

    /// <summary>터졌다(자리, 맞은 수).</summary>
    public event Action<Vector2, int> OnShellImpactEvent;

    private struct Shell
    {
        public Vector2 at;
        public Vector2 from;
        public int mount; // 탄 그림이 나는 포신(-1 = 몸). 시차 발은 원을 그릴 때의 포신 자리에서 난다
        public float marksAt;
        public float landsAt;
        public Marker marker;
    }

    private sealed class Marker
    {
        public GameObject root;
        public Transform inner;
        public Transform missile; // 루트 밖(원은 땅, 탄은 날아감). 그림이 없으면 null
    }

    private Agent _owner;
    private CircleCaster _blast;
    private readonly List<Shell> _shells = new();
    private readonly List<Marker> _freeMarkers = new();
    private readonly List<Marker> _allMarkers = new();
    private float _nextVolleyAt;
    private int _nextMount;

    /// <summary>쉼 배율(보스 마지막 페이즈). 1보다 작으면 자주.</summary>
    public float RestScale { get; set; } = 1f;

    public float Range => _range;
    public float BlastRadius => _blastRadius;
    public float Damage => _damage;
    public float Telegraph => _telegraph;

    /// <summary>그려져 있거나 그려질 차례인 발 수.</summary>
    public int PendingCount => _shells.Count;

    public int VolleyCount { get; private set; }

    public void Initialize(Agent owner) => _owner = owner;

    public void AfterInitialize()
    {
        if (_blastPrefab != null)
        {
            _blast = Instantiate(_blastPrefab);
            _blast.name = $"{_owner.name} Blast";
            _blast.Owner = _owner;
            // 하이브 편끼리는 안 맞는다. 기체·건물·중립 블록만.
            _blast.OverrideHitFactions(FactionType.Player | FactionType.Neutral);
        }

        _nextVolleyAt = Time.time + _interval * 0.5f;
    }

    public void Dispose()
    {
        Clear();
        for (int i = 0; i < _allMarkers.Count; i++)
        {
            if (_allMarkers[i].root != null) Destroy(_allMarkers[i].root);
            if (_allMarkers[i].missile != null) Destroy(_allMarkers[i].missile.gameObject);
        }
        _allMarkers.Clear();
        _freeMarkers.Clear();
        if (_blast != null) Destroy(_blast.gameObject);
    }

    private void OnDestroy() => Dispose();

    /// <summary>남은 원을 지운다(죽음).</summary>
    public void Clear()
    {
        for (int i = 0; i < _shells.Count; i++) Release(_shells[i].marker);
        _shells.Clear();
    }

    /// <summary>
    /// 보스가 매 프레임 부른다. <paramref name="canFire"/> = 대상 있음·안 주저앉음. 거짓이어도 이미 그린 원은 떨어진다.
    /// </summary>
    public void Tick(TargetBase target, int phase, bool canFire)
    {
        float now = Time.time;
        UpdateShells(now);

        if (!canFire || target == null || !target.IsTargetable || now < _nextVolleyAt) return;

        Vector2 aim = target.AimPosition;
        if (Vector2.Distance(transform.position, aim) > _range) return;

        int count = ShellsFor(phase);
        if (count <= 0) return;

        int mount = -1;
        if (_alternateMounts && _mounts != null && _mounts.Length > 0)
        {
            mount = _nextMount % _mounts.Length;
            _nextMount++;
        }

        _nextVolleyAt = now + _interval * RestScale;
        if (mount >= 0 && (_mounts[mount] == null || _mounts[mount].IsBroken)) return; // 부서진 쪽 차례 — 쉼

        Fire(aim, count, now, mount);
    }

    /// <summary>다음 번갈아 쏘기 차례의 포신(0부터). 번갈아 쏘지 않으면 -1.</summary>
    public int NextMount => _alternateMounts && _mounts != null && _mounts.Length > 0 ? _nextMount % _mounts.Length : -1;

    /// <summary>이 페이즈에 성한 포신으로 한 번에 몇 발인가.</summary>
    public int ShellsFor(int phase)
    {
        if (_shellsByPhase == null || _shellsByPhase.Length == 0) return 0;
        int baseCount = _shellsByPhase[Mathf.Clamp(phase, 0, _shellsByPhase.Length - 1)];

        if (_mounts == null || _mounts.Length == 0) return baseCount;

        int intact = 0;
        for (int i = 0; i < _mounts.Length; i++) if (_mounts[i] != null && !_mounts[i].IsBroken) intact++;
        if (intact == 0) return 0;

        // 번갈아 쏘면 한 번에 포신 하나라 발 수는 그대로. 부서진 쪽 차례는 쉰다(Tick) — 하나 부서지면 절반.
        if (_alternateMounts) return baseCount;

        // 정수 올림 — 포신 하나만 남아도 한 발은 간다.
        return (baseCount * intact + _mounts.Length - 1) / _mounts.Length;
    }

    private void Fire(Vector2 aim, int count, float now, int mount)
    {
        VolleyCount++;

        for (int i = 0; i < count; i++)
        {
            Vector2 at = aim;
            // 자리는 판정이라 월드 시드. 굴림 횟수는 발마다 둘로 고정.
            float a = GameRandom.World.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Sqrt(GameRandom.World.Value) * _spread;
            if (i > 0) at += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;

            float marksAt = now + i * _stagger;
            _shells.Add(new Shell { at = at, mount = mount, marksAt = marksAt, landsAt = marksAt + _telegraph });
        }

        if (_launchEffect != PoolType.None)
            for (int i = 0; i < (_muzzles?.Length ?? 0); i++)
                if ((mount < 0 || i == mount) && _muzzles[i] != null && _muzzles[i].gameObject.activeInHierarchy)
                    EffectPlayer.Play(_launchEffect, _muzzles[i].position, _muzzles[i].up);
    }

    // 포신 번호 → 포신 끝. _mounts[i] ↔ _muzzles[i](같은 번호). 끝이 없으면 몸.
    private Vector2 MuzzleOf(int mount)
    {
        if (mount >= 0 && _muzzles != null && mount < _muzzles.Length && _muzzles[mount] != null) return _muzzles[mount].position;
        return transform.position;
    }

    private void UpdateShells(float now)
    {
        for (int i = _shells.Count - 1; i >= 0; i--)
        {
            Shell s = _shells[i];
            if (now < s.marksAt) continue;

            if (s.marker == null)
            {
                s.marker = Take(s.at);
                s.from = MuzzleOf(s.mount); // 시차 발 — 지금 포신 자리(선회자는 도는 중)
                _shells[i] = s;
                OnShellMarkedEvent?.Invoke(s.at, _blastRadius, s.landsAt - now);
            }

            if (now >= s.landsAt)
            {
                Impact(s.at);
                Release(s.marker);
                _shells.RemoveAt(i);
                continue;
            }

            float t = Mathf.Clamp01(1f - (s.landsAt - now) / _telegraph);
            float d = _blastRadius * 2f * t / SpriteSize;
            s.marker.inner.localScale = new Vector3(d, d, 1f);
            if (s.marker.missile != null) PlaceMissile(s.marker.missile, s.from, s.at, t);
        }
    }

    // 포신 → 착탄 자리 곡선(화면 위쪽으로 부푼 포물선). 연출이라 판정과 상관없다.
    private void PlaceMissile(Transform missile, Vector2 from, Vector2 to, float t)
    {
        float lift = Vector2.Distance(from, to) * _missileArc;
        Vector2 p = Vector2.Lerp(from, to, t) + Vector2.up * (4f * lift * t * (1f - t));
        Vector2 v = (to - from) + Vector2.up * (4f * lift * (1f - 2f * t));
        missile.position = p;
        if (v.sqrMagnitude > 0.0001f) missile.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
    }

    private void Impact(Vector2 at)
    {
        int hits = 0;
        if (_blast != null)
        {
            _blast.transform.position = at;
            _blast.Radius = _blastRadius;
            _blast.Power = new CastPower(_damage, 0f, _profile);
            _blast.Cast();
            hits = _blast.LastHitCount;
        }

        EffectPlayer.Play(_impactEffect, at, Vector2.up);
        OnShellImpactEvent?.Invoke(at, hits);
    }

    private Marker Take(Vector2 at)
    {
        Marker m;
        if (_freeMarkers.Count > 0)
        {
            m = _freeMarkers[_freeMarkers.Count - 1];
            _freeMarkers.RemoveAt(_freeMarkers.Count - 1);
        }
        else
        {
            m = new Marker { root = new GameObject("BarrageMarker") };
            float d = _blastRadius * 2f / SpriteSize;
            AddCircle(m.root.transform, _outerColor, _sortingOrder).localScale = new Vector3(d, d, 1f);
            m.inner = AddCircle(m.root.transform, _innerColor, _sortingOrder + 1);
            if (_missileSprite != null)
            {
                var go = new GameObject("BarrageMissile");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _missileSprite;
                sr.sortingLayerName = "Unit";
                sr.sortingOrder = 20;
                Vector2 size = _missileSprite.bounds.size;
                go.transform.localScale = new Vector3(_missileSize.x / Mathf.Max(0.01f, size.x), _missileSize.y / Mathf.Max(0.01f, size.y), 1f);
                m.missile = go.transform;
            }
            _allMarkers.Add(m);
        }

        m.root.transform.position = at;
        m.inner.localScale = Vector3.zero;
        m.root.SetActive(true);
        if (m.missile != null) m.missile.gameObject.SetActive(true);
        return m;
    }

    // 스프라이트 PPU와 상관없이 지름이 맞게.
    private float SpriteSize => _markerSprite != null && _markerSprite.bounds.size.x > 0f ? _markerSprite.bounds.size.x : 1f;

    private Transform AddCircle(Transform parent, Color color, int order)
    {
        var go = new GameObject("Circle");
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = _markerSprite;
        sr.color = color;
        sr.sortingLayerName = _sortingLayer;
        sr.sortingOrder = order;
        return go.transform;
    }

    private void Release(Marker m)
    {
        if (m == null || m.root == null) return;
        m.root.SetActive(false);
        if (m.missile != null) m.missile.gameObject.SetActive(false);
        _freeMarkers.Add(m);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // 번갈아 쏘기는 _mounts[i] ↔ _muzzles[i] 짝으로 탄이 난다.
        if (_alternateMounts && _mounts != null && _muzzles != null && _muzzles.Length > 0 && _mounts.Length != _muzzles.Length)
            Debug.LogWarning($"[BossBarrage] {name}: _mounts({_mounts.Length})와 _muzzles({_muzzles.Length}) 길이가 다르다 — 같은 번호끼리 짝.", this);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, _range);
    }
#endif
}
