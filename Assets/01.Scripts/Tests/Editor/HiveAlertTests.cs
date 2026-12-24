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
    public void Waves_MonotonicAndWithinCap()
    {
        for (int s = 1; s <= HiveAlert.MaxStep; s++)
        {
            Assert.That(HiveAlert.WaveSize(s), Is.GreaterThan(0));
            Assert.That(HiveAlert.WaveSize(s), Is.LessThanOrEqualTo(HiveAlert.LiveCapAt(s)));
            Assert.That(HiveAlert.LiveCapAt(s), Is.GreaterThanOrEqualTo(HiveAlert.LiveCapAt(s - 1)));
            if (s > 1) Assert.That(HiveAlert.WaveIntervalMs(s), Is.LessThan(HiveAlert.WaveIntervalMs(s - 1)));
        }

        Assert.AreEqual(0, HiveAlert.WaveSize(0));
        Assert.AreEqual(0, HiveAlert.LiveCapAt(0));
    }
}
