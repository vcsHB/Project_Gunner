using System;

/// <summary>
/// 안내 진행 — 플레이어 한 명의 것(<see cref="PlayerProfile.Tutorial"/>). 싱글턴에 두지 않는다(RULES 멀티).
/// 기본값 = 끝남(안 돎). 새 게임 구성(<see cref="GarrisonLoadoutSO.StartsTutorial"/>)이 <see cref="Begin"/>으로 켠다.
/// 저장 = <see cref="TutorialSnapshot"/>(<see cref="BaseSnapshot.tutorial"/>).
/// 화면은 <see cref="TutorialDirector"/>가 0.25초마다 읽는다 — 바뀜 알림 없음.
/// </summary>
public sealed class TutorialProgress
{
    /// <summary>지금 단계 Id(<see cref="TutorialStepSO.Id"/>). 0 = 처음 단계부터.</summary>
    public int StepId { get; private set; }

    public bool Finished { get; private set; } = true;

    /// <summary>설정 "안내 끄기". 끝나지 않았어도 돌지 않는다. 다시 켜면 그 단계부터.</summary>
    public bool Disabled { get; private set; }

    /// <summary>탈출한 횟수(<see cref="PlayerPilot.LeaveScene"/>가 셈). 결과 창이 <see cref="PlayerProfile.LastResult"/>를 비워도 남는다.</summary>
    public int Extractions { get; private set; }

    /// <summary>지금 단계가 시작될 때의 <see cref="Extractions"/> — 단계 Id가 실제로 바뀔 때만 적는다.</summary>
    public int StepExtractions { get; private set; }

    /// <summary>한 번만 하는 중개인 한 줄(<see cref="TutorialRemarkType"/> 비트) — 이미 한 것.</summary>
    public int Remarks { get; private set; }

    public bool HasRemark(TutorialRemarkType remark) => (Remarks & (1 << (int)remark)) != 0;

    /// <summary>처음이면 표시하고 true. 이미 했으면 false.</summary>
    public bool MarkRemark(TutorialRemarkType remark)
    {
        int bit = 1 << (int)remark;
        if ((Remarks & bit) != 0) return false;
        Remarks |= bit;
        return true;
    }

    /// <summary>돌아야 하는가.</summary>
    public bool IsActive => !Finished && !Disabled;

    /// <summary>지금 단계가 시작된 뒤 탈출했다.</summary>
    public bool ExtractedSinceStep => Extractions > StepExtractions;

    /// <summary>안내가 시작된 뒤 한 번이라도 탈출했다 — 탈출 단계와 필드 단계의 "이미 끝남". 단계 순서와 무관(앞 단계에서 미리 탈출해도 센다).</summary>
    public bool HasExtracted => Extractions > 0;

    /// <summary>켠다 — 탈출 횟수도 0부터(<see cref="HasExtracted"/>는 안내 시작 뒤만 센다).</summary>
    public void Begin()
    {
        StepId = 0;
        Finished = false;
        Disabled = false;
        Extractions = 0;
        StepExtractions = 0;
        Remarks = 0;
    }

    public void SetStep(int id)
    {
        if (StepId == id) return;
        StepId = id;
        StepExtractions = Extractions;
    }

    public void NoteExtracted() => Extractions++;

    public void Finish() => Finished = true;

    public void SetDisabled(bool disabled) => Disabled = disabled;

    /// <summary>새 게임 전 — 끝남(안 돎)으로. 구성이 다시 켠다.</summary>
    public void Reset()
    {
        StepId = 0;
        Finished = true;
        Disabled = false;
        Extractions = 0;
        StepExtractions = 0;
        Remarks = 0;
    }

    public TutorialSnapshot ToSnapshot() => new() { stepId = StepId, finished = Finished, disabled = Disabled, extractions = Extractions, stepExtractions = StepExtractions, remarks = Remarks };

    public void Restore(TutorialSnapshot s)
    {
        s ??= new TutorialSnapshot();
        StepId = s.stepId;
        Finished = s.finished;
        Disabled = s.disabled;
        Extractions = s.extractions;
        StepExtractions = s.stepExtractions;
        Remarks = s.remarks;
    }
}

/// <summary>저장 모양. <b>없던 저장 = 끝남</b>(<see cref="finished"/> 기본 true) — 이어 하던 사람을 안내로 끌어들이지 않는다. 덧붙인 필드는 기본 0.</summary>
[Serializable]
public sealed class TutorialSnapshot
{
    public int stepId;
    public bool finished = true;
    public bool disabled;
    public int extractions;
    public int stepExtractions;
    public int remarks;
}

/// <summary>
/// 단계 밖의 중개인 한 줄(<see cref="HudTutorialComms.Remark"/>) — 일이 처음 생길 때 한 번(<see cref="TutorialDirector"/>). 비트 자리가 저장된다(<see cref="TutorialSnapshot.remarks"/>) — <b>재사용 금지, 뒤에만 추가</b>, 31까지.
/// </summary>
public enum TutorialRemarkType
{
    /// <summary>하이브 경계가 처음 올랐다.</summary>
    HiveRaised = 0,

    /// <summary>보스를 처음 잡았다.</summary>
    BossKilled = 1,
}
