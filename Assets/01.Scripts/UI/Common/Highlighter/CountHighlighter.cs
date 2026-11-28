using TMPro;
using UnityEngine;

/// <summary>
/// 수가 적힌 배지. 강조 값을 숫자로 보여 준다 — "받을 수 있는 퀘스트 3". 0이면 숨긴다. 너무 크면 "99+".
/// 배지 그림은 <see cref="_root"/>(비우면 첫 자식)이다. 이 오브젝트 자체는 켜 둔다 — 꺼지면 알림을 못 듣는다.
/// </summary>
public class CountHighlighter : HighlighterBase
{
    [SerializeField] private TextMeshProUGUI _textCount;

    [Tooltip("켜고 끌 배지. 비우면 첫 자식.")]
    [SerializeField] private GameObject _root;

    [SerializeField, Min(1)] private int _maxShown = 99;

    private void Awake()
    {
        if (_root == null && transform.childCount > 0) _root = transform.GetChild(0).gameObject;
    }

    protected override void Apply(int count)
    {
        bool show = count > 0;
        if (_root != null && _root.activeSelf != show) _root.SetActive(show);

        if (show && _textCount != null)
            _textCount.text = count > _maxShown ? $"{_maxShown}+" : count.ToString();
    }
}
