using UnityEngine;

/// <summary>
/// 화면 UI의 뿌리. <b>프리팹 하나</b>(<c>03.Prefabs/UI/MainCanvas</c>)를 주둔지·필드가 같이 쓴다(2026-12-06) — 씬마다 따로 두면 한쪽만 고쳐져 어긋난다.
/// 씬 전용 창(조립·건설·제작 / 죽음·탈출 진행)도 다 들어 있다. 각 창은 자기 씬의 대상이 없으면 뜨지 않는다.
///
/// Screen Space - Camera라 카메라가 필요하다. 프리팹은 씬의 카메라를 들 수 없으니 깨어날 때 씬의 주 카메라를 붙인다.
/// </summary>
public class MainCanvas : MonoBehaviour
{
    public SubCanvas[] subCanvases;

    private void Awake()
    {
        BindCamera();

        for (int i = 0; i < subCanvases.Length; i++)
        {
            subCanvases[i].Initialize();
        }
        for (int i = 0; i < subCanvases.Length; i++)
        {
            subCanvases[i].LateInitialize();
        }
    }

    private static Camera FindCameraFor(int layer)
    {
        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
            if (cameras[i].isActiveAndEnabled && (cameras[i].cullingMask & (1 << layer)) != 0) return cameras[i];

        return null;
    }

    private void BindCamera()
    {
        // UI는 따로 그리는 카메라(UICamera, UI 레이어만)가 있다 — 이 캔버스의 레이어를 그리는 카메라를 고른다.
        // 주 카메라에 붙이면 주 카메라가 UI 레이어를 안 그려서 화면에서 사라진다(2026-12-06 함정).
        Camera camera = FindCameraFor(gameObject.layer);
        if (camera == null) return;

        // 뿌리 캔버스에만 — 자식은 따라간다. 카메라가 비어 있으면 renderMode가 Overlay로 읽히니 모드로 거르지 않는다(2026-12-06 함정).
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null && canvas.worldCamera == null)
            canvas.worldCamera = camera;
    }
}
