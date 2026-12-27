using UnityEngine;

/// <summary>
/// 보스 연출 — 부위 부서짐 폭발, 부서진 부위 연기, 포격 섬광·착탄 폭발. <b>보스 유닛 루트에 붙인다</b> — 보스·포격은 유닛 아래 어디서든 찾는다.
/// 보스는 이 컴포넌트를 모른다 — 여기가 <see cref="BossController.OnPartBrokenEvent"/>·<see cref="BossBarrage.OnLaunchedEvent"/>·<see cref="BossBarrage.OnShellImpactEvent"/>를 듣는다.
/// 포격이 없는 보스(거미)는 포격 칸을 안 쓴다. 화면 흔들림·멈칫은 <see cref="PartBreakFeedback.RaiseBroken"/> 쪽.
/// </summary>
public class BossFeedback : MonoBehaviour
{
    [Header("부위")]
    [Tooltip("부위가 부서질 때. 보스 중심에서 바깥으로 뿜는다.")]
    [SerializeField] private PoolType _partBreakEffect = PoolType.FX_Explosion_Small;
    [Tooltip("부서진 동안 이 간격으로 연기. None이면 안 함(그림 = ART FX_Smoke).")]
    [SerializeField] private PoolType _smokeEffect = PoolType.None;
    [SerializeField, Min(0.1f)] private float _smokeInterval = 0.6f;

    [Header("포격")]
    [SerializeField] private PoolType _launchEffect = PoolType.None;
    [SerializeField] private PoolType _impactEffect = PoolType.FX_Explosion_Small;

    private BossController _boss;
    private BossBarrage _barrage;
    private float[] _nextSmokeAt;

    private void Awake()
    {
        // 둘 다 IAgentComponent라 유닛 아래 어디에 있어도 된다 — 유닛 루트에서 찾는다(등록 순서와 무관하게).
        Agent owner = GetComponentInParent<Agent>();
        Transform root = owner != null ? owner.transform : transform;
        _boss = root.GetComponentInChildren<BossController>(true);
        _barrage = root.GetComponentInChildren<BossBarrage>(true);
        if (_boss == null) Debug.LogWarning($"[BossFeedback] {name}: 유닛 아래에 BossController가 없다 — 부위 연출이 안 난다.", this);
    }

    private void OnEnable()
    {
        if (_boss != null) _boss.OnPartBrokenEvent += HandlePartBroken;
        if (_barrage != null)
        {
            _barrage.OnLaunchedEvent += HandleLaunched;
            _barrage.OnShellImpactEvent += HandleImpact;
        }
    }

    private void OnDisable()
    {
        if (_boss != null) _boss.OnPartBrokenEvent -= HandlePartBroken;
        if (_barrage != null)
        {
            _barrage.OnLaunchedEvent -= HandleLaunched;
            _barrage.OnShellImpactEvent -= HandleImpact;
        }
    }

    private void HandlePartBroken(BossPart part, Vector2 at)
        => EffectPlayer.Play(_partBreakEffect, at, (at - (Vector2)transform.position).normalized);

    private void HandleLaunched(Vector2 at, Vector2 direction) => EffectPlayer.Play(_launchEffect, at, direction);

    private void HandleImpact(Vector2 at, int hits) => EffectPlayer.Play(_impactEffect, at, Vector2.up);

    private void Update()
    {
        if (_smokeEffect == PoolType.None || _boss == null || _boss.Parts == null) return;

        int count = _boss.Parts.Count;
        if (_nextSmokeAt == null || _nextSmokeAt.Length != count) _nextSmokeAt = new float[count];

        for (int i = 0; i < count; i++)
        {
            BossPart part = _boss.Parts[i];
            if (part == null || !part.IsBroken || Time.time < _nextSmokeAt[i]) continue;

            _nextSmokeAt[i] = Time.time + _smokeInterval;
            EffectPlayer.Play(_smokeEffect, part.transform.position, Vector2.up);
        }
    }
}
