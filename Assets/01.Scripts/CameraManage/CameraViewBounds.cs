using UnityEngine;

/// <summary>
/// 카메라가 보는 월드 영역 — 돌아간 화면 사각형(orthographicSize·aspect·z 회전)을 감싸는 축 정렬 상자.
/// 거리 원(기체 기준 고정 반경)으로 끄고 켜면 줌·앞보기·회전에 따라 화면 안에서 꺼진다(U-1). 화면 기준 판정은 이걸로.
/// </summary>
public static class CameraViewBounds
{
    /// <summary>화면을 감싸는 상자 + 사방 <paramref name="margin"/>. 카메라가 없으면 false.</summary>
    public static bool TryGet(Camera cam, float margin, out Rect rect)
    {
        rect = Rect.zero;
        if (cam == null || !cam.orthographic) return false;

        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;
        float angle = cam.transform.eulerAngles.z * Mathf.Deg2Rad;
        float c = Mathf.Abs(Mathf.Cos(angle));
        float s = Mathf.Abs(Mathf.Sin(angle));

        // 돌아간 사각형의 AABB 반폭.
        float ex = halfW * c + halfH * s + margin;
        float ey = halfW * s + halfH * c + margin;

        Vector2 center = cam.transform.position;
        rect = new Rect(center.x - ex, center.y - ey, ex * 2f, ey * 2f);
        return true;
    }

    /// <summary>Camera.main 기준으로 이 점이 화면(+여유) 안인가.</summary>
    public static bool Contains(Vector2 at, float margin)
    {
        return TryGet(Camera.main, margin, out Rect rect) && rect.Contains(at);
    }
}
