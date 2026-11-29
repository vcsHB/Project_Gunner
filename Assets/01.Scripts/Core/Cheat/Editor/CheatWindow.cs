using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// <c>Tools > Cheats</c> — <see cref="CheatAttribute"/>가 붙은 정적 메서드를 묶음별 버튼으로 띄운다. 새 치트는 메서드에 속성만 붙이면 된다.
/// 묶음 머리에는 <see cref="CheatInfoAttribute"/>의 상태 글(플레이 중 계속 갱신). 입력 칸의 값·접힘은 EditorPrefs에(개인 것이라 에셋으로 두지 않는다).
/// </summary>
public class CheatWindow : EditorWindow
{
    private const string PrefPrefix = "Gunner.Cheat.";

    private readonly Dictionary<string, object[]> _args = new();
    private Vector2 _scroll;
    private string _search = "";

    [MenuItem("Tools/Cheats")]
    private static void Open() => GetWindow<CheatWindow>("Cheats");

    private void OnEnable() => CheatRegistry.Invalidate();

    // 상태 글(남은 시간 등)이 흐르게.
    private void OnInspectorUpdate()
    {
        if (Application.isPlaying) Repaint();
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("다시 훑기", EditorStyles.toolbarButton, GUILayout.Width(64))) CheatRegistry.Invalidate();
        }

        if (!Application.isPlaying)
            EditorGUILayout.HelpBox("대부분의 치트는 플레이 중에만 누를 수 있습니다.", MessageType.Info);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        foreach (CheatRegistry.Category category in CheatRegistry.Categories)
            DrawCategory(category);

        EditorGUILayout.EndScrollView();
    }

    private void DrawCategory(CheatRegistry.Category category)
    {
        bool searching = !string.IsNullOrEmpty(_search);
        string foldKey = PrefPrefix + "Fold." + category.name;

        bool open = EditorPrefs.GetBool(foldKey, true);
        bool next = EditorGUILayout.BeginFoldoutHeaderGroup(open || searching, category.name);
        if (!searching && next != open) EditorPrefs.SetBool(foldKey, next);

        if (next)
        {
            if (Application.isPlaying && !searching)
            {
                foreach (CheatRegistry.Info info in category.infos)
                {
                    string text = CheatRegistry.Read(info);
                    if (!string.IsNullOrEmpty(text)) EditorGUILayout.HelpBox(text, MessageType.None);
                }
            }

            foreach (CheatRegistry.Entry entry in category.cheats)
            {
                if (searching && entry.attribute.Label.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                DrawCheat(entry);
            }
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(2);
    }

    private void DrawCheat(CheatRegistry.Entry entry)
    {
        object[] args = GetArgs(entry);
        bool enabled = Application.isPlaying || entry.attribute.EditMode;

        using (new EditorGUILayout.HorizontalScope())
        {
            for (int i = 0; i < entry.parameters.Length; i++)
            {
                EditorGUI.BeginChangeCheck();
                object value = DrawArg(entry.parameters[i], args[i]);
                if (EditorGUI.EndChangeCheck())
                {
                    args[i] = value;
                    SaveArg(entry, i, value);
                }
            }

            using (new EditorGUI.DisabledScope(!enabled))
            {
                GUIContent label = new(entry.attribute.Label, entry.attribute.Tooltip);
                if (GUILayout.Button(label, GUILayout.MinWidth(120)))
                    CheatRegistry.Invoke(entry, (object[])args.Clone());
            }
        }
    }

    private static object DrawArg(System.Reflection.ParameterInfo p, object value)
    {
        GUILayoutOption width = GUILayout.Width(70);

        if (p.ParameterType == typeof(int)) return EditorGUILayout.IntField((int)value, width);
        if (p.ParameterType == typeof(float)) return EditorGUILayout.FloatField((float)value, width);
        if (p.ParameterType == typeof(double)) return EditorGUILayout.DoubleField((double)value, width);
        if (p.ParameterType == typeof(bool)) return EditorGUILayout.ToggleLeft(p.Name, (bool)value, GUILayout.Width(70));
        return EditorGUILayout.TextField((string)value ?? "", width);
    }

    private object[] GetArgs(CheatRegistry.Entry entry)
    {
        if (_args.TryGetValue(entry.Id, out object[] args)) return args;

        args = new object[entry.parameters.Length];
        for (int i = 0; i < args.Length; i++)
            args[i] = LoadArg(entry, i);

        _args[entry.Id] = args;
        return args;
    }

    private static object LoadArg(CheatRegistry.Entry entry, int index)
    {
        System.Reflection.ParameterInfo p = entry.parameters[index];
        string key = $"{PrefPrefix}{entry.Id}.{index}";
        object fallback = p.HasDefaultValue ? p.DefaultValue : null;

        if (p.ParameterType == typeof(int)) return EditorPrefs.GetInt(key, fallback is int i ? i : 0);
        if (p.ParameterType == typeof(float)) return EditorPrefs.GetFloat(key, fallback is float f ? f : 0f);
        if (p.ParameterType == typeof(double)) return double.TryParse(EditorPrefs.GetString(key, ""), out double d) ? d : fallback is double fd ? fd : 0d;
        if (p.ParameterType == typeof(bool)) return EditorPrefs.GetBool(key, fallback is bool b && b);
        return EditorPrefs.GetString(key, fallback as string ?? "");
    }

    private static void SaveArg(CheatRegistry.Entry entry, int index, object value)
    {
        string key = $"{PrefPrefix}{entry.Id}.{index}";

        switch (value)
        {
            case int i: EditorPrefs.SetInt(key, i); break;
            case float f: EditorPrefs.SetFloat(key, f); break;
            case double d: EditorPrefs.SetString(key, d.ToString("R")); break;
            case bool b: EditorPrefs.SetBool(key, b); break;
            case string s: EditorPrefs.SetString(key, s); break;
        }
    }
}
