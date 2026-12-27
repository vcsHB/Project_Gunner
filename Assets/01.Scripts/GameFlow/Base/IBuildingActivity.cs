/// <summary>
/// 건물이 지금 일하는 중인가 — 표현 전용(<see cref="BuildingWorkAnim"/>가 작동 시트를 돌릴지).
/// 건물 프리팹 루트에서 <see cref="Building"/>과 같이 붙는 기능 컴포넌트가 구현한다. 부서짐·짓는 중은 보는 쪽이 <see cref="Building.IsOperational"/>로 거른다.
/// </summary>
public interface IBuildingActivity
{
    bool IsBusy { get; }
}
