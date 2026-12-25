/// <summary>
/// 기체 파츠(코어·추진체) 한 개의 개체 상태 — 내구도 + 모듈 칸.
/// 장착 중이면 <see cref="MechaPartController"/>가 모듈의 기체 스탯·동작을 따라 건다.
/// </summary>
public class PartItemInstance : ModdableItemInstance
{
    public PartDataSO PartData => Data as PartDataSO;
}
