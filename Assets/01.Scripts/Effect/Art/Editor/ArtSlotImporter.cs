using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// <see cref="ArtSlotTableSO.ArtFolder"/> 아래 그림의 들여오기 설정 고정 + 슬롯 표 채우기.
/// 설정: Sprite Single, Point, 압축 없음, 밉맵 끔, Full Rect, PPU = <see cref="ArtSlotTableSO.PixelsPerUnit"/>. 들여올 때마다 덮어쓴다(손으로 바꿔도 돌아온다).
/// 표: 파일 이름(확장자 뺀) = 슬롯 이름 → <see cref="ArtSlotTableSO.Entry.art"/>. 지우면 비운다. 표에 없는 이름은 경고.
/// </summary>
public class ArtSlotImporter : AssetPostprocessor
{
    private static bool InArtFolder(string path) => path.Replace('\\', '/').StartsWith(ArtSlotTableSO.ArtFolder + "/");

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
        foreach (string p in imported) any |= InArtFolder(p);
        foreach (string p in deleted) any |= InArtFolder(p);
        foreach (string p in moved) any |= InArtFolder(p);
        foreach (string p in movedFrom) any |= InArtFolder(p);
        if (!any) return;

        // 슬롯 그림이 바뀔 때 표를 통째로 다시 맞춘다(몇 줄 안 된다).
        EditorApplication.delayCall += Sync;
    }

    [MenuItem("Tools/Art Slots/Sync Table")]
    public static void Sync()
    {
        ArtSlotTableSO table = Resources.Load<ArtSlotTableSO>(ArtSlotTableSO.ResourcePath);
        if (table == null) return;

        bool dirty = false;
        foreach (ArtSlotTableSO.Entry e in table.Entries)
        {
            if (e == null || string.IsNullOrEmpty(e.slot)) continue;
            Sprite found = AssetDatabase.LoadAssetAtPath<Sprite>(ArtSlotTableSO.ArtFolder + "/" + e.slot + ".png");
            if (found == e.art) continue;
            e.art = found;
            dirty = true;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Sprite", new[] { ArtSlotTableSO.ArtFolder }))
        {
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
            if (table.FindEntry(name) == null)
                Debug.LogWarning($"[ArtSlot] '{name}' — 슬롯 표(Resources/ArtSlotTable)에 없는 이름. docs/ART.md의 슬롯 이름으로 바꿀 것.");
        }

        if (!dirty) return;
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssetIfDirty(table);
    }
}
