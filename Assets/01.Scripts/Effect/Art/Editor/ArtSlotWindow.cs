using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 아트 슬롯 창(<c>Tools/Art Slots</c>) — 그려야 할 그림 전부: 미리보기·상태·필요 크기·쓰는 곳, PNG 끌어 놓기(→ <c>Art/&lt;슬롯&gt;.png</c>).
/// 목록 원본 = <see cref="ArtSlotCatalogSO"/>. 들여오기 설정·런타임 표는 <see cref="ArtSlotImporter"/>가 맞춘다.
/// </summary>
public class ArtSlotWindow : EditorWindow
{
    private const float RowHeight = 64f;
    private const float Thumb = 56f;

    private static readonly string[] StatusFilterLabels = { "상태 전부", "빈칸", "임시", "완료" };

    private ArtSlotCatalogSO _catalog;
    private Vector2 _scroll;
    private int _categoryFilter = -1; // -1 = 전부
    private int _statusFilter;        // 0 = 전부, 1.. = ArtSlotStatus + 1
    private string _search = "";

    // 슬롯 → 미리보기 스프라이트(그린 그림 있으면 그것). 프로젝트가 바뀌면 비운다.
    private readonly Dictionary<string, Sprite> _artCache = new();

    private GUIStyle _wrap;
    private GUIStyle _status;

    [MenuItem("Tools/Art Slots")]
    public static void Open() => GetWindow<ArtSlotWindow>("Art Slots");

    private void OnEnable()
    {
        _catalog = ArtSlotCatalogSO.Load();
        EditorApplication.projectChanged += OnProjectChanged;
    }

    private void OnDisable() => EditorApplication.projectChanged -= OnProjectChanged;

    private void OnProjectChanged()
    {
        _artCache.Clear();
        Repaint();
    }

    private Sprite ArtOf(string slot)
    {
        if (_artCache.TryGetValue(slot, out Sprite s)) return s;
        s = AssetDatabase.LoadAssetAtPath<Sprite>(ArtSlotCatalogSO.ArtPath(slot));
        _artCache[slot] = s;
        return s;
    }

    private void OnGUI()
    {
        _wrap ??= new GUIStyle(EditorStyles.label) { wordWrap = true, richText = true };
        _status ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };

        if (_catalog == null) _catalog = ArtSlotCatalogSO.Load();
        if (_catalog == null)
        {
            EditorGUILayout.HelpBox($"카탈로그가 없다: {ArtSlotCatalogSO.AssetPath}", MessageType.Error);
            return;
        }

        DrawHeader();
        DrawToolbar();

        List<ArtSlotCatalogSO.Entry> rows = new();
        int done = 0, temp = 0, empty = 0;
        foreach (ArtSlotCatalogSO.Entry e in _catalog.Entries)
        {
            if (e == null || string.IsNullOrEmpty(e.slot)) continue;
            ArtSlotStatus st = ArtSlotCatalogSO.StatusOf(e);
            if (st == ArtSlotStatus.Done) done++; else if (st == ArtSlotStatus.Temp) temp++; else empty++;
            if (Passes(e, st)) rows.Add(e);
        }

        EditorGUILayout.LabelField($"슬롯 {done + temp + empty} — 완료 {done} · 임시 {temp} · 빈칸 {empty}   (보이는 줄 {rows.Count})", EditorStyles.miniLabel);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        foreach (ArtSlotCatalogSO.Entry e in rows) DrawRow(e);
        EditorGUILayout.EndScrollView();
    }

    private void DrawHeader()
    {
        EditorGUILayout.HelpBox(
            $"PPU {ArtSlotTableSO.PixelsPerUnit} (1칸 = {ArtSlotTableSO.PixelsPerUnit}px) · 파일 = {ArtSlotTableSO.ArtFolder}/<슬롯>.png · PNG만\n" +
            "들여오기 자동: Sprite Single · Point · 무압축 · 밉맵 끔 · Full Rect (손으로 바꿔도 돌아온다)\n" +
            "연결됨 = 넣는 순간 게임에서 바뀜(임시 그림 크기에 맞춤) · 미연결 = 그림이 오면 쓰는 곳을 잇는다\n" +
            "새 슬롯은 카탈로그(ArtSlotCatalog)에 더한다 — 줄 오른쪽 칸에 PNG를 끌어 놓으면 이름을 맞춰 넣는다",
            MessageType.None);
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        string[] cats = System.Enum.GetNames(typeof(ArtSlotCategory));
        string[] catLabels = new string[cats.Length + 1];
        catLabels[0] = "분류 전부";
        for (int i = 0; i < cats.Length; i++) catLabels[i + 1] = cats[i];
        _categoryFilter = EditorGUILayout.Popup(_categoryFilter + 1, catLabels, EditorStyles.toolbarPopup, GUILayout.Width(100)) - 1;
        _statusFilter = EditorGUILayout.Popup(_statusFilter, StatusFilterLabels, EditorStyles.toolbarPopup, GUILayout.Width(80));
        _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120));

        GUILayout.FlexibleSpace();
        if (GUILayout.Button("카탈로그", EditorStyles.toolbarButton, GUILayout.Width(60)))
        {
            Selection.activeObject = _catalog;
            EditorGUIUtility.PingObject(_catalog);
        }
        if (GUILayout.Button("Sync", EditorStyles.toolbarButton, GUILayout.Width(44)))
        {
            ArtSlotImporter.Sync();
            _artCache.Clear();
        }
        EditorGUILayout.EndHorizontal();
    }

    private bool Passes(ArtSlotCatalogSO.Entry e, ArtSlotStatus st)
    {
        if (_categoryFilter >= 0 && (int)e.category != _categoryFilter) return false;
        if (_statusFilter > 0 && (int)st != _statusFilter - 1) return false;
        if (string.IsNullOrEmpty(_search)) return true;
        return Contains(e.slot) || Contains(e.usedBy) || Contains(e.notes) || Contains(e.placeholderNote);
    }

    private bool Contains(string s) => !string.IsNullOrEmpty(s) && s.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0;

    private void DrawRow(ArtSlotCatalogSO.Entry e)
    {
        ArtSlotStatus st = ArtSlotCatalogSO.StatusOf(e);
        Sprite art = ArtOf(e.slot);
        Sprite shown = art != null ? art : e.placeholder;

        Rect row = EditorGUILayout.GetControlRect(false, RowHeight);
        EditorGUI.DrawRect(row, new Color(0f, 0f, 0f, 0.12f));

        // 미리보기
        Rect thumb = new(row.x + 4, row.y + 4, Thumb, Thumb);
        EditorGUI.DrawRect(thumb, new Color(0.15f, 0.15f, 0.15f));
        if (shown != null) DrawSprite(thumb, shown, art == null);
        else GUI.Label(thumb, "없음", _status);

        // 상태
        Rect status = new(thumb.xMax + 4, row.y + 4, 40, 20);
        Color prev = GUI.color;
        GUI.color = st == ArtSlotStatus.Done ? new Color(0.5f, 1f, 0.5f) : st == ArtSlotStatus.Temp ? new Color(1f, 0.85f, 0.4f) : new Color(1f, 0.5f, 0.5f);
        GUI.Label(status, ArtSlotCatalogSO.StatusLabel(st), _status);
        GUI.color = prev;
        GUI.Label(new Rect(status.x, status.yMax, 40, 16), e.linked ? "연결됨" : "미연결", EditorStyles.centeredGreyMiniLabel);
        GUI.Label(new Rect(status.x, status.yMax + 16, 40, 16), e.category.ToString(), EditorStyles.centeredGreyMiniLabel);

        // 글
        const float dropW = 110f;
        float textX = status.xMax + 6;
        Rect text = new(textX, row.y + 2, row.xMax - dropW - 8 - textX, RowHeight - 4);
        string temp = !string.IsNullOrEmpty(e.placeholderNote) ? $"  ·  지금: {e.placeholderNote}" : "";
        string notes = !string.IsNullOrEmpty(e.notes) ? $"\n<color=#999999>{e.notes}</color>" : "";
        GUI.Label(text, $"<b>{e.slot}</b>   {ArtSlotCatalogSO.SizeLabel(e)}\n{e.usedBy}{temp}{notes}", _wrap);

        // 끌어 놓기 + 파일
        Rect drop = new(row.xMax - dropW - 4, row.y + 4, dropW, RowHeight - 28);
        DrawDropZone(drop, e.slot);
        Rect ping = new(drop.x, drop.yMax + 2, dropW, 18);
        using (new EditorGUI.DisabledScope(art == null))
        {
            if (GUI.Button(ping, "파일 보기"))
            {
                Object file = AssetDatabase.LoadMainAssetAtPath(ArtSlotCatalogSO.ArtPath(e.slot));
                Selection.activeObject = file;
                EditorGUIUtility.PingObject(file);
            }
        }

        GUILayout.Space(2);
    }

    private static void DrawSprite(Rect area, Sprite s, bool placeholder)
    {
        Rect tr = s.textureRect;
        Texture tex = s.texture;
        if (tex == null) return;
        float scale = Mathf.Min(area.width / tr.width, area.height / tr.height);
        Vector2 size = new(tr.width * scale, tr.height * scale);
        Rect r = new(area.center.x - size.x * 0.5f, area.center.y - size.y * 0.5f, size.x, size.y);
        Rect uv = new(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
        Color prev = GUI.color;
        if (placeholder) GUI.color = new Color(1f, 1f, 1f, 0.55f); // 임시 그림은 흐리게
        GUI.DrawTextureWithTexCoords(r, tex, uv, true);
        GUI.color = prev;
    }

    private void DrawDropZone(Rect r, string slot)
    {
        Event ev = Event.current;
        bool over = r.Contains(ev.mousePosition);
        GUI.Box(r, over && DragAndDrop.paths.Length > 0 ? "놓으면 넣기" : "PNG 끌어 놓기", EditorStyles.helpBox);
        if (!over) return;

        if (ev.type == EventType.DragUpdated)
        {
            DragAndDrop.visualMode = SinglePng(DragAndDrop.paths) != null ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            ev.Use();
        }
        else if (ev.type == EventType.DragPerform)
        {
            string src = SinglePng(DragAndDrop.paths);
            if (src == null) return;
            DragAndDrop.AcceptDrag();
            ev.Use();

            // OnGUI 레이아웃 도중 대화창·임포트를 하면 레이아웃이 깨진다 — 다음 틱으로 미룬다.
            EditorApplication.delayCall += () =>
            {
                ImportInto(slot, src, true);
                if (this == null) return; // 그 사이 창이 닫혔다
                _artCache.Clear();
                Repaint();
            };
        }
    }

    private static string SinglePng(string[] paths)
    {
        if (paths == null || paths.Length != 1) return null;
        return paths[0].EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) ? paths[0] : null;
    }

    /// <summary>
    /// PNG를 슬롯 자리(<c>Art/&lt;슬롯&gt;.png</c>)로. 이미 있으면 내용만 덮어 GUID 유지. Art 폴더 안의 다른 이름이면 이름 바꾸기 —
    /// 그 이름이 다른 슬롯이면 물어본다(기본 복사, 옮기면 그 슬롯이 빈다). 프로젝트의 다른 곳이면 복사(원본 둠), 프로젝트 밖이면 파일 복사.
    /// 경로는 전체 경로로 바꿔 대소문자 무시로 비교 — 탐색기에서 온 절대 경로도 프로젝트 안이면 에셋으로 다룬다.
    /// 들여오기 설정·표 채우기는 <see cref="ArtSlotImporter"/>.
    /// </summary>
    public static bool ImportInto(string slot, string sourcePath, bool confirmOverwrite)
    {
        string target = ArtSlotCatalogSO.ArtPath(slot);
        string srcFull = Path.GetFullPath(sourcePath).Replace('\\', '/');
        string targetFull = Path.GetFullPath(target).Replace('\\', '/');
        if (string.Equals(srcFull, targetFull, System.StringComparison.OrdinalIgnoreCase)) return true;

        string src = ToAssetPath(srcFull);
        bool inProject = src != null;

        try
        {
            if (File.Exists(target))
            {
                if (confirmOverwrite && !EditorUtility.DisplayDialog("아트 슬롯", $"{slot}.png를 덮어쓸까?", "덮어쓰기", "그만"))
                    return false;
                File.Copy(srcFull, targetFull, true);
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
            }
            else if (inProject && src.StartsWith(ArtSlotTableSO.ArtFolder + "/", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!MoveOrCopyFromArtFolder(slot, src, target)) return false;
            }
            else if (inProject)
            {
                if (!AssetDatabase.CopyAsset(src, target)) { Fail($"복사 실패: {src}"); return false; }
            }
            else
            {
                File.Copy(srcFull, targetFull, false);
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
            }
        }
        catch (System.Exception e)
        {
            Fail($"{Path.GetFileName(srcFull)} → {slot}.png 실패: {e.Message}");
            return false;
        }

        Debug.Log($"[ArtSlot] {slot} ← {Path.GetFileName(srcFull)}");
        return true;
    }

    /// <summary>Art 폴더 안 파일. 이름이 다른 카탈로그 슬롯이면 옮기기 전에 묻는다 — 말없이 옮기면 그 슬롯의 그림이 사라진다.</summary>
    private static bool MoveOrCopyFromArtFolder(string slot, string src, string target)
    {
        string otherSlot = Path.GetFileNameWithoutExtension(src);
        ArtSlotCatalogSO catalog = ArtSlotCatalogSO.Load();
        bool isOtherSlot = catalog != null && catalog.FindEntry(otherSlot) != null;

        if (isOtherSlot)
        {
            int choice = EditorUtility.DisplayDialogComplex("아트 슬롯",
                $"{otherSlot}.png는 슬롯 {otherSlot}의 그림이다. 옮기면 그 슬롯이 빈다.", "복사", "그만", "옮기기");
            if (choice == 1) return false;
            if (choice == 0)
            {
                if (!AssetDatabase.CopyAsset(src, target)) { Fail($"복사 실패: {src}"); return false; }
                return true;
            }
        }

        string err = AssetDatabase.MoveAsset(src, target);
        if (!string.IsNullOrEmpty(err)) { Fail($"이름 바꾸기 실패: {err}"); return false; }
        return true;
    }

    /// <summary>전체 경로 → <c>Assets/...</c>. 프로젝트 밖이면 null.</summary>
    private static string ToAssetPath(string fullPath)
    {
        string dataPath = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
        if (string.Equals(fullPath, dataPath, System.StringComparison.OrdinalIgnoreCase)) return "Assets";
        if (!fullPath.StartsWith(dataPath + "/", System.StringComparison.OrdinalIgnoreCase)) return null;
        return "Assets" + fullPath.Substring(dataPath.Length);
    }

    private static void Fail(string message)
    {
        Debug.LogError($"[ArtSlot] {message}");
        EditorUtility.DisplayDialog("아트 슬롯", message, "확인");
    }
}
