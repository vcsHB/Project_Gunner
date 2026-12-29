using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 안내 한 단계 — 에셋 하나. 중개인 통신 글(키 여럿, 차례로) + 목표 글 + 강조 대상 + 끝내는 조건.
/// <see cref="Id"/>는 저장에 들어간다 — <b>재사용 금지</b>, 순서를 바꿔도 Id는 그대로(RULES 식별자). 0은 "처음부터"라 쓰지 않는다.
/// 목록·순서 = <see cref="TutorialSequenceSO"/>.
/// </summary>
[CreateAssetMenu(menuName = "SO/Tutorial/Step")]
public class TutorialStepSO : ScriptableObject
{
    [Tooltip("저장되는 Id. 1부터, 재사용 금지.")]
    [SerializeField, Min(1)] private int _id = 1;

    [Tooltip("중개인 통신 글 키(tut.*). 차례로 나온다 — 글 넘김은 단계를 넘기지 않는다.")]
    [SerializeField] private string[] _lineKeys = new string[0];

    [Tooltip("목표 줄 키(tut.*). 비우면 목표 줄 없음.")]
    [SerializeField] private string _objectiveKey;

    [Tooltip("강조할 곳. 그 자리에 TutorialMarker가 있어야 보인다.")]
    [SerializeField] private TutorialTargetType _highlight;

    [Tooltip("끝내는 조건 — 게임 상태로 판정. 비우면 끝나지 않는다.")]
    [SerializeReference] private TutorialCondition _condition;

    [Tooltip("보이기 조건 — 맞을 때까지 이 단계는 숨어 있다(통신 상자 없음, 시간 안 셈). 비우면 바로 보인다. 예: n번째 귀환.")]
    [SerializeReference] private TutorialCondition _showWhen;

    [Tooltip("끝나면 기지 창고에 넣는 보상(재료).")]
    [SerializeField] private List<ItemAmount> _rewards = new();

    [Tooltip("보이는 동안 주둔지면 정해진 첫 습격을 부른다(RaidDirector.CallFirstRaid — 한 번만).")]
    [SerializeField] private bool _startsFirstRaid;

    [Tooltip("보이면 받는 의뢰 Id(0 = 없음). 이미 받았거나 끝냈으면 그대로.")]
    [SerializeField, Min(0)] private int _acceptContractId;

    public int Id => _id;
    public int AcceptContractId => _acceptContractId;
    public string[] LineKeys => _lineKeys;
    public string ObjectiveKey => _objectiveKey;
    public TutorialTargetType Highlight => _highlight;
    public TutorialCondition Condition => _condition;
    public TutorialCondition ShowWhen => _showWhen;
    public IReadOnlyList<ItemAmount> Rewards => _rewards;
    public bool StartsFirstRaid => _startsFirstRaid;

    public bool IsMet(TutorialContext ctx) => _condition != null && _condition.IsMet(ctx);

    public bool IsShown(TutorialContext ctx) => _showWhen == null || _showWhen.IsMet(ctx);
}
