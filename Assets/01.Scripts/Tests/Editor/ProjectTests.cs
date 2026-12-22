using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>대형 프로젝트 상태(<see cref="ProjectState"/>)와 위협 상한 확장(<see cref="RegionThreat"/>).</summary>
public class ProjectTests
{
    private static ProjectDataSO MakeGate()
    {
        ProjectDataSO so = ScriptableObject.CreateInstance<ProjectDataSO>();
        var stages = (List<ProjectStage>)typeof(ProjectDataSO)
            .GetField("_stages", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(so);
        typeof(ProjectDataSO).GetField("_id", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(so, 1);
        stages.Add(new ProjectStage { seconds = 60, effect = ProjectEffectType.ThreatCap, value = 1 });
        stages.Add(new ProjectStage { seconds = 60, effect = ProjectEffectType.RevealRegion, value = 2 });
        stages.Add(new ProjectStage { seconds = 60, effect = ProjectEffectType.ThreatCap, value = 1 });
        stages.Add(new ProjectStage { seconds = 60, effect = ProjectEffectType.FinalRegion, value = 6 });
        return so;
    }

    [Test]
    public void Stage_CompletesLazily_AtEndTime()
    {
        ProjectState st = new();
        Assert.IsTrue(st.Begin(1, 4, 60, 1000));
        Assert.IsFalse(st.Begin(1, 4, 60, 1000), "짓는 중에는 다음 단계를 못 시작");
        Assert.IsFalse(st.Settle(1000 + 59_999));
        Assert.AreEqual(0, st.StageOf(1));
        Assert.IsTrue(st.Settle(1000 + 60_000));
        Assert.AreEqual(1, st.StageOf(1));
        Assert.IsFalse(st.Find(1).building);
    }

    [Test]
    public void Stage_CannotPassLast()
    {
        ProjectState st = new();
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(st.Begin(1, 2, 1, 0));
            st.Settle(long.MaxValue);
        }

        Assert.IsFalse(st.Begin(1, 2, 1, 0));
        Assert.AreEqual(2, st.StageOf(1));
    }

    [Test]
    public void Effects_SumOnlyFinishedStages()
    {
        ProjectDataSO gate = MakeGate();
        var all = new List<ProjectDataSO> { gate };
        ProjectState st = new();
        Assert.IsTrue(ProjectState.IsGated(all, 2));
        Assert.IsTrue(ProjectState.IsGated(all, 6));
        Assert.IsFalse(ProjectState.IsGated(all, 1));

        st.Begin(1, 4, 1, 0);
        Assert.AreEqual(0, st.SumEffect(all, ProjectEffectType.ThreatCap), "짓는 중은 아직");
        st.Settle(10_000);
        Assert.AreEqual(1, st.SumEffect(all, ProjectEffectType.ThreatCap));
        Assert.IsFalse(st.Reveals(all, 2));

        for (int i = 0; i < 3; i++) { st.Begin(1, 4, 1, 0); st.Settle(10_000); }
        Assert.AreEqual(2, st.SumEffect(all, ProjectEffectType.ThreatCap));
        Assert.IsTrue(st.Reveals(all, 2));
        Assert.IsTrue(st.Reveals(all, 6));
        Object.DestroyImmediate(gate);
    }

    [Test]
    public void Threat_CapAboveThree_ReachesFourAndFive()
    {
        int[] counts = new int[6];
        for (long p = 0; p < 20000; p++) counts[RegionThreat.Of(7, 1, p, 5)]++;
        Assert.That(counts[4] / 20000f, Is.InRange(0.06f, 0.11f));
        Assert.That(counts[5] / 20000f, Is.InRange(0.03f, 0.08f));

        for (long p = 0; p < 2000; p++)
        {
            Assert.That(RegionThreat.Of(7, 1, p, 4), Is.InRange(1, 4));
            Assert.AreEqual(RegionThreat.Of(7, 1, p), RegionThreat.Of(7, 1, p, 3), "상한 3 이하는 예전 굴림 그대로");
        }
    }
}
