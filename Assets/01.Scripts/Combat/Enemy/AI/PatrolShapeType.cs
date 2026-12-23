/// <summary>
/// 소대 순찰 경로 모양. 맵마다 하나(<see cref="MapDataSO.SquadPatrolShape"/>) — 소대 자리 둘레에 자동으로 만든다(<see cref="SquadPatrolRoute"/>).
/// 맵 에셋에 박히므로 값 재사용 금지, 뒤에만 추가.
/// </summary>
public enum PatrolShapeType
{
    /// <summary>원 — 8점.</summary>
    Ring = 0,

    /// <summary>정사각형 — 모서리 4 + 변 가운데 4.</summary>
    Square = 1,

    /// <summary>8자 — 집을 가운데로 두 고리, 10점.</summary>
    FigureEight = 2,
}
