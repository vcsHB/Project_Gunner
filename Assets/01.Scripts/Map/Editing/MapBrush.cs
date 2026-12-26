using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 붓 모양과 선 — 정수만. 붓 = 지름 size 칸의 원(두 배 좌표로 짝수 크기도 가운데가 칸 모서리), 1·2·3은 꽉 찬 사각형.
/// 크기별 칸 수 1·4·9·12·21·32·37.
/// </summary>
public static class MapBrush
{
    public const int MinSize = 1;
    public const int MaxSize = 7;

    private static readonly Vector2Int[][] s_discs = new Vector2Int[MaxSize + 1][];

    public static int ClampSize(int size) => Mathf.Clamp(size, MinSize, MaxSize);

    /// <summary>붓 칸의 중심 기준 오프셋. 짝수 크기는 중심 칸이 왼쪽 아래 쪽.</summary>
    public static Vector2Int[] Disc(int size)
    {
        size = ClampSize(size);
        if (s_discs[size] != null) return s_discs[size];

        var cells = new List<Vector2Int>();
        int half = (size - 1) / 2;
        for (int j = 0; j < size; j++)
        for (int i = 0; i < size; i++)
        {
            int dx = 2 * i - (size - 1), dy = 2 * j - (size - 1);
            if (dx * dx + dy * dy <= size * size) cells.Add(new Vector2Int(i - half, j - half));
        }
        return s_discs[size] = cells.ToArray();
    }

    /// <summary>a → b 브레젠험 선(양 끝 포함). 칸마다 visit.</summary>
    public static void Line(Vector2Int a, Vector2Int b, Action<Vector2Int> visit)
    {
        int x = a.x, y = a.y;
        int dx = Math.Abs(b.x - a.x), dy = -Math.Abs(b.y - a.y);
        int sx = a.x < b.x ? 1 : -1, sy = a.y < b.y ? 1 : -1;
        int err = dx + dy;
        int steps = dx - dy + 1; // 최대 칸 수 — 무한 반복 방지
        for (int g = 0; g < steps; g++)
        {
            visit(new Vector2Int(x, y));
            if (x == b.x && y == b.y) return;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x += sx; }
            if (e2 <= dx) { err += dx; y += sy; }
        }
    }
}
