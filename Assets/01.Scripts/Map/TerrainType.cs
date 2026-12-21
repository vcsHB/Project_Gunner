/// <summary>
/// 지형 Id. 맵 데이터(<see cref="MapDataSO"/>)에 바이트로 박힌다 — <b>번호 재사용·변경 금지</b>, 뒤에만 추가.
/// <see cref="Empty"/>는 안 그린 칸 — 막힘 취급(맵 밖과 같다).
/// </summary>
public enum TerrainType : byte
{
    Empty = 0,
    Floor = 1,
    /// <summary>안 부서진다.</summary>
    OuterWall = 2,
    /// <summary>드릴로 부서진다. 무기로는 안 부서진다.</summary>
    WeakWall = 3,
    /// <summary>구렁 — 착지 불가 규칙(<see cref="NoLandingZone"/>). 탄·시야는 통과.</summary>
    Chasm = 4,
    /// <summary>플레이어가 놓은 블록. 내구도가 있어 탄에 부서진다. 맵에 그리지 않는다.</summary>
    Block = 5,
}

public static class TerrainTypeExtensions
{
    /// <summary>기체·적·탄·시야를 막는다. 비어 있는 칸도 막는다.</summary>
    public static bool IsWall(this TerrainType t)
        => t is TerrainType.Empty or TerrainType.OuterWall or TerrainType.WeakWall or TerrainType.Block;
}
