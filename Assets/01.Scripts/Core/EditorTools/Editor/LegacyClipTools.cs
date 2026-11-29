using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 레거시 클립 편의 — 클립을 만들 때마다 디버그 인스펙터를 열어 Legacy를 켜던 수고를 없앤다(2026-11-30).
///
/// | 경로 | 하는 일 |
/// |---|---|
/// | 프로젝트 창 <c>Create/Animation (Legacy)</c> | 처음부터 레거시인 빈 클립 |
/// | 클립 우클릭 <c>Animation/Legacy 켜기 · 끄기</c> | 고른 클립 여러 개를 한 번에 |
/// | <see cref="AutoLegacyFolder"/> 아래 새 클립 | <b>자동으로 켠다</b> — 애니메이션 창에서 만들어도, 복사해 와도 |
/// | <see cref="UIAnimationPlayer"/> 인스펙터 | 레거시 아닌 클립 경고 + 바꾸기 버튼, 빈 칸에 새 클립 만들기 |
///
/// 자동 변환을 폴더로 한정한 이유 — Animator용 클립까지 레거시가 되면 Animator에서 안 돈다.
/// </summary>
public class LegacyClipTools : AssetPostprocessor
{
    /// <summary>이 폴더 아래 새로 생긴 클립은 레거시로 만든다.</summary>
    public const string AutoLegacyFolder = "Assets/04.Animations/UI";

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        List<AnimationClip> fixedClips = null;

        Collect(imported, ref fixedClips);
        Collect(moved, ref fixedClips);

        if (fixedClips == null) return;

        // 임포트 콜백 안에서 저장하면 다시 임포트가 돈다 — 한 박자 미룬다.
        EditorApplication.delayCall += () =>
        {
            foreach (AnimationClip clip in fixedClips)
                if (clip != null) SetLegacy(clip, true);

            AssetDatabase.SaveAssets();
        };
    }

    private static void Collect(string[] paths, ref List<AnimationClip> into)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            string path = paths[i];
            if (!path.EndsWith(".anim") || !path.StartsWith(AutoLegacyFolder + "/")) continue;

            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null || clip.legacy) continue;

            (into ??= new List<AnimationClip>()).Add(clip);
        }
    }

    /// <summary>클립의 레거시 표시를 바꾼다. 실행 취소가 된다.</summary>
    public static void SetLegacy(AnimationClip clip, bool legacy)
    {
        if (clip == null || clip.legacy == legacy) return;

        Undo.RecordObject(clip, legacy ? "Legacy 켜기" : "Legacy 끄기");
        clip.legacy = legacy;
        EditorUtility.SetDirty(clip);
    }

    /// <summary>레거시 빈 클립을 만든다. 같은 이름이 있으면 번호를 붙인다.</summary>
    public static AnimationClip CreateLegacyClip(string folder, string clipName)
    {
        if (!AssetDatabase.IsValidFolder(folder)) CreateFolders(folder);

        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{clipName}.anim");
        AnimationClip clip = new() { legacy = true, name = Path.GetFileNameWithoutExtension(path) };

        AssetDatabase.CreateAsset(clip, path);
        AssetDatabase.SaveAssets();
        return clip;
    }

    private static void CreateFolders(string folder)
    {
        string[] parts = folder.Split('/');
        string current = parts[0];

        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    #region 메뉴

    [MenuItem("Assets/Create/Animation (Legacy)", false, 402)]
    private static void CreateFromMenu()
    {
        string folder = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (string.IsNullOrEmpty(folder)) folder = "Assets";
        else if (!AssetDatabase.IsValidFolder(folder)) folder = Path.GetDirectoryName(folder)?.Replace('\\', '/');

        AnimationClip clip = CreateLegacyClip(folder, "New Legacy Animation");
        Selection.activeObject = clip;
        EditorGUIUtility.PingObject(clip);
    }

    [MenuItem("Assets/Animation/Legacy 켜기")]
    private static void TurnOn() => SetSelected(true);

    [MenuItem("Assets/Animation/Legacy 끄기")]
    private static void TurnOff() => SetSelected(false);

    [MenuItem("Assets/Animation/Legacy 켜기", true)]
    [MenuItem("Assets/Animation/Legacy 끄기", true)]
    private static bool HasSelectedClip() => Selection.GetFiltered<AnimationClip>(SelectionMode.Assets).Length > 0;

    private static void SetSelected(bool legacy)
    {
        AnimationClip[] clips = Selection.GetFiltered<AnimationClip>(SelectionMode.Assets);
        for (int i = 0; i < clips.Length; i++)
            SetLegacy(clips[i], legacy);

        AssetDatabase.SaveAssets();
    }

    #endregion
}
