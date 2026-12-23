using System;
using UnityEditor;
using UnityEngine;

/// <summary><see cref="TutorialCondition"/> 칸 — 위에 종류 고르기(상속한 클래스 전부), 아래에 그 필드.</summary>
[CustomPropertyDrawer(typeof(TutorialCondition), true)]
public class TutorialConditionDrawer : PropertyDrawer
{
    private static Type[] s_types;
    private static string[] s_names;

    private static void Collect()
    {
        if (s_types != null) return;
        TypeCache.TypeCollection found = TypeCache.GetTypesDerivedFrom<TutorialCondition>();
        System.Collections.Generic.List<Type> types = new() { null };
        foreach (Type t in found)
            if (!t.IsAbstract && !t.IsGenericType) types.Add(t);
        s_types = types.ToArray();
        s_names = new string[s_types.Length];
        s_names[0] = "(없음)";
        const string prefix = "TutorialCond";
        for (int i = 1; i < s_types.Length; i++)
        {
            string name = s_types[i].Name;
            s_names[i] = name.StartsWith(prefix) ? name.Substring(prefix.Length) : name;
        }
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => EditorGUI.GetPropertyHeight(property, label, true) + EditorGUIUtility.singleLineHeight + 2f;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        Collect();
        Type current = property.managedReferenceValue?.GetType();
        int index = Mathf.Max(0, Array.IndexOf(s_types, current));

        Rect line = new(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        int picked = EditorGUI.Popup(line, label.text, index, s_names);
        if (picked != index)
        {
            property.managedReferenceValue = s_types[picked] != null ? Activator.CreateInstance(s_types[picked]) : null;
            property.serializedObject.ApplyModifiedProperties();
        }

        Rect body = new(position.x, line.yMax + 2f, position.width, position.height - line.height - 2f);
        EditorGUI.PropertyField(body, property, new GUIContent("조건 값"), true);
    }
}
