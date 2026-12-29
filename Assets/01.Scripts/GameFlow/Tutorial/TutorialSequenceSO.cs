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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static TutorialSequenceSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<TutorialSequenceSO>(ResourcePath);

    /// <summary>Id의 자리. 0·없는 Id = 첫 단계(<see cref="NextIndex"/>(-1)). 빈 칸(null)은 늘 건너뛴다. 단계가 하나도 없으면 -1.</summary>
    public int IndexOf(int id)
    {
        if (id != 0)
        {
            for (int i = 0; i < _steps.Count; i++)
                if (_steps[i] != null && _steps[i].Id == id) return i;
            Debug.LogWarning($"[Tutorial] 저장된 단계 Id {id}가 목록에 없다 — 처음부터.", this);
        }
        return NextIndex(-1);
    }

    /// <summary>index 뒤의 첫 단계 자리(빈 칸 건너뜀). 없으면 -1.</summary>
    public int NextIndex(int index)
    {
        for (int i = index + 1; i < _steps.Count; i++)
            if (_steps[i] != null) return i;
        return -1;
    }

    /// <summary>첫 단계인가 — 통신 상자의 "건너뛰기"가 보인다.</summary>
    public bool IsFirst(int index) => index >= 0 && index == NextIndex(-1);

#if UNITY_EDITOR
    private void OnValidate()
    {
        HashSet<int> seen = new();
        foreach (TutorialStepSO step in _steps)
            if (step != null && !seen.Add(step.Id)) Debug.LogError($"[Tutorial] 단계 Id {step.Id}가 겹친다 — {step.name}", step);
    }
#endif
}
