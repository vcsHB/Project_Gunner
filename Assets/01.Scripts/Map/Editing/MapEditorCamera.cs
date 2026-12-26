using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 맵 에디터 카메라 — WASD·방향키 이동, 가운데 끌기, 휠 확대(커서 자리 고정). 직교 카메라에 붙인다.
/// 이동 속도는 화면 높이에 비례. 글 입력 중엔 키 이동 안 함(<see cref="MapEditorController.IsTyping"/>).
/// </summary>
[RequireComponent(typeof(Camera))]
public class MapEditorCamera : MonoBehaviour
{
    [SerializeField] private float _minSize = 3f;
    [SerializeField] private float _maxSize = 600f;
    [Tooltip("초당 화면 높이의 몇 배를 움직이나")]
    [SerializeField] private float _panSpeed = 1.2f;
    [Tooltip("휠 한 칸에 크기 몇 배")]
    [SerializeField] private float _zoomStep = 1.15f;

    private Camera _camera;
    private bool _dragging;
    private Vector3 _dragWorld;

    public Camera Camera => _camera != null ? _camera : _camera = GetComponent<Camera>();

    /// <summary>맵 전체가 보이게 — 새 맵·열기 뒤.</summary>
    public void Frame(int width, int height)
    {
        Camera cam = Camera;
        transform.position = new Vector3(width * 0.5f, height * 0.5f, transform.position.z);
        float size = Mathf.Max(height * 0.5f, width * 0.5f / Mathf.Max(0.1f, cam.aspect)) * 1.1f;
        cam.orthographicSize = Mathf.Clamp(size, _minSize, _maxSize);
    }

    /// <summary>그 자리를 화면 가운데로(크기 유지) — 미니맵 클릭.</summary>
    public void CenterOn(Vector2 world) => transform.position = new Vector3(world.x, world.y, transform.position.z);

    private void Update()
    {
        Camera cam = Camera;
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && !MapEditorController.IsTyping && !keyboard.ctrlKey.isPressed)
        {
            Vector2 move = Vector2.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1f;
            if (move != Vector2.zero)
                transform.position += (Vector3)(move.normalized * (cam.orthographicSize * 2f * _panSpeed * Time.unscaledDeltaTime));
        }

        if (mouse == null) return;
        Vector2 screen = mouse.position.ReadValue();

        if (mouse.middleButton.wasPressedThisFrame && !MapEditorController.PointerOverUI())
        {
            _dragging = true;
            _dragWorld = cam.ScreenToWorldPoint(screen);
        }
        if (!mouse.middleButton.isPressed) _dragging = false;
        if (_dragging)
        {
            Vector3 now = cam.ScreenToWorldPoint(screen);
            transform.position += _dragWorld - now;
        }

        float wheel = mouse.scroll.ReadValue().y;
        if (wheel != 0f && !MapEditorController.PointerOverUI())
        {
            Vector3 before = cam.ScreenToWorldPoint(screen);
            float factor = wheel > 0f ? 1f / _zoomStep : _zoomStep;
            cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * factor, _minSize, _maxSize);
            Vector3 after = cam.ScreenToWorldPoint(screen);
            transform.position += before - after;
        }
    }
}
