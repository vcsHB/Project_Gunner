using Unity.Collections;
using UnityEngine;

/// <summary>
/// 텍스처의 바뀐 사각형만 GPU로 — <see cref="Texture2D.Apply(bool)"/>는 늘 통째로 올려서(2048² RG16 = 8MB) 끄는 중 프레임마다 쓰면 무겁다.
/// 128² 조각 텍스처(staging)에 그 사각형을 채워 올리고 <see cref="Graphics.CopyTexture(Texture,int,int,int,int,int,int,Texture,int,int,int,int)"/>로 붙인다.
/// 사각형이 절반을 넘거나 CopyTexture가 안 되는 기기면 통째로. 픽셀 배열 = 텍스처 mip 0과 같은 배치(<see cref="Texture2D.SetPixelData{T}(T[],int,int)"/>).
/// staging은 부르는 쪽이 들고 있다가 지운다.
/// </summary>
public static class TextureRegionUpload
{
    public const int StagingSide = 128;

    /// <summary>올린 텍셀 수(통째 = 전체, 범위가 비면 0). stride = 텍셀 하나의 원소 수(RG16 byte[] = 2, Color32[] = 1).</summary>
    public static int Upload<T>(Texture2D dst, T[] pixels, int stride, RectInt rect, ref Texture2D staging, bool linear) where T : struct
    {
        int w = dst.width, h = dst.height;
        int x0 = Mathf.Max(0, rect.xMin), y0 = Mathf.Max(0, rect.yMin);
        int x1 = Mathf.Min(w, rect.xMax), y1 = Mathf.Min(h, rect.yMax);
        if (x0 >= x1 || y0 >= y1) return 0;

        long area = (long)(x1 - x0) * (y1 - y0);
        if (area * 2 > (long)w * h || SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None)
        {
            dst.SetPixelData(pixels, 0);
            dst.Apply(false);
            return w * h;
        }

        if (staging != null && staging.format != dst.format)
        {
            Object.Destroy(staging);
            staging = null;
        }
        if (staging == null)
            staging = new Texture2D(StagingSide, StagingSide, dst.format, false, linear) { name = dst.name + "_Staging", filterMode = FilterMode.Point };

        for (int by = y0; by < y1; by += StagingSide)
        for (int bx = x0; bx < x1; bx += StagingSide)
        {
            int bw = Mathf.Min(StagingSide, x1 - bx), bh = Mathf.Min(StagingSide, y1 - by);
            NativeArray<T> block = staging.GetPixelData<T>(0);
            for (int y = 0; y < bh; y++)
                NativeArray<T>.Copy(pixels, ((by + y) * w + bx) * stride, block, y * StagingSide * stride, bw * stride);
            staging.Apply(false);
            Graphics.CopyTexture(staging, 0, 0, 0, 0, bw, bh, dst, 0, 0, bx, by);
        }
        return (int)area;
    }
}
