/// <summary>
/// 안내가 강조하는 자리 — 단계 에셋이 이 값으로 가리키고, 그 자리의 <see cref="TutorialMarker"/>가 같은 값을 든다.
/// 에셋에 저장되는 값이다 — <b>재사용 금지, 뒤에만 추가</b>(RULES 식별자).
/// </summary>
public enum TutorialTargetType
{
    None = 0,

    /// <summary>주둔지 조립기(<c>Building_Assembler</c>).</summary>
    Assembler = 1,

    /// <summary>센터타워(<c>Building_CenterTower</c>) — 출격.</summary>
    CenterTower = 2,

    /// <summary>연구 자리 — 건설 창의 연구소 줄·"시설" 탭(<see cref="PanelBuild"/>가 붙임) + 지은 연구소(<c>Building_ResearchLab</c>).</summary>
    ResearchLab = 3,

    /// <summary>필드 탈출 지점(<c>ExtractionZone</c> 프리팹의 자식) — 맵의 모든 지점이 같이 켜진다.</summary>
    Extraction = 4,

    /// <summary>건설 창의 자동 채굴기 줄·그 분류 탭(<see cref="BuildingDataSO.TutorialTarget"/>).</summary>
    BuildAutoMiner = 5,

    /// <summary>건설 창의 제작소 줄·그 분류 탭.</summary>
    BuildFabricator = 6,

    /// <summary>건설 창의 작업장 줄·그 분류 탭(R-6).</summary>
    BuildWorkshop = 7,
}
