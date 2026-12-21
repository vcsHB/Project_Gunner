using UnityEngine;

/// <summary>탄이 벽에 막힌 자리의 연출. <see cref="Projectile.OnWallHitEvent"/>를 듣는다 — 판정은 탄이.</summary>
[RequireComponent(typeof(Projectile))]
public class ProjectileWallHitFeedback : MonoBehaviour
{
    [SerializeField] private PoolType _effect = PoolType.None;
    [SerializeField] private SoundDataSO _sound;

    private Projectile _projectile;

    private void Awake() => _projectile = GetComponent<Projectile>();

    private void OnEnable() => _projectile.OnWallHitEvent += HandleWallHit;
    private void OnDisable() => _projectile.OnWallHitEvent -= HandleWallHit;

    private void HandleWallHit(Vector2 point, Vector2 normal)
    {
        EffectPlayer.Play(_effect, point, normal);
        SoundManager.Play(_sound, point);
    }
}
