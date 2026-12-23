using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 저장(<see cref="SaveSystem"/>) 메뉴 — <c>Tools/Save</c>.
/// 에디터도 플레이할 때마다 이어 한다(실제 게임과 같게). 시작 구성을 다시 보려면 "새 게임".
/// </summary>
public static class SaveMenu
{
    private const string Root = "Tools/Save/";

    [MenuItem(Root + "새 게임 (저장 지우기)")]
    private static void NewGame()
    {
        if (Application.isPlaying)
        {
            SaveSystem.NewGame();
            return;
        }

        if (!Directory.Exists(SaveSystem.Folder)) { Debug.Log("[Save] 저장이 없다."); return; }
        if (!EditorUtility.DisplayDialog("새 게임", "저장 폴더의 save.json·save.prev.json을 지웁니다. 다음 플레이는 새 게임 구성으로 시작합니다.", "지우기", "취소")) return;

        foreach (string name in new[] { "save.json", "save.prev.json", "save.tmp" })
        {
            string path = Path.Combine(SaveSystem.Folder, name);
            if (File.Exists(path)) File.Delete(path);
        }

        Debug.Log($"[Save] 지웠다: {SaveSystem.Folder}");
    }

    private const string DevLoadoutPath = "Assets/08.SO/Base/GarrisonLoadout_Test.asset";

    /// <summary>개발 구성(창고 가득·탄 기체·제작소)으로 새 게임 — 정식 새 게임 구성은 건드리지 않고 이번 한 번만.</summary>
    [MenuItem(Root + "새 게임 (개발 구성)")]
    private static void NewGameDev()
    {
        if (!Application.isPlaying)
        {
            EditorUtility.DisplayDialog("새 게임 (개발 구성)", "플레이 중에 쓰는 메뉴입니다. 주둔지(또는 타이틀)를 플레이한 뒤 다시 누르세요.", "확인");
            return;
        }

        GarrisonLoadoutSO dev = AssetDatabase.LoadAssetAtPath<GarrisonLoadoutSO>(DevLoadoutPath);
        if (dev == null) { Debug.LogError($"[Save] 개발 구성이 없다: {DevLoadoutPath}"); return; }

        // 씬을 여는 중이면 NewGame이 그냥 돌아온다 — 그때 UseOnce가 남으면 다음 정식 새 게임이 개발 구성이 된다.
        if (SceneFlow.IsLoading) { Debug.LogWarning("[Save] 씬을 여는 중 — 끝난 뒤 다시 누를 것."); return; }

        GarrisonBootstrap.UseOnce(dev);
        SaveSystem.NewGame();
    }

    [MenuItem(Root + "저장 폴더 열기")]
    private static void OpenFolder()
    {
        Directory.CreateDirectory(SaveSystem.Folder);
        EditorUtility.RevealInFinder(SaveSystem.PathMain.Replace('\\', '/') is string p && File.Exists(p) ? p : SaveSystem.Folder);
    }
}
