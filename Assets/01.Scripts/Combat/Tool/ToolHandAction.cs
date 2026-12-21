using System;
using UnityEngine;

/// <summary>
/// 팔에 달린 도구. <b>누르고 있는 동안</b> 끝(<see cref="_tip"/>) 근처의 자원을 캔다 — 드릴.
/// 닿는 자원이 없으면 몸 → 끝 → 앞으로 Reach 선이 처음 만나는 약한 벽·설치 블록을 깬다(<see cref="MapBlocks.Dig"/>). 블록이면 재료 일부가 돌아온다.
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
    private Vector2Int? _digCell;
    private float _digProgress;

    /// <summary>깨는 중인 칸의 진행(0~1). 없으면 0.</summary>
    public float DigProgress => _digCell.HasValue ? _digProgress : 0f;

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
        StopDig();
    }

    private void Update()
    {
        if (!_held || !CanWork())
        {
            SetTarget(null);
            StopDig();
            return;
        }

        ResourceNode node = ResourceNode.FindNearest(TipPosition, _data.Reach);
        SetTarget(node);

        if (node != null)
        {
            StopDig();
            node.Mine(_data.MineRate * Time.deltaTime, Owner);
            return;
        }

        Dig();
    }

    private void Dig()
    {
        MapBlocks blocks = MapBlocks.Current;
        if (blocks == null || !TryFindDigCell(blocks, out Vector2Int cell))
        {
            StopDig();
            return;
        }

        if (_digCell != cell)
        {
            _digCell = cell;
            _digProgress = 0f;
        }

        float hardness = blocks.Grid.Get(cell) == TerrainType.Block ? MapBlocks.BlockHardness : MapBlocks.WeakWallHardness;
        _digProgress += _data.MineRate * Time.deltaTime / hardness;
        if (_digProgress < 1f) return;

        ItemStack refund = blocks.Dig(cell);
        StopDig();
        if (!refund.IsEmpty) Give(refund, blocks.Grid.CellCenter(cell));
    }

    /// <summary>몸 → 끝 → 앞으로 Reach. 처음 막는 칸이 깰 수 있는 칸이면.</summary>
    private bool TryFindDigCell(MapBlocks blocks, out Vector2Int cell)
    {
        cell = Vector2Int.zero;
        Vector2 body = Owner.transform.position;
        Vector2 tip = TipPosition;
        Vector2 dir = tip - body;
        if (dir.sqrMagnitude < 0.0001f) dir = transform.up;
        Vector2 end = tip + dir.normalized * _data.Reach;

        if (!blocks.Grid.Raycast(body, end, out MapGrid.Hit hit) || !blocks.IsDiggable(hit.Cell)) return false;

        cell = hit.Cell;
        return true;
    }

    private void Give(ItemStack stack, Vector2 at)
    {
        InventoryController inventory = Owner.GetCompo<InventoryController>();
        int left = inventory != null && inventory.Inventory != null ? inventory.Inventory.Add(stack.itemId, stack.count) : stack.count;
        if (left > 0) WorldItemSpawner.Spawn(new ItemStack(stack.itemId, left), at);
    }

    private void StopDig()
    {
        _digCell = null;
        _digProgress = 0f;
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
