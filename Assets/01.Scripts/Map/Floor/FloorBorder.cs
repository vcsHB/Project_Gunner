using UnityEngine;

/// <summary>
/// 테두리 바닥 조각 고르기 — 셰이더 <c>Gunner/MapTerrain</c>의 <c>BorderPiece</c>와 같은 규칙(테스트용 C# 짝, 바꾸면 둘 다).
/// 그림 = 시트 한 장 3×2칸(<see cref="FloorDefSO.BorderSheet"/>): 윗줄 [판 TL][판 TR][안쪽 모서리], 아랫줄 [판 BL][판 BR][빈칸].
/// 판 = 2×2칸에 네 변 테두리를 두른 판(안쪽은 칸 크기 주기로 이음매 없이). 안쪽 모서리 칸 = 채움 + 네 귀에 안쪽 모서리.
/// 칸을 네 쪽(사분면)으로 나눠 쪽마다 조각 하나 — 텍셀은 칸 안 좌표 그대로, 조각만 바뀐다.
/// 쪽의 가로 이웃(왼쪽 쪽 = W)이 같으면 판의 반대 칸(안쪽), 다르면 같은 쪽 칸(테두리). 세로도 같게. 둘 다 같고 대각이 다르면 안쪽 모서리.
/// = 13장 세트(채움·변 4·바깥 모서리 4·안쪽 모서리 4)를 사분면으로 쪼갠 것과 같은 결과, 1칸 줄도 됨.
/// </summary>
public static class FloorBorder
{
    public const int PieceCount = 5;
    public const int PlateTL = 0, PlateTR = 1, Inner = 2, PlateBL = 3, PlateBR = 4;
    public const int SheetCols = 3, SheetRows = 2;

    // 이웃 비트 — 1 = 같은 바닥(지형 Floor·Block + 같은 바닥 Id). 맵 밖·벽·구렁 = 다름.
    public const int N = 1 << 0, NE = 1 << 1, E = 1 << 2, SE = 1 << 3, S = 1 << 4, SW = 1 << 5, W = 1 << 6, NW = 1 << 7;

    /// <summary>사분면(right = 칸 오른쪽 절반, top = 위 절반)의 조각. 셰이더 짝 = MapTerrain.shader <c>BorderPiece</c> — 바꾸면 둘 다.</summary>
    public static int PieceAt(int mask, bool right, bool top)
    {
        bool sameX = (mask & (right ? E : W)) != 0;
        bool sameY = (mask & (top ? N : S)) != 0;
        int diag = right ? (top ? NE : SE) : (top ? NW : SW);
        if (sameX && sameY && (mask & diag) == 0) return Inner;
        int cx = right != sameX ? 1 : 0;   // 판 칸 가로(0 왼쪽)
        int cy = top != sameY ? 1 : 0;     // 판 칸 세로(1 위)
        return cy == 1 ? cx : 3 + cx;
    }

    /// <summary>칸 안 텍셀(y 위로, 0..size-1)의 조각.</summary>
    public static int PieceAtTexel(int mask, int tx, int ty, int size) => PieceAt(mask, tx >= size / 2, ty >= size / 2);

    /// <summary>시트 안 조각 왼쪽 아래 픽셀(텍스처 y 위로).</summary>
    public static Vector2Int SheetOffset(int piece, int size) => piece switch
    {
        PlateTL => new Vector2Int(0, size),
        PlateTR => new Vector2Int(size, size),
        Inner => new Vector2Int(2 * size, size),
        PlateBL => new Vector2Int(0, 0),
        _ => new Vector2Int(size, 0),
    };

    /// <summary>(x, y) 칸의 이웃 마스크. same(nx, ny) = 그 칸이 같은 바닥인가.</summary>
    public static int MaskAt(int x, int y, System.Func<int, int, bool> same)
    {
        int m = 0;
        if (same(x, y + 1)) m |= N;
        if (same(x + 1, y + 1)) m |= NE;
        if (same(x + 1, y)) m |= E;
        if (same(x + 1, y - 1)) m |= SE;
        if (same(x, y - 1)) m |= S;
        if (same(x - 1, y - 1)) m |= SW;
        if (same(x - 1, y)) m |= W;
        if (same(x - 1, y + 1)) m |= NW;
        return m;
    }

    /// <summary>격자에서 — 셰이더 칸 텍스처와 같은 판정(맵 밖 = 다름).</summary>
    public static int MaskAt(MapGrid grid, int x, int y)
    {
        byte id = grid.GetFloor(x, y);
        return MaskAt(x, y, (nx, ny) => nx >= 0 && ny >= 0 && nx < grid.Width && ny < grid.Height
                                        && (grid.Get(nx, ny) == TerrainType.Floor || grid.Get(nx, ny) == TerrainType.Block)
                                        && grid.GetFloor(nx, ny) == id);
    }
}
