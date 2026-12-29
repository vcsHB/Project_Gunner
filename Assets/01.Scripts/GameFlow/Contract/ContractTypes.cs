/// <summary>
/// 의뢰를 주는 세력. 전투 편(<see cref="FactionType"/>)과 축이 다르다. 하이브는 의뢰를 주지 않는다.
/// <b>값 재사용 금지</b>(RULES 식별자) — 저장(평판 목록 인덱스)이 값으로 가리킨다.
/// </summary>
public enum ContractFactionType
{
    None = 0,
    Frontier = 1,
    Consortium = 2,
}

/// <summary>의뢰 종류. 값 재사용 금지.</summary>
public enum ContractKindType
{
    /// <summary>필수, 이어짐. 늘 받은 상태(칸 하나를 차지), 포기 불가.</summary>
    Main = 0,

    /// <summary>세력 분기 — 같은 묶음(<see cref="ContractDataSO.BranchGroup"/>) 중 하나만. 준 쪽 +, 맞수 −.</summary>
    Branch = 1,

    /// <summary>잡다한 것 — 위협 주기마다 틀에서 다시 굴린다. 평판 소폭 +.</summary>
    Misc = 2,
}

/// <summary>의뢰 목표. 값 재사용 금지.</summary>
public enum ContractObjectiveType
{
    None = 0,

    /// <summary>적 거점 파괴 — 거점 자리 가까운 적 자리를 다 없앤다.</summary>
    DestroyStrongholds = 1,

    /// <summary>지역 탐사도(천분율) 달성. 판을 넘어 쌓인다.</summary>
    Explore = 2,

    /// <summary>상호작용 지점에서 통신(다가가 E, 곁에 머문다).</summary>
    Interact = 3,

    /// <summary>이번 판 맵 전체 적 중 처치 비율(천분율).</summary>
    KillRatio = 4,

    /// <summary>보관함(상자·잔해) N개를 끝까지 뒤진다 — 이 판, 로컬 기체 기준(<see cref="LootContainer.OnAnySearchedEvent"/>).</summary>
    Salvage = 5,

    /// <summary>지역 확보 — 거점 전부 파괴 → 핵심 자리에 거점 핵심 → 방어(<see cref="CaptureQuest"/>). 끝나면 그 지역이 기지(터).</summary>
    Capture = 6,
}

public static class ContractFactionTypeExtensions
{
    public const int Count = 3;

    public static ContractFactionType Rival(this ContractFactionType faction) => faction switch
    {
        ContractFactionType.Frontier => ContractFactionType.Consortium,
        ContractFactionType.Consortium => ContractFactionType.Frontier,
        _ => ContractFactionType.None,
    };

    public static string DisplayName(this ContractFactionType faction) => faction switch
    {
        ContractFactionType.Frontier => Localization.Get("faction.frontier", "프론티어"),
        ContractFactionType.Consortium => Localization.Get("faction.consortium", "컨소시엄"),
        _ => Localization.Get("faction.none", "없음"),
    };
}
