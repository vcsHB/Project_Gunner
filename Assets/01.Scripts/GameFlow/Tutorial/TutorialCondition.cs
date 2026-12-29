using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting.APIUpdating;

/// <summary>
/// 단계를 끝내는 조건 — <b>게임 상태로 판정</b>한다(UI 클릭 아님, SPEC 9 걱정되는 것). 매 판정마다 새로 본다.
/// <see cref="TutorialStepSO"/>에 <c>[SerializeReference]</c>로 붙는다 — 새 조건 = 이 클래스를 상속한 [Serializable] 클래스 하나.
/// 이름 = <c>TutorialCond*</c>(직렬화에 전역 타입 이름이 들어가 겹치지 않게). <b>클래스 이름·네임스페이스를 바꾸면 에셋이 끊긴다</b> — 바꿀 때 <c>[MovedFrom]</c>.
/// SO에 붙어 있으므로 판정 중 상태를 필드에 두지 않는다(플레이 사이에 남는다) — 필요한 기억은 <see cref="TutorialContext"/>.
/// </summary>
[Serializable]
public abstract class TutorialCondition
{
    public abstract bool IsMet(TutorialContext ctx);

    /// <summary>인스펙터·로그용 짧은 설명.</summary>
    public virtual string Describe() => GetType().Name;
}

/// <summary>판정에 넘기는 것 — 로컬 플레이어 기준. <see cref="TutorialDirector"/>가 판정마다 채운다.</summary>
public sealed class TutorialContext
{
    public PlayerProfile Profile;

    /// <summary>이 플레이어의 기체들 — 필드 = 탄 기체, 주둔지 = 씬에 선 기체 전부(지휘 모드는 타지 않는다). 1인 기준(주둔지 기체는 아직 주인이 없다).</summary>
    public readonly List<Player> Mechas = new();

    /// <summary>단계가 시작된 뒤 흐른 시간(초) — 멈춤(<see cref="GameTime.IsPaused"/>)·로딩 동안은 안 셈. <see cref="TutorialDirector"/>가 더한다.</summary>
    public float StepSeconds;

    /// <summary><see cref="StepSeconds"/> 중 필드에 있던 시간 — 필드 단계의 시간 끝(<see cref="TutorialCondStepTime.fieldOnly"/>, 훈련 <see cref="TutorialFieldSession"/>이 있는 동안). 죽고 주둔지에 서 있는 동안 필드 단계가 지나가지 않게.</summary>
    public float FieldStepSeconds;

    /// <summary>단계가 시작될 때 카메라 자리. 카메라가 없었으면 <see cref="HasCameraAtStepStart"/> false — 처음 본 자리로 채운다.</summary>
    public Vector2 CameraAtStepStart;
    public bool HasCameraAtStepStart;

    /// <summary>이 단계에서 통신 상자의 마지막 글을 넘겼다(<see cref="TutorialDirector.Acknowledge"/>). 정보만 주는 단계용.</summary>
    public bool Acknowledged;

    /// <summary>단계 시작 때 <see cref="PanelAssembly.OpenCount"/>.</summary>
    public int AssemblerOpensAtStepStart;

    /// <summary>단계 시작 때의 <see cref="PanelWorkshop.OpenCount"/>.</summary>
    public int WorkshopOpensAtStepStart;

    /// <summary>이 단계가 진행 단계가 된 뒤(숨은 채여도) 필드에 있었던 적 — <see cref="TutorialCondBackFromField"/>. 보일 때(Publish)는 안 비운다, 진행 단계가 바뀔 때만.</summary>
    public bool WasInFieldThisStep;

    /// <summary>단계가 바뀔 때 — 단계마다 새로 재는 것들을 비운다.</summary>
    public void BeginStep()
    {
        StepSeconds = 0f;
        FieldStepSeconds = 0f;
        HasCameraAtStepStart = false;
        Acknowledged = false;
        AssemblerOpensAtStepStart = PanelAssembly.OpenCount;
        WorkshopOpensAtStepStart = PanelWorkshop.OpenCount;
    }

    public bool InField => !SceneFlow.IsLoading && SceneManager.GetActiveScene().name == SceneFlow.FieldScene;
    public bool InGarrison => !SceneFlow.IsLoading && SceneFlow.IsInGarrison;

    public void CollectMechas()
    {
        Mechas.Clear();
        Player local = PlayerPilot.LocalMecha;
        if (local != null && !local.IsDead) Mechas.Add(local);
        if (!InGarrison) return;

        // TODO 멀티: 주둔지 기체에 주인이 생기면 내 것만.
        foreach (Player p in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (p != null && !p.IsDead && !p.IsRemoteView && !Mechas.Contains(p)) Mechas.Add(p);
    }
}

/// <summary>기체 하나라도 그 팔에 <b>무기</b>(도구 아님)가 달렸다.</summary>
[Serializable, MovedFrom(false, null, null, "ArmWeaponEquipped")]
public sealed class TutorialCondArmWeaponEquipped : TutorialCondition
{
    public EquipSlotType slot = EquipSlotType.ArmRight;

    public override bool IsMet(TutorialContext ctx)
    {
        for (int i = 0; i < ctx.Mechas.Count; i++)
        {
            EquipmentController eq = ctx.Mechas[i].GetCompo<EquipmentController>();
            if (eq != null && eq.Get(slot) is PlayerWeaponDataSO) return true;
        }
        return false;
    }

    public override string Describe() => $"{slot}에 무기";
}

/// <summary>기체 하나라도 적재함에 탄이 <see cref="minCount"/> 이상(달린 무기에 맞는 탄만 셀 수 있음).</summary>
[Serializable, MovedFrom(false, null, null, "CargoHasAmmo")]
public sealed class TutorialCondCargoHasAmmo : TutorialCondition
{
    [Min(1)] public int minCount = 1;

    [Tooltip("켜면 그 기체 팔 무기에 맞는 탄만 센다.")]
    public bool fitsEquipped = true;

    public override bool IsMet(TutorialContext ctx)
    {
        for (int i = 0; i < ctx.Mechas.Count; i++)
            if (Count(ctx.Mechas[i]) >= minCount) return true;
        return false;
    }

    private int Count(Player mecha)
    {
        InventoryController ic = mecha.GetCompo<InventoryController>();
        Inventory cargo = ic != null ? ic.Inventory : null;
        if (cargo == null) return 0;

        EquipmentController eq = mecha.GetCompo<EquipmentController>();
        PlayerWeaponDataSO left = eq != null ? eq.Get(EquipSlotType.ArmLeft) as PlayerWeaponDataSO : null;
        PlayerWeaponDataSO right = eq != null ? eq.Get(EquipSlotType.ArmRight) as PlayerWeaponDataSO : null;

        int sum = 0;
        for (int i = 0; i < cargo.Capacity; i++)
        {
            ItemStack stack = cargo[i];
            if (stack.IsEmpty) continue;
            AmmoDataSO ammo = stack.Resolve<AmmoDataSO>();
            if (ammo == null) continue;
            if (fitsEquipped && !(left != null && ammo.FitsIn(left)) && !(right != null && ammo.FitsIn(right))) continue;
            sum += stack.count;
        }
        return sum;
    }

    public override string Describe() => $"적재 탄 ≥ {minCount}";
}

/// <summary>필드에 있다(출격함).</summary>
[Serializable, MovedFrom(false, null, null, "InField")]
public sealed class TutorialCondInField : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.InField;
}

/// <summary>
/// 하나라도 맞으면 — "이미 뒤 단계를 해 뒀으면 지나간다"를 만든다(예: 조립기 열기 ∨ 탔음 ∨ 오른팔 장착).
/// 원소도 <c>[SerializeReference]</c> — 인스펙터 드롭다운 그대로.
/// </summary>
[Serializable]
public sealed class TutorialCondAnyOf : TutorialCondition
{
    [SerializeReference] public List<TutorialCondition> any = new();

    public override bool IsMet(TutorialContext ctx)
    {
        for (int i = 0; i < any.Count; i++)
            if (any[i] != null && any[i].IsMet(ctx)) return true;
        return false;
    }

    public override string Describe()
    {
        System.Text.StringBuilder sb = new("any(");
        for (int i = 0; i < any.Count; i++)
        {
            if (i > 0) sb.Append(" | ");
            sb.Append(any[i] != null ? any[i].Describe() : "null");
        }
        return sb.Append(')').ToString();
    }
}

/// <summary>통신 상자의 마지막 글까지 보고 한 번 더 넘겼다(클릭·Enter). 정보만 주는 단계. 화면 상태라 <see cref="TutorialCondAnyOf"/>로 시간과 같이 쓴다.</summary>
[Serializable]
public sealed class TutorialCondAcknowledged : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.Acknowledged;
}

/// <summary>단계가 시작된 지 <see cref="seconds"/>초(일시정지 동안은 안 셈) — 막히지 않게 하는 시간 끝.</summary>
[Serializable]
public sealed class TutorialCondStepTime : TutorialCondition
{
    [Min(0f)] public float seconds = 20f;

    [Tooltip("켜면 필드에 있던 시간만 센다(필드 단계 — 죽고 주둔지에 있는 동안 지나가지 않게).")]
    public bool fieldOnly;

    public override bool IsMet(TutorialContext ctx) => (fieldOnly ? ctx.FieldStepSeconds : ctx.StepSeconds) >= seconds;

    public override string Describe() => fieldOnly ? $"필드 {seconds}초" : $"{seconds}초";
}

/// <summary>카메라가 단계 시작 자리에서 <see cref="distance"/>(유닛) 이상 떨어진 적이 있다 — 지휘 시점 WASD·가장자리 스크롤(탔으면 기체를 따라 움직여도 같다).</summary>
[Serializable]
public sealed class TutorialCondCameraMoved : TutorialCondition
{
    [Min(0.1f)] public float distance = 8f;

    public override bool IsMet(TutorialContext ctx)
    {
        Camera cam = Camera.main;
        if (cam == null) return false;

        Vector2 at = cam.transform.position;
        if (!ctx.HasCameraAtStepStart)
        {
            ctx.CameraAtStepStart = at;
            ctx.HasCameraAtStepStart = true;
            return false;
        }

        return (at - ctx.CameraAtStepStart).sqrMagnitude >= distance * distance;
    }

    public override string Describe() => $"카메라 {distance}";
}

/// <summary>단계가 시작된 뒤 조립기 창(<see cref="PanelAssembly"/>)을 열었다(<see cref="PanelAssembly.OpenCount"/> 증가 — 이전 판·이전 새 게임의 연 기록은 안 셈). 연 것 자체가 목표인 단계.</summary>
[Serializable]
public sealed class TutorialCondAssemblerOpened : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => PanelAssembly.OpenCount > ctx.AssemblerOpensAtStepStart;
}

/// <summary>주둔지에서 기체에 탔다(지휘 → 탑승). 장착·적재는 탄 기체의 인벤토리(Tab)에서.</summary>
[Serializable]
public sealed class TutorialCondBoarded : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => PlayerPilot.LocalMecha != null;
}

/// <summary>안내가 시작된 뒤 탈출했다(<see cref="TutorialProgress.HasExtracted"/> — 탈출 횟수, 결과 창이 결과를 비워도 남는다). 앞 단계에서 미리 탈출했어도 맞는다.</summary>
[Serializable, MovedFrom(false, null, null, "Extracted")]
public sealed class TutorialCondExtracted : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.Profile != null && ctx.Profile.Tutorial.HasExtracted;
}

#region 첫 출격 — TutorialFieldSession 값

/// <summary>
/// 첫 출격 훈련(<see cref="TutorialFieldSession"/>)의 값으로 판정하는 조건의 바탕. 막히지 않게:
/// 필드인데 훈련이 없으면(이미 탈출했거나 만들 수 없음) 맞음, 주둔지면 "이미 탈출했다"일 때만 맞음(죽고 돌아오면 다음 출격에서 다시).
/// </summary>
[Serializable]
public abstract class TutorialCondFieldSessionBase : TutorialCondition
{
    public sealed override bool IsMet(TutorialContext ctx)
    {
        TutorialFieldSession session = TutorialFieldSession.Current;
        if (ctx.InField) return session == null || IsMet(session);
        return ctx.Profile != null && ctx.Profile.Tutorial.HasExtracted;
    }

    protected abstract bool IsMet(TutorialFieldSession session);
}

/// <summary>이 판에서 <see cref="distance"/>만큼 움직였다.</summary>
[Serializable]
public sealed class TutorialCondFieldMoved : TutorialCondFieldSessionBase
{
    [Min(0f)] public float distance = 10f;
    protected override bool IsMet(TutorialFieldSession s) => s.Moved >= distance;
    public override string Describe() => $"이동 {distance}";
}

/// <summary>양팔을 다 쐈다, 또는 적을 맞혔다.</summary>
[Serializable]
public sealed class TutorialCondFieldFired : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => (s.FiredLeft && s.FiredRight) || s.HitEnemy;
    public override string Describe() => "양팔 사격 또는 명중";
}

/// <summary>대시를 한 번 이상.</summary>
[Serializable]
public sealed class TutorialCondFieldDashed : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => s.Dashes > 0;
    public override string Describe() => "대시";
}

/// <summary>훈련조 드론을 다 잡았다(지난 단계라 안 나왔어도 맞음).</summary>
[Serializable]
public sealed class TutorialCondTrainingDronesCleared : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => s.DronesCleared;
    public override string Describe() => "훈련 드론 처치";
}

/// <summary>훈련조 호위의 부위를 떼어 냈다(호위가 먼저 죽어도 맞음).</summary>
[Serializable]
public sealed class TutorialCondTrainingPartBroken : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => s.EscortPartBroken;
    public override string Describe() => "호위 부위 파괴";
}

/// <summary>훈련조 호위를 잡았다.</summary>
[Serializable]
public sealed class TutorialCondTrainingEscortDead : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => s.EscortDead;
    public override string Describe() => "호위 처치";
}

/// <summary>필드에서 적재함에 무언가 들어왔다.</summary>
[Serializable]
public sealed class TutorialCondFieldLootGained : TutorialCondFieldSessionBase
{
    protected override bool IsMet(TutorialFieldSession s) => s.LootGained;
    public override string Describe() => "전리품 적재";
}

#endregion

#region 세 고리 — 주둔지 상태

/// <summary>모두 맞으면.</summary>
[Serializable]
public sealed class TutorialCondAllOf : TutorialCondition
{
    [SerializeReference] public List<TutorialCondition> all = new();

    public override bool IsMet(TutorialContext ctx)
    {
        if (all.Count == 0) return false;
        for (int i = 0; i < all.Count; i++)
            if (all[i] == null || !all[i].IsMet(ctx)) return false;
        return true;
    }

    public override string Describe()
    {
        System.Text.StringBuilder sb = new("all(");
        for (int i = 0; i < all.Count; i++)
        {
            if (i > 0) sb.Append(" & ");
            sb.Append(all[i] != null ? all[i].Describe() : "null");
        }
        return sb.Append(')').ToString();
    }
}

/// <summary>주둔지에 있고 안내 시작 뒤 탈출이 <see cref="extractions"/>번 이상 — "n번째 귀환". 보이기 조건·출격 시간 끝(막히지 않게)에 쓴다.</summary>
[Serializable]
public sealed class TutorialCondReturned : TutorialCondition
{
    [Min(1)] public int extractions = 1;

    public override bool IsMet(TutorialContext ctx) => ctx.InGarrison && ctx.Profile != null && ctx.Profile.Tutorial.Extractions >= extractions;

    public override string Describe() => $"귀환 {extractions}";
}

/// <summary>주둔지에서 채굴기 줄로 캔 것이 창고(센터타워)에 들어왔다(<see cref="BaseState.MinedDelivered"/>, 이 실행 동안).</summary>
[Serializable]
public sealed class TutorialCondMinedToStorage : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.InGarrison && BaseState.Current != null && BaseState.Current.MinedDelivered > 0;

    public override string Describe() => "채굴 → 창고";
}

/// <summary>주둔지에서 연구가 하나라도 걸렸거나 끝났다(진행 중 작업 또는 단계 하나 이상).</summary>
[Serializable]
public sealed class TutorialCondResearchStarted : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx)
    {
        ResearchState research = ctx.InGarrison && BaseState.Current != null ? BaseState.Current.Research : null;
        return research != null && (research.Jobs.Count > 0 || research.Levels.Count > 0);
    }

    public override string Describe() => "연구 시작";
}

/// <summary>주둔지 제작소 하나라도 대기열이나 출고함이 비어 있지 않다(걸었다·만들었다).</summary>
[Serializable]
public sealed class TutorialCondFabricated : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx)
    {
        if (!ctx.InGarrison || BaseState.Current == null) return false;
        foreach (FabricatorState fab in BaseState.Current.Fabricators.Values)
            if (!fab.IsEmpty) return true;
        return false;
    }

    public override string Describe() => "제작";
}

/// <summary>정해진 첫 습격을 치렀다(<see cref="RaidState.firstRaidDone"/> — 이기든 지든). 시계 세움이 풀린 것만으론 안 맞는다(안내를 껐다 켜면 풀린다).</summary>
[Serializable]
public sealed class TutorialCondFirstRaidDone : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.InGarrison && BaseState.Current != null && BaseState.Current.Raid.firstRaidDone;

    public override string Describe() => "첫 습격 끝";
}

/// <summary>필드에 보스가 예고됐거나 내려왔다(<see cref="HiveAlert"/>). 게스트는 호스트 시계를 비춰서 안 맞을 수 있다 — 보이기 조건 전용, 다른 탈출구와 같이 쓴다.</summary>
[Serializable]
public sealed class TutorialCondBossSeen : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx)
        => ctx.InField && HiveAlert.Current != null && (HiveAlert.Current.BossesPending > 0 || HiveAlert.Current.BossesDropped > 0);

    public override string Describe() => "보스 예고";
}

/// <summary>보스를 잡았다 — 이번 판 대기(<see cref="BaseState.PendingBossKills"/>)나 확정 기록(<see cref="BaseState.BossKills"/>).
/// TODO(협동): BaseState는 호스트 기지 하나 — 손님이 잡아도, 호스트가 잡아도 같이 맞는다(누가 잡았는지 안 본다).</summary>
[Serializable]
public sealed class TutorialCondBossKilled : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx)
        => BaseState.Current != null && (BaseState.Current.BossKills.Count > 0 || BaseState.Current.PendingBossKills.Count > 0);

    public override string Describe() => "보스 처치";
}

/// <summary>이 단계 동안 필드에 다녀왔다 — 탈출이든 파괴(죽음)든 지금 주둔지. 필드에서만 보이는 단계를 죽은 뒤에도 조용히 넘긴다.</summary>
[Serializable]
public sealed class TutorialCondBackFromField : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.InGarrison && ctx.WasInFieldThisStep;

    public override string Describe() => "필드 다녀옴";
}

/// <summary>작업장을 썼다 — 단계 시작 뒤 작업장 창을 열었거나(<see cref="PanelWorkshop.OpenCount"/>, 모듈 교체는 즉시라 남는 게 없다) 개량 작업·출고함이 있다.</summary>
[Serializable]
public sealed class TutorialCondWorkshopUsed : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx)
    {
        if (!ctx.InGarrison || BaseState.Current == null) return false;
        if (PanelWorkshop.IsOpenNow || PanelWorkshop.OpenCount > ctx.WorkshopOpensAtStepStart) return true;
        foreach (WorkshopState shop in BaseState.Current.Workshops.Values)
            if (!shop.IsEmpty) return true;
        return false;
    }

    public override string Describe() => "작업장";
}

#endregion
