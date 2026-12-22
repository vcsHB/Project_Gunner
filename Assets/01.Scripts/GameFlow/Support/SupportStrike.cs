using UnityEngine;

/// <summary>
/// 지원 포격 한 번. 지점에 범위 표시 → 지연 뒤 포탄 <see cref="SupportDataSO.Shells"/>발이 범위 안에 떨어진다.
/// 판정은 자식 폭발 캐스터(<see cref="CircleCaster"/>, 적·중립만 — 기체는 안 맞는다). 떨어지는 자리는 <see cref="GameRandom.World"/>.
/// </summary>
public class SupportStrike : MonoBehaviour
{
    [SerializeField] private CircleCaster _explosion;
    [SerializeField] private SpriteRenderer _marker;
    [SerializeField] private PoolType _effect = PoolType.FX_Explosion_Small;
    [SerializeField] private SoundDataSO _sound;

    private SupportDataSO _data;
    private float _nextIn;
    private int _fired;

    public void Run(SupportDataSO data)
    {
        _data = data;
        _nextIn = data.Delay;
        _fired = 0;

        if (_marker != null)
        {
            float d = (data.Spread + data.ShellRadius) * 2f;
            _marker.transform.localScale = new Vector3(d, d, 1f);
        }

        if (_explosion != null)
        {
            _explosion.OverrideHitFactions(FactionType.Enemy | FactionType.Neutral);
            _explosion.Owner = null;
        }
    }

    private void Update()
    {
        if (_data == null) return;

        _nextIn -= Time.deltaTime;
        if (_nextIn > 0f) return;

        Fire();
        _fired++;
        _nextIn = _data.ShellInterval;

        if (_fired >= _data.Shells) Destroy(gameObject);
    }

    private void Fire()
    {
        Vector2 offset = new Vector2(GameRandom.World.Range(-1f, 1f), GameRandom.World.Range(-1f, 1f));
        if (offset.sqrMagnitude > 1f) offset.Normalize();
        Vector2 at = (Vector2)transform.position + offset * _data.Spread;

        if (_explosion != null)
        {
            _explosion.transform.position = at;
            _explosion.Radius = _data.ShellRadius;
            _explosion.Power = new CastPower(_data.ShellDamage, 0f, DamageProfile.Explosive);
            _explosion.Cast();
        }

        EffectPlayer.Play(_effect, at, Vector2.up);
        if (_sound != null) SoundManager.Play(_sound, at);
    }
}
