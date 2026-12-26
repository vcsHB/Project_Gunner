using Unity.Collections;
using UnityEngine;

/// <summary>
/// 텍스처의 바뀐 사각형만 GPU로 — <see cref="Texture2D.Apply(bool)"/>는 늘 통째로 올려서(2048² RGBA32 = 16MB) 끄는 중 프레임마다 쓰면 무겁다.
/// 128² 조각 텍스처(staging)에 그 사각형을 채워 올리고 <see cref="Graphics.CopyTexture(Texture,int,int,int,int,int,int,Texture,int,int,int,int)"/>로 붙인다.
/// 조각은 블록마다 따로(최대 <see cref="MaxBlocks"/>) — 하나를 덮어쓰며 돌리면 대기 중인 복사와 섞일 수 있다.
/// 블록이 그보다 많거나 사각형이 절반을 넘거나 CopyTexture가 안 되는 기기면 통째로. 픽셀 배열 = 텍스처 mip 0과 같은 배치(<see cref="Texture2D.SetPixelData{T}(T[],int,int)"/>).
/// staging 배열은 부르는 쪽이 들고 있다가 <see cref="Release"/>로 지운다.
/// </summary>
public static class TextureRegionUpload
{
    public const int StagingSide = 128;
    public const int MaxBlocks = 4;

    /// <summary>올린 텍셀 수(통째 = 전체, 범위가 비면 0). stride = 텍셀 하나의 원소 수(RGBA32 byte[] = 4, Color32[] = 1).</summary>
    public static int Upload<T>(Texture2D dst, T[] pixels, int stride, RectInt rect, ref Texture2D[] staging) where T : struct
    {
        int w = dst.width, h = dst.height;
        int x0 = Mathf.Max(0, rect.xMin), y0 = Mathf.Max(0, rect.yMin);
        int x1 = Mathf.Min(w, rect.xMax), y1 = Mathf.Min(h, rect.yMax);
        if (x0 >= x1 || y0 >= y1) return 0;

        long area = (long)(x1 - x0) * (y1 - y0);
        int blocks = ((x1 - x0 + StagingSide - 1) / StagingSide) * ((y1 - y0 + StagingSide - 1) / StagingSide);
        if (blocks > MaxBlocks || area * 2 > (long)w * h || SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None)
        {
            dst.SetPixelData(pixels, 0);
            dst.Apply(false);
            return w * h;
        }

        staging ??= new Texture2D[MaxBlocks];
        int n = 0;
        for (int by = y0; by < y1; by += StagingSide)
        for (int bx = x0; bx < x1; bx += StagingSide, n++)
        {
            Texture2D s = staging[n];
            if (s != null && s.graphicsFormat != dst.graphicsFormat)
            {
                Object.Destroy(s);
                s = null;
            }
            if (s == null)
                staging[n] = s = new Texture2D(StagingSide, StagingSide, dst.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.None) { name = dst.name + "_Staging" + n, filterMode = FilterMode.Point };

            int bw = Mathf.Min(StagingSide, x1 - bx), bh = Mathf.Min(StagingSide, y1 - by);
            NativeArray<T> block = s.GetPixelData<T>(0);
            for (int y = 0; y < bh; y++)
                NativeArray<T>.Copy(pixels, ((by + y) * w + bx) * stride, block, y * StagingSide * stride, bw * stride);
            s.Apply(false);
            Graphics.CopyTexture(s, 0, 0, 0, 0, bw, bh, dst, 0, 0, bx, by);
        }
        return (int)area;
    }

    public static void Release(ref Texture2D[] staging)
    {
        if (staging == null) return;
        for (int i = 0; i < staging.Length; i++)
            if (staging[i] != null) Object.Destroy(staging[i]);
        staging = null;
    }
}
