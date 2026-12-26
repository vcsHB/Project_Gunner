using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// 맵 파일 자리. 내장 = <c>StreamingAssets/Maps</c>(읽기만), 사용자 = <c>persistentDataPath/Maps</c>(에디터가 저장).
/// 파일 이름은 사용자 입력에서 <see cref="SafeFileName"/>로. StreamingAssets를 File로 읽으므로 PC 전용(안드로이드는 UnityWebRequest 필요).
/// </summary>
public static class MapLibrary
{
    public const string FolderName = "Maps";

    public struct Entry
    {
        /// <summary>확장자 뺀 파일 이름.</summary>
        public string FileName;

        public string Path;
        public bool BuiltIn;
    }

    public static string BuiltInDir => System.IO.Path.Combine(Application.streamingAssetsPath, FolderName);
    public static string UserDir => System.IO.Path.Combine(Application.persistentDataPath, FolderName);

    /// <summary>사용자 맵 저장 경로. 이름은 안전한 파일 이름으로 바꾼다.</summary>
    public static string UserPath(string name) => System.IO.Path.Combine(UserDir, SafeFileName(name) + MapFile.Extension);

    public static string BuiltInPath(string name) => System.IO.Path.Combine(BuiltInDir, SafeFileName(name) + MapFile.Extension);

    /// <summary>내장 먼저, 그다음 사용자 맵. 이름순. results를 비우고 채운다.</summary>
    public static void List(List<Entry> results)
    {
        results.Clear();
        AddFrom(BuiltInDir, true, results);
        AddFrom(UserDir, false, results);
    }

    private static void AddFrom(string dir, bool builtIn, List<Entry> results)
    {
        if (!Directory.Exists(dir)) return;
        string[] files = Directory.GetFiles(dir, "*" + MapFile.Extension);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string f in files)
            results.Add(new Entry { FileName = System.IO.Path.GetFileNameWithoutExtension(f), Path = f, BuiltIn = builtIn });
    }

    private static readonly HashSet<char> s_invalid = new(System.IO.Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };

    private static readonly HashSet<string> s_reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public const int MaxFileNameLength = 64;

    /// <summary>
    /// 사용자 입력 → 어느 OS에서나 쓸 수 있는 파일 이름. 금지 문자·제어 문자 → '_', 앞뒤 공백·점 제거(경로 오르기 ".." 막음),
    /// 예약 이름(CON 등) 앞에 '_', 길이 <see cref="MaxFileNameLength"/>, 비면 "Map". 한글 등은 그대로.
    /// </summary>
    public static string SafeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Map";

        var sb = new StringBuilder(name.Length);
        foreach (char c in name.Trim())
            sb.Append(char.IsControl(c) || s_invalid.Contains(c) ? '_' : c);

        string s = sb.ToString().Trim(' ', '.');
        if (s.Length > MaxFileNameLength) s = s.Substring(0, MaxFileNameLength).TrimEnd(' ', '.');
        if (s.Length == 0) return "Map";

        int dot = s.IndexOf('.');
        string stem = dot >= 0 ? s.Substring(0, dot) : s;
        if (s_reserved.Contains(stem)) s = "_" + s;
        return s;
    }
}
