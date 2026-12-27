using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// 바닥·벽 모양 그림을 셰이더(<c>Gunner/MapTerrain</c>)용으로 묶는다 — 맵을 깔 때 한 번(<see cref="MapChunkView.Bind"/>).
/// <see cref="Array"/>: 스프라이트 한 장 = 한 층(RGBA32 sRGB). 0층부터 = 지형 묶음 Floor 스프라이트(그림 없는 바닥이 쓴다), 뒤로 바닥 정의·벽 정의 그림.
/// 옮겨 담기: 형식이 같으면 <see cref="Graphics.CopyTexture(Texture, int, int, int, int, int, int, Texture, int, int, int, int)"/>, 다르면 임시 RT에 Blit 뒤 복사.
/// GPU 복사가 안 되는 기기면 그림 없이 흰 한 층(색·노이즈만) + 경고 한 번.
/// <see cref="Info"/>: 256×4 — 0줄 바닥 (색 rgb, 노이즈/0.3), 1줄 바닥 (첫 층, 장 수, 테두리 첫 층, 테두리면 255 — 조각 <see cref="FloorBorder"/>), 2줄 벽 모양 (색, 노이즈), 3줄 벽 모양 (첫 층, 장 수 — 0 = 그림 없음, 메시의 지형 스프라이트 × 색).
/// 모르는 바닥 Id = 기본 바닥 값. 벽 칸 Id는 칸 텍스처가 이미 판정에 맞게 고쳐 넣는다(<see cref="WallDatabaseSO.ResolveId"/>) — 모르는 Id 줄은 기본 외벽 값.
/// 새 바닥·벽 = <see cref="FloorDefSO"/>·<see cref="WallDefSO"/> 하나 — 여기 코드는 안 바뀐다. 스프라이트는 Floor 스프라이트와 같은 크기여야 한다(아니면 경고 후 뺌).
/// </summary>
public sealed class FloorAtlas
{
    public const float NoiseScale = 0.3f;
    public const int MaxSlices = 255; // 첫 층 번호가 Info 한 바이트
    private const int DefaultTileSize = 16;
    private const GraphicsFormat ArrayFormat = GraphicsFormat.R8G8B8A8_SRGB;

    public Texture2DArray Array { get; private set; }
    public Texture2D Info { get; private set; }
    public int TileSize { get; private set; }
    /// <summary>그림 없이 색만(GPU 복사 불가·실패).</summary>
    public bool ColorOnly { get; private set; }

    private static bool s_warnedCopy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_warnedCopy = false;

    public const int InfoRows = 4;

    // 배열 한 층 = 스프라이트 안 칸 하나(보통 칸 = 스프라이트 전체, 테두리 시트 = 그 안 조각).
    private readonly struct Piece
    {
        public readonly Sprite sprite;
        public readonly Vector2 offset;
        public Piece(Sprite s, Vector2Int o) { sprite = s; offset = o; }
    }

    public static FloorAtlas Build(FloorDatabaseSO db, MapTileSetSO set, WallDatabaseSO walls = null)
    {
        MapTileSetSO.Entry floorEntry = set != null ? set.Find(TerrainType.Floor) : null;
        Sprite[] floorSprites = floorEntry != null ? floorEntry.sprites : System.Array.Empty<Sprite>();
        // Floor 스프라이트가 없어도 null을 주지 않는다 — 흰 한 층(색만)
        int size = floorSprites.Length > 0 && floorSprites[0] != null ? (int)floorSprites[0].rect.width : DefaultTileSize;
        bool slicesFull = false;

        List<Piece> slices = new();
        // offset = 스프라이트 안 조각 왼쪽 아래(테두리 시트). cols×rows = 스프라이트가 칸 몇 개 크기여야 하나.
        bool TryAdd(Sprite s, Object owner, Vector2Int offset = default, int cols = 1, int rows = 1)
        {
            if (s == null) return false;
            if ((int)s.rect.width != size * cols || (int)s.rect.height != size * rows)
            {
                Debug.LogWarning($"[FloorAtlas] {owner.name}: 스프라이트 {s.name}가 {s.rect.width}×{s.rect.height} — {size * cols}×{size * rows}만, 빠진다", owner);
                return false;
            }
            // 복사는 textureRect로 한다 — Tight 패킹이면 textureRect가 던지고, 알파 트림이면 rect와 크기가 달라 옆 조각이 섞인다
            if (!HasFullTextureRect(s))
            {
                Debug.LogWarning($"[FloorAtlas] {owner.name}: 스프라이트 {s.name}가 Tight 패킹·알파 트림 — 칸 그림은 Full Rect만, 빠진다", owner);
                return false;
            }
            if (slices.Count >= MaxSlices)
            {
                if (!slicesFull) Debug.LogWarning($"[FloorAtlas] 칸 그림이 {MaxSlices}장을 넘는다 — {owner.name}의 {s.name}부터 빠진다(지형 묶음 그림으로 그림)", owner);
                slicesFull = true;
                return false;
            }
            slices.Add(new Piece(s, offset));
            return true;
        }

        foreach (Sprite s in floorSprites) TryAdd(s, set);
        int fallbackCount = Mathf.Max(1, slices.Count);

        // 정의별 (첫 층, 장 수). 기본·목록 정의만 — 모르는 Id는 아래에서 기본으로.
        Dictionary<FloorDefSO, Vector2Int> groups = new();
        Dictionary<FloorDefSO, int> borders = new(); // 테두리 바닥 → 첫 층(조각 FloorBorder.PieceCount장 연속)
        void AddGroup(FloorDefSO def)
        {
            if (def == null || groups.ContainsKey(def)) return;
            int start = slices.Count;
            if (def.HasBorder)
            {
                // 다섯 조각이 다 들어가야 테두리 — 하나라도 빠지면 되돌리고 색만(_sprites 안 씀)
                bool wasFull = slicesFull;
                bool all = true;
                for (int i = 0; i < FloorBorder.PieceCount && all; i++)
                    all = TryAdd(def.BorderSheet, def, FloorBorder.SheetOffset(i, size), FloorBorder.SheetCols, FloorBorder.SheetRows);
                if (all)
                {
                    borders[def] = start;
                    groups[def] = new Vector2Int(0, fallbackCount);
                    return;
                }
                slices.RemoveRange(start, slices.Count - start);
                slicesFull = wasFull; // 다음 넘침 경고가 그 주인 이름을 대게
                groups[def] = new Vector2Int(0, fallbackCount);
                return;
            }
            foreach (Sprite s in def.Sprites) TryAdd(s, def);
            groups[def] = slices.Count > start ? new Vector2Int(start, slices.Count - start) : new Vector2Int(0, fallbackCount);
        }

        if (db != null)
        {
            AddGroup(db.Default);
            foreach (FloorDefSO def in db.Floors) AddGroup(def);
        }

        // 벽 모양 — 그림 넣은 것만 배열에. 없으면 (0, 0) = 셰이더가 메시의 지형 스프라이트(_MainTex) × 색(지금 그림 그대로).
        Dictionary<WallDefSO, Vector2Int> wallGroups = new();
        void AddWall(WallDefSO def)
        {
            if (def == null || wallGroups.ContainsKey(def)) return;
            int start = slices.Count;
            foreach (Sprite s in def.Sprites) TryAdd(s, def);
            wallGroups[def] = slices.Count > start ? new Vector2Int(start, slices.Count - start) : Vector2Int.zero;
        }

        if (walls != null)
        {
            AddWall(walls.DefaultOuter);
            AddWall(walls.DefaultWeak);
            foreach (WallDefSO def in walls.Walls) AddWall(def);
        }

        var atlas = new FloorAtlas { TileSize = size };
        if (!atlas.FillArray(slices, size))
        {
            atlas.ColorOnly = true;
            groups.Clear(); // 전부 0층(흰색)
            borders.Clear(); // 테두리도 끔
            wallGroups.Clear(); // 벽은 메시 스프라이트
            fallbackCount = 1;
        }

        atlas.Info = new Texture2D(256, InfoRows, TextureFormat.RGBA32, false, true)
        {
            name = "FloorInfo",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        Color32[] info = new Color32[256 * InfoRows];
        for (int id = 0; id < 256; id++)
        {
            FloorDefSO def = db != null ? db.Find((byte)id) : null;
            Vector2Int group = def != null && groups.TryGetValue(def, out Vector2Int g) ? g : new Vector2Int(0, fallbackCount);
            Color tint = def != null ? def.Tint : Color.white;
            // 테두리 바닥은 노이즈 0 — 2×2 판이 칸마다 밝기 계단지지 않게
            float noise = def != null && !borders.ContainsKey(def) ? def.Noise : 0f;
            info[id] = new Color32(ToByte(tint.r), ToByte(tint.g), ToByte(tint.b), ToByte(noise / NoiseScale));
            // b = 테두리 첫 층, a = 테두리면 255(아니면 0)
            int borderFirst = 0;
            bool border = def != null && borders.TryGetValue(def, out borderFirst);
            info[256 + id] = new Color32((byte)group.x, (byte)group.y, (byte)borderFirst, border ? (byte)255 : (byte)0);

            WallDefSO wall = walls != null ? walls.Find((byte)id) : null;
            if (wall == null && walls != null) wall = walls.DefaultOuter;
            Vector2Int wg = wall != null && wallGroups.TryGetValue(wall, out Vector2Int w) ? w : Vector2Int.zero;
            Color wTint = wall != null ? wall.Tint : Color.white;
            float wNoise = wall != null ? wall.Noise : 0f;
            info[512 + id] = new Color32(ToByte(wTint.r), ToByte(wTint.g), ToByte(wTint.b), ToByte(wNoise / NoiseScale));
            info[768 + id] = new Color32((byte)wg.x, (byte)wg.y, 0, 255);
        }

        atlas.Info.SetPixels32(info);
        atlas.Info.Apply(false, true);
        return atlas;
    }

    // GPU로 층마다 옮겨 담는다. 안 되면 false — 흰 한 층 배열을 만들어 둔다.
    // CopyTexture는 형식·범위가 안 맞아도 예외 없이 콘솔 오류만 낸다 → 복사 전에 직접 검사해서 길을 고른다.
    private bool FillArray(List<Piece> slices, int size)
    {
        if (slices.Count == 0) return FillWhite(size);

        UnityEngine.Rendering.CopyTextureSupport support = SystemInfo.copyTextureSupport;
        bool canCopy = (support & UnityEngine.Rendering.CopyTextureSupport.Basic) != 0;
        bool canBlit = canCopy && (support & UnityEngine.Rendering.CopyTextureSupport.RTToTexture) != 0;

        bool[] direct = new bool[slices.Count];
        bool needBlit = false;
        try
        {
            for (int i = 0; i < slices.Count; i++)
            {
                direct[i] = CanCopyDirect(slices[i], size);
                needBlit |= !direct[i];
            }
        }
        catch (System.Exception e)
        {
            WarnOnce($"바닥 스프라이트 영역을 못 읽는다({e.Message})");
            return FillWhite(size);
        }

        if (!canCopy || (needBlit && !canBlit))
        {
            WarnOnce($"이 기기는 바닥 그림을 옮길 텍스처 복사가 안 된다(copyTextureSupport {support})");
            return FillWhite(size);
        }

        Array = NewArray(size, slices.Count);
        RenderTexture rtSrgb = null, rtLinear = null;
        RenderTexture prevActive = RenderTexture.active;
        try
        {
            for (int i = 0; i < slices.Count; i++)
            {
                Sprite s = slices[i].sprite;
                Rect r = s.textureRect;
                r.position += slices[i].offset;
                if (direct[i])
                {
                    Graphics.CopyTexture(s.texture, 0, 0, (int)r.x, (int)r.y, size, size, Array, i, 0, 0, 0);
                    continue;
                }

                // 형식이 다르면(따로 들어온 PNG·압축) RT에 그려 같은 바이트 배치로. 원본이 linear면 linear RT —
                // sRGB RT에 쓰면 감마가 한 번 더 걸려 밝아진다. RGBA8 UNorm·SRGB는 복사 호환(바이트 그대로)
                bool srgb = GraphicsFormatUtility.IsSRGBFormat(s.texture.graphicsFormat);
                RenderTexture rt = srgb
                    ? rtSrgb ??= RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size, ArrayFormat, 0))
                    : rtLinear ??= RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size, GraphicsFormat.R8G8B8A8_UNorm, 0));
                Vector2 texSize = new(s.texture.width, s.texture.height);
                Graphics.Blit(s.texture, rt, new Vector2(size, size) / texSize, r.position / texSize);
                Graphics.CopyTexture(rt, 0, 0, Array, i, 0);
            }
            return true;
        }
        catch (System.Exception e)
        {
            WarnOnce($"GPU 복사 실패({e.Message})");
            DestroyObject(Array);
            return FillWhite(size);
        }
        finally
        {
            RenderTexture.active = prevActive;
            if (rtSrgb != null) RenderTexture.ReleaseTemporary(rtSrgb);
            if (rtLinear != null) RenderTexture.ReleaseTemporary(rtLinear);
        }
    }

    // 같은 형식(ArrayFormat)·정수 칸·텍스처 안쪽이면 그대로 GPU 복사.
    private static bool CanCopyDirect(Piece p, int size)
    {
        Texture2D t = p.sprite.texture;
        if (t == null || t.graphicsFormat != ArrayFormat) return false;
        Rect r = p.sprite.textureRect;
        r.position += p.offset;
        int x = (int)r.x, y = (int)r.y;
        return x == r.x && y == r.y && x >= 0 && y >= 0 && x + size <= t.width && y + size <= t.height;
    }

    // Tight 패킹이 아니고 textureRect가 rect와 같은 크기(알파 트림 없음)인가. textureRect가 던지면 false.
    private static bool HasFullTextureRect(Sprite s)
    {
        if (s.packed && s.packingMode == SpritePackingMode.Tight) return false;
        try { return s.textureRect.size == s.rect.size; }
        catch (System.Exception) { return false; }
    }

    private bool FillWhite(int size)
    {
        Array = NewArray(size, 1); // 셰이더가 칸 안 픽셀(0..size-1)로 읽으니 크기는 그대로
        Color32[] white = new Color32[size * size];
        for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
        Array.SetPixels32(white, 0);
        Array.Apply(false, true);
        return false;
    }

    private static Texture2DArray NewArray(int size, int depth) => new(size, size, depth, ArrayFormat, TextureCreationFlags.None)
    {
        name = "FloorArray",
        filterMode = FilterMode.Point,
        wrapMode = TextureWrapMode.Clamp,
    };

    private static void WarnOnce(string why)
    {
        if (s_warnedCopy) return;
        s_warnedCopy = true;
        Debug.LogWarning($"[FloorAtlas] {why} — 바닥은 그림 없이 색·노이즈로만 그린다");
    }

    // 색은 0~1로 자른다(셰이더 텍스처 한 바이트). 1보다 밝게는 못 한다.
    private static byte ToByte(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

    private static void DestroyObject(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Object.Destroy(o);
        else Object.DestroyImmediate(o);
    }

    public void Destroy()
    {
        DestroyObject(Array);
        DestroyObject(Info);
        Array = null;
        Info = null;
    }
}
