using System;
using System.Collections.Generic;

/// <summary>받은 의뢰 하나. <see cref="progress"/>·<see cref="met"/>는 판마다 처음부터(탐사도는 기록에서 다시 읽는다).</summary>
[Serializable]
public sealed class ActiveContract
{
    public int contractId;

    /// <summary>받을 때 정한 지역(틀의 지역이 0이면 굴린 것).</summary>
    public int regionId;

    /// <summary>표시용 진행 — 천분율 또는 개수.</summary>
    public int progress;

    /// <summary>목표를 채웠고 탈출을 기다린다(<see cref="ContractDataSO.RequiresExtraction"/>).</summary>
    public bool met;
}

/// <summary>
/// 의뢰·평판 — 기지 것(협동에서 함께). 판정은 여기, 보상 지급·로그는 <see cref="ContractService"/>, 필드 진행은 <see cref="ContractTracker"/>.
/// 메인은 열리면 저절로 받은 상태(칸 하나 차지, 포기 불가). 잡다한 것은 위협 주기(<see cref="RegionThreat.PeriodOf"/>)마다 시드로 굴린다 — 제안 목록은 저장 안 함.
/// </summary>
[Serializable]
public sealed class ContractState
{
    public const int MaxActive = 3;
    public const int MiscOffers = 3;
    public const int ReputationMin = -100;
    public const int ReputationMax = 100;

    public List<ActiveContract> active = new();

    /// <summary>끝낸 메인·분기 + 맞수에게 넘어가 닫힌 분기.</summary>
    public List<int> completed = new();

    /// <summary>인덱스 = <see cref="ContractFactionType"/> 값.</summary>
    public List<int> reputation = new();

    /// <summary><see cref="miscDone"/>이 가리키는 주기. 바뀌면 비운다.</summary>
    public long miscPeriod;
    public List<int> miscDone = new();

    #region 조회

    public ActiveContract Find(int contractId)
    {
        for (int i = 0; i < active.Count; i++)
            if (active[i].contractId == contractId) return active[i];
        return null;
    }

    public bool IsActive(int contractId) => Find(contractId) != null;
    public bool IsCompleted(int contractId) => completed.Contains(contractId);

    public int Reputation(ContractFactionType faction)
    {
        int i = (int)faction;
        return i > 0 && i < reputation.Count ? reputation[i] : 0;
    }

    public int AddReputation(ContractFactionType faction, int delta)
    {
        int i = (int)faction;
        if (i <= 0 || delta == 0) return 0;
        while (reputation.Count < ContractFactionTypeExtensions.Count) reputation.Add(0);

        int before = reputation[i];
        reputation[i] = Math.Clamp(before + delta, ReputationMin, ReputationMax);
        return reputation[i] - before;
    }

    private bool Unlocked(ContractDataSO c) => c.RequiresId <= 0 || IsCompleted(c.RequiresId);

    private bool GroupTaken(IReadOnlyList<ContractDataSO> all, ContractDataSO c)
    {
        if (c.BranchGroup == 0) return false;
        for (int i = 0; i < all.Count; i++)
        {
            ContractDataSO other = all[i];
            if (other == null || other == c || other.BranchGroup != c.BranchGroup) continue;
            if (IsActive(other.Id) || IsCompleted(other.Id)) return true;
        }
        return false;
    }

    #endregion

    #region 주기·메인

    /// <summary>주기가 바뀌었으면 잡다한 것 기록을 비우고, 열린 메인을 받은 상태로 둔다. 화면을 열 때·출격 때 부른다.</summary>
    public void Sync(IReadOnlyList<ContractDataSO> all, long period, IReadOnlyList<int> openRegions)
    {
        if (miscPeriod != period)
        {
            miscPeriod = period;
            miscDone.Clear();
        }

        for (int i = 0; i < all.Count; i++)
        {
            ContractDataSO c = all[i];
            if (c == null || c.Kind != ContractKindType.Main || IsCompleted(c.Id) || IsActive(c.Id) || !Unlocked(c)) continue;

            // 메인은 맨 위. 칸이 다 차 있어도 넣는다(잠깐 넷).
            active.Insert(0, new ActiveContract { contractId = c.Id, regionId = ResolveRegion(c, 0, 0, openRegions) });
            break;
        }
    }

    /// <summary>지금 받을 수 있는 것 — 분기(묶음 안 잡힘) + 이번 주기 잡다한 것. 메인은 제안하지 않는다.</summary>
    public void Offers(IReadOnlyList<ContractDataSO> all, long period, int seed, List<ContractDataSO> into)
    {
        into.Clear();

        for (int i = 0; i < all.Count; i++)
        {
            ContractDataSO c = all[i];
            if (c == null || c.Kind != ContractKindType.Branch) continue;
            if (IsActive(c.Id) || IsCompleted(c.Id) || !Unlocked(c) || GroupTaken(all, c)) continue;
            into.Add(c);
        }

        RollMisc(all, period, seed, into);
    }

    /// <summary>이번 주기의 잡다한 것 — 틀 중 <see cref="MiscOffers"/>개를 시드로. 받은 것·이번 주기에 끝낸 것은 뺀다.</summary>
    private void RollMisc(IReadOnlyList<ContractDataSO> all, long period, int seed, List<ContractDataSO> into)
    {
        List<ContractDataSO> pool = new();
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].Kind == ContractKindType.Misc && Unlocked(all[i])) pool.Add(all[i]);

        SeededRandomSource random = new(MiscSeed(seed, period));
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = random.Range(0, i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int picked = 0;
        for (int i = 0; i < pool.Count && picked < MiscOffers; i++, picked++)
        {
            ContractDataSO c = pool[i];
            if (IsActive(c.Id) || (miscPeriod == period && miscDone.Contains(c.Id))) continue;
            into.Add(c);
        }
    }

    private static int MiscSeed(int seed, long period) => unchecked(seed * 486187739 + (int)period * 16777619 + 0x5A17);

    /// <summary>틀의 지역. 0이면 열린 지역 중 시드로(주기·의뢰마다 같은 답).</summary>
    public static int ResolveRegion(ContractDataSO c, int seed, long period, IReadOnlyList<int> openRegions)
    {
        if (c.RegionId > 0 || openRegions == null || openRegions.Count == 0) return c.RegionId;
        SeededRandomSource random = new(unchecked(MiscSeed(seed, period) ^ (c.Id * 92821)));
        return openRegions[random.Range(0, openRegions.Count)];
    }

    #endregion

    #region 받기·포기·끝

    /// <summary>못 받는 이유. 받을 수 있으면 null.</summary>
    public string AcceptBlockReason(IReadOnlyList<ContractDataSO> all, ContractDataSO c)
    {
        if (c == null) return "";
        if (c.Kind == ContractKindType.Main) return Localization.Get("contract.block.main", "메인 의뢰는 저절로 받습니다");
        if (IsActive(c.Id)) return Localization.Get("contract.block.active", "이미 받은 의뢰입니다");
        if (IsCompleted(c.Id) || GroupTaken(all, c)) return Localization.Get("contract.block.closed", "닫힌 의뢰입니다");
        if (!Unlocked(c)) return Localization.Get("contract.block.locked", "아직 열리지 않았습니다");
        if (active.Count >= MaxActive) return Localization.Format("contract.block.full", "의뢰는 {0}개까지 받을 수 있습니다", MaxActive);
        return null;
    }

    public bool Accept(IReadOnlyList<ContractDataSO> all, ContractDataSO c, int regionId)
    {
        if (AcceptBlockReason(all, c) != null) return false;
        active.Add(new ActiveContract { contractId = c.Id, regionId = regionId });
        return true;
    }

    public bool Abandon(ContractDataSO c)
    {
        if (c == null || c.Kind == ContractKindType.Main) return false;
        ActiveContract a = Find(c.Id);
        return a != null && active.Remove(a);
    }

    /// <summary>끝낸다 — 목록에서 빼고, 기록·평판을 남긴다. 보상 지급은 부르는 쪽. 준 세력·맞수 평판 변화를 돌려준다.</summary>
    public (int giver, int rival) Complete(IReadOnlyList<ContractDataSO> all, ContractDataSO c)
    {
        ActiveContract a = Find(c.Id);
        if (a != null) active.Remove(a);

        if (c.Kind == ContractKindType.Misc)
        {
            if (!miscDone.Contains(c.Id)) miscDone.Add(c.Id);
        }
        else if (!completed.Contains(c.Id))
        {
            completed.Add(c.Id);
        }

        // 분기 — 같은 묶음 나머지는 닫는다(받아 둔 것도 뺀다).
        if (c.BranchGroup != 0)
        {
            for (int i = 0; i < all.Count; i++)
            {
                ContractDataSO other = all[i];
                if (other == null || other == c || other.BranchGroup != c.BranchGroup) continue;
                ActiveContract taken = Find(other.Id);
                if (taken != null) active.Remove(taken);
                if (!completed.Contains(other.Id)) completed.Add(other.Id);
            }
        }

        int giver = AddReputation(c.Faction, c.Reputation);
        int rival = c.RivalPenalty > 0 ? AddReputation(c.Faction.Rival(), -c.RivalPenalty) : 0;
        return (giver, rival);
    }

    #endregion
}

public sealed partial class BaseState
{
    public ContractState Contracts { get; private set; } = new();
}
