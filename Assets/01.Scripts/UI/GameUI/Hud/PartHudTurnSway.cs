using UnityEngine;

/// <summary>
/// 돌 때 HUD 묶음(<c>PartHud/CenterGroup</c>)을 도는 쪽으로 조금 기울인다(2026-12-14) — 조준이 차체보다 앞서 비틀린 만큼(<see cref="PlayerAimController.HullYaw"/> → <see cref="PlayerAimController.ViewYaw"/>)의 일부.
/// 차체가 따라와 비틀림이 풀리면 제자리로 돌아온다. 표현 전용 — 판정은 읽기만 한다.
/// </summary>
public class PartHudTurnSway : MonoBehaviour
{
    [Tooltip("비틀림 1도당 기울기(도). 0.1이면 60도 비틀렸을 때 6도.")]
    [SerializeField, Range(0f, 0.5f)] private float _ratio = 0.12f;

    [Tooltip("최대 기울기(도).")]
    [SerializeField, Range(0f, 30f)] private float _maxAngle = 7f;

    [Tooltip("따라가는 부드러움(초).")]
    [SerializeField, Min(0f)] private float _smoothTime = 0.08f;

    private PlayerAimController _aim;
    private float _angle;
    private float _velocity;

    private void Start()
    {
        if (_aim == null)
            Bind(PlayerPilot.LocalMecha);

        PlayerPilot.OnLocalMechaChangedEvent += Bind;
    }

    private void OnDestroy() => PlayerPilot.OnLocalMechaChangedEvent -= Bind;

    public void Bind(Player player) => _aim = player != null ? player.GetCompo<PlayerAimController>() : null;

    private void LateUpdate()
    {
        float target = 0f;
        if (_aim != null && _aim.MouseLook)
            target = Mathf.Clamp(Mathf.DeltaAngle(_aim.HullYaw, _aim.ViewYaw) * _ratio, -_maxAngle, _maxAngle);

        // 화면이 일시정지여도 HUD는 제자리로 — unscaled.
        _angle = _smoothTime > 0f
            ? Mathf.SmoothDamp(_angle, target, ref _velocity, _smoothTime, Mathf.Infinity, Time.unscaledDeltaTime)
            : target;

        transform.localRotation = Quaternion.Euler(0f, 0f, _angle);
    }
}
