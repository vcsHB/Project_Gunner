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

    /// <summary>목록에서의 자리(빈 칸 포함). -1 = 없음.</summary>
    public int StepIndex { get; private set; } = -1;

    /// <summary>첫 단계다 — 통신 상자의 "건너뛰기"가 보인다.</summary>
    public bool IsFirstStep => Step != null && TutorialSequenceSO.Instance != null && TutorialSequenceSO.Instance.IsFirst(StepIndex);

    private readonly TutorialContext _ctx = new();
    private float _nextTick;

    // 진행 중인 단계(숨어 있어도) — Step은 보이는 것만.
    private TutorialStepSO _active;
    private int _activeIndex = -1;
    private bool _revealed;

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

    /// <summary>새 게임의 습격 시계 세움(<see cref="RaidState.held"/>)을 풀어도 된다 — 로컬 안내가 끝났거나 꺼졌다. 조종권이 아직 없으면 false(기다린다).</summary>
    public static bool ReleasesRaidHold => LocalProgress != null && !LocalProgress.IsActive;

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

    /// <summary>이 단계가 "넘기면 끝"을 기다린다(조건에 <see cref="TutorialCondAcknowledged"/>) — 통신 상자가 마지막 글에서도 클릭을 받는다.</summary>
    public bool AwaitingAcknowledge => Step != null && !_ctx.Acknowledged && UsesAcknowledge(Step.Condition);

    private static bool UsesAcknowledge(TutorialCondition condition)
    {
        if (condition is TutorialCondAcknowledged) return true;
        if (condition is TutorialCondAnyOf anyOf)
            for (int i = 0; i < anyOf.any.Count; i++)
                if (UsesAcknowledge(anyOf.any[i])) return true;
        return false;
    }

    /// <summary>통신 상자의 마지막 글을 넘겼다 — <see cref="TutorialCondAcknowledged"/> 조건. 이 단계 동안만 남는다.</summary>
    public static void Acknowledge()
    {
        if (Current == null || Current.Step == null) return;
        Current._ctx.Acknowledged = true;
        Current.Tick();
    }

    private void Update()
    {
        // 단계 시간 — 일시정지·로딩 동안은 안 센다(정보 단계의 시간 끝이 멈춘 화면 뒤에서 지나가지 않게).
        if (Step != null && !SceneFlow.IsLoading && !GameTime.IsPaused)
        {
            _ctx.StepSeconds += Time.unscaledDeltaTime;
            if (TutorialFieldSession.Current != null) _ctx.FieldStepSeconds += Time.unscaledDeltaTime; // 필드(첫 출격) 동안만 있다
        }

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

        // 맵 에디터 시험 출격은 저장 판이 아니다 — 안내를 띄우지 않는다.
        if (progress == null || !progress.IsActive || SortieMap.IsTest || sequence == null || sequence.Steps.Count == 0)
        {
            Activate(null, -1);
            return;
        }

        IReadOnlyList<TutorialStepSO> steps = sequence.Steps;
        int index = sequence.IndexOf(progress.StepId);
        if (index < 0) { progress.Finish(); Activate(null, -1); return; }

        TutorialStepSO step = steps[index];
        progress.SetStep(step.Id);
        Activate(step, index);

        _ctx.Profile = pilot.Profile;
        _ctx.CollectMechas();

        // 첫 출격(아직 탈출 전)이면 필드에 훈련을 세운다 — 필드 씬 것이라 씬과 함께 사라진다.
        if (_ctx.InField && !progress.HasExtracted && TutorialFieldSession.Current == null) TutorialFieldSession.Ensure();

        // 보이기 조건(예: n번째 귀환) — 맞을 때까지 숨어서 기다린다. 한 번 보이면 계속 보인다.
        if (!_revealed)
        {
            if (!step.IsShown(_ctx)) return;
            _revealed = true;
            Publish();
        }

        if (step.StartsFirstRaid && _ctx.InGarrison && RaidDirector.Current != null) RaidDirector.Current.CallFirstRaid();

        if (!step.IsMet(_ctx)) return;

        Debug.Log($"[Tutorial] 단계 {step.Id}({step.name}) 끝 — {step.Condition?.Describe()}");
        GrantRewards(step);

        int next = sequence.NextIndex(index);
        if (next < 0)
        {
            progress.Finish();
            Activate(null, -1);
            return;
        }

        progress.SetStep(steps[next].Id);
        Activate(steps[next], next);
    }

    /// <summary>진행 단계를 바꾼다. 보이기 조건이 있으면 숨긴 채로 — 다음 판정에서 맞으면 보인다.</summary>
    private void Activate(TutorialStepSO step, int index)
    {
        if (step == _active && index == _activeIndex) return;

        _active = step;
        _activeIndex = index;
        _revealed = step != null && step.ShowWhen == null;
        Publish();
    }

    private void Publish()
    {
        TutorialStepSO step = _revealed ? _active : null;
        int index = _revealed ? _activeIndex : -1;
        if (step == Step && index == StepIndex) return;

        Step = step;
        StepIndex = index;
        _ctx.BeginStep();

        Highlight.ClearAll(HighlightType.Tutorial);
        if (step != null) Highlight.Mark(HighlightType.Tutorial, TutorialMarker.KeyOf(step.Highlight));
        if (step != null && step.AcceptContractId > 0) ContractService.AcceptById(step.AcceptContractId);

        OnStepChangedEvent?.Invoke();
    }

    /// <summary>단계 보상 — 기지 창고로(<see cref="StorageRoute"/>). 넘친 것은 버린다(재료 보상이라 작다).</summary>
    private static void GrantRewards(TutorialStepSO step)
    {
        IReadOnlyList<ItemAmount> rewards = step.Rewards;
        if (rewards == null || rewards.Count == 0 || BaseState.Current == null) return;

        System.Text.StringBuilder sb = new();
        PlayerProfile owner = PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;
        for (int i = 0; i < rewards.Count; i++)
        {
            if (!rewards[i].IsValid) continue;
            ItemStack left = StorageRoute.Store(new ItemStack(rewards[i].item.Id, rewards[i].count), owner);
            int got = rewards[i].count - (left.IsEmpty ? 0 : left.count);
            if (got <= 0) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(rewards[i].item.DisplayName).Append(" ×").Append(got);
        }

        if (sb.Length > 0) Toast.Show(Localization.Format("tut.reward", "중개인 지원: {0}", sb.ToString()));
    }
}
