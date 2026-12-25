using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// <see cref="ArtSlotTableSO.ArtFolder"/> 아래 그림의 들여오기 설정 고정 + 슬롯 표 채우기.
/// 설정: Sprite Single, Point, 압축 없음, 밉맵 끔, Full Rect, PPU = <see cref="ArtSlotTableSO.PixelsPerUnit"/>. 들여올 때마다 덮어쓴다(손으로 바꿔도 돌아온다).
/// 표: 줄 = <see cref="ArtSlotCatalogSO"/> 슬롯, 파일 이름(확장자 뺀) = 슬롯 이름 → <see cref="ArtSlotTableSO.Entry.art"/>. 지우면 비운다. 카탈로그에 없는 이름은 경고.
/// </summary>
public class ArtSlotImporter : AssetPostprocessor
{
    private static bool InArtFolder(string path) => path.Replace('\\', '/').StartsWith(ArtSlotTableSO.ArtFolder + "/");

    // 카탈로그를 저장해도 표를 맞춘다(슬롯 더하기·빼기).
    private static bool Watched(string path) => InArtFolder(path) || path == ArtSlotCatalogSO.AssetPath;

    private void OnPreprocessTexture()
    {
        if (!InArtFolder(assetPath)) return;

        TextureImporter ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = ArtSlotTableSO.PixelsPerUnit;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;

        TextureImporterSettings s = new();
        ti.ReadTextureSettings(s);
        s.spriteMeshType = SpriteMeshType.FullRect;
        ti.SetTextureSettings(s);
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        bool any = false;
        foreach (string p in imported) any |= Watched(p);
        foreach (string p in deleted) any |= Watched(p);
        foreach (string p in moved) any |= Watched(p);
        foreach (string p in movedFrom) any |= Watched(p);
        if (!any) return;

        // 슬롯 그림이 바뀔 때 표를 통째로 다시 맞춘다(몇 줄 안 된다).
        EditorApplication.delayCall += Sync;
    }

    // 도메인 리로드(컴파일·플레이 진입·종료)마다 한 번 — 리로드에 걸려 delayCall이 날아간 지우기도 맞춘다.
    [InitializeOnLoadMethod]
    private static void SyncOnLoad() => EditorApplication.delayCall += Sync;

    // 슬롯 그림 =<폴더>/<슬롯>.png 한 장(psd·aseprite는 경고만 — 같은 이름 여러 확장자가 갈리지 않게).
    private static Sprite FindSlotSprite(string slot) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtSlotTableSO.ArtFolder + "/" + slot + ".png");

    /// <summary>
    /// 런타임 표를 카탈로그에 맞춘다 — 줄 = 카탈로그 슬롯(같은 순서), art = 폴더의 PNG. 창(<see cref="ArtSlotWindow"/>)의 Sync 버튼도 이것.
    /// </summary>
    public static void Sync()
    {
        ArtSlotTableSO table = Resources.Load<ArtSlotTableSO>(ArtSlotTableSO.ResourcePath);
        ArtSlotCatalogSO catalog = ArtSlotCatalogSO.Load();
        if (table == null || catalog == null) return;
        if (catalog.Entries == null || catalog.Entries.Count == 0)
        {
            // 빈 카탈로그(로드 실패·초기화 직후)로 다시 지으면 표가 통째로 비어 런타임 그림이 다 빠진다.
            Debug.LogWarning("[ArtSlot] 카탈로그가 비어 있어 표 동기화를 건너뛴다.");
            return;
        }

        bool dirty = false;
        List<ArtSlotTableSO.Entry> rows = table.Entries;
        List<string> names = new();
        foreach (ArtSlotCatalogSO.Entry c in catalog.Entries)
            if (c != null && !string.IsNullOrEmpty(c.slot) && !names.Contains(c.slot)) names.Add(c.slot);

        // 줄 구성(이름·순서)이 카탈로그와 다르면 다시 짓는다 — art는 아래에서 채운다.
        bool sameRows = rows.Count == names.Count;
        for (int i = 0; sameRows && i < names.Count; i++) sameRows = rows[i] != null && rows[i].slot == names[i];
        if (!sameRows)
        {
            rows.Clear();
            foreach (string n in names) rows.Add(new ArtSlotTableSO.Entry { slot = n });
            dirty = true;
        }

        foreach (ArtSlotTableSO.Entry e in rows)
        {
            Sprite found = FindSlotSprite(e.slot);
            // 지운 파일을 가리키는 칸은 == null이지만 진짜 null이 아니다(빠진 참조) — 그것도 비워 저장한다.
            bool same = found != null ? found == e.art : ReferenceEquals(e.art, null);
            if (same) continue;
            e.art = found;
            dirty = true;
        }

        // 폴더의 모든 에셋(README·폴더 빼고) — psd·aseprite처럼 PNG 아닌 그림도 잡아 경고한다.
        foreach (string guid in AssetDatabase.FindAssets("", new[] { ArtSlotTableSO.ArtFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetDatabase.IsValidFolder(path) || path.EndsWith(".md", System.StringComparison.OrdinalIgnoreCase)) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            if (!path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
                Debug.LogWarning($"[ArtSlot] '{Path.GetFileName(path)}' — 슬롯 그림은 .png만 읽는다. PNG로 내보내 넣을 것.");
            else if (table.FindEntry(name) == null)
                Debug.LogWarning($"[ArtSlot] '{name}' — 슬롯 카탈로그에 없는 이름. Tools/Art Slots의 슬롯 이름으로 바꾸거나 카탈로그에 슬롯을 더할 것.");
        }

        if (!dirty) return;
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssetIfDirty(table);
    }
}
