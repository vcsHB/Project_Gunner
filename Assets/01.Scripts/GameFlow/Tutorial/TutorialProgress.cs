using System;

/// <summary>
/// 안내 진행 — 플레이어 한 명의 것(<see cref="PlayerProfile.Tutorial"/>). 싱글턴에 두지 않는다(RULES 멀티).
/// 기본값 = 끝남(안 돎). 새 게임 구성(<see cref="GarrisonLoadoutSO.StartsTutorial"/>)이 <see cref="Begin"/>으로 켠다.
/// 저장 = <see cref="TutorialSnapshot"/>(<see cref="BaseSnapshot.tutorial"/>).
/// </summary>
public sealed class TutorialProgress
{
    /// <summary>지금 단계 Id(<see cref="TutorialStepSO.Id"/>). 0 = 처음 단계부터.</summary>
    public int StepId { get; private set; }

    public bool Finished { get; private set; } = true;

    /// <summary>설정 "안내 끄기". 끝나지 않았어도 돌지 않는다. 다시 켜면 그 단계부터.</summary>
    public bool Disabled { get; private set; }

    /// <summary>돌아야 하는가.</summary>
    public bool IsActive => !Finished && !Disabled;

    /// <summary>값이 바뀌었다(단계·끝남·끔). 로컬 화면이 듣는다.</summary>
    public event Action OnChangedEvent;

    public void Begin()
    {
        StepId = 0;
        Finished = false;
        Disabled = false;
        OnChangedEvent?.Invoke();
    }

    public void SetStep(int id)
    {
        if (StepId == id) return;
        StepId = id;
        OnChangedEvent?.Invoke();
    }

    public void Finish()
    {
        if (Finished) return;
        Finished = true;
        OnChangedEvent?.Invoke();
    }

    public void SetDisabled(bool disabled)
    {
        if (Disabled == disabled) return;
        Disabled = disabled;
        OnChangedEvent?.Invoke();
    }

    /// <summary>새 게임 전 — 끝남(안 돎)으로. 구성이 다시 켠다.</summary>
    public void Reset()
    {
        StepId = 0;
        Finished = true;
        Disabled = false;
        OnChangedEvent?.Invoke();
    }

    public TutorialSnapshot ToSnapshot() => new() { stepId = StepId, finished = Finished, disabled = Disabled };

    public void Restore(TutorialSnapshot s)
    {
        s ??= new TutorialSnapshot();
        StepId = s.stepId;
        Finished = s.finished;
        Disabled = s.disabled;
        OnChangedEvent?.Invoke();
    }
}

/// <summary>저장 모양. <b>없던 저장 = 끝남</b>(<see cref="finished"/> 기본 true) — 이어 하던 사람을 안내로 끌어들이지 않는다.</summary>
[Serializable]
public sealed class TutorialSnapshot
{
    public int stepId;
    public bool finished = true;
    public bool disabled;
}
