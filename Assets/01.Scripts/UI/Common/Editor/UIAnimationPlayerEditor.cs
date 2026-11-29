using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// <see cref="UIAnimationPlayer"/> 인스펙터 — Show/Hide 칸 옆에 "새로" 버튼(레거시 클립을 만들어 끼운다), 레거시가 아닌 클립 경고와 바꾸기 버튼.
/// 버튼은 할 일을 적어 두고 그리기가 끝난 뒤 실행한다(CONVENTIONS 에디터 툴).
/// </summary>
[CustomEditor(typeof(UIAnimationPlayer))]
[CanEditMultipleObjects]
public class UIAnimationPlayerEditor : Editor
{
    private SerializedProperty _show;
    private SerializedProperty _hide;
    private SerializedProperty _clips;
    private SerializedProperty _unscaled;
    private SerializedProperty _speed;

    private Action _pending;

    private void OnEnable()
    {
        _show = serializedObject.FindProperty("_showClip");
        _hide = serializedObject.FindProperty("_hideClip");
        _clips = serializedObject.FindProperty("_clips");
        _unscaled = serializedObject.FindProperty("_unscaledTime");
        _speed = serializedObject.FindProperty("_speed");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawClipField(_show, "Show");
        DrawClipField(_hide, "Hide");
        EditorGUILayout.PropertyField(_clips, true);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(_unscaled);
        EditorGUILayout.PropertyField(_speed);

        serializedObject.ApplyModifiedProperties();

        DrawLegacyWarning();

        if (_pending == null) return;

        Action run = _pending;
        _pending = null;
        run();
    }

    private void DrawClipField(SerializedProperty property, string suffix)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PropertyField(property);

            using (new EditorGUI.DisabledScope(serializedObject.isEditingMultipleObjects || property.objectReferenceValue != null))
            {
                if (GUILayout.Button("새로", GUILayout.Width(44)))
                {
                    string propertyPath = property.propertyPath;
                    UIAnimationPlayer player = (UIAnimationPlayer)target;
                    _pending = () => CreateAndAssign(player, propertyPath, suffix);
                }
            }
        }
    }

    private static void CreateAndAssign(UIAnimationPlayer player, string propertyPath, string suffix)
    {
        AnimationClip clip = LegacyClipTools.CreateLegacyClip(LegacyClipTools.AutoLegacyFolder, $"{player.gameObject.name}_{suffix}");

        SerializedObject so = new(player);
        so.FindProperty(propertyPath).objectReferenceValue = clip;
        so.ApplyModifiedProperties();

        EditorGUIUtility.PingObject(clip);
    }

    private void DrawLegacyWarning()
    {
        List<AnimationClip> bad = targets.OfType<UIAnimationPlayer>()
            .SelectMany(p => p.EnumerateClips())
            .Where(c => c != null && !c.legacy)
            .Distinct()
            .ToList();

        if (bad.Count == 0) return;

        EditorGUILayout.HelpBox($"레거시가 아닌 클립: {string.Join(", ", bad.Select(c => c.name))}\n이대로는 재생되지 않습니다.", MessageType.Warning);

        if (GUILayout.Button("Legacy로 바꾸기"))
        {
            _pending = () =>
            {
                foreach (AnimationClip clip in bad) LegacyClipTools.SetLegacy(clip, true);
                AssetDatabase.SaveAssets();
            };
        }
    }
}
