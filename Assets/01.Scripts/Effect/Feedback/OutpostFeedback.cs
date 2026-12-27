using UnityEngine;

/// <summary>
/// 전초기지 파괴 폭발. <b>본체 프리팹(OutpostBody)에 붙인다</b> — 본체는 <see cref="OutpostSite"/> 아래에 생기므로 부모를 듣는다(<see cref="OutpostSite.OnDestroyedEvent"/>).
/// 부서진 본체는 잔해로 남는다 — 한 번 터뜨리고 듣기를 끊는다(다시 서면 새 본체가 듣는다).
/// </summary>
public class OutpostFeedback : MonoBehaviour
{
    [SerializeField] private PoolType _destroyEffect = PoolType.FX_Explosion_Small;

    private OutpostSite _site;

    private void Start()
    {
        _site = GetComponentInParent<OutpostSite>();
        if (_site != null) _site.OnDestroyedEvent += HandleDestroyed;
    }

    private void OnDestroy() => Unsubscribe();

    private void HandleDestroyed(Vector2 at)
    {
        EffectPlayer.Play(_destroyEffect, at, 0f);
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (_site != null) _site.OnDestroyedEvent -= HandleDestroyed;
        _site = null;
    }
}
