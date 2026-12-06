using UnityEngine;

/// <summary>
/// <b>화면 위</b>가 월드에서 어느 쪽인가 — 카메라가 조준을 따라 돌기 시작한 뒤(2026-12-06)로는 +Y가 아니다.
/// "높이"를 화면 위로 그리는 표현(활공 고도, 떠 있는 적, 두께 셰이더)이 이 축을 쓴다.
///
/// 표현 전용이다. 보는 사람의 카메라 기준이라 멀티에서는 사람마다 다르다 — 판정이 이 값에 기대면 안 된다.
/// 예외: 자기 기체의 조준 원점(<see cref="PlayerAimController"/>) — 활공 중 몸체가 화면 위로 떠 보이는 만큼 올린다.
/// </summary>
public static class ViewAxis
{
    private static Camera s_camera;

    /// <summary>화면 위 방향(월드, 정규화). 카메라가 없으면 +Y.</summary>
    public static Vector2 Up
    {
        get
        {
            if (s_camera == null) s_camera = CameraManager.HasInstance ? CameraManager.Instance.MainCamera : Camera.main;
            return s_camera != null ? (Vector2)s_camera.transform.up : Vector2.up;
        }
    }

    /// <summary>화면 오른쪽 방향(월드, 정규화).</summary>
    public static Vector2 Right
    {
        get
        {
            Vector2 up = Up;
            return new Vector2(up.y, -up.x);
        }
    }
}
