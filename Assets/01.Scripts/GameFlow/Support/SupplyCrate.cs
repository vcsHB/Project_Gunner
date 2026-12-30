using UnityEngine;

/// <summary>
/// 보급 투하 상자. <see cref="Drop"/> 뒤 지연 동안 그림자(표시)만 있다가 착지하면 E로 연다.
/// 열면 코어·각 부위를 코어 최대 체력 × <see cref="SupportDataSO.RepairRatio"/>만큼, 연료·전력은 가득. 한 번 열면 사라진다.
/// </summary>
public class SupplyCrate : MonoBehaviour, IInteractable
{
    [SerializeField] private SpriteRenderer _body;
    [SerializeField] private SpriteRenderer _marker;

    /// <summary>착지했다(자리). 먼지는 <see cref="SupportFeedback"/>.</summary>
    public event System.Action<Vector2> OnLandedEvent;

    private SupportDataSO _data;
    private float _landIn;
    private bool _landed;

    public Vector2 InteractPosition => transform.position;
    public string InteractLabel => Localization.Get("support.crate", "보급 상자 열기");

    public bool CanInteract(Agent who) => _landed && who is Player mecha && !mecha.IsDead;

    public void Drop(SupportDataSO data)
    {
        _data = data;
        _landIn = data != null ? data.Delay : 0f;
        _landed = false;
        if (_body != null) _body.enabled = false;
        if (_marker != null) _marker.enabled = true;
    }

    private void Update()
    {
        if (_landed) return;

        _landIn -= Time.deltaTime;
        if (_landIn > 0f) return;

        _landed = true;
        if (_body != null) _body.enabled = true;
        if (_marker != null) _marker.enabled = false;
        StructureSort.ApplyFootprint(gameObject, transform.position, 1f); // 내려앉은 뒤에만 — 떨어질 자리 표시는 늘 위에
        OnLandedEvent?.Invoke(transform.position);
        InteractableRegistry.Register(this);
    }

    private void OnDisable() => InteractableRegistry.Unregister(this);

    public void Interact(Agent who)
    {
        if (!CanInteract(who)) return;

        Health health = who.GetCompo<Health>();
        float amount = health != null ? health.MaxHealth * (_data != null ? _data.RepairRatio : 0.4f) : 0f;
        if (health != null) health.Heal(amount);

        MechaPartHealth parts = who.GetCompo<MechaPartHealth>();
        if (parts != null) parts.Repair(amount);

        VitalStatus vitals = who.GetCompo<VitalStatus>();
        if (vitals != null)
        {
            vitals.Restore(VitalType.Fuel, vitals.GetMax(VitalType.Fuel));
            vitals.Restore(VitalType.Power, vitals.GetMax(VitalType.Power));
        }

        Toast.Show(Localization.Get("support.crateOpened", "보급 완료 — 수리·연료·전력"));
        Destroy(gameObject);
    }
}
