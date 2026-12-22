using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>대형 프로젝트 단계가 끝나면 생기는 일. SO에 박히니 재사용 금지·뒤에만 추가.</summary>
public enum ProjectEffectType
{
    None = 0,
    /// <summary>모든 지역의 위협 상한 +value(<see cref="RegionThreat"/>).</summary>
    ThreatCap = 1,
    /// <summary>지역 value를 밝힌다 — 게이트로 잠긴 지역은 밝혀야 출격할 수 있다(맵이 있을 때).</summary>
    RevealRegion = 2,
    /// <summary>최종 지역 value를 밝힌다(보스 자리). RevealRegion + 최종 표시.</summary>
    FinalRegion = 3,
}

[Serializable]
public class ProjectStage
{
    public string displayName;
    [TextArea] public string description;
    public List<ItemAmount> cost = new();
    [Min(1)] public int seconds = 600;
    public ProjectEffectType effect;
    public int value;
}

/// <summary>
/// 대형 프로젝트 — 기지 창고 물자를 크게 먹고 실시간으로 짓는 여러 단계. 단계는 순서대로, 하나씩.
/// 상태 = <see cref="ProjectState"/>(기지 저장). 조회 = <see cref="ProjectService"/>(<c>Resources/Project</c>).
/// Id는 저장에 박힌다 — 1 = 전진 게이트.
/// </summary>
[CreateAssetMenu(menuName = "SO/Base/ProjectData")]
public class ProjectDataSO : ScriptableObject
{
    [SerializeField] private int _id;
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;
    [SerializeField] private List<ProjectStage> _stages = new();

    public int Id => _id;
    public string DisplayName => Localization.Get($"project.{_id}.name", string.IsNullOrEmpty(_displayName) ? name : _displayName);
    public string Description => Localization.Get($"project.{_id}.desc", _description);
    public IReadOnlyList<ProjectStage> Stages => _stages;
    public int StageCount => _stages.Count;

    public string StageName(int index) => index < 0 || index >= _stages.Count ? string.Empty
        : Localization.Get($"project.{_id}.stage{index + 1}", _stages[index].displayName);
}
