using NUnit.Framework;

/// <summary>출격 지원 — 컨소시엄 할인·담기 칸. 창고·씬은 안 건드린다.</summary>
public class SupportTests
{
    [Test]
    public void Discount_FollowsConsortiumReputation()
    {
        Assert.AreEqual(0, SupportService.DiscountFor(-50));
        Assert.AreEqual(0, SupportService.DiscountFor(0));
        Assert.AreEqual(100, SupportService.DiscountFor(50));
        Assert.AreEqual(200, SupportService.DiscountFor(100));
        Assert.AreEqual(200, SupportService.DiscountFor(500));
    }

    [Test]
    public void Discounted_RoundsDownButNeverZero()
    {
        Assert.AreEqual(20, SupportService.Discounted(20, 0));
        Assert.AreEqual(16, SupportService.Discounted(20, 200));
        Assert.AreEqual(2, SupportService.Discounted(3, 200));
        Assert.AreEqual(1, SupportService.Discounted(1, 200));
    }

    [Test]
    public void Picks_LimitedToSlots()
    {
        PlayerProfile profile = new();
        Assert.IsTrue(SupportService.AddPick(profile, SupportType.Artillery));
        Assert.IsTrue(SupportService.AddPick(profile, SupportType.Artillery));
        Assert.IsFalse(SupportService.AddPick(profile, SupportType.SupplyDrop));
        Assert.IsFalse(SupportService.AddPick(profile, SupportType.None));
        Assert.AreEqual(2, SupportService.CountPicked(profile, SupportType.Artillery));
        Assert.IsTrue(SupportService.RemovePick(profile, SupportType.Artillery));
        Assert.AreEqual(1, profile.SupportPicks.Count);
    }
}
