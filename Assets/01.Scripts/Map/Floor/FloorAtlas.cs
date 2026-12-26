using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// 바닥 그림을 셰이더(<c>Gunner/MapTerrain</c>)용으로 묶는다 — 맵을 깔 때 한 번(<see cref="MapChunkView.Bind"/>).
/// <see cref="Array"/>: 바닥 스프라이트 한 장 = 한 층(GPU 복사, 읽기 가능 불필요). 0층부터 = 지형 묶음 Floor 스프라이트(그림 없는 바닥이 쓴다).
/// <see cref="Info"/>: 256×2 — 0줄 (색 rgb, 노이즈/0.3), 1줄 (첫 층, 장 수). 모르는 Id = 기본 바닥 값.
/// 새 바닥 = <see cref="FloorDefSO"/> 하나 — 여기 코드는 안 바뀐다. 스프라이트는 Floor 스프라이트와 같은 크기·형식이어야 한다(아니면 경고 후 Floor 것).
/// </summary>
public sealed class FloorAtlas
{
    public const float NoiseScale = 0.3f;

    public Texture2DArray Array { get; private set; }
    public Texture2D Info { get; private set; }
    public int TileSize { get; private set; }

    public static FloorAtlas Build(FloorDatabaseSO db, MapTileSetSO set)
    {
        MapTileSetSO.Entry floorEntry = set != null ? set.Find(TerrainType.Floor) : null;
        if (floorEntry == null || floorEntry.sprites.Length == 0 || floorEntry.sprites[0] == null) return null;

        Sprite first = floorEntry.sprites[0];
        int size = (int)first.rect.width;
        GraphicsFormat format = first.texture.graphicsFormat;

        List<Sprite> slices = new();
        foreach (Sprite s in floorEntry.sprites)
            if (Fits(s, size, format)) slices.Add(s);
        int fallbackCount = slices.Count;

        // Id별 (첫 층, 장 수, 정의). 기본·목록 정의만 — 모르는 Id는 아래에서 기본으로.
        Dictionary<FloorDefSO, Vector2Int> groups = new();
        void AddGroup(FloorDefSO def)
        {
            if (def == null || groups.ContainsKey(def)) return;
            int start = slices.Count;
            foreach (Sprite s in def.Sprites)
            {
                if (s == null) continue;
                if (Fits(s, size, format)) slices.Add(s);
                else Debug.LogWarning($"[FloorAtlas] {def.name}: 스프라이트 {s.name}가 Floor 스프라이트({size}px, {format})와 크기·형식이 달라 빠진다", def);
            }

            groups[def] = slices.Count > start ? new Vector2Int(start, slices.Count - start) : new Vector2Int(0, fallbackCount);
        }

        if (db != null)
        {
            AddGroup(db.Default);
            foreach (FloorDefSO def in db.Floors) AddGroup(def);
        }

        var atlas = new FloorAtlas { TileSize = size };
        atlas.Array = new Texture2DArray(size, size, Mathf.Max(1, slices.Count), format, TextureCreationFlags.None)
        {
            name = "FloorArray",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        for (int i = 0; i < slices.Count; i++)
        {
            Rect r = slices[i].rect;
            Graphics.CopyTexture(slices[i].texture, 0, 0, (int)r.x, (int)r.y, size, size, atlas.Array, i, 0, 0, 0);
        }

        atlas.Info = new Texture2D(256, 2, TextureFormat.RGBA32, false, true)
        {
            name = "FloorInfo",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        Color32[] info = new Color32[512];
        for (int id = 0; id < 256; id++)
        {
            FloorDefSO def = db != null ? db.Find((byte)id) : null;
            Vector2Int group = def != null && groups.TryGetValue(def, out Vector2Int g) ? g : new Vector2Int(0, fallbackCount);
            Color tint = def != null ? def.Tint : Color.white;
            float noise = def != null ? def.Noise : 0f;
            info[id] = new Color32(ToByte(tint.r), ToByte(tint.g), ToByte(tint.b), ToByte(noise / NoiseScale));
            info[256 + id] = new Color32((byte)Mathf.Min(group.x, 255), (byte)Mathf.Min(group.y, 255), 0, 255);
        }

        atlas.Info.SetPixels32(info);
        atlas.Info.Apply(false, true);
        return atlas;
    }

    private static bool Fits(Sprite s, int size, GraphicsFormat format)
        => s != null && (int)s.rect.width == size && (int)s.rect.height == size && s.texture.graphicsFormat == format;

    // 색은 0~1로 자른다(셰이더 텍스처 한 바이트). 1보다 밝게는 못 한다.
    private static byte ToByte(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

    public void Destroy()
    {
        if (Array != null) Object.Destroy(Array);
        if (Info != null) Object.Destroy(Info);
        Array = null;
        Info = null;
    }
}
