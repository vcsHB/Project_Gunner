using NUnit.Framework;

/// <summary>하이브 경계 표(<see cref="HiveAlert"/>의 정적 함수). 씬·싱글턴을 건드리지 않는다.</summary>
public class HiveAlertTests
{
    [Test]
    public void Step_RisesEveryStepMsAndCaps()
    {
        Assert.AreEqual(0, HiveAlert.StepAt(0));
        Assert.AreEqual(0, HiveAlert.StepAt(-5));
        Assert.AreEqual(0, HiveAlert.StepAt(HiveAlert.StepMs - 1));
        Assert.AreEqual(1, HiveAlert.StepAt(HiveAlert.StepMs));
        Assert.AreEqual(3, HiveAlert.StepAt(HiveAlert.StepMs * 3 + 10));
        Assert.AreEqual(HiveAlert.MaxStep, HiveAlert.StepAt(HiveAlert.StepMs * HiveAlert.MaxStep));
        Assert.AreEqual(HiveAlert.MaxStep, HiveAlert.StepAt(long.MaxValue / 2));
    }

    [Test]
    public void Step_MaxArrivesWithinPacingWindow()
    {
        // 12~15분엔 3~4단계여야 한다(SPEC 10-4).
        Assert.That(HiveAlert.StepAt(12 * 60_000), Is.InRange(3, 4));
        Assert.That(HiveAlert.StepAt(5 * 60_000), Is.LessThanOrEqualTo(1));
    }

    [Test]
    public void EffectiveThreat_BumpsAndCaps()
    {
        Assert.AreEqual(1, HiveAlert.EffectiveThreat(1, 0, 3));
        Assert.AreEqual(1, HiveAlert.EffectiveThreat(1, 1, 3));
        Assert.AreEqual(2, HiveAlert.EffectiveThreat(1, 2, 3));
        Assert.AreEqual(3, HiveAlert.EffectiveThreat(1, 4, 3));
        Assert.AreEqual(3, HiveAlert.EffectiveThreat(3, 4, 3)); // 상한
        Assert.AreEqual(3, HiveAlert.EffectiveThreat(3, 4, 2)); // 상한이 낮아도 맵 위협 아래로 안 내림
        Assert.AreEqual(5, HiveAlert.EffectiveThreat(4, 4, 9)); // 전체 상한
    }

    [Test]
    public void Waves_GrowWithinCapAndRange()
    {
        for (int s = 0; s <= HiveAlert.MaxStep; s++)
        {
            Assert.That(HiveAlert.WaveSize(s), Is.InRange(4, 20));
            Assert.That(HiveAlert.WaveSize(s), Is.LessThanOrEqualTo(HiveAlert.LiveCapAt(s)));
            Assert.That(HiveAlert.LiveCapAt(s), Is.LessThanOrEqualTo(30));
            if (s == 0) continue;
            Assert.That(HiveAlert.WaveSize(s), Is.GreaterThan(HiveAlert.WaveSize(s - 1)));
            Assert.That(HiveAlert.LiveCapAt(s), Is.GreaterThanOrEqualTo(HiveAlert.LiveCapAt(s - 1)));
            Assert.That(HiveAlert.WaveIntervalMs(s), Is.LessThan(HiveAlert.WaveIntervalMs(s - 1)));
        }

        Assert.That(HiveAlert.FirstWaveMs, Is.LessThan(HiveAlert.StepMs));
    }

    [Test]
    public void TimeLimit_IsMaxStep()
    {
        Assert.AreEqual(HiveAlert.MaxStep, HiveAlert.StepAt(HiveAlert.TimeLimitMs));
        Assert.AreEqual(HiveAlert.MaxStep - 1, HiveAlert.StepAt(HiveAlert.TimeLimitMs - 1));
        Assert.That(HiveAlert.BossDropMs, Is.LessThan(HiveAlert.TimeLimitMs));
        Assert.That(HiveAlert.BossWarnMs, Is.LessThan(HiveAlert.BossDropMs));
    }

    [Test]
    public void ClosedExits_OnePerStepShareLastAtLimit()
    {
        int[] two = { 0, 0, 1, 1, 2 };
        for (int s = 0; s <= HiveAlert.MaxStep; s++) Assert.AreEqual(two[s], HiveAlert.ClosedExitsAt(s, 2), "step " + s);

        for (int count = 1; count <= 6; count++)
        {
            Assert.AreEqual(0, HiveAlert.ClosedExitsAt(0, count));
            Assert.AreEqual(count, HiveAlert.ClosedExitsAt(HiveAlert.MaxStep, count));
            Assert.That(HiveAlert.ClosedExitsAt(HiveAlert.MaxStep - 1, count), Is.LessThan(count), "last exit stays open until the limit");
            for (int s = 1; s <= HiveAlert.MaxStep; s++)
                Assert.That(HiveAlert.ClosedExitsAt(s, count), Is.GreaterThanOrEqualTo(HiveAlert.ClosedExitsAt(s - 1, count)));
        }

        Assert.AreEqual(0, HiveAlert.ClosedExitsAt(HiveAlert.MaxStep, 0));
    }

    [Test]
    public void ExitCloseOrder_DeterministicPermutation()
    {
        for (int seed = -3; seed < 40; seed++)
        {
            int[] a = HiveAlert.ExitCloseOrder(seed, 5);
            int[] b = HiveAlert.ExitCloseOrder(seed, 5);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3, 4 }, a);
        }

        bool differs = false;
        int[] first = HiveAlert.ExitCloseOrder(1, 2);
        for (int seed = 2; seed < 20 && !differs; seed++) differs = HiveAlert.ExitCloseOrder(seed, 2)[0] != first[0];
        Assert.IsTrue(differs, "seed should change which exit closes first");
        Assert.AreEqual(0, HiveAlert.ExitCloseOrder(7, 0).Length);
    }

    [Test]
    public void BossCount_ScalesWithMapArea()
    {
        Assert.AreEqual(1, HiveAlert.BossCountFor(160, 120));
        Assert.AreEqual(1, HiveAlert.BossCountFor(0, 0));
        Assert.AreEqual(2, HiveAlert.BossCountFor(200, 160));
        Assert.AreEqual(HiveAlert.MaxBosses, HiveAlert.BossCountFor(1000, 1000));
    }

    [Test]
    public void IsExitOpen_FollowsCloseOrderAndReopen()
    {
        int[] order = { 2, 0, 1 };
        var none = new System.Collections.Generic.HashSet<int>();
        for (int i = 0; i < 3; i++) Assert.IsTrue(HiveAlert.IsExitOpen(0, i, order, none), "step 0 all open");

        // 닫힌 개수만큼 순서 앞에서부터 닫힌다
        for (int s = 0; s <= HiveAlert.MaxStep; s++)
        {
            int closed = HiveAlert.ClosedExitsAt(s, order.Length);
            for (int k = 0; k < order.Length; k++)
                Assert.AreEqual(k >= closed, HiveAlert.IsExitOpen(s, order[k], order, none), "step " + s + " order " + k);
        }

        // 시간 끝 — 다 닫혔다가 신호기로 연 것만 열림
        var reopened = new System.Collections.Generic.HashSet<int> { 0 };
        Assert.IsTrue(HiveAlert.IsExitOpen(HiveAlert.MaxStep, 0, order, reopened));
        Assert.IsFalse(HiveAlert.IsExitOpen(HiveAlert.MaxStep, 1, order, reopened));
        Assert.IsFalse(HiveAlert.IsExitOpen(HiveAlert.MaxStep, 2, order, reopened));

        // 순서 없음(경계 꺼짐·탈출구 정보 없음) = 열림
        Assert.IsTrue(HiveAlert.IsExitOpen(HiveAlert.MaxStep, 0, null, null));
        Assert.IsFalse(HiveAlert.IsExitOpen(HiveAlert.MaxStep, 2, order, null));
    }
}
