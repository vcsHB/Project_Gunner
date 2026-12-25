using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

/// <summary>SO Id 겹침 — 제작법·연구·아이템. 복제해 만든 에셋이 원본 Id를 그대로 달고 오는 일을 잡는다(11-6 제작법 30 겹침).</summary>
public class IdTests
{
    private static List<T> LoadAll<T>() where T : UnityEngine.Object
    {
        var list = new List<T>();
        foreach (string guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
            if (asset != null) list.Add(asset);
        }
        return list;
    }

    private static void AssertUnique<T, TId>(System.Func<T, TId> id, System.Func<TId, bool> skip) where T : UnityEngine.Object
    {
        var seen = new Dictionary<TId, string>();
        var clashes = new List<string>();
        foreach (T asset in LoadAll<T>())
        {
            TId key = id(asset);
            if (skip(key)) continue;
            if (seen.TryGetValue(key, out string other)) clashes.Add($"{key}: {other} / {asset.name}");
            else seen[key] = asset.name;
        }

        Assert.IsEmpty(clashes, typeof(T).Name + " Id 겹침 — " + string.Join(", ", clashes));
        Assert.IsNotEmpty(seen, typeof(T).Name + " 에셋을 못 찾음");
    }

    [Test]
    public void RecipeIds_AreUnique() => AssertUnique<RecipeSO, int>(r => r.Id, k => k <= 0);

    [Test]
    public void TechNodeIds_AreUnique() => AssertUnique<TechNodeSO, int>(t => t.Id, k => k <= 0);

    [Test]
    public void ItemIds_AreUnique() => AssertUnique<ItemDataSO, uint>(i => i.Id, k => k == 0);
}
