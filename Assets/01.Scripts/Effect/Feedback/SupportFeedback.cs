using UnityEngine;

/// <summary>
/// 지원 연출 — 포격 포탄 폭발·소리(<see cref="SupportStrike.OnShellImpactEvent"/>), 보급 상자 착지 먼지(<see cref="SupplyCrate.OnLandedEvent"/>).
/// <b>지원 프리팹 루트에 붙인다</b> — 같은 오브젝트의 둘 중 있는 쪽을 듣는다.
/// </summary>
public class SupportFeedback : MonoBehaviour
{
    [SerializeField] private PoolType _effect = PoolType.None;
    [SerializeField] private SoundDataSO _sound;

    private SupportStrike _strike;
    private SupplyCrate _crate;

    private void Awake()
    {
        _strike = GetComponent<SupportStrike>();
        _crate = GetComponent<SupplyCrate>();
    }

    private void OnEnable()
    {
        if (_strike != null) _strike.OnShellImpactEvent += Play;
        if (_crate != null) _crate.OnLandedEvent += Play;
    }

    private void OnDisable()
    {
        if (_strike != null) _strike.OnShellImpactEvent -= Play;
        if (_crate != null) _crate.OnLandedEvent -= Play;
    }

    private void Play(Vector2 at)
    {
        EffectPlayer.Play(_effect, at, Vector2.up);
        if (_sound != null) SoundManager.Play(_sound, at);
    }
}
