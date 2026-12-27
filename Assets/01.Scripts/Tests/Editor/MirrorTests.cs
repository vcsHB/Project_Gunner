using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 협동 기지 비춤(<see cref="BaseState.ApplyMirror"/>) — 개체 없는 기지로. 씬·<see cref="BaseState.Current"/>는 건드리지 않는다.
/// </summary>
public class MirrorTests
{
    private static BaseSnapshot Host()
    {
        BaseSnapshot s = new() { seed = 7, nextBuildingId = 3, nextOrder = 5 };
        s.buildings.Add(new BuildingRecord { id = 1, dataId = 10, cell = new Vector2Int(2, 3), level = 1, health = 50, maxHealth = 50 });
        s.buildings.Add(new BuildingRecord { id = 2, dataId = 11, cell = new Vector2Int(5, 5), level = 2, health = 80, maxHealth = 80 });
        s.storage.Add(new SlotSnapshot { index = 4, stack = new ItemStack(1001, 30) });
        s.nodeKeys.Add(9);
        s.nodeValues.Add(2);
        FabricatorSnapshot fab = new() { buildingId = 2, nextOrder = 4 };
        fab.queue.Add(new FabricationJob { recipeId = 3, outputItemId = 1002, outputCount = 1, order = 3, durationMs = 1000 });
        s.fabricators.Add(fab);
        s.researchKeys.Add(40);
        s.researchValues.Add(1);
        return s;
    }

    private static BaseSnapshot Wire(BaseSnapshot s) => JsonUtility.FromJson<BaseSnapshot>(JsonUtility.ToJson(s));

    [SetUp]
    public void Setup() => BaseState.ClearMirror();

    [TearDown]
    public void Teardown() => BaseState.ClearMirror();

    [Test]
    public void Apply_CopiesHostState()
    {
        BaseState guest = new(7);
        guest.ApplyMirror(Wire(Host()));

        Assert.AreEqual(2, guest.Buildings.Count);
        Assert.AreEqual(new Vector2Int(5, 5), guest.Find(2).cell);
        Assert.AreEqual(30, guest.Storage[4].count);
        Assert.AreEqual(2, guest.Nodes[9]);
        Assert.AreEqual(1, guest.GetFabricator(2).Queue.Count);
        Assert.AreEqual(1, guest.Research.LevelOf(40));
    }

    [Test]
    public void SecondApply_KeepsObjectsAndRemovesGone()
    {
        BaseState guest = new(7);
        guest.ApplyMirror(Wire(Host()));
        BuildingRecord first = guest.Find(1);
        FabricatorState fab = guest.GetFabricator(2);

        BaseSnapshot next = Host();
        next.buildings[0].level = 2;
        next.buildings.RemoveAt(1);
        next.storage.Clear();
        next.fabricators.Clear();
        guest.ApplyMirror(Wire(next));

        Assert.AreSame(first, guest.Find(1), "건물 기록은 제자리 — 창·뷰가 든 객체");
        Assert.AreEqual(2, first.level);
        Assert.IsNull(guest.Find(2));
        Assert.IsTrue(guest.Storage[4].IsEmpty);
        Assert.AreSame(fab, guest.GetFabricator(2));
        Assert.AreEqual(0, fab.Queue.Count);
    }

    [Test]
    public void MirrorCapture_MatchesHost()
    {
        BaseState a = new(7);
        a.ApplyMirror(Wire(Host()));
        string json = a.CaptureSyncJson();

        BaseState.ClearMirror();
        BaseState b = new(7);
        b.ApplyMirror(JsonUtility.FromJson<BaseSnapshot>(json));
        Assert.AreEqual(json, b.CaptureSyncJson());
    }
}
