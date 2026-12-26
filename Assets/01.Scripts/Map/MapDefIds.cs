using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>맵 칸 Id를 받는 정의(바닥 <see cref="FloorDefSO"/>·벽 <see cref="WallDefSO"/>). 표가 <see cref="MapDefIds.Reconcile{T}"/>로 Id를 준다.</summary>
internal interface IMapDefId
{
    byte Id { get; }
#if UNITY_EDITOR
    string IdGuid { get; }
    void AssignId(byte id, string guid);
    void RecordGuid(string guid);
#endif
}

/// <summary>바닥·벽 표가 같이 쓰는 Id 정리(에디터). 규칙은 <see cref="FloorDatabaseSO.ReconcileIds"/> 설명.</summary>
internal static class MapDefIds
{
#if UNITY_EDITOR
    /// <summary>
    /// fixedDefs[k] = Id k 고정(기본 정의 — 바닥 0, 벽 0·1). list = 나머지, 커서 nextId에서 Id를 받는다.
    /// 복제본(적은 GUID ≠ 실제 GUID이고 Id가 겹침)·Id 0·겹친 것 = 새 Id. 원본 Id는 안 바뀐다. 커서는 줄지 않는다.
    /// </summary>
    public static void Reconcile<T>(IReadOnlyList<T> fixedDefs, List<T> list, ref int nextId, Func<T, string> guidOf, UnityEngine.Object owner, string tag)
        where T : ScriptableObject, IMapDefId
    {
        var fixedSet = new HashSet<T>();
        HashSet<byte> seen = new();
        for (int k = 0; k < fixedDefs.Count; k++)
        {
            seen.Add((byte)k);
            T d = fixedDefs[k];
            if (d == null) continue;
            fixedSet.Add(d);
            if (d.Id != k) Debug.LogWarning($"[{tag}] 기본 {d.name}의 Id가 {k}가 아니다({d.Id})", owner);
            string g = guidOf(d);
            if (!string.IsNullOrEmpty(g) && d.IdGuid != g) { d.RecordGuid(g); UnityEditor.EditorUtility.SetDirty(d); }
        }

        int max = fixedDefs.Count - 1;
        foreach (T f in list)
            if (f != null && !fixedSet.Contains(f) && f.Id > max) max = f.Id;
        if (nextId <= max) { nextId = max + 1; UnityEditor.EditorUtility.SetDirty(owner); }

        // 1) GUID가 맞는(또는 기록 없는) 항목이 먼저 자기 Id를 잡는다 — GUID 다른 쪽은 앞에 있어도 미룸
        HashSet<T> visited = new();
        List<T> mismatched = new();
        List<T> pending = new();
        foreach (T f in list)
        {
            if (f == null || fixedSet.Contains(f) || !visited.Add(f)) continue;
            string actual = guidOf(f) ?? string.Empty;
            if (!string.IsNullOrEmpty(f.IdGuid) && actual.Length > 0 && f.IdGuid != actual) { mismatched.Add(f); continue; }
            if (f.Id >= fixedDefs.Count && seen.Add(f.Id))
            {
                if (actual.Length > 0 && f.IdGuid != actual) { f.RecordGuid(actual); UnityEditor.EditorUtility.SetDirty(f); }
                continue;
            }
            pending.Add(f);
        }

        // 1b) GUID가 다른 쪽: 같은 Id가 이미 있으면 복제본 → 새 Id. 안 겹치면(.meta 재생성 등) Id 그대로 GUID만 다시 적는다
        foreach (T f in mismatched)
        {
            if (f.Id >= fixedDefs.Count && seen.Add(f.Id))
            {
                f.RecordGuid(guidOf(f));
                UnityEditor.EditorUtility.SetDirty(f);
                continue;
            }
            pending.Add(f);
        }

        // 2) 복제본·새 항목·겹친 것에 커서 Id
        foreach (T f in pending)
        {
            if (nextId > byte.MaxValue) { Debug.LogError($"[{tag}] Id 255까지 다 썼다 — {f.name}에 줄 수 없다", owner); continue; }
            if (f.Id != 0) Debug.LogWarning($"[{tag}] Id {f.Id}가 겹친다(복제본) — {f.name}에 새 Id {nextId}", f);
            f.AssignId((byte)nextId++, guidOf(f) ?? string.Empty);
            seen.Add(f.Id);
            UnityEditor.EditorUtility.SetDirty(f);
            UnityEditor.EditorUtility.SetDirty(owner);
        }
    }
#endif
}
