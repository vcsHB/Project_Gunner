using System;

/// <summary>
/// 무엇을 강조하나. 종류(<see cref="HighlightType"/>) 안에서 대상을 가른다 — 아이템 하나, 퀘스트 하나.
///
/// | 키 | 뜻 |
/// |---|---|
/// | <see cref="None"/> | 아무것도 아님. 빈 칸 — 늘 0 |
/// | <see cref="Any"/> | 그 종류 전체. 탭·버튼의 합계 배지가 본다 |
/// | <see cref="ForItem"/> | 아이템. 개체면 그 개체 하나, 겹치는 것이면 그 종류 전부(같은 Id의 다른 칸에도 뜬다) |
/// | <see cref="Of"/> | 그 밖의 대상 — 퀘스트 Id 등. 위쪽 32비트에 대역을 둬 아이템과 겹치지 않게 한다 |
/// </summary>
public readonly struct HighlightKey : IEquatable<HighlightKey>
{
    private const ulong AnyValue = ulong.MaxValue;

    // 위쪽 32비트 — 대역. 아이템 Id(0)와 개체(1)가 겹치지 않게.
    private const ulong ItemBand = 0UL << 32;
    private const ulong InstanceBand = 1UL << 32;

    public readonly ulong Value;

    private HighlightKey(ulong value) => Value = value;

    public static readonly HighlightKey None = new(0);
    public static readonly HighlightKey Any = new(AnyValue);

    public bool IsNone => Value == 0;
    public bool IsAny => Value == AnyValue;

    public static HighlightKey ForItem(ItemStack stack)
    {
        if (stack.IsEmpty) return None;

        return stack.instanceId != 0
            ? new HighlightKey(InstanceBand | stack.instanceId)
            : new HighlightKey(ItemBand | stack.itemId);
    }

    /// <summary>아이템이 아닌 대상. <paramref name="band"/>는 2 이상 — 종류마다 하나씩 정해 쓴다(재사용 금지).</summary>
    public static HighlightKey Of(uint band, uint id) => new(((ulong)Math.Max(2u, band) << 32) | id);

    public bool Equals(HighlightKey other) => Value == other.Value;
    public override bool Equals(object obj) => obj is HighlightKey other && Equals(other);
    public override int GetHashCode() => Value.GetHashCode();
    public static bool operator ==(HighlightKey a, HighlightKey b) => a.Value == b.Value;
    public static bool operator !=(HighlightKey a, HighlightKey b) => a.Value != b.Value;
    public override string ToString() => IsAny ? "Any" : IsNone ? "None" : $"{Value >> 32}:{Value & 0xFFFFFFFF}";
}
