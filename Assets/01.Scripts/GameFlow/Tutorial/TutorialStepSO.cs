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

    public int Id => _id;
    public string[] LineKeys => _lineKeys;
    public string ObjectiveKey => _objectiveKey;
    public TutorialTargetType Highlight => _highlight;
    public TutorialCondition Condition => _condition;

    public bool IsMet(TutorialContext ctx) => _condition != null && _condition.IsMet(ctx);
}
