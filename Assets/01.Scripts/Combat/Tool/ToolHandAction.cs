using System;
using UnityEngine;

/// <summary>
/// 팔에 달린 도구. <b>누르고 있는 동안</b> 끝(<see cref="_tip"/>) 근처의 자원을 캔다 — 드릴.
///
/// 무기의 길(캐스터·투사체·편)을 타지 않는다. 자원 목록(<see cref="ResourceNode"/>)에서 가장 가까운 것을 고른다 — 물리 질의도, 레이어도 없다.
/// 캔 것은 다는 쪽의 적재함으로 간다(꽉 차면 그 자리에 떨어진다 — <see cref="ResourceNode"/>).
/// 기체가 죽었거나, 팔이 부서졌거나(<see cref="HandActionBase.IsDisabled"/>), 떠 있으면(활공) 캐지 않는다.
/// </summary>
public class ToolHandAction : HandActionBase
{
    /// <summary>캐는 중인 자원이 바뀌었다. 없으면 null. 연출(회전·불꽃·소리)이 듣는다.</summary>
    public event Action<ResourceNode> OnTargetChangedEvent;

    [Tooltip("도구 끝. 여기서 닿는 거리를 잰다. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _tip;

    private ToolDataSO _data;
    private PlayerMoveController _move;
    private bool _held;

    public ResourceNode Target { get; private set; }
    public bool IsWorking => Target != null;

    public Vector2 TipPosition => _tip != null ? (Vector2)_tip.position : (Vector2)transform.position;

    public override void Initialize(Agent owner, EquipSlotType slot, ItemStack stack)
    {
        base.Initialize(owner, slot, stack);

        _data = stack.Resolve<ToolDataSO>();
        _move = owner != null ? owner.GetCompo<PlayerMoveController>() : null;
    }

    public override void OnUsePressed() => _held = true;

    public override void OnUseReleased()
    {
        _held = false;
        SetTarget(null);
    }

    private void Update()
    {
        if (!_held || !CanWork())
        {
            SetTarget(null);
            return;
        }

        ResourceNode node = ResourceNode.FindNearest(TipPosition, _data.Reach);
        SetTarget(node);

        if (node != null)
            node.Mine(_data.MineRate * Time.deltaTime, Owner);
    }

    private bool CanWork()
    {
        if (_data == null || Owner == null || Owner.IsDead || IsDisabled || !IsEquipped) return false;
        if (_move != null && _move.IsGliding) return false;

        return true;
    }

    private void SetTarget(ResourceNode node)
    {
        if (Target == node) return;

        Target = node;
        OnTargetChangedEvent?.Invoke(node);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.6f);
        Gizmos.DrawWireSphere(TipPosition, _data != null ? _data.Reach : 1.2f);
    }
#endif
}
