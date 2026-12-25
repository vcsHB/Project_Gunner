using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 돌진 충전 — 대시하면 정해진 시간 안에 <b>각 팔 무기의 다음 한 발</b> 피해가 오른다.
/// 그 무기의 <see cref="PlayerRangedWeapon.OnFiredEvent"/>에서 걷는다(피해는 발사 순간 스냅샷이라 쏜 뒤에 걷어도 그 발엔 실린다).
/// 시간이 지나거나 팔이 바뀌거나 떼면 걷는다. modifier origin은 이 컴포넌트(참조 동일성).
/// </summary>
public class DashChargeModule : MechaModuleBehaviour
{
    private sealed class Charge
    {
        public PlayerRangedWeapon weapon;
        public Action<float> onFired;
    }

    [Tooltip("다음 한 발 피해 증가율. 0.4면 +40%.")]
    [SerializeField, Min(0f)] private float _damageBonus = 0.4f;

    [Tooltip("대시 뒤 이 시간 안에 쏴야 실린다(초).")]
    [SerializeField, Min(0.1f)] private float _window = 1.5f;

    [Tooltip("한 번 건 뒤 이 시간 동안은 대시해도 다시 걸지 않는다(초). 대시 쿨보다 길어야 상시 버프가 안 된다.")]
    [SerializeField, Min(0f)] private float _rearmTime = 3f;

    private readonly List<Charge> _charges = new();

    private PlayerMoveController _move;
    private HandController _hands;
    private Health _health;
    private float _timeLeft;
    private float _rearmLeft;

    public float DamageBonus => _damageBonus;
    public float Window => _window;
    public float RearmTime => _rearmTime;
    public int ChargedCount => _charges.Count;

    public override void OnAttached(Agent owner, ModuleDataSO data)
    {
        base.OnAttached(owner, data);

        _move = owner != null ? owner.GetCompo<PlayerMoveController>() : null;
        _hands = owner != null ? owner.GetCompo<HandController>(true) : null;

        if (_move != null) _move.OnDashEvent += HandleDash;
        if (_hands != null) _hands.OnHandChangedEvent += HandleHandChanged;

        _health = owner != null ? owner.AgentHealth : null;
        if (_health != null) _health.OnRevivedEvent += HandleRevived;
    }

    public override void OnDetached() => Shutdown();

    private void OnDestroy() => Shutdown();

    private void Shutdown()
    {
        if (_move != null) _move.OnDashEvent -= HandleDash;
        if (_hands != null) _hands.OnHandChangedEvent -= HandleHandChanged;
        if (_health != null) _health.OnRevivedEvent -= HandleRevived;
        _move = null;
        _hands = null;
        _health = null;
        _rearmLeft = 0f;

        ClearCharges();
    }

    private void Update()
    {
        if (_rearmLeft > 0f) _rearmLeft -= Time.deltaTime;

        if (_charges.Count == 0) return;

        _timeLeft -= Time.deltaTime;
        if (_timeLeft <= 0f) ClearCharges();
    }

    private void HandleHandChanged(EquipSlotType slot, HandActionBase hand) => ClearCharges();

    private void HandleDash(Vector2 direction)
    {
        // 재충전 중이면 아무것도 안 한다 — 걸린 것도 그대로 둔다(대시마다 상시 +40% 방지, 다듬기 2-2).
        if (_rearmLeft > 0f) return;

        // 다시 대시하면 새로 건다(겹치지 않는다).
        ClearCharges();
        if (_hands == null) return;

        for (int i = 0; i < _hands.MountCount; i++)
        {
            if (_hands.HandAt(i) is not PlayerRangedWeapon weapon || weapon.Status == null) continue;

            Charge charge = new() { weapon = weapon };
            charge.onFired = _ => Release(charge);

            weapon.Status.Get(WeaponStatType.Damage)?.AddModifier(this, _damageBonus, ModifierMode.Percent);
            weapon.OnFiredEvent += charge.onFired;
            _charges.Add(charge);
        }

        // 건 팔이 없으면(무기 없음) 재충전도 안 돈다 — 다음 대시에 바로 걸리게.
        if (_charges.Count == 0) return;

        _timeLeft = _window;
        _rearmLeft = _rearmTime;
    }

    // 되살아나면 지난 목숨의 재충전·충전을 걷는다. 새 판은 장비를 다시 입혀 이 오브젝트가 새로 생기므로 따로 할 일 없음.
    private void HandleRevived()
    {
        _rearmLeft = 0f;
        ClearCharges();
    }

    private void Release(Charge charge)
    {
        Remove(charge);
        _charges.Remove(charge);
    }

    private void ClearCharges()
    {
        for (int i = 0; i < _charges.Count; i++) Remove(_charges[i]);
        _charges.Clear();
    }

    private void Remove(Charge charge)
    {
        if (charge.weapon == null) return;

        charge.weapon.OnFiredEvent -= charge.onFired;
        charge.weapon.Status?.Get(WeaponStatType.Damage)?.RemoveModifier(this);
    }
}
