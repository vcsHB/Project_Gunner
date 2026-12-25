using UnityEngine;

/// <summary>
/// 고치기 연출 — <see cref="UnitRepairAura.OnPulseEvent"/>를 듣고 초록 고리가 반경까지 번진다. 판정과 무관(이벤트 구독).
/// 고리는 같은 오브젝트의 <see cref="LineRenderer"/>(월드 좌표 꺼 둠, loop).
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class UnitRepairAuraFeedback : MonoBehaviour
{
    [SerializeField] private UnitRepairAura _aura;
    [SerializeField, Min(0.05f)] private float _duration = 0.5f;
    [SerializeField] private Color _color = new(0.45f, 1f, 0.55f, 0.8f);
    [SerializeField, Range(12, 64)] private int _segments = 32;

    private LineRenderer _line;
    private float _t = -1f;

    private void Awake()
    {
        _line = GetComponent<LineRenderer>();
        _line.useWorldSpace = false;
        _line.loop = true;
        _line.positionCount = _segments;
        _line.enabled = false;
        if (_aura == null) _aura = GetComponentInParent<UnitRepairAura>();
    }

    private void OnEnable()
    {
        if (_aura != null) _aura.OnPulseEvent += HandlePulse;
    }

    private void OnDisable()
    {
        if (_aura != null) _aura.OnPulseEvent -= HandlePulse;
        _t = -1f;
        if (_line != null) _line.enabled = false;
    }

    private void HandlePulse(int healed)
    {
        _t = 0f;
        _line.enabled = true;
    }

    private void Update()
    {
        if (_t < 0f) return;

        _t += Time.deltaTime / _duration;
        if (_t >= 1f)
        {
            _t = -1f;
            _line.enabled = false;
            return;
        }

        float r = Mathf.Lerp(0.4f, _aura != null ? _aura.Radius : 6f, _t);
        for (int i = 0; i < _segments; i++)
        {
            float a = i * Mathf.PI * 2f / _segments;
            _line.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
        }

        Color c = _color;
        c.a *= 1f - _t;
        _line.startColor = c;
        _line.endColor = c;
    }
}
