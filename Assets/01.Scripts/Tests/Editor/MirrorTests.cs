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

    // C-8 — 호스트가 켠 확보 지역 터 하나만 보내고, 게스트는 그 터에 섰을 때만 입힌다. 호스트가 비우면 마지막 모습 그대로.
    [Test]
    public void Sites_HostActiveOnly_GuestAppliesWhenStanding()
    {
        BaseState host = new(7);
        BaseState guest = new(7);
        try
        {
            host.AddSite(2); // 꺼진 확보 지역 — 안 보낸다
            host.AddSite(3).Pending = true;
            host.AddSite(1);
            host.SetActiveSite(1);
            host.AddBuilt(10, new Vector2Int(4, 4), 1, 50);

            BaseSnapshot here = JsonUtility.FromJson<BaseSnapshot>(host.CaptureSyncJson());
            Assert.AreEqual(1, here.activeSite);
            Assert.AreEqual(1, here.sites.Count);
            Assert.AreEqual(1, here.sites[0].regionId);
            Assert.AreEqual(0, here.buildings.Count, "평평한 필드는 늘 주둔지");

            guest.ApplyMirror(here);
            Assert.IsTrue(guest.HasSite(1));
            Assert.IsTrue(guest.FindSite(1).Storage.IsReadOnly);
            Assert.AreEqual(0, guest.Buildings.Count, "주둔지에 선 게스트는 주둔지를 비춘다");

            guest.SetActiveSite(1);
            guest.ApplyMirror(here);
            Assert.AreEqual(1, guest.Buildings.Count);

            host.SetActiveSite(SiteState.GarrisonId);
            BaseSnapshot away = JsonUtility.FromJson<BaseSnapshot>(host.CaptureSyncJson());
            Assert.AreEqual(0, away.sites.Count);
            guest.ApplyMirror(away);
            Assert.AreEqual(1, guest.Buildings.Count, "호스트가 비운 터는 마지막 모습");

            guest.SetActiveSite(SiteState.GarrisonId);
            guest.ApplyMirror(away);
            Assert.IsFalse(guest.HasSite(1), "안 보낸 터는 내려놓는다");
        }
        finally
        {
            host.Dispose();
            guest.Dispose();
        }
    }
}
