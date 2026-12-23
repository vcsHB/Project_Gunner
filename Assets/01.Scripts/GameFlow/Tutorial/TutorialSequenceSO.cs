using System.Collections.Generic;
using UnityEngine;

/// <summary>안내 단계 목록 — <c>Resources/Tutorial/TutorialSequence</c> 하나. 순서 = 목록 순서, 저장은 단계 Id.</summary>
[CreateAssetMenu(menuName = "SO/Tutorial/Sequence")]
public class TutorialSequenceSO : ScriptableObject
{
    public const string ResourcePath = "Tutorial/TutorialSequence";

    [SerializeField] private List<TutorialStepSO> _steps = new();

    public IReadOnlyList<TutorialStepSO> Steps => _steps;

    private static TutorialSequenceSO s_instance;

    public static TutorialSequenceSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<TutorialSequenceSO>(ResourcePath);

    /// <summary>Id의 자리. 0·없는 Id = 처음(0).</summary>
    public int IndexOf(int id)
    {
        if (id == 0) return 0;
        for (int i = 0; i < _steps.Count; i++)
            if (_steps[i] != null && _steps[i].Id == id) return i;
        Debug.LogWarning($"[Tutorial] 저장된 단계 Id {id}가 목록에 없다 — 처음부터.", this);
        return 0;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        HashSet<int> seen = new();
        foreach (TutorialStepSO step in _steps)
            if (step != null && !seen.Add(step.Id)) Debug.LogError($"[Tutorial] 단계 Id {step.Id}가 겹친다 — {step.name}", step);
    }
#endif
}
