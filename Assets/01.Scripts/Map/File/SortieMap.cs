using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 출격 맵 고르기 — 필드가 어느 <c>.gmap</c>으로 깔릴지. 파일 → <see cref="MapDataSO"/>(런타임 그릇) → <see cref="MapValidator"/> 오류 없음까지 여기서.
///
/// | 길 | 부르는 것 | 판 |
/// |---|---|---|
/// | 지역 맵(기본) | <see cref="BuiltIn"/> — <see cref="RegionDataSO"/>가 파일 이름으로 | 지역·위협 그대로 |
/// | 다음 출격만 다른 파일 | <see cref="ChooseFile"/>(시험 출격 중엔 안 됨) | 지역 없음(탐사·의뢰 기록 안 남음), 위협은 지역 것 |
/// | 맵 에디터 시험 출격 | <see cref="SetTest"/> → <see cref="SceneFlow.TestSortie"/> | 주둔지 없이, 끝나면 에디터로 |
///
/// 고른 맵은 한 번 쓰고 끝(<see cref="TakePending"/>, 필드가 가져가 다 쓰면 지운다). 내장 맵은 캐시 — 주둔지 로딩(<see cref="PreloadRegions"/>) 때 버리고 새로 읽는다.
/// 지역이 열렸는지(<see cref="HasBuiltIn"/>)는 파일 머리만 본다 — 전체 읽기·검사는 주둔지 로딩(<see cref="PreloadRegions"/>)이나 출격 때.
/// </summary>
public static class SortieMap
{
    private static readonly Dictionary<string, MapDataSO> s_builtIn = new();
    private static readonly Dictionary<string, bool> s_present = new();
    private static MapDataSO s_pending;

    /// <summary>다음 필드에 깔 맵의 이름(표시용). 없으면 null.</summary>
    public static string PendingName { get; private set; }

    /// <summary>맵 에디터 시험 출격 중 — 끝나면(<see cref="SceneFlow.ReturnToGarrison"/>) 에디터로 돌아간다.</summary>
    public static bool IsTest { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        foreach (MapDataSO map in s_builtIn.Values)
            Discard(map);
        s_builtIn.Clear();
        s_present.Clear();
        ClearPending();
        IsTest = false;
    }

    /// <summary>파일을 읽어 검사까지. 실패·검사 오류면 null과 까닭(첫 오류).</summary>
    public static MapDataSO LoadChecked(string path, out string error)
    {
        error = null;
        MapFileData data = MapFile.Load(path);
        if (data == null)
        {
            error = Localization.Format("ui.map.loadFail", "맵을 읽지 못했습니다 — {0}", System.IO.Path.GetFileName(path));
            return null;
        }

        return Check(MapFileConvert.ToMap(data, MapRefs.Default), out error);
    }

    /// <summary>검사 오류가 있으면 지우고 null.</summary>
    public static MapDataSO Check(MapDataSO map, out string error)
    {
        error = null;
        if (map == null || !map.IsValid)
        {
            Discard(map);
            error = Localization.Get("ui.map.empty", "맵이 비었습니다");
            return null;
        }

        var issues = new List<MapIssue>();
        MapValidator.Validate(map, issues);
        for (int i = 0; i < issues.Count; i++)
        {
            if (!issues[i].Error) continue;

            error = issues[i].Message;
            Discard(map);
            return null;
        }

        return map;
    }

    /// <summary>
    /// 내장 맵 파일이 있어 보이는가 — 파일과 머리(형식·이름)만, 한 번 보고 둔다. 전체를 읽다 실패하면(<see cref="BuiltIn"/>) 그때부터 false.
    /// 행성 지도가 그릴 때마다 묻는다(<see cref="RegionDataSO.HasMap"/>) — 무겁게 하지 말 것.
    /// </summary>
    public static bool HasBuiltIn(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return false;
        if (s_builtIn.TryGetValue(fileName, out MapDataSO cached)) return cached != null;
        if (s_present.TryGetValue(fileName, out bool present)) return present;

        string path = MapLibrary.BuiltInPath(fileName);
        present = System.IO.File.Exists(path) && MapFile.PeekName(path) != null;
        s_present[fileName] = present;
        return present;
    }

    /// <summary>주둔지 로딩 때 — 캐시를 비우고 열린 지역 맵을 다시 읽어 검사까지(바뀐 파일 반영, 행성 지도 첫 그림·출격이 걸리지 않게).</summary>
    public static void PreloadRegions()
    {
        RegionDatabaseSO db = RegionDatabaseSO.Instance;
        if (db == null) return;

        // 주둔지에 들어올 때마다 새로 — 판 사이에 바뀐 파일(에디터 저장)을 다시 읽는다. 필드는 이미 내렸으니 옛 맵을 지워도 된다.
        foreach (MapDataSO map in s_builtIn.Values)
            Discard(map);
        s_builtIn.Clear();
        s_present.Clear();

        for (int i = 0; i < db.Regions.Count; i++)
        {
            RegionDataSO region = db.Regions[i];
            if (region != null && region.HasMap) BuiltIn(region.MapFileName);
        }
    }

    /// <summary>내장 맵(<see cref="MapLibrary.BuiltInDir"/>)을 이름으로. 한 번 읽어 둔다. 없거나 검사 오류면 null(콘솔에 남김).</summary>
    public static MapDataSO BuiltIn(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        if (s_builtIn.TryGetValue(fileName, out MapDataSO cached)) return cached;

        MapDataSO map = LoadChecked(MapLibrary.BuiltInPath(fileName), out string error);
        if (map == null) Debug.LogError($"[SortieMap] 내장 맵 {fileName} — {error}");
        else
        {
            map.name = fileName;
            map.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        s_builtIn[fileName] = map;
        return map;
    }

    /// <summary>다음 출격 한 번만 이 파일로. 못 읽으면 토스트로 까닭을 띄우고 false — 지역 맵 그대로. 시험 출격 중엔 안 된다(false).</summary>
    public static bool ChooseFile(string path)
    {
        if (IsTest)
        {
            Toast.Warn(Localization.Get("ui.map.chooseInTest", "시험 출격 중에는 출격 맵을 고를 수 없습니다"));
            return false;
        }

        MapDataSO map = LoadChecked(path, out string error);
        if (map == null)
        {
            Toast.Warn(error);
            return false;
        }

        map.name = System.IO.Path.GetFileNameWithoutExtension(path);
        SetPending(map);
        return true;
    }

    /// <summary>맵 에디터의 시험 출격 맵. 검사는 부르는 쪽이 이미 했다. 맵은 넘겨받는다(필드가 지운다).</summary>
    public static void SetTest(MapDataSO map)
    {
        SetPending(map);
        IsTest = map != null;
    }

    /// <summary>시험 출격을 끝낸다(에디터로 돌아갈 때).</summary>
    public static void EndTest()
    {
        IsTest = false;
        ClearPending();
    }

    /// <summary>고른 맵을 꺼낸다 — 받은 쪽이 다 쓰면 지운다. 없으면 null.</summary>
    public static MapDataSO TakePending()
    {
        MapDataSO map = s_pending;
        s_pending = null;
        PendingName = null;
        return map;
    }

    /// <summary>다음 출격 맵 고른 것을 무른다.</summary>
    public static void ClearPending()
    {
        Discard(s_pending);
        s_pending = null;
        PendingName = null;
    }

    /// <summary>런타임 맵 그릇을 지운다 — 에디터 시험(플레이 밖)에서도.</summary>
    public static void Discard(MapDataSO map)
    {
        if (map == null) return;
        if (Application.isPlaying) Object.Destroy(map);
        else Object.DestroyImmediate(map);
    }

    private static void SetPending(MapDataSO map)
    {
        ClearPending();
        s_pending = map;
        if (map == null) return;

        map.hideFlags = HideFlags.DontUnloadUnusedAsset;
        PendingName = map.name;
    }
}
