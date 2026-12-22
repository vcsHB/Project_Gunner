using System.Collections.Generic;
using UnityEngine;

/// <summary>출격 지원 종류 = 지원 Id. 저장(<see cref="PlayerProfile.SupportPicks"/>)에 박히니 재사용 금지·뒤에만 추가.</summary>
public enum SupportType
{
    None = 0,
    SupplyDrop = 1,
    Artillery = 2,
}

/// <summary>
/// 출격 지원 하나 — 출격 전에 지원 칸에 담고(값은 출격 때 기지 창고에서), 필드에서 기지 통신 창(C)으로 부른다.
/// 담은 것 하나 = 한 번. 안 쓴 것은 돌아오면 환불(<see cref="SupportService"/>).
/// 조회 = <see cref="SupportService.Find"/>(<c>Resources/Support</c>).
/// </summary>
[CreateAssetMenu(menuName = "SO/Field/SupportData")]
public class SupportDataSO : ScriptableObject
{
    [SerializeField] private SupportType _type;
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;

    [Tooltip("한 번 담는 값. 컨소시엄 평판으로 깎인다(SupportService.DiscountPermille).")]
    [SerializeField] private List<ItemAmount> _cost = new();

    [Tooltip("부르고 도착까지(초).")]
    [SerializeField, Min(0f)] private float _delay = 3f;

    [Header("보급 투하")]
    [Tooltip("상자를 열면 코어·부위를 코어 최대 체력의 이 비율만큼 채운다.")]
    [SerializeField, Range(0f, 1f)] private float _repairRatio = 0.4f;

    [Header("지원 포격")]
    [SerializeField, Min(1)] private int _shells = 4;
    [SerializeField, Min(0.1f)] private float _shellRadius = 2.5f;
    [SerializeField, Min(0f)] private float _shellDamage = 80f;
    [Tooltip("포탄이 떨어지는 범위(반지름).")]
    [SerializeField, Min(0f)] private float _spread = 3f;
    [Tooltip("포탄 사이(초).")]
    [SerializeField, Min(0f)] private float _shellInterval = 0.25f;

    public SupportType Type => _type;
    public int Id => (int)_type;
    public string DisplayName => Localization.Get($"support.{Id}.name", string.IsNullOrEmpty(_displayName) ? name : _displayName);
    public string Description => Localization.Get($"support.{Id}.desc", _description);
    public IReadOnlyList<ItemAmount> Cost => _cost;
    public float Delay => _delay;
    public float RepairRatio => _repairRatio;
    public int Shells => _shells;
    public float ShellRadius => _shellRadius;
    public float ShellDamage => _shellDamage;
    public float Spread => _spread;
    public float ShellInterval => _shellInterval;

    /// <summary>화면 클릭으로 지점을 고르는가.</summary>
    public bool NeedsTarget => _type == SupportType.Artillery;
}
