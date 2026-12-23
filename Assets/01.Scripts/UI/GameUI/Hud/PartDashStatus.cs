using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대시(Shift 짧게) 상태 — 쿨다운 막대(차오름 = 준비)와 한 줄. 눌렀는데 못 하면(<see cref="PlayerMoveController.OnDashFailedEvent"/>)
/// 잠깐 빨갛게 "대시 대기"/"연료 부족". <see cref="PartGlideStatus"/> 옆 칸.
/// </summary>
public class PartDashStatus : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _label;
    [Tooltip("1 = 준비. 쿨다운 동안 0에서 찬다.")]
    [SerializeField] private Image _fill;

    [SerializeField] private string _readyText = "SHIFT 대시";
    [SerializeField] private string _coolingText = "대시";
    [SerializeField] private string _failCooldownText = "대시 대기";
    [SerializeField] private string _failFuelText = "연료 부족";
    [SerializeField] private string _brokenText = "대시 불가";

    [SerializeField] private Color _readyColor = new(1f, 1f, 1f, 0.7f);
    [SerializeField] private Color _coolingColor = new(0.7f, 0.7f, 0.7f, 1f);
    [SerializeField] private Color _failColor = new(1f, 0.45f, 0.35f, 1f);
    [SerializeField, Min(0f)] private float _failShowTime = 0.6f;

    private PlayerMoveController _move;
    private float _failUntil;
    private string _failText;

    private void Start()
    {
        if (_move == null) Bind(PlayerPilot.LocalMecha);
        PlayerPilot.OnLocalMechaChangedEvent += Bind;
    }

    private void OnDestroy()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= Bind;
        if (_move != null) _move.OnDashFailedEvent -= HandleFailed;
    }

    public void Bind(Player player)
    {
        if (_move != null) _move.OnDashFailedEvent -= HandleFailed;
        _move = player != null ? player.GetCompo<PlayerMoveController>() : null;
        if (_move != null) _move.OnDashFailedEvent += HandleFailed;
        _failUntil = 0f;
    }

    private void HandleFailed(PlayerMoveController.DashFailReason reason)
    {
        _failText = reason == PlayerMoveController.DashFailReason.Fuel ? _failFuelText : _failCooldownText;
        _failUntil = Time.time + _failShowTime;
    }

    private void Update()
    {
        if (_move == null) return;

        float cooling = _move.DashCooldownRatio;
        if (_fill != null) _fill.fillAmount = 1f - cooling;

        string text;
        Color color;
        if (Time.time < _failUntil) { text = _failText; color = _failColor; }
        else if (_move.IsBoosterBroken) { text = _brokenText; color = _coolingColor; }
        else if (cooling > 0f) { text = _coolingText; color = _coolingColor; }
        else { text = _readyText; color = _readyColor; }

        if (_label != null && (_label.text != text || _label.color != color))
        {
            _label.text = text;
            _label.color = color;
        }
    }
}
