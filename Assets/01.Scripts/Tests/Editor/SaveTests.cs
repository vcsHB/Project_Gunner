using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 저장 형식 회귀 — <see cref="SaveFile"/>(+ <see cref="BaseSnapshot"/> 전체)를 JsonUtility로 왕복.
/// 리플렉션으로 <b>모든 저장 필드</b>를 채우므로 새 필드를 더하면 자동으로 검사된다.
/// 싱글턴·디스크는 건드리지 않는다(<see cref="SaveSystem"/>의 읽기·쓰기 흐름은 손 확인).
/// </summary>
public class SaveTests
{
    // Rebuild가 세운 기지 — 시계 구독(WorldClock.OnSuspendingEvent)이 쌓이지 않게 끝에 푼다
    private readonly List<BaseState> _built = new();

    private BaseState Track(BaseState st) { _built.Add(st); return st; }

    [TearDown]
    public void DisposeBuilt()
    {
        foreach (BaseState st in _built) st.Dispose();
        _built.Clear();
    }

    private const int MaxDepth = 8;

    [Test]
    public void RoundTrip_EveryFieldSurvives()
    {
        int counter = 0;
        var file = (SaveFile)Fill(typeof(SaveFile), ref counter, 0);

        string json = JsonUtility.ToJson(file);
        var back = JsonUtility.FromJson<SaveFile>(json);

        var mismatches = new List<string>();
        Compare(file, back, "SaveFile", mismatches, 0);
        Assert.IsEmpty(mismatches, "왕복에서 사라지거나 바뀐 값 — [Serializable] 빠짐·지원 안 되는 타입(Dictionary·중첩 List 등):\n" + string.Join("\n", mismatches));
        Assert.Greater(counter, 50, "채운 값이 너무 적다 — 리플렉션이 필드를 못 찾는다");
    }

    /// <summary>옛 저장 = 키가 없는 JSON. 없는 값은 기본값으로 읽히고, 목록·묶음이 null로 남지 않아야 한다(이어 하기가 NRE로 죽지 않게).</summary>
    [Test]
    public void MissingKeys_ReadAsDefaultsNotNull()
    {
        var nulls = new List<string>();
        var visited = new HashSet<Type>();
        CheckEmptyJson(typeof(SaveFile), "SaveFile", nulls, visited, 0);
        Assert.IsEmpty(nulls, "빈 JSON에서 null로 남는 필드 — 필드 초기값(= new())이 필요:\n" + string.Join("\n", nulls));
    }

    [Test]
    public void OldSaveRaidClock_NotHeld()
    {
        // 첫 습격(9-6) 전 저장 — 시계 세움 없음 = 평소 습격 시계.
        var file = JsonUtility.FromJson<SaveFile>("{\"version\":1,\"data\":{\"day\":3,\"raid\":{\"clockMs\":5000,\"count\":2}}}");
        Assert.IsNotNull(file.data.raid);
        Assert.AreEqual(5000L, file.data.raid.clockMs);
        Assert.IsFalse(file.data.raid.held);
        Assert.IsFalse(file.data.raid.scripted);
        Assert.IsFalse(file.data.raid.IsFirstRaid);
        Assert.IsFalse(file.data.raid.firstRaidDone);

        var raid = new RaidState { clockMs = 1, count = 0, held = true, scripted = true, firstRaidDone = true };
        var back = JsonUtility.FromJson<RaidState>(JsonUtility.ToJson(raid));
        Assert.IsTrue(back.held);
        Assert.IsTrue(back.IsFirstRaid);
        Assert.IsTrue(back.firstRaidDone);
    }

    [Test]
    public void OldSaveWithoutTutorial_ReadsFinished()
    {
        // 안내(9-3) 전 저장 — 이어 하던 사람은 안내를 다시 보지 않는다.
        var file = JsonUtility.FromJson<SaveFile>("{\"version\":1,\"data\":{\"day\":3}}");
        Assert.IsNotNull(file.data.tutorial);
        Assert.IsTrue(file.data.tutorial.finished);

        var progress = new TutorialProgress();
        progress.Begin();
        progress.Restore(file.data.tutorial);
        Assert.IsFalse(progress.IsActive);

        // 진행 중 저장 → 왕복 → 같은 단계
        progress.Begin();
        progress.SetStep(2);
        progress.SetDisabled(true);
        progress.NoteExtracted();
        var back = JsonUtility.FromJson<TutorialSnapshot>(JsonUtility.ToJson(progress.ToSnapshot()));
        var again = new TutorialProgress();
        again.Restore(back);
        Assert.AreEqual(2, again.StepId);
        Assert.IsFalse(again.Finished);
        Assert.IsTrue(again.Disabled);
        Assert.IsTrue(again.ExtractedSinceStep);

        // 같은 단계를 다시 정해도 기준은 그대로, 다른 단계로 가면 새 기준.
        again.SetStep(2);
        Assert.IsTrue(again.ExtractedSinceStep);
        again.SetStep(3);
        Assert.IsFalse(again.ExtractedSinceStep);

        // 탈출 단계 판정은 단계와 무관 — 안내 시작 뒤 한 번이라도. 다시 켜면 0부터.
        Assert.IsTrue(again.HasExtracted);
        again.Begin();
        Assert.IsFalse(again.HasExtracted);
    }

    /// <summary>개인 프로필 전송 단위(<see cref="ProfileSnapshot"/>) — 게스트 ↔ 호스트가 같은 JsonUtility로 오간다.</summary>
    [Test]
    public void ProfileSnapshot_RoundTripAndMissingKeys()
    {
        int counter = 0;
        var profile = (ProfileSnapshot)Fill(typeof(ProfileSnapshot), ref counter, 0);
        var back = JsonUtility.FromJson<ProfileSnapshot>(JsonUtility.ToJson(profile));

        var mismatches = new List<string>();
        Compare(profile, back, "ProfileSnapshot", mismatches, 0);
        Assert.IsEmpty(mismatches, string.Join("\n", mismatches));

        var nulls = new List<string>();
        CheckEmptyJson(typeof(ProfileSnapshot), "ProfileSnapshot", nulls, new HashSet<Type>(), 0);
        Assert.IsEmpty(nulls, string.Join("\n", nulls));
    }

    /// <summary>터(C-1) 전 저장 — sites 키 없음 = 주둔지 하나, 평평한 필드가 그대로 주둔지.</summary>
    [Test]
    public void OldSaveWithoutSites_IsGarrisonOnly()
    {
        var file = JsonUtility.FromJson<SaveFile>(
            "{\"version\":1,\"data\":{\"seed\":7,\"nextBuildingId\":3,\"buildings\":[{\"id\":1,\"dataId\":5,\"level\":2,\"cell\":{\"x\":4,\"y\":6}}],"
            + "\"nodeKeys\":[9],\"nodeValues\":[2],\"raid\":{\"clockMs\":5000,\"count\":2}}}");
        Assert.IsNotNull(file.data.sites);
        Assert.AreEqual(0, file.data.sites.Count);
        Assert.AreEqual(0, file.data.activeSite);

        BaseState st = Track(BaseState.Rebuild(file.data, shiftTime: false, out _));
        Assert.AreEqual(1, st.Sites.Count);
        Assert.AreEqual(SiteState.GarrisonId, st.ActiveSiteId);
        Assert.AreEqual(1, st.Buildings.Count);
        Assert.AreEqual(2, st.Buildings[0].level);
        Assert.AreEqual(2, st.Nodes[9]);
        Assert.AreEqual(5000L, st.Raid.clockMs);

        // 다시 담으면 옛 모양 그대로(평평한 필드) + 빈 sites
        BaseSnapshot again = st.Capture(null, null);
        Assert.AreEqual(1, again.buildings.Count);
        Assert.AreEqual(0, again.sites.Count);
        Assert.AreEqual(-1, again.droneOverride);
    }

    /// <summary>확보 지역 터 — 담기 → JSON → 세우기 → 담기가 같은 글자. 주둔지 것과 섞이지 않는다.</summary>
    [Test]
    public void SitesRoundTrip_SameJsonAndSeparated()
    {
        var src = JsonUtility.FromJson<BaseSnapshot>("{\"seed\":11,\"nextBuildingId\":10}");
        src.buildings.Add(new BuildingRecord { id = 1, dataId = 5, level = 1, cell = new Vector2Int(2, 3), maxHealth = 100, health = 100 });
        src.nodeKeys.Add(1); src.nodeValues.Add(4);

        var site = new SiteSnapshot { regionId = 3, droneOverride = 2, workPausedMs = 4242 };
        site.buildings.Add(new BuildingRecord { id = 7, dataId = 6, level = 2, cell = new Vector2Int(40, 50), maxHealth = 300, health = 120 });
        site.nodeKeys.Add(12); site.nodeValues.Add(0);
        site.storage.Add(new SlotSnapshot { index = 4, stack = new ItemStack(7005, 30) });
        site.raid.clockMs = 777;
        site.outpost.destroyed = true;
        site.blocks.AddRange(new[] { 5, 6, 1, 0, 0, 0 });
        src.sites.Add(site);
        src.activeSite = 3;
        src.workPausedMs = 5151;

        string json = JsonUtility.ToJson(src);
        StringAssert.Contains("\"activeSite\":3", json, "기록은 된다");
        BaseState st = Track(BaseState.Rebuild(JsonUtility.FromJson<BaseSnapshot>(json), shiftTime: false, out _));
        Assert.AreEqual(2, st.Sites.Count);
        Assert.AreEqual(SiteState.GarrisonId, st.ActiveSiteId, "불러오면 늘 주둔지 — 확보 지역은 필드에서 켠다");
        Assert.AreEqual(1, st.Buildings[0].id);
        Assert.IsTrue(st.Storage[4].IsEmpty, "창고는 터마다");
        SiteState region = st.FindSite(3);
        Assert.AreEqual(7, region.Buildings[0].id);
        Assert.AreEqual(30, region.Storage[4].count);
        Assert.AreEqual(2, region.DroneOverride);
        Assert.AreEqual(4242L, region.WorkPausedMs, "공사 멈춤은 터마다");
        Assert.AreEqual(5151L, st.FindSite(SiteState.GarrisonId).WorkPausedMs);
        Assert.AreEqual(6, region.Blocks.Count);
        Assert.IsTrue(st.SetActiveSite(3));
        Assert.AreEqual(2, st.DroneCount);
        Assert.IsTrue(st.SetActiveSite(SiteState.GarrisonId));

        BaseSnapshot a = st.Capture(null, null);
        BaseState st2 = Track(BaseState.Rebuild(JsonUtility.FromJson<BaseSnapshot>(JsonUtility.ToJson(a)), shiftTime: false, out _));
        BaseSnapshot b = st2.Capture(null, null);
        a.savedMs = b.savedMs = 0;
        a.lastSeenMs = b.lastSeenMs = 0;
        Assert.AreEqual(JsonUtility.ToJson(a), JsonUtility.ToJson(b));
        Assert.AreEqual(1, a.buildings.Count, "평평한 필드 = 주둔지");
        Assert.AreEqual(1, a.sites.Count);
        Assert.AreEqual(3, a.sites[0].regionId);
    }

    [Test]
    public void RuinsCrateInstance_RoundTripAndRelease()
    {
        ItemDatabaseSO db = ItemDatabaseSO.Instance;
        if (db == null) Assert.Ignore("아이템 DB 없음");

        ItemInstance inst = null;
        ItemDataSO data = null;
        for (int i = 0; i < db.All.Count && inst == null; i++)
        {
            data = db.All[i];
            inst = data != null ? ItemInstanceRegistry.Create(data) : null;
        }
        if (inst == null) Assert.Ignore("개체 아이템 없음");

        uint made = inst.InstanceId;
        BaseState st = Track(BaseState.Rebuild(JsonUtility.FromJson<BaseSnapshot>("{\"seed\":11}"), shiftTime: false, out _));
        uint rebuiltId = 0;
        try
        {
            RuinsRecord ruins = new() { regionId = 3 };
            ruins.crate.Add(new ItemStack(data.Id, 1, made));
            st.Regions.SetRuins(ruins);

            BaseSnapshot snap = st.Capture(null, null);
            Assert.IsTrue(snap.instances.Exists(x => x.id == made), "폐허 상자 개체도 저장에 실린다");

            BaseState st2 = Track(BaseState.Rebuild(JsonUtility.FromJson<BaseSnapshot>(JsonUtility.ToJson(snap)), shiftTime: false, out _));
            RuinsRecord back = st2.Regions.FindRuins(3);
            Assert.IsNotNull(back);
            Assert.AreEqual(1, back.crate.Count);
            rebuiltId = back.crate[0].instanceId;
            Assert.AreNotEqual(0u, rebuiltId);
            Assert.IsTrue(ItemInstanceRegistry.TryGet(rebuiltId, out _), "불러온 개체가 레지스트리에 있다");

            Assert.IsTrue(st2.Regions.RemoveRuins(3));
            Assert.IsFalse(ItemInstanceRegistry.TryGet(rebuiltId, out _), "폐허를 지우면 상자 개체를 놓는다");
        }
        finally
        {
            ItemInstanceRegistry.Release(made);
            if (rebuiltId != 0) ItemInstanceRegistry.Release(rebuiltId);
        }
    }

    [Test]
    public void PendingSite_NotSaved()
    {
        BaseState st = Track(BaseState.Rebuild(JsonUtility.FromJson<BaseSnapshot>("{\"seed\":11}"), shiftTime: false, out _));
        st.AddSite(3).Pending = true;
        st.AddSite(4);
        Assert.IsTrue(st.SetActiveSite(3));

        BaseSnapshot s = st.Capture(null, null);
        Assert.AreEqual(1, s.sites.Count, "확보 퀘스트 중인 터는 아직 기지가 아니다");
        Assert.AreEqual(4, s.sites[0].regionId);
        Assert.AreEqual(SiteState.GarrisonId, s.activeSite);
        Assert.IsTrue(st.SetActiveSite(SiteState.GarrisonId));
    }

    [Test]
    public void VersionIsStable()
    {
        // 올리면 지금 저장이 전부 새 게임으로 밀린다(save.md). 필드 추가는 "없으면 0"으로 버전 유지가 추천안.
        // 2 = 주둔지 고정 맵 전환(U-7) — 칸 좌표가 바뀌어 옛 저장을 새 판으로.
        Assert.AreEqual(2, SaveSystem.Version);
    }

    #region 채우기·비교

    private static IEnumerable<FieldInfo> SavedFields(Type type)
    {
        for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (f.IsInitOnly || f.IsNotSerialized) continue;
                if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
                yield return f;
            }
        }
    }

    private static bool IsList(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>);

    private static bool IsLeaf(Type t)
        => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(Vector2) || t == typeof(Vector2Int)
           || t == typeof(Vector3) || t == typeof(Vector3Int) || t == typeof(Color);

    private static object Leaf(Type t, int n)
    {
        if (t == typeof(bool)) return n % 2 == 1;
        if (t == typeof(string)) return "s" + n;
        if (t == typeof(float)) return n * 0.5f;
        if (t == typeof(double)) return n * 0.5;
        if (t == typeof(Vector2)) return new Vector2(n, -n * 0.5f);
        if (t == typeof(Vector2Int)) return new Vector2Int(n, -n);
        if (t == typeof(Vector3)) return new Vector3(n, -n, n * 0.5f);
        if (t == typeof(Vector3Int)) return new Vector3Int(n, -n, n);
        if (t == typeof(Color)) return new Color(0.25f, 0.5f, 0.75f, 1f);
        if (t.IsEnum)
        {
            Array values = Enum.GetValues(t);
            return values.Length == 0 ? Activator.CreateInstance(t) : values.GetValue(values.Length - 1);
        }
        return Convert.ChangeType(n % 100 + 1, t);
    }

    private static object Fill(Type type, ref int counter, int depth)
    {
        if (IsLeaf(type)) return Leaf(type, ++counter);

        if (IsList(type))
        {
            var list = (IList)Activator.CreateInstance(type);
            if (depth >= MaxDepth) return list;
            Type item = type.GetGenericArguments()[0];
            for (int i = 0; i < 2; i++) list.Add(Fill(item, ref counter, depth + 1));
            return list;
        }

        if (type.IsArray)
        {
            Type item = type.GetElementType();
            Array array = Array.CreateInstance(item, depth >= MaxDepth ? 0 : 2);
            for (int i = 0; i < array.Length; i++) array.SetValue(Fill(item, ref counter, depth + 1), i);
            return array;
        }

        object obj = Activator.CreateInstance(type);
        if (depth >= MaxDepth) return obj;
        foreach (FieldInfo f in SavedFields(type)) f.SetValue(obj, Fill(f.FieldType, ref counter, depth + 1));
        return obj;
    }

    private static void Compare(object a, object b, string path, List<string> mismatches, int depth)
    {
        if (a == null && b == null) return;
        if (a == null || b == null) { mismatches.Add($"{path}: {a ?? "null"} → {b ?? "null"}"); return; }

        Type type = a.GetType();
        if (IsLeaf(type))
        {
            if (!a.Equals(b)) mismatches.Add($"{path}: {a} → {b}");
            return;
        }

        if (a is IList la)
        {
            var lb = (IList)b;
            if (la.Count != lb.Count) { mismatches.Add($"{path}: 개수 {la.Count} → {lb.Count}"); return; }
            for (int i = 0; i < la.Count; i++) Compare(la[i], lb[i], $"{path}[{i}]", mismatches, depth + 1);
            return;
        }

        if (depth >= MaxDepth) return;
        foreach (FieldInfo f in SavedFields(type)) Compare(f.GetValue(a), f.GetValue(b), $"{path}.{f.Name}", mismatches, depth + 1);
    }

    private static void CheckEmptyJson(Type type, string path, List<string> nulls, HashSet<Type> visited, int depth)
    {
        if (depth >= MaxDepth || !visited.Add(type)) return;

        object obj = JsonUtility.FromJson("{}", type);
        foreach (FieldInfo f in SavedFields(type))
        {
            Type ft = f.FieldType;
            if (IsLeaf(ft)) continue; // 문자열 null은 JsonUtility가 ""로 쓴다 — 읽는 쪽 문제 아님

            if (f.GetValue(obj) == null && !ft.IsValueType) nulls.Add($"{path}.{f.Name}");

            Type inner = IsList(ft) ? ft.GetGenericArguments()[0] : ft.IsArray ? ft.GetElementType() : ft;
            if (!IsLeaf(inner)) CheckEmptyJson(inner, $"{path}.{f.Name}", nulls, visited, depth + 1);
        }
    }

    #endregion
}
