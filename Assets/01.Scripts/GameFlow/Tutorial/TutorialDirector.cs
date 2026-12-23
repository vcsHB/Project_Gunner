using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 안내 진행 — 숨긴 DDOL 하나(씬을 건넌다, <see cref="SaveDriver"/>와 같은 방식). 0.25초마다 <b>로컬 플레이어</b>의 지금 단계 조건을 상태로 판정하고 맞으면 다음 단계.
/// 진행 값은 여기 없다 — <see cref="PlayerProfile.Tutorial"/>(플레이어 것, 저장됨). 여기는 로컬 화면용 캐시(지금 단계·강조)만(RULES 멀티).
/// 새 게임에만 돈다 — 진행이 켜지는 곳은 <see cref="GarrisonBootstrap"/>(구성 <see cref="GarrisonLoadoutSO.StartsTutorial"/>).
/// 화면 = <see cref="HudTutorialComms"/>, 강조 = <see cref="TutorialMarker"/>.
/// </summary>
public sealed class TutorialDirector : MonoBehaviour
{
    private const float TickSeconds = 0.25f;

    public static TutorialDirector Current { get; private set; }

    /// <summary>보여 줄 단계가 바뀌었다(다른 단계·끝남·꺼짐 → null).</summary>
    public static event Action OnStepChangedEvent;

    /// <summary>지금 단계. 안내가 안 돌면 null.</summary>
    public TutorialStepSO Step { get; private set; }

    /// <summary>목록에서의 자리(0 = 첫 단계 — 건너뛰기가 보인다).</summary>
    public int StepIndex { get; private set; } = -1;

    private readonly TutorialContext _ctx = new();
    private float _nextTick;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Current = null;
        OnStepChangedEvent = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[TutorialDirector]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        Current = go.AddComponent<TutorialDirector>();
    }

    private static TutorialProgress LocalProgress => PlayerPilot.Local != null ? PlayerPilot.Local.Profile.Tutorial : null;

    /// <summary>안내가 끝나지 않았다(꺼졌어도) — 일시정지 "안내 끄기/켜기"가 보인다.</summary>
    public static bool HasUnfinished => LocalProgress != null && !LocalProgress.Finished;

    public static bool IsDisabled => LocalProgress != null && LocalProgress.Disabled;

    /// <summary>건너뛰기 — 안내를 끝낸다(첫 단계의 통신 상자).</summary>
    public static void Skip()
    {
        LocalProgress?.Finish();
        if (Current != null) Current.Tick();
    }

    /// <summary>설정 "안내 끄기"(true) / 다시 켜기 — 켜면 그 단계부터.</summary>
    public static void SetDisabled(bool disabled)
    {
        LocalProgress?.SetDisabled(disabled);
        if (Current != null) Current.Tick();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + TickSeconds;
        Tick();
    }

    /// <summary>한 번 판정. 단계는 한 번에 하나만 넘는다(이미 맞은 단계도 한 박자씩 보인다).</summary>
    public void Tick()
    {
        if (SceneFlow.IsLoading) return;

        PlayerPilot pilot = PlayerPilot.Local;
        TutorialProgress progress = pilot != null ? pilot.Profile.Tutorial : null;
        TutorialSequenceSO sequence = TutorialSequenceSO.Instance;

        if (progress == null || !progress.IsActive || sequence == null || sequence.Steps.Count == 0)
        {
            Show(null, -1, null);
            return;
        }

        IReadOnlyList<TutorialStepSO> steps = sequence.Steps;
        int index = sequence.IndexOf(progress.StepId);
        TutorialStepSO step = steps[index];
        if (step == null) { progress.Finish(); Show(null, -1, null); return; }
        progress.SetStep(step.Id);

        Show(step, index, pilot.Profile);

        _ctx.Profile = pilot.Profile;
        _ctx.CollectMechas();
        if (!step.IsMet(_ctx)) return;

        Debug.Log($"[Tutorial] 단계 {step.Id}({step.name}) 끝 — {step.Condition?.Describe()}");
        int next = index + 1;
        while (next < steps.Count && steps[next] == null) next++;
        if (next >= steps.Count)
        {
            progress.Finish();
            Show(null, -1, null);
            return;
        }

        progress.SetStep(steps[next].Id);
        Show(steps[next], next, pilot.Profile);
    }

    private void Show(TutorialStepSO step, int index, PlayerProfile profile)
    {
        if (step == Step && index == StepIndex) return;

        Step = step;
        StepIndex = index;
        _ctx.ResultAtStepStart = profile != null ? profile.LastResult : null;

        Highlight.ClearAll(HighlightType.Tutorial);
        if (step != null) Highlight.Mark(HighlightType.Tutorial, TutorialMarker.KeyOf(step.Highlight));

        OnStepChangedEvent?.Invoke();
    }
}
