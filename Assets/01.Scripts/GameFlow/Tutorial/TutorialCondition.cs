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
            if (p != null && !p.IsDead && !Mechas.Contains(p)) Mechas.Add(p);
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

/// <summary>단계가 시작된 뒤 탈출했다(<see cref="TutorialProgress.ExtractedSinceStep"/> — 탈출 횟수, 결과 창이 결과를 비워도 남는다).</summary>
[Serializable, MovedFrom(false, null, null, "Extracted")]
public sealed class TutorialCondExtracted : TutorialCondition
{
    public override bool IsMet(TutorialContext ctx) => ctx.Profile != null && ctx.Profile.Tutorial.ExtractedSinceStep;
}
