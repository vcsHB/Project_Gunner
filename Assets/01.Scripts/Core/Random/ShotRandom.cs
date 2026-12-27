/// <summary>
/// 발사 한 번의 난수 — 시드 하나 + 알갱이 번호로 값이 정해진다(상태 없음, 호출 순서 무관).
/// 협동에서 주인·호스트·다른 클라가 같은 시드로 같은 산탄 퍼짐을 그린다(D-5).
///
/// System.Random을 쓰지 않는다 — 구현이 런타임마다 같다는 보장이 없다. 정수 해시(lowbias32)만 쓴다.
/// </summary>
public static class ShotRandom
{
    /// <summary>정수 섞기(lowbias32). 같은 입력이면 어디서나 같은 값.</summary>
    public static uint Hash(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352dU;
            x ^= x >> 15;
            x *= 0x846ca68bU;
            x ^= x >> 16;
            return x;
        }
    }

    /// <summary>주인·기체·팔·발 번호로 시드 하나.</summary>
    public static int SeedOf(ulong owner, int mechaKey, int slot, int shotIndex)
    {
        unchecked
        {
            uint h = Hash((uint)owner ^ 0x9e3779b9U);
            h = Hash(h ^ (uint)mechaKey);
            h = Hash(h ^ (uint)slot * 0x85ebca6bU);
            h = Hash(h ^ (uint)shotIndex);
            return (int)h;
        }
    }

    /// <summary>0 이상 1 미만 — 시드의 <paramref name="index"/>번째 값(24비트).</summary>
    public static float Value(int seed, int index)
    {
        unchecked
        {
            uint h = Hash((uint)seed ^ Hash((uint)index + 0x632be5abU));
            return (h >> 8) * (1f / 16777216f);
        }
    }

    public static float Range(int seed, int index, float min, float max)
        => max <= min ? min : min + Value(seed, index) * (max - min);
}
