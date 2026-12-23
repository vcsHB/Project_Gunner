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

    // 도메인 리로드(컴파일·플레이 진입·종료)마다 한 번 — 리로드에 걸려 delayCall이 날아간 지우기도 맞춘다.
    [InitializeOnLoadMethod]
    private static void SyncOnLoad() => EditorApplication.delayCall += Sync;

    // 슬롯 그림 =<폴더>/<슬롯>.png 한 장(psd·aseprite는 경고만 — 같은 이름 여러 확장자가 갈리지 않게).
    private static Sprite FindSlotSprite(string slot) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtSlotTableSO.ArtFolder + "/" + slot + ".png");

    [MenuItem("Tools/Art Slots/Sync Table")]
    public static void Sync()
    {
        ArtSlotTableSO table = Resources.Load<ArtSlotTableSO>(ArtSlotTableSO.ResourcePath);
        if (table == null) return;

        bool dirty = false;
        foreach (ArtSlotTableSO.Entry e in table.Entries)
        {
            if (e == null || string.IsNullOrEmpty(e.slot)) continue;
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
                Debug.LogWarning($"[ArtSlot] '{name}' — 슬롯 표(Resources/ArtSlotTable)에 없는 이름. docs/ART.md의 슬롯 이름으로 바꿀 것.");
        }

        if (!dirty) return;
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssetIfDirty(table);
    }
}
