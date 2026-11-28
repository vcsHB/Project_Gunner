using UnityEngine;

/// <summary>
/// 강조를 <b>보여 주는</b> 쪽의 바탕. 상태는 <see cref="Highlight"/>에 있고, 여기는 듣고 그린다.
///
/// | 설정 | 뜻 |
/// |---|---|
/// | <see cref="_highlightType"/> | 볼 종류. 플래그라 여럿을 합칠 수 있다 |
/// | <see cref="_ignoreHighlightType"/> | 그중 뺄 종류. "전부 보되 퀘스트는 빼고" 같은 배지 |
/// | <see cref="_aggregate"/> | 대상 없이 그 종류 전체 합계를 본다 — 탭·버튼 배지. 끄면 주인이 <see cref="SetKey"/>로 대상을 정한다(아이템 칸) |
/// | <see cref="_clearOnAcknowledge"/> | 주인이 <see cref="Acknowledge"/>를 부르면(커서를 올렸다) 지운다 — "새것" 점 |
///
/// 꺼져 있는 동안은 듣지 않는다. 켜질 때 한 번 다시 읽는다. 그리는 일은 파생이 <see cref="Apply"/>에서.
/// </summary>
public abstract class HighlighterBase : MonoBehaviour
{
    [SerializeField] protected HighlightType _highlightType;

    [SerializeField] protected HighlightType _ignoreHighlightType;

    [Tooltip("대상 없이 이 종류 전체의 합계를 본다. 탭·버튼 배지. 끄면 주인(아이템 칸 등)이 대상을 넘긴다.")]
    [SerializeField] private bool _aggregate;

    [Tooltip("주인이 확인을 알리면(커서를 올림) 이 대상의 강조를 지운다. 관측 소스의 값은 지워지지 않는다.")]
    [SerializeField] private bool _clearOnAcknowledge = true;

    private HighlightKey _key = HighlightKey.None;

    /// <summary>실제로 보는 종류 — 볼 것에서 뺄 것을 뺀다.</summary>
    protected HighlightType Mask => _highlightType & ~_ignoreHighlightType;

    protected HighlightKey Key => _aggregate ? HighlightKey.Any : _key;

    /// <summary>지금 값. 0이면 강조 없음.</summary>
    public int Count { get; private set; }

    protected virtual void OnEnable()
    {
        Highlight.OnChangedEvent += HandleChanged;
        Refresh();
    }

    protected virtual void OnDisable() => Highlight.OnChangedEvent -= HandleChanged;

    /// <summary>무엇을 강조하나. 아이템 칸이 내용이 바뀔 때마다 부른다.</summary>
    public void SetKey(HighlightKey key)
    {
        if (_key == key && !_aggregate) return;

        _key = key;
        Refresh();
    }

    /// <summary>봤다. <see cref="_clearOnAcknowledge"/>면 이 대상(또는 전체)의 찍힌 강조를 지운다.</summary>
    public void Acknowledge()
    {
        if (!_clearOnAcknowledge || Count <= 0) return;

        HighlightKey key = Key;
        if (key.IsNone) return;

        foreach (HighlightType type in Highlight.Split(Mask))
        {
            if (key.IsAny) Highlight.ClearAll(type);
            else Highlight.Clear(type, key);
        }
    }

    private void HandleChanged(HighlightType type, HighlightKey key)
    {
        if ((type & Mask) == 0) return;

        HighlightKey mine = Key;
        if (!key.IsAny && !mine.IsAny && key != mine) return;

        Refresh();
    }

    public void Refresh()
    {
        Count = Highlight.Count(Mask, Key);
        Apply(Count);
    }

    /// <summary>값을 그린다. 0이면 숨긴다.</summary>
    protected abstract void Apply(int count);
}
