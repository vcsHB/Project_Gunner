using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 팔 하나의 상태를 보여주는 HUD 조각. <b>좌우로 두 개가 뜬다.</b>
/// 어느 팔을 볼지는 <see cref="WeaponPartBase.Slot"/>이 정한다.
///
/// 원거리 무기를 달았을 때만 뜨고, 비었거나 근접이면 숨는다.
/// </summary>
public class PartEquipmentStatus : WeaponPartBase
{
    [Header("무기")]
    [SerializeField] private TextMeshProUGUI _textCurrentAmmo;
    [SerializeField] private TextMeshProUGUI _textAmmoType;

    [Tooltip("탄약을 쓰지 않는 무기일 때 잔탄 자리에 표시할 문자열.")]
    [SerializeField] private string _noAmmoText = "-";

    [Tooltip("적재함이 비었을 때 잔탄·탄종 글자 색. 재장전이 없어 0이 되는 순간이 유일한 신호다.")]
    [SerializeField] private Color _emptyColor = new(1f, 0.3f, 0.25f);

    [Tooltip("빈 무기를 당겼을 때 잔탄 글자가 커졌다 돌아오는 시간(초).")]
    [SerializeField, Min(0.05f)] private float _dryPulseDuration = 0.25f;

    [Header("과열")]
    [Tooltip("열 게이지. 과열로 잠기면 남은 시간이 줄어드는 것으로 바뀐다.")]
    [SerializeField] private Image _heatGaugeImage;

    [SerializeField] private Color _heatCoolColor = new(0.45f, 0.7f, 1f);
    [SerializeField] private Color _heatHotColor = new(1f, 0.45f, 0.2f);
    [SerializeField] private Color _overheatColor = new(1f, 0.2f, 0.15f);

    [Tooltip("과열로 잠긴 동안에만 켜둘 것. 'OVERHEAT' 같은 글자나 테두리.")]
    [SerializeField] private GameObject _overheatMark;

    [Tooltip("열을 쓰지 않는 무기일 때 게이지를 통째로 숨길지. 빈 게이지가 남아 있으면 고장난 것처럼 보인다.")]
    [SerializeField] private GameObject _heatRoot;

    [Header("탄 없는 무기")]
    [Tooltip("탄을 안 쓰는 무기일 때 잔탄 자리에 켜는 작은 가로 막대. 차지 중엔 충전, 아니면 열(과열이면 남은 잠금).")]
    [SerializeField] private GameObject _ammoBarRoot;

    [SerializeField] private Image _ammoBarFill;
    [SerializeField] private Color _chargeColor = new(0.9f, 0.97f, 1f);

    // 잠긴 동안에는 열이 안 변해서 이벤트가 오지 않는다. 남은 시간은 직접 세야 한다.
    private bool _locked;

    // 프리팹에 칠해 둔 색 — 탄이 다시 생기면 돌아간다.
    private Color _countColor, _typeColor;
    private bool _colorsCaptured;
    private float _dryPulseLeft;

    // 잔탄 = 적재함 재고. 줍기·잃기는 발사 이벤트가 안 나므로 적재함 변경을 직접 듣는다.
    private Inventory _cargo;

    protected override void OnWeaponAttached(PlayerRangedWeapon weapon)
    {
        weapon.Ammo.OnAmmoChangedEvent += HandleAmmoChanged;
        weapon.OnDryFireEvent += HandleDryFire;
        weapon.OnFireModeChangedEvent += HandleFireModeChanged;
        WatchCargo(weapon);

        if (weapon.Heat != null)
        {
            weapon.Heat.OnHeatChangedEvent += HandleHeatChanged;
            weapon.Heat.OnOverheatChangedEvent += HandleOverheatChanged;
        }

        RefreshAmmoText();
        RefreshHeat(weapon);

        Show();
    }

    protected override void OnWeaponDetached(PlayerRangedWeapon weapon)
    {
        // 무기가 먼저 정리되면(씬 내리기 OnDestroy 순서) Ammo가 비어 있다.
        if (weapon.Ammo != null) weapon.Ammo.OnAmmoChangedEvent -= HandleAmmoChanged;
        weapon.OnDryFireEvent -= HandleDryFire;
        weapon.OnFireModeChangedEvent -= HandleFireModeChanged;
        WatchCargo(null);

        if (weapon.Heat != null)
        {
            weapon.Heat.OnHeatChangedEvent -= HandleHeatChanged;
            weapon.Heat.OnOverheatChangedEvent -= HandleOverheatChanged;
        }

        SetOverheat(false);
        StopDryPulse();
    }

    protected override void OnWeaponCleared()
    {
        WatchCargo(null);
        SetOverheat(false);
        Hide();
    }

    #region 무기·탄약

    private void HandleAmmoChanged(AmmoDataSO ammo, int count) => RefreshAmmoText();

    private static bool HasBarSource(PlayerRangedWeapon weapon)
        => weapon != null && ((weapon.Heat != null && weapon.Heat.IsEnabled) || weapon.CurrentFireMode == WeaponFireMode.Charge);

    private void HandleFireModeChanged(WeaponFireMode mode) => RefreshAmmoText();

    private void WatchCargo(PlayerRangedWeapon weapon)
    {
        if (_cargo != null) _cargo.OnSlotChangedEvent -= HandleCargoChanged;

        InventoryController controller = weapon != null && weapon.Owner != null ? weapon.Owner.GetCompo<InventoryController>() : null;
        _cargo = controller != null ? controller.Inventory : null;

        if (_cargo != null) _cargo.OnSlotChangedEvent += HandleCargoChanged;
    }

    private void HandleCargoChanged(int slot)
    {
        Ammo?.Invalidate();
        RefreshAmmoText();
    }

    // 탄종 이름이 언어를 탄다. 잔탄 숫자는 안 타지만 같이 다시 그려도 비용이 없다.
    protected override void RefreshLocalization() => RefreshAmmoText();

    /// <summary>
    /// 탄창이 없으므로 "X/Y"가 아니라 <b>적재함 재고 하나</b>를 보여준다.
    /// 분모를 억지로 만들면(최대 적재량 등) 플레이어가 재장전을 기대하게 된다.
    /// </summary>
    private void RefreshAmmoText()
    {
        WeaponAmmoController ammo = Ammo;
        bool uses = ammo != null && ammo.UsesAmmo;

        // 탄 없는 무기는 "-" 대신 막대(충전/열) — 열을 쓰거나 차지 사격일 때만. 둘 다 아니거나 막대가 없는 프리팹이면 옛 글자.
        bool bar = !uses && ammo != null && _ammoBarRoot != null && HasBarSource(Weapon);
        if (_ammoBarRoot != null) _ammoBarRoot.SetActive(bar);
        if (_textCurrentAmmo != null) _textCurrentAmmo.gameObject.SetActive(!bar);
        _barCharging = null;

        SetText(_textCurrentAmmo, uses ? ammo.Loaded.ToString() : _noAmmoText);

        // 비면 탄종 자리에 "탄 없음" — 적재함 재고가 끝이라 보급 전까지 이 팔은 못 쏜다.
        bool empty = uses && ammo.Loaded <= 0;
        AmmoDataSO loaded = ammo != null ? ammo.LoadedAmmo : null;
        if (!bar)
            SetText(_textAmmoType, empty
                ? Localization.Get("ui.weapon.noAmmo", "탄 없음")
                : loaded != null ? loaded.DisplayName : string.Empty);
        else
            TickAmmoBar();

        CaptureColors();
        if (_textCurrentAmmo != null) _textCurrentAmmo.color = empty ? _emptyColor : _countColor;
        if (_textAmmoType != null) _textAmmoType.color = empty ? _emptyColor : _typeColor;
    }

    private void CaptureColors()
    {
        if (_colorsCaptured) return;
        _colorsCaptured = true;
        if (_textCurrentAmmo != null) _countColor = _textCurrentAmmo.color;
        if (_textAmmoType != null) _typeColor = _textAmmoType.color;
    }

    // 빈 무기(또는 부서진 무기)를 당겼다 — 왜 안 나가는지 눈이 잔탄으로 가게.
    private void HandleDryFire()
    {
        if (_textCurrentAmmo == null) return;
        _dryPulseLeft = _dryPulseDuration;
    }

    private void TickDryPulse()
    {
        if (_dryPulseLeft <= 0f || _textCurrentAmmo == null) return;

        _dryPulseLeft -= Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(_dryPulseLeft / _dryPulseDuration);
        _textCurrentAmmo.transform.localScale = Vector3.one * (1f + 0.35f * Mathf.Sin(t * Mathf.PI));
        if (_dryPulseLeft <= 0f) StopDryPulse();
    }

    private void StopDryPulse()
    {
        _dryPulseLeft = 0f;
        if (_textCurrentAmmo != null) _textCurrentAmmo.transform.localScale = Vector3.one;
    }

    // 막대 이름표(충전/열)가 바뀔 때만 글을 고친다. null = 다시 써야 함.
    private bool? _barCharging;

    /// <summary>
    /// 탄 없는 무기의 막대 — 차지 중이면 충전(<see cref="PlayerRangedWeapon.ChargeRatio01"/>), 아니면 열.
    /// 충전은 이벤트가 없어 매 프레임 읽는다(필드 몇 개라 싸다). 세로 열 게이지는 그대로 둔다 — 막대는 "–" 자리를 채우는 것.
    /// </summary>
    private void TickAmmoBar()
    {
        if (_ammoBarRoot == null || !_ammoBarRoot.activeSelf) return;

        PlayerRangedWeapon weapon = Weapon;
        if (weapon == null) return;

        WeaponHeatController heat = weapon.Heat;
        bool charging = weapon.IsCharging;
        float ratio;
        Color color;
        if (charging) { ratio = weapon.ChargeRatio01; color = _chargeColor; }
        else if (heat != null && heat.IsLocked) { ratio = heat.LockRatio01; color = _overheatColor; }
        else { ratio = heat != null ? heat.Ratio01 : 0f; color = Color.Lerp(_heatCoolColor, _heatHotColor, ratio); }

        if (_ammoBarFill != null)
        {
            _ammoBarFill.fillAmount = ratio;
            _ammoBarFill.color = color;
        }

        if (_barCharging == charging) return;
        _barCharging = charging;
        SetText(_textAmmoType, charging ? Localization.Get("ui.weapon.charge", "충전") : Localization.Get("ui.weapon.heat", "열"));
    }

    private static void SetText(TextMeshProUGUI target, string value)
    {
        if (target == null) return;

        target.text = value;
    }

    #endregion

    #region 과열

    /// <summary>
    /// 빈 탄 깜빡임 + 과열 잠금 동안의 게이지. 열은 이벤트로 오지만 <b>남은 락 시간은 아무도 알려주지 않는다</b> —
    /// 열이 용량에 멈춰 있어서 변경 이벤트가 나지 않기 때문이다.
    /// </summary>
    private void Update()
    {
        TickDryPulse();
        TickAmmoBar();

        if (!_locked) return;

        PlayerRangedWeapon weapon = Weapon;
        if (weapon == null || weapon.Heat == null) return;

        // 1에서 0으로 간다. 기다리면 풀린다는 것이 보여야 한다.
        SetGauge(weapon.Heat.LockRatio01, _overheatColor);
    }

    private void RefreshHeat(PlayerRangedWeapon weapon)
    {
        WeaponHeatController heat = weapon != null ? weapon.Heat : null;
        bool uses = heat != null && heat.IsEnabled;

        // 열을 쓰지 않는 무기에 빈 게이지가 남아 있으면 고장난 것처럼 보인다.
        if (_heatRoot != null)
            _heatRoot.SetActive(uses);

        SetOverheat(uses && heat.IsLocked);

        if (!uses) return;

        if (!heat.IsLocked)
            SetGauge(heat.Ratio01, Color.Lerp(_heatCoolColor, _heatHotColor, heat.Ratio01));
    }

    private void HandleHeatChanged(float heat, float capacity)
    {
        // 잠긴 동안에는 Update가 남은 시간을 그린다. 여기서 덮으면 둘이 싸운다.
        if (_locked) return;

        float ratio = capacity > 0f ? Mathf.Clamp01(heat / capacity) : 0f;

        SetGauge(ratio, Color.Lerp(_heatCoolColor, _heatHotColor, ratio));
    }

    private void HandleOverheatChanged(bool locked) => SetOverheat(locked);

    private void SetOverheat(bool locked)
    {
        _locked = locked;

        if (_overheatMark != null)
            _overheatMark.SetActive(locked);
    }

    private void SetGauge(float ratio, Color color)
    {
        if (_heatGaugeImage != null)
        {
            _heatGaugeImage.fillAmount = ratio;
            _heatGaugeImage.color = color;
        }

    }

    #endregion
}
