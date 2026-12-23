using UnityEngine;

public class PartPlayerStatus : MonoBehaviour
{
    [Header("Default Status Displays")]
    [SerializeField] private SimpleGauge _healthGauge;

    [Tooltip("체력 게이지 위의 얇은 띠. 실드가 있는 기체면(최대 > 0) 깨져 있어도 보인다. 비워두면 자식 중 이름이 GaugeShield인 게이지를 찾는다.")]
    [SerializeField] private SimpleGauge _shieldGauge;

    [Tooltip("실드 띠가 보일 때 체력 게이지 윗변을 이만큼 내린다(px) — 띠 높이 + 틈.")]
    [SerializeField, Min(0f)] private float _shieldReserve = 11f;

    [Header("체력 낮음")]
    [Tooltip("체력 비율이 이 아래면 체력 게이지 바탕이 빨갛게 깜빡인다.")]
    [SerializeField, Range(0f, 1f)] private float _lowHealthRatio = 0.25f;

    [SerializeField, Min(0.1f)] private float _lowHealthPulseHz = 2.5f;

    [Tooltip("깜빡일 바탕(체력 게이지의 Background). 비워두면 체력 게이지 바로 밑 자식 Background.")]
    [SerializeField] private UnityEngine.UI.Image _healthBackground;

    [UnityEngine.Serialization.FormerlySerializedAs("_staminaGauge")]
    [SerializeField] private SimpleGauge _powerGauge;
    [UnityEngine.Serialization.FormerlySerializedAs("_hungerGauge")]
    [SerializeField] private SimpleGauge _fuelGauge;

    [Header("Additional")]
    [SerializeField] private PartConditionDisplay _conditionDisplayGroup;

    private Health _health;
    private VitalStatus _vitals;
    private ShieldStatus _shield;

    private const string ShieldGaugeName = "GaugeShield";

    private bool _lowHealth;
    private Color _healthBackgroundBase;
    private Vector2 _healthOffsetMax; // 프리팹 값 — 실드 띠가 있으면 여기서 _shieldReserve만큼 내린다

    private void Awake()
    {
        if (_shieldGauge == null)
        {
            foreach (SimpleGauge gauge in GetComponentsInChildren<SimpleGauge>(true))
            {
                if (gauge.name != ShieldGaugeName) continue;

                _shieldGauge = gauge;
                break;
            }
        }

        if (_healthBackground == null && _healthGauge != null)
        {
            Transform background = _healthGauge.transform.Find("Background");
            if (background != null) _healthBackground = background.GetComponent<UnityEngine.UI.Image>();
        }
        if (_healthBackground != null) _healthBackgroundBase = _healthBackground.color;
        if (_healthGauge != null && _healthGauge.transform is RectTransform healthRect) _healthOffsetMax = healthRect.offsetMax;
    }

    private void Update()
    {
        if (!_lowHealth || _healthBackground == null) return;

        float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * _lowHealthPulseHz * Mathf.PI * 2f);
        Color warn = UIPaletteSO.Current.buttonDanger;
        warn.a = _healthBackgroundBase.a;
        _healthBackground.color = Color.Lerp(_healthBackgroundBase, warn, t);
    }

    private void SetLowHealth(bool low)
    {
        if (_lowHealth == low) return;
        _lowHealth = low;
        if (!low && _healthBackground != null) _healthBackground.color = _healthBackgroundBase;
    }

    public void Bind(Player player)
    {
        Unbind();

        if (player == null) return;

        _health = player.GetCompo<Health>();
        if (_health != null)
        {
            _health.OnHealthChangedEvent += HandleHealthChanged;
            HandleHealthChanged(_health.CurrentHealth, _health.MaxHealth);
        }

        _shield = player.GetCompo<ShieldStatus>();
        if (_shield != null)
        {
            _shield.OnShieldChangedEvent += HandleShieldChanged;
            HandleShieldChanged(_shield.Current, _shield.Max);
        }
        else
        {
            HandleShieldChanged(0f, 0f);
        }

        _vitals = player.GetCompo<VitalStatus>();
        if (_vitals != null)
        {
            _vitals.OnVitalChangedEvent += HandleVitalChanged;

            // 이벤트는 값이 바뀔 때만 온다. 붙는 순간의 값은 직접 한 번 읽어야 한다.
            foreach (VitalType type in System.Enum.GetValues(typeof(VitalType)))
                HandleVitalChanged(type, _vitals.Get(type), _vitals.GetMax(type));
        }

        if (_conditionDisplayGroup != null)
            _conditionDisplayGroup.Bind(player.GetCompo<AgentConditionEffector>());
    }

    public void Unbind()
    {
        if (_health != null)
        {
            _health.OnHealthChangedEvent -= HandleHealthChanged;
            _health = null;
        }

        if (_vitals != null)
        {
            _vitals.OnVitalChangedEvent -= HandleVitalChanged;
            _vitals = null;
        }

        if (_shield != null)
        {
            _shield.OnShieldChangedEvent -= HandleShieldChanged;
            _shield = null;
        }

        if (_conditionDisplayGroup != null)
            _conditionDisplayGroup.Unbind();

        SetLowHealth(false);
    }

    private void HandleVitalChanged(VitalType type, float current, float max)
    {
        SimpleGauge gauge = GetGauge(type);
        if (gauge == null) return;

        gauge.UpdateProgress(Mathf.CeilToInt(current), Mathf.CeilToInt(max));
    }

    private SimpleGauge GetGauge(VitalType type)
    {
        switch (type)
        {
            case VitalType.Power: return _powerGauge;
            case VitalType.Fuel: return _fuelGauge;
        }

        return null;
    }

    private void OnDestroy() => Unbind();

    /// <summary>
    /// 체력은 <b>늘 보인다</b>. 실드는 그 위 얇은 띠 — 실드가 있는 기체면(최대 > 0) 깨져서 0이어도 빈 띠로 남고, 체력 게이지는 띠만큼 윗변을 내린다.
    /// 실드가 없는 기체면 띠를 숨기고 체력 게이지가 칸을 다 쓴다.
    /// </summary>
    private void HandleShieldChanged(float current, float max)
    {
        bool hasShield = _shieldGauge != null && max > 0f;

        if (_shieldGauge != null)
        {
            SetGaugeVisible(_shieldGauge, hasShield);

            if (hasShield)
                _shieldGauge.UpdateProgress(Mathf.CeilToInt(current), Mathf.CeilToInt(max));
        }

        if (_healthGauge != null)
        {
            SetGaugeVisible(_healthGauge, true);
            if (_healthGauge.transform is RectTransform rt)
            {
                Vector2 top = hasShield ? _healthOffsetMax - new Vector2(0f, _shieldReserve) : _healthOffsetMax;
                if (rt.offsetMax != top) rt.offsetMax = top;
            }
        }
    }

    private static void SetGaugeVisible(SimpleGauge gauge, bool visible)
    {
        if (gauge.gameObject.activeSelf != visible)
            gauge.gameObject.SetActive(visible);
    }

    private void HandleHealthChanged(float current, float max)
    {
        SetLowHealth(max > 0f && current > 0f && current < max * _lowHealthRatio);

        if (_healthGauge == null) return;

        // 게이지 텍스트가 정수라 올림으로 맞춘다. 1 남았는데 0으로 보이면 안 된다.
        _healthGauge.UpdateProgress(Mathf.CeilToInt(current), Mathf.CeilToInt(max));
    }
}
