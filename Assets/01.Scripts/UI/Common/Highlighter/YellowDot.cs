using UnityEngine;

/// <summary>
/// 노란 점. 강조가 있으면 켠다 — 수는 보이지 않는다. 아이템 칸 우상단의 "새것" 표시.
/// 점 그림은 자식(<see cref="_dot"/>)이다. 이 오브젝트 자체는 켜 둔다 — 꺼지면 알림을 못 듣는다.
/// </summary>
public class YellowDot : HighlighterBase
{
    [Tooltip("켜고 끌 점. 비우면 첫 자식.")]
    [SerializeField] private GameObject _dot;

    private void Awake()
    {
        if (_dot == null && transform.childCount > 0) _dot = transform.GetChild(0).gameObject;
    }

    protected override void Apply(int count)
    {
        if (_dot != null && _dot.activeSelf != count > 0)
            _dot.SetActive(count > 0);
    }
}
