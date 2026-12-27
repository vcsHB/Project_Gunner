using UnityEngine;

/// <summary>
/// 건물·전초기지 몸이 맞은 불꽃. 몸은 코드로 만들어지므로(<see cref="StructureBody.Build"/>) 거기서 붙는다 — 그래서 값은 기본값.
/// 맞은 지점이 없는 피해는 안 낸다. 튕김이면 반사 방향, 아니면 공격이 온 쪽으로.
/// </summary>
public class StructureHitFeedback : MonoBehaviour
{
    [SerializeField] private PoolType _hitEffect = PoolType.FX_DefaultHit;

    private Health _health;

    private void Awake() => _health = GetComponent<Health>();

    private void OnEnable()
    {
        if (_health != null) _health.OnDamagedEvent += HandleDamaged;
    }

    private void OnDisable()
    {
        if (_health != null) _health.OnDamagedEvent -= HandleDamaged;
    }

    private void HandleDamaged(DamageData data)
    {
        if (!data.hasHitPoint) return;

        Vector2 incoming = data.direction.sqrMagnitude > Mathf.Epsilon ? data.direction.normalized : Vector2.down;
        Vector2 outward = data.ricocheted && data.surfaceNormal.sqrMagnitude > Mathf.Epsilon ? Vector2.Reflect(incoming, data.surfaceNormal.normalized) : -incoming;
        EffectPlayer.Play(_hitEffect, data.hitPoint, outward);
    }
}
