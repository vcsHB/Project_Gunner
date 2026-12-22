using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>의뢰 판정(<see cref="ContractState"/>) — 메인 자동 받기·칸 수·분기 닫힘·평판 범위·잡다한 것 굴림. SO는 메모리에만 만든다.</summary>
public class ContractTests
{
    private readonly List<ContractDataSO> _made = new();

    [TearDown]
    public void TearDown()
    {
        foreach (ContractDataSO c in _made) Object.DestroyImmediate(c);
        _made.Clear();
    }

    private ContractDataSO Make(int id, ContractKindType kind, ContractFactionType faction = ContractFactionType.Frontier,
        int requires = 0, int group = 0, int rep = 10, int penalty = 0, int region = 1)
    {
        ContractDataSO c = ScriptableObject.CreateInstance<ContractDataSO>();
        Set(c, "_id", id);
        Set(c, "_kind", kind);
        Set(c, "_faction", faction);
        Set(c, "_requiresId", requires);
        Set(c, "_branchGroup", group);
        Set(c, "_reputation", rep);
        Set(c, "_rivalPenalty", penalty);
        Set(c, "_regionId", region);
        _made.Add(c);
        return c;
    }

    private static void Set(object o, string field, object value) =>
        typeof(ContractDataSO).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, value);

    private static readonly List<int> Open = new() { 1 };

    [Test]
    public void Main_AutoActive_InOrder_NotAbandonable()
    {
        ContractDataSO m1 = Make(1, ContractKindType.Main), m2 = Make(2, ContractKindType.Main, requires: 1);
        List<ContractDataSO> all = new() { m1, m2 };
        ContractState s = new();

        s.Sync(all, 0, Open);
        Assert.IsTrue(s.IsActive(1));
        Assert.IsFalse(s.IsActive(2));
        Assert.IsFalse(s.Abandon(m1));

        s.Complete(all, m1);
        s.Sync(all, 0, Open);
        Assert.IsTrue(s.IsActive(2));
        Assert.IsTrue(s.IsCompleted(1));
    }

    [Test]
    public void Accept_CapsAtThree()
    {
        List<ContractDataSO> all = new();
        for (int i = 1; i <= 5; i++) all.Add(Make(i, ContractKindType.Branch));
        ContractState s = new();

        for (int i = 0; i < 3; i++) Assert.IsTrue(s.Accept(all, all[i], 1));
        Assert.IsFalse(s.Accept(all, all[3], 1));
        Assert.IsNotNull(s.AcceptBlockReason(all, all[3]));
        Assert.IsFalse(s.Accept(all, all[0], 1), "같은 의뢰 두 번");
    }

    [Test]
    public void Branch_OneOfGroup_ClosesRival_ReputationMoves()
    {
        ContractDataSO a = Make(1, ContractKindType.Branch, ContractFactionType.Frontier, group: 7, rep: 15, penalty: 10);
        ContractDataSO b = Make(2, ContractKindType.Branch, ContractFactionType.Consortium, group: 7);
        List<ContractDataSO> all = new() { a, b };
        ContractState s = new();
        List<ContractDataSO> offers = new();

        s.Offers(all, 0, 1, offers);
        Assert.AreEqual(2, offers.Count);

        Assert.IsTrue(s.Accept(all, a, 1));
        s.Offers(all, 0, 1, offers);
        Assert.AreEqual(0, offers.Count, "묶음이 잡히면 맞수 의뢰는 안 보인다");
        Assert.IsFalse(s.Accept(all, b, 1));

        (int giver, int rival) = s.Complete(all, a);
        Assert.AreEqual(15, giver);
        Assert.AreEqual(-10, rival);
        Assert.AreEqual(15, s.Reputation(ContractFactionType.Frontier));
        Assert.AreEqual(-10, s.Reputation(ContractFactionType.Consortium));
        Assert.IsTrue(s.IsCompleted(2), "맞수 의뢰는 닫힌다");
    }

    [Test]
    public void Reputation_Clamped()
    {
        ContractState s = new();
        Assert.AreEqual(100, s.AddReputation(ContractFactionType.Frontier, 250));
        Assert.AreEqual(0, s.AddReputation(ContractFactionType.Frontier, 5));
        Assert.AreEqual(-200, s.AddReputation(ContractFactionType.Frontier, -500));
        Assert.AreEqual(-100, s.Reputation(ContractFactionType.Frontier));
        Assert.AreEqual(0, s.AddReputation(ContractFactionType.None, 5));
    }

    [Test]
    public void Misc_StableWithinPeriod_DoneHiddenUntilNextPeriod()
    {
        List<ContractDataSO> all = new();
        for (int i = 1; i <= 8; i++) all.Add(Make(i, ContractKindType.Misc));
        ContractState s = new();
        List<ContractDataSO> first = new(), again = new();

        s.Sync(all, 5, Open);
        s.Offers(all, 5, 42, first);
        s.Offers(all, 5, 42, again);
        Assert.AreEqual(ContractState.MiscOffers, first.Count);
        CollectionAssert.AreEqual(first, again);

        ContractDataSO done = first[0];
        s.Accept(all, done, 1);
        s.Complete(all, done);
        s.Offers(all, 5, 42, again);
        CollectionAssert.DoesNotContain(again, done);
        Assert.IsFalse(s.IsCompleted(done.Id), "잡다한 것은 영구 완료로 남지 않는다");

        s.Sync(all, 6, Open);
        Assert.AreEqual(0, s.miscDone.Count);
    }

    [Test]
    public void ResolveRegion_FixedOrSeeded()
    {
        ContractDataSO fixedRegion = Make(1, ContractKindType.Misc, region: 3);
        ContractDataSO any = Make(2, ContractKindType.Misc, region: 0);
        List<int> open = new() { 1, 4, 5 };

        Assert.AreEqual(3, ContractState.ResolveRegion(fixedRegion, 9, 2, open));
        int r = ContractState.ResolveRegion(any, 9, 2, open);
        CollectionAssert.Contains(open, r);
        Assert.AreEqual(r, ContractState.ResolveRegion(any, 9, 2, open));
    }
}
