using NUnit.Framework;

/// <summary>지역 위협 등급(<see cref="RegionThreat"/>)·탐사 기록(<see cref="RegionRecord"/>). 씬·싱글턴을 건드리지 않는다.</summary>
public class RegionTests
{
    [Test]
    public void Threat_SameInputsSameValue()
    {
        for (int r = 1; r <= 6; r++)
        for (long p = 0; p < 50; p++)
            Assert.AreEqual(RegionThreat.Of(1234, r, p), RegionThreat.Of(1234, r, p));
    }

    [Test]
    public void Threat_InRangeAndRespectsCap()
    {
        for (long p = 0; p < 2000; p++)
        {
            int t = RegionThreat.Of(99, 3, p);
            Assert.That(t, Is.InRange(RegionThreat.Min, RegionThreat.Max));
            Assert.That(RegionThreat.Of(99, 3, p, 2), Is.LessThanOrEqualTo(2));
            Assert.AreEqual(1, RegionThreat.Of(99, 3, p, 1));
        }
    }

    [Test]
    public void Threat_DistributionRoughly_45_40_15()
    {
        int[] counts = new int[4];
        const int N = 20000;
        for (long p = 0; p < N; p++) counts[RegionThreat.Of(7, 1, p)]++;

        Assert.That(counts[1] / (float)N, Is.InRange(0.41f, 0.49f));
        Assert.That(counts[2] / (float)N, Is.InRange(0.36f, 0.44f));
        Assert.That(counts[3] / (float)N, Is.InRange(0.12f, 0.18f));
    }

    [Test]
    public void Threat_ChangesAcrossPeriodsAndRegions()
    {
        bool differsByPeriod = false, differsByRegion = false;
        for (long p = 0; p < 30; p++)
        {
            if (RegionThreat.Of(5, 1, p) != RegionThreat.Of(5, 1, p + 1)) differsByPeriod = true;
            if (RegionThreat.Of(5, 1, p) != RegionThreat.Of(5, 2, p)) differsByRegion = true;
        }

        Assert.IsTrue(differsByPeriod);
        Assert.IsTrue(differsByRegion);
    }

    [Test]
    public void Period_Boundaries()
    {
        Assert.AreEqual(0, RegionThreat.PeriodOf(RegionThreat.PeriodMs - 1));
        Assert.AreEqual(1, RegionThreat.PeriodOf(RegionThreat.PeriodMs));
        Assert.AreEqual(RegionThreat.PeriodMs * 2, RegionThreat.NextChangeMs(RegionThreat.PeriodMs + 5));
    }

    [TestCase(1, 1, 1)] [TestCase(1, 2, 2)] [TestCase(1, 3, 2)]
    [TestCase(3, 1, 3)] [TestCase(3, 2, 5)] [TestCase(3, 3, 6)]
    [TestCase(4, 2, 6)] [TestCase(4, 3, 8)]
    public void EnemyCount_ByThreat(int baseCount, int threat, int expected)
        => Assert.AreEqual(expected, RegionThreat.EnemyCount(baseCount, threat));

    [Test]
    public void SalvageTier_ClampedTo3()
    {
        Assert.AreEqual(1, RegionThreat.SalvageTier(1, 1));
        Assert.AreEqual(3, RegionThreat.SalvageTier(1, 3));
        Assert.AreEqual(3, RegionThreat.SalvageTier(2, 3));
    }

    [Test]
    public void Record_MarkCountsOnlyCountedCellsOnce()
    {
        RegionRecord record = new() { regionId = 1, width = 10, height = 7 };
        for (int i = 0; i < (70 + 31) / 32; i++) record.seen.Add(0);

        Assert.IsTrue(record.Mark(0, true));
        Assert.IsFalse(record.Mark(0, true));
        Assert.IsTrue(record.Mark(33, false));
        Assert.IsTrue(record.Mark(69, true));
        Assert.IsFalse(record.Mark(70, true)); // 밖

        Assert.IsTrue(record.IsSeen(0) && record.IsSeen(33) && record.IsSeen(69));
        Assert.IsFalse(record.IsSeen(1));
        Assert.AreEqual(2, record.seenCount);
    }

    [Test]
    public void Record_Bit31Works()
    {
        RegionRecord record = new();
        record.seen.Add(0);
        Assert.IsTrue(record.Mark(31, true));
        Assert.IsTrue(record.IsSeen(31));
        Assert.IsFalse(record.IsSeen(30));
    }
}
