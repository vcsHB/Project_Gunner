using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 의뢰 하나(잡다한 것은 틀 하나). <b>Id는 1부터, 재사용 금지</b> — 저장(받은·끝낸 의뢰)이 Id로 가리킨다. 목록 = <see cref="ContractDatabaseSO"/>.
/// 상태·판정은 <see cref="ContractState"/>, 필드 진행은 <see cref="ContractTracker"/>.
/// </summary>
[CreateAssetMenu(menuName = "SO/Contract/Contract")]
public class ContractDataSO : ScriptableObject
{
    [SerializeField, Min(1)] private int _id = 1;
    [SerializeField] private string _nameKey;
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;

    [Header("누가")]
    [SerializeField] private ContractKindType _kind = ContractKindType.Misc;
    [SerializeField] private ContractFactionType _faction = ContractFactionType.Frontier;

    [Tooltip("화면에는 '익명'. 보상·평판은 실제 세력으로.")]
    [SerializeField] private bool _anonymous;

    [Tooltip("익명이면 — 끝난 뒤 결과 화면에서 세력을 드러낸다.")]
    [SerializeField] private bool _revealOnComplete;

    [Header("이어짐")]
    [Tooltip("이 의뢰를 끝내야 열린다. 0 = 처음부터.")]
    [SerializeField] private int _requiresId;

    [Tooltip("세력 분기 — 같은 수끼리 하나만 받을 수 있고, 하나를 끝내면 나머지는 닫힌다. 0 = 없음.")]
    [SerializeField] private int _branchGroup;

    [Header("목표")]
    [Tooltip("0 = 열린 지역 중 아무 데(잡다한 것은 주기마다 굴림).")]
    [SerializeField] private int _regionId;
    [SerializeField] private ContractObjectiveType _objective = ContractObjectiveType.Explore;

    [Tooltip("탐사도·처치 비율 = 천분율(400 = 40%). 거점·상호작용 = 개수(0 = 전부).")]
    [SerializeField, Min(0)] private int _amount = 400;

    [Tooltip("거점·상호작용 자리(맵 칸). 비면 맵에 찍은 표시를 쓴다.")]
    [SerializeField] private List<Vector2Int> _points = new();

    [Tooltip("목표를 채운 뒤 탈출까지 해야 성공.")]
    [SerializeField] private bool _requiresExtraction;

    [Header("보상")]
    [SerializeField] private List<ItemAmount> _rewards = new();
    [SerializeField] private int _reputation = 10;

    [Tooltip("세력 분기 — 맞수 세력 평판에서 뺀다(양수로 적는다).")]
    [SerializeField, Min(0)] private int _rivalPenalty;

    public int Id => _id;
    public string DisplayName => Localization.Get(_nameKey, string.IsNullOrEmpty(_displayName) ? name : _displayName);
    public string Description => string.IsNullOrEmpty(_nameKey) ? _description : Localization.Get(_nameKey + ".desc", _description);
    public ContractKindType Kind => _kind;
    public ContractFactionType Faction => _faction;
    public bool Anonymous => _anonymous;
    public bool RevealOnComplete => _revealOnComplete;
    public int RequiresId => _requiresId;
    public int BranchGroup => _branchGroup;
    public int RegionId => _regionId;
    public ContractObjectiveType Objective => _objective;
    public int Amount => _amount;
    public IReadOnlyList<Vector2Int> Points => _points;
    public bool RequiresExtraction => _requiresExtraction;
    public IReadOnlyList<ItemAmount> Rewards => _rewards;
    public int Reputation => _reputation;
    public int RivalPenalty => _rivalPenalty;

    /// <summary>화면에 보이는 세력 이름. 익명이면 "익명"(<paramref name="revealed"/>면 실제).</summary>
    public string GiverName(bool revealed = false) =>
        _anonymous && !revealed ? Localization.Get("faction.anonymous", "익명") : _faction.DisplayName();
}
