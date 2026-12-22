using NUnit.Framework;

/// <summary>무한 연구 — 비용 증가(<see cref="TechNodeSO.RepeatCost"/>)와 마지막 단계 너머(<see cref="TechNodeSO.GetLevel"/>).</summary>
public class TechRepeatTests
{
    [TestCase(80, 0, 80)]
    [TestCase(80, 1, 120)]
    [TestCase(80, 3, 270)]
    [TestCase(3, 1, 5)]
    [TestCase(3, 3, 12)]
    [TestCase(1, 1, 2)]
    public void RepeatCost_GrowsByHalf_RoundedUp(int baseCount, int steps, int expected)
        => Assert.AreEqual(expected, TechNodeSO.RepeatCost(baseCount, steps));

    [Test]
    public void RepeatCost_DoesNotOverflow()
        => Assert.AreEqual(int.MaxValue, TechNodeSO.RepeatCost(1000, 200));

    [Test]
    public void RepeatableNodes_GiveLevelsPastLast_OthersStop()
    {
        foreach (TechNodeSO node in TechNodeSO.All)
        {
            TechLevel past = node.GetLevel(node.MaxLevel + 5);
            if (!node.IsRepeatable)
            {
                Assert.IsNull(past, node.name);
                Assert.IsTrue(node.IsMaxed(node.MaxLevel), node.name);
                continue;
            }

            Assert.IsNotNull(past, node.name);
            Assert.IsFalse(node.IsMaxed(999), node.name);
            TechLevel last = node.GetLevel(node.MaxLevel);
            Assert.AreSame(last.effects, past.effects, "효과는 마지막 단계 그대로");
            for (int i = 0; i < last.cost.Count; i++)
                Assert.AreEqual(TechNodeSO.RepeatCost(last.cost[i].count, 5), past.cost[i].count);
        }
    }
}
