using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 아트 슬롯 창(<c>Tools/Art Slots</c>) — 그려야 할 그림 전부: 미리보기·상태·필요 크기·쓰는 곳, 스프라이트 칸(끌어 놓기·고르기 → <see cref="Link"/>, 참조만).
/// 목록 원본 = <see cref="ArtSlotCatalogSO"/>. 표의 줄 구성·<c>Art/&lt;슬롯&gt;.png</c> 대체 채우기는 <see cref="ArtSlotImporter"/>.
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

    private GUIStyle _wrap;
    private GUIStyle _status;

    [MenuItem("Tools/Art Slots")]
    public static void Open() => GetWindow<ArtSlotWindow>("Art Slots");

    private void OnEnable()
    {
        _catalog = ArtSlotCatalogSO.Load();
        EditorApplication.projectChanged += Repaint;
    }

    private void OnDisable() => EditorApplication.projectChanged -= Repaint;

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
            $"PPU {ArtSlotTableSO.PixelsPerUnit} (1칸 = {ArtSlotTableSO.PixelsPerUnit}px) · 줄 오른쪽 칸에 스프라이트를 끌어 놓거나 고르면 잇는다(참조만 — 파일·들여오기 설정 그대로, 자른 시트 한 장도 됨)\n" +
            $"대체: {ArtSlotTableSO.ArtFolder}/<슬롯>.png가 있고 칸이 비어 있으면 그것으로 채운다(그 폴더만 들여오기 자동 — PixelLab 출력용)\n" +
            "연결됨 = 잇는 순간 게임에서 바뀜(임시 그림 크기에 맞춤) · 미연결 = 그림이 오면 쓰는 곳을 잇는다\n" +
            "새 슬롯은 카탈로그(ArtSlotCatalog)에 더한다",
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
            ArtSlotImporter.Sync();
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
        Sprite art = ArtSlotTableSO.GetArt(e.slot);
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

        // 스프라이트 칸(끌어 놓기·고르기, 시트를 놓으면 첫 장) + 파일 보기
        Rect field = new(row.xMax - dropW - 4, row.y + 4, dropW, 18);
        EditorGUI.BeginChangeCheck();
        Sprite picked = (Sprite)EditorGUI.ObjectField(field, art, typeof(Sprite), false);
        if (EditorGUI.EndChangeCheck())
        {
            string slot = e.slot;
            // OnGUI 도중 에셋 저장을 하면 레이아웃이 깨질 수 있다 — 다음 틱으로 미룬다.
            EditorApplication.delayCall += () =>
            {
                Link(slot, picked);
                if (this != null) Repaint();
            };
        }
        Rect ping = new(field.x, field.yMax + 4, dropW, 18);
        using (new EditorGUI.DisabledScope(art == null))
        {
            if (GUI.Button(ping, "파일 보기"))
            {
                Selection.activeObject = art;
                EditorGUIUtility.PingObject(art);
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

    /// <summary>
    /// 슬롯에 스프라이트를 잇는다 — 런타임 표(<see cref="ArtSlotTableSO.Entry.art"/>)에 참조만 넣는다. 파일 복사·이름 바꾸기·들여오기 설정 변경 없음
    /// (사용자가 들여오기·자르기·PPU를 이미 맞춘 스프라이트, 자른 시트의 한 장도 됨). null = 연결 끊기(Art/&lt;슬롯&gt;.png가 있으면 Sync가 그것으로 채운다).
    /// </summary>
    public static bool Link(string slot, Sprite sprite)
    {
        ArtSlotTableSO table = Resources.Load<ArtSlotTableSO>(ArtSlotTableSO.ResourcePath);
        ArtSlotTableSO.Entry e = table != null ? table.FindEntry(slot) : null;
        if (e == null)
        {
            Debug.LogError($"[ArtSlot] 표에 슬롯 {slot}이 없다 — Sync 먼저.");
            return false;
        }
        if (ReferenceEquals(e.art, sprite)) return true; // 빠진 참조(== null이지만 진짜 null 아님)는 비워 저장한다

        Undo.RecordObject(table, "Link Art Slot");
        e.art = sprite;
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssetIfDirty(table);
        Debug.Log($"[ArtSlot] {slot} ← {(sprite != null ? AssetDatabase.GetAssetPath(sprite) + " (" + sprite.name + ")" : "비움")}");
        return true;
    }
}
