using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>이번 출격에 실은 지원 하나 — 낸 값을 들고 있다가 안 쓰면 돌려준다.</summary>
[Serializable]
public sealed class SupportCharge
{
    public int type;
    public bool used;
    public List<ItemStack> paid = new();
}

/// <summary>
/// 출격 지원 — 담기(주둔지) · 싣기(출격 때 값 냄) · 부르기(필드, <see cref="SupportCaller"/>) · 환불(돌아올 때).
///
/// | 때 | 하는 일 |
/// |---|---|
/// | 행성 지도 "지원" 탭 | <see cref="PlayerProfile.SupportPicks"/>에 담는다(칸 <see cref="Slots"/>, 같은 것 여럿 OK). 저장됨 |
/// | 출격(<see cref="PlayerPilot.LeaveScene"/> startsRun) | <see cref="Load"/> — 담은 것마다 기지 창고에서 값을 내고 <see cref="PlayerProfile.SupportLoaded"/>에. 모자라면 그것만 빠진다 |
/// | 필드 | <see cref="SupportCaller.Request"/> → used |
/// | 돌아옴(판 끝) | <see cref="RefundUnused"/> — 안 쓴 것의 낸 값을 돌려준다(파괴돼도 — 물자는 기지를 떠나지 않았다) |
///
/// 출격 중에 끄면 실은 것은 잃는다(출격 기체와 같은 규칙 — 저장은 담은 것만).
/// </summary>
public static class SupportService
{
    public const int Slots = 2;
    public const string ResourcesFolder = "Support";

    private static List<SupportDataSO> s_all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_all = null;

    /// <summary>전부(Id 순).</summary>
    public static IReadOnlyList<SupportDataSO> All
    {
        get
        {
            if (s_all == null)
            {
                s_all = new List<SupportDataSO>(Resources.LoadAll<SupportDataSO>(ResourcesFolder));
                s_all.Sort((a, b) => a.Id.CompareTo(b.Id));
            }

            return s_all;
        }
    }

    public static SupportDataSO Find(int id)
    {
        IReadOnlyList<SupportDataSO> all = All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].Id == id) return all[i];
        return null;
    }

    /// <summary>컨소시엄 평판 할인(‰) — 평판 1당 2‰, 최대 200(20%).</summary>
    public static int DiscountPermille
    {
        get
        {
            ContractState contracts = BaseState.Current != null ? BaseState.Current.Contracts : null;
            return DiscountFor(contracts != null ? contracts.Reputation(ContractFactionType.Consortium) : 0);
        }
    }

    public static int DiscountFor(int consortiumReputation) => Mathf.Clamp(consortiumReputation, 0, ContractState.ReputationMax) * 2;

    /// <summary>할인 건 개수 — 내림, 1 아래로는 안 내려간다.</summary>
    public static int Discounted(int count, int discountPermille) => Math.Max(1, count * (1000 - discountPermille) / 1000);

    /// <summary>할인을 건 값(정수, 1 아래로는 안 내려간다).</summary>
    public static void CostOf(SupportDataSO data, int discountPermille, List<ItemStack> into)
    {
        into.Clear();
        if (data == null) return;

        for (int i = 0; i < data.Cost.Count; i++)
        {
            ItemAmount a = data.Cost[i];
            if (!a.IsValid) continue;
            into.Add(new ItemStack(a.item.Id, Discounted(a.count, discountPermille)));
        }
    }

    public static string CostText(SupportDataSO data, int discountPermille)
    {
        List<ItemStack> cost = new();
        CostOf(data, discountPermille, cost);

        StringBuilder sb = new();
        for (int i = 0; i < cost.Count; i++)
        {
            if (i > 0) sb.Append(" · ");
            ItemDataSO item = ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(cost[i].itemId, out ItemDataSO d) ? d : null;
            sb.Append(item != null ? item.DisplayName : "?").Append(" ×").Append(cost[i].count);
        }

        return cost.Count == 0 ? "-" : sb.ToString();
    }

    #region 담기

    public static bool AddPick(PlayerProfile profile, SupportType type)
    {
        if (profile == null || type == SupportType.None || profile.SupportPicks.Count >= Slots) return false;
        profile.SupportPicks.Add((int)type);
        return true;
    }

    public static bool RemovePick(PlayerProfile profile, SupportType type)
        => profile != null && profile.SupportPicks.Remove((int)type);

    public static int CountPicked(PlayerProfile profile, SupportType type)
    {
        if (profile == null) return 0;
        int n = 0;
        for (int i = 0; i < profile.SupportPicks.Count; i++)
            if (profile.SupportPicks[i] == (int)type) n++;
        return n;
    }

    #endregion

    #region 싣기·환불

    /// <summary>출격 — 담은 것마다 값을 내고 싣는다. 지난 판에 남은 것이 있으면 먼저 돌려준다.</summary>
    public static void Load(PlayerProfile profile)
    {
        if (profile == null) return;
        RefundUnused(profile);

        CostWallet wallet = StorageRoute.WalletOf(profile);
        int discount = DiscountPermille;
        List<ItemStack> cost = new();

        for (int i = 0; i < profile.SupportPicks.Count; i++)
        {
            SupportDataSO data = Find(profile.SupportPicks[i]);
            if (data == null) continue;

            CostOf(data, discount, cost);
            if (!wallet.CanAfford(cost))
            {
                Toast.Warn(Localization.Format("support.short", "물자가 모자라 {0}을(를) 싣지 못했습니다", data.DisplayName));
                continue;
            }

            SupportCharge charge = new() { type = data.Id };
            for (int k = 0; k < cost.Count; k++)
            {
                wallet.Remove(cost[k].itemId, cost[k].count);
                charge.paid.Add(cost[k]);
            }

            profile.SupportLoaded.Add(charge);
        }
    }

    /// <summary>안 쓴 것의 값을 돌려주고 비운다.</summary>
    public static void RefundUnused(PlayerProfile profile)
    {
        if (profile == null || profile.SupportLoaded.Count == 0) return;

        CostWallet wallet = StorageRoute.WalletOf(profile);
        for (int i = 0; i < profile.SupportLoaded.Count; i++)
        {
            SupportCharge charge = profile.SupportLoaded[i];
            if (charge.used) continue;

            for (int k = 0; k < charge.paid.Count; k++)
            {
                ItemStack left = wallet.Refund(charge.paid[k].itemId, charge.paid[k].count);
                if (!left.IsEmpty) Debug.LogWarning($"[SupportService] 환불이 넘쳤다 — {left.itemId} ×{left.count}");
            }
        }

        profile.SupportLoaded.Clear();
    }

    #endregion
}
