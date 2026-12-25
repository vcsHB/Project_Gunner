using UnityEngine;

/// <summary>
/// 적이 한눈에 적으로 읽히게 — 그림자 밑에 빨간 테두리(그림자 그림을 키워 빨갛게 깐 복사본)와 적 실드 색.
/// 적 프리팹 루트에 붙인다(다듬기 1). 그림이 생기면 테두리는 끌 수 있게 둔다(<see cref="_rim"/>).
/// 실드 색은 <see cref="ShieldHitArea"/> 그림에 한 번 입힌다 — 깨짐 복제본(<see cref="ShieldFeedback"/>)은 깨질 때 그 색을 복사해 간다.
/// 파츠 실드(<see cref="PartShield"/>)는 색을 넘겨 둔다(다시 깔아도 유지). Start 뒤에 붙는 것은 <see cref="Enemy"/>가 <see cref="TintPartShield"/>를 부른다.
/// 테두리 색·굵기는 역할(<see cref="UnitDataSO.Role"/>, 소대 대장은 <see cref="SetRole"/>로 Elite)별로 <see cref="EnemyRoleLookSO"/>에서 — 표에 없으면 기본 빨강.
/// </summary>
public class HostileLook : MonoBehaviour
{
    [SerializeField] private bool _rim = true;
    [SerializeField] private Color _rimColor = new(1f, 0.2f, 0.15f, 0.55f);
    [Tooltip("그림자보다 이만큼 크게. 바깥으로 삐져나온 만큼이 테두리로 보인다.")]
    [SerializeField, Min(1f)] private float _rimScale = 1.25f;

    [SerializeField] private Color _shieldColor = new(1f, 0.42f, 0.3f, 1f);

    private SpriteRenderer _rimRenderer;
    private EnemyRole? _roleOverride;

    /// <summary>표시 역할을 데이터 대신 이걸로(소대 대장 = Elite). Start 전이면 Start에서, 뒤면 바로 다시 칠한다.</summary>
    public void SetRole(EnemyRole role)
    {
        _roleOverride = role;
        ApplyRoleLook();
    }

    private EnemyRole Role
    {
        get
        {
            if (_roleOverride.HasValue) return _roleOverride.Value;
            Enemy enemy = GetComponent<Enemy>();
            return enemy != null && enemy.Data != null ? enemy.Data.Role : EnemyRole.None;
        }
    }

    private void ApplyRoleLook()
    {
        if (_rimRenderer == null) return;

        Color color = _rimColor;
        float scale = _rimScale;
        EnemyRoleLookSO table = EnemyRoleLookSO.Current;
        if (table != null && table.TryGet(Role, out EnemyRoleLookSO.Entry entry))
        {
            color = entry.rimColor;
            scale = entry.rimScale;
        }

        _rimRenderer.color = color;
        _rimRenderer.transform.localScale = Vector3.one * scale;
    }

    private void Start()
    {
        if (_rim) BuildRim();
        ApplyRoleLook();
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
        _rimRenderer = rim;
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
