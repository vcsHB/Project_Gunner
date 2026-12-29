using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 처음 켠 사람처럼 시험(U-1) — <c>Tools/처음부터 시작</c>·<c>Tools/처음부터 되돌리기</c>.
/// 시작 = 저장 폴더(<see cref="SaveSystem.Folder"/>)를 <see cref="BackupFolder"/>로 옮김(백업이 이미 있으면 그대로 두고 지금 저장만 지움) → 타이틀 씬부터 플레이.
/// 열린 씬은 바꾸지 않는다 — <see cref="EditorSceneManager.playModeStartScene"/>를 이번 플레이에만 걸고 끝나면 푼다.
/// 되돌리기 = 지금 저장 지우고 백업을 제자리로. 플레이 중엔 안 한다(끌 때 저장이 덮는다).
/// </summary>
public static class FreshStartMenu
{
    private const string TitleScenePath = "Assets/00.Scenes/TitleScene.unity";
    private const string PendingKey = "Gunner.FreshStart.Pending";

    public static string BackupFolder => SaveSystem.Folder + "_beforeFresh";

    [MenuItem("Tools/처음부터 시작", false, 0)]
    private static void StartFresh()
    {
        if (Application.isPlaying) { Debug.LogWarning("[FreshStart] 플레이를 멈춘 뒤에."); return; }

        bool hasBackup = Directory.Exists(BackupFolder);
        string msg = hasBackup
            ? "이미 백업이 있습니다(" + BackupFolder + "). 백업은 그대로 두고 지금 저장만 지운 뒤 타이틀부터 시작합니다."
            : "저장 폴더를 백업으로 옮기고(" + BackupFolder + ") 타이틀부터 시작합니다. 되돌리기는 Tools/처음부터 되돌리기.";
        if (!EditorUtility.DisplayDialog("처음부터 시작", msg, "시작", "취소")) return;

        if (Directory.Exists(SaveSystem.Folder))
        {
            if (hasBackup) Directory.Delete(SaveSystem.Folder, true);
            else Directory.Move(SaveSystem.Folder, BackupFolder);
        }

        SceneAsset title = AssetDatabase.LoadAssetAtPath<SceneAsset>(TitleScenePath);
        if (title == null) { Debug.LogError("[FreshStart] 타이틀 씬 없음: " + TitleScenePath); return; }

        EditorSceneManager.playModeStartScene = title;
        SessionState.SetBool(PendingKey, true);
        EditorApplication.isPlaying = true;
        Debug.Log("[FreshStart] 저장 비움 → 타이틀부터. 백업 = " + BackupFolder);
    }

    [MenuItem("Tools/처음부터 되돌리기", false, 1)]
    private static void Restore()
    {
        if (Application.isPlaying) { Debug.LogWarning("[FreshStart] 플레이를 멈춘 뒤에 — 끌 때 저장이 다시 덮는다."); return; }
        if (!Directory.Exists(BackupFolder)) { Debug.Log("[FreshStart] 백업이 없다: " + BackupFolder); return; }
        if (!EditorUtility.DisplayDialog("처음부터 되돌리기", "지금 저장을 지우고 백업(" + BackupFolder + ")을 제자리로 돌립니다.", "되돌리기", "취소")) return;

        if (Directory.Exists(SaveSystem.Folder)) Directory.Delete(SaveSystem.Folder, true);
        Directory.Move(BackupFolder, SaveSystem.Folder);
        Debug.Log("[FreshStart] 저장을 되돌렸다.");
    }

    [MenuItem("Tools/처음부터 되돌리기", true)]
    private static bool CanRestore() => Directory.Exists(BackupFolder);

    // 이번 플레이에만 건 시작 씬을 푼다 — 다음 플레이는 열린 씬부터(평소대로).
    [InitializeOnLoadMethod]
    private static void Hook()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, false);
            EditorSceneManager.playModeStartScene = null;
        };
    }
}
