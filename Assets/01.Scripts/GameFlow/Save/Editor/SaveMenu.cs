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
        if (!EditorUtility.DisplayDialog("새 게임", "저장 폴더의 save.json·save.prev.json을 지웁니다. 다음 플레이는 시작 구성으로 시작합니다.", "지우기", "취소")) return;

        foreach (string name in new[] { "save.json", "save.prev.json", "save.tmp" })
        {
            string path = Path.Combine(SaveSystem.Folder, name);
            if (File.Exists(path)) File.Delete(path);
        }

        Debug.Log($"[Save] 지웠다: {SaveSystem.Folder}");
    }

    [MenuItem(Root + "저장 폴더 열기")]
    private static void OpenFolder()
    {
        Directory.CreateDirectory(SaveSystem.Folder);
        EditorUtility.RevealInFinder(SaveSystem.PathMain.Replace('\\', '/') is string p && File.Exists(p) ? p : SaveSystem.Folder);
    }
}
