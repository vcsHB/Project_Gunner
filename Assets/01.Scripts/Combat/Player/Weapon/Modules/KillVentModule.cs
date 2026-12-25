using UnityEngine;

/// <summary>
/// 처치 배기 — 기체가 적을 처치하면 이 무기의 열을 용량의 일정 비율만큼 즉시 식힌다. 잠겨 있으면 안 식힌다(락은 기다림으로만).
/// 처치는 <see cref="Agent.OnKillEvent"/>(기체 단위) — 어느 팔이 끊었는지는 따지지 않는다.
/// </summary>
public class KillVentModule : ModuleBehaviour
{
    [Tooltip("처치 한 번에 식히는 양 — 열 용량 대비 비율. 0.35면 35%.")]
    [SerializeField, Range(0f, 1f)] private float _ventRatio = 0.35f;

    private Agent _owner;

    public float VentRatio => _ventRatio;

    public override void OnAttached(PlayerWeaponBase weapon, ModuleDataSO data)
    {
        base.OnAttached(weapon, data);

        _owner = weapon != null ? weapon.Owner : null;
        if (_owner != null) _owner.OnKillEvent += HandleKill;
    }

    public override void OnDetached() => Unsubscribe();

    private void OnDestroy() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_owner != null) _owner.OnKillEvent -= HandleKill;
        _owner = null;
    }

    private void HandleKill(Health victim)
    {
        // 열 컨트롤러는 모딩 뒤에 만들어진다 — 붙는 순간엔 없을 수 있어 쓸 때 찾는다.
        if (Weapon != null && Weapon.Heat != null) Weapon.Heat.Vent(_ventRatio);
    }
}
