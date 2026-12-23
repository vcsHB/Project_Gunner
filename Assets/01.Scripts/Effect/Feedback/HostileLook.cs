using UnityEngine;

/// <summary>
/// 적이 한눈에 적으로 읽히게 — 그림자 밑에 빨간 테두리(그림자 그림을 키워 빨갛게 깐 복사본)와 적 실드 색.
/// 적 프리팹 루트에 붙인다(다듬기 1). 그림이 생기면 테두리는 끌 수 있게 둔다(<see cref="_rim"/>).
/// 실드 색은 <see cref="ShieldHitArea"/> 그림에 한 번 입힌다 — 깨짐 복제본(<see cref="ShieldFeedback"/>)은 깨질 때 그 색을 복사해 간다.
/// 파츠 실드(<see cref="PartShield"/>)는 색을 넘겨 둔다(다시 깔아도 유지). Start 뒤에 붙는 것은 <see cref="Enemy"/>가 <see cref="TintPartShield"/>를 부른다.
/// </summary>
public class HostileLook : MonoBehaviour
{
    [SerializeField] private bool _rim = true;
    [SerializeField] private Color _rimColor = new(1f, 0.2f, 0.15f, 0.55f);
    [Tooltip("그림자보다 이만큼 크게. 바깥으로 삐져나온 만큼이 테두리로 보인다.")]
    [SerializeField, Min(1f)] private float _rimScale = 1.25f;

    [SerializeField] private Color _shieldColor = new(1f, 0.42f, 0.3f, 1f);

    private void Start()
    {
        if (_rim) BuildRim();
        TintShield();
        foreach (PartShield part in GetComponentsInChildren<PartShield>(true)) TintPartShield(part);
    }

    public void TintPartShield(PartShield shield)
    {
        if (shield != null) shield.SetTint(_shieldColor);
    }

    private void BuildRim()
    {
        Shadow shadow = GetComponentInChildren<Shadow>(true);
        SpriteRenderer src = shadow != null ? shadow.GetComponentInChildren<SpriteRenderer>(true) : null;
        if (src == null || src.sprite == null) return;

        var go = new GameObject("HostileRim");
        go.transform.SetParent(src.transform, false);
        go.transform.localScale = Vector3.one * _rimScale;

        SpriteRenderer rim = go.AddComponent<SpriteRenderer>();
        ArtSlotSprite.CopyShape(src, rim);
        rim.sortingLayerID = src.sortingLayerID;
        rim.sortingOrder = src.sortingOrder - 1;
        rim.color = _rimColor;
    }

    private void TintShield()
    {
        ShieldHitArea shield = GetComponentInChildren<ShieldHitArea>(true);
        if (shield == null) return;

        foreach (SpriteRenderer sr in shield.GetComponentsInChildren<SpriteRenderer>(true))
        {
            Color c = _shieldColor;
            c.a *= sr.color.a;
            sr.color = c;
        }
    }
}
