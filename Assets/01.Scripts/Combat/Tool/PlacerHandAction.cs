using UnityEngine;

/// <summary>
/// 설치기 — 누르고 있는 동안 조준한 칸에 설치 블록을 놓는다(<see cref="MapBlocks.Place"/>). 칸마다 재료를 적재함에서 낸다.
///
/// 칸 = 몸에서 포인터 쪽으로 <see cref="ToolDataSO.PlaceRange"/> 안. 벽이 막으면 그 앞 칸. 기체·적·자원이 걸친 칸엔 못 놓는다.
/// 로컬 기체에만 놓일 칸 미리보기(초록 = 놓임, 빨강 = 안 됨). 활공 중·팔이 부서지면 안 된다.
/// </summary>
public class PlacerHandAction : HandActionBase
{
    private static readonly Color s_okColor = new(0.3f, 1f, 0.4f, 0.35f);
    private static readonly Color s_badColor = new(1f, 0.3f, 0.3f, 0.35f);
    private static Sprite s_square;

    private ToolDataSO _data;
    private PlayerMoveController _move;
    private PlayerAimController _aim;
    private InventoryController _inventory;
    private SpriteRenderer _preview;
    private bool _held;
    private float _cooldown;
    private bool _warned;

    public override void Initialize(Agent owner, EquipSlotType slot, ItemStack stack)
    {
        base.Initialize(owner, slot, stack);

        _data = stack.Resolve<ToolDataSO>();
        _move = owner != null ? owner.GetCompo<PlayerMoveController>() : null;
        _aim = owner != null ? owner.GetCompo<PlayerAimController>() : null;
        _inventory = owner != null ? owner.GetCompo<InventoryController>() : null;
    }

    public override void OnUsePressed()
    {
        _held = true;
        _warned = false;
    }

    public override void OnUseReleased() => _held = false;

    private void OnDisable()
    {
        _held = false;
        if (_preview != null) _preview.enabled = false;
    }

    private void OnDestroy()
    {
        if (_preview != null) Destroy(_preview.gameObject);
    }

    private void Update()
    {
        _cooldown -= Time.deltaTime;

        MapBlocks blocks = MapBlocks.Current;
        bool ready = blocks != null && CanWork();
        Vector2Int cell = Vector2Int.zero;
        bool hasCell = ready && TryGetCell(blocks, out cell);
        bool placeable = hasCell && blocks.CanPlace(cell);

        ShowPreview(hasCell && IsLocal(), placeable, hasCell ? blocks.Grid.CellCenter(cell) : Vector2.zero);

        if (!_held || !placeable || _cooldown > 0f) return;

        ItemDataSO cost = _data.BlockCostItem;
        if (cost != null && (_inventory == null || _inventory.Inventory == null || !_inventory.Inventory.Has(cost.Id, _data.BlockCostCount)))
        {
            if (!_warned && IsLocal())
                Toast.Warn(Localization.Get("toast.placer.nocost", "블록 재료가 모자랍니다"));
            _warned = true;
            return;
        }

        ItemStack refund = cost != null && _data.BlockRefundCount > 0 ? new ItemStack(cost.Id, _data.BlockRefundCount) : ItemStack.Empty;
        if (!blocks.Place(cell, refund)) return;

        if (cost != null) _inventory.Inventory.Remove(cost.Id, _data.BlockCostCount);
        _cooldown = _data.PlaceInterval;
    }

    private bool CanWork()
    {
        if (_data == null || Owner == null || Owner.IsDead || IsDisabled || !IsEquipped) return false;
        if (_move != null && _move.IsGliding) return false;
        return _aim != null;
    }

    private bool TryGetCell(MapBlocks blocks, out Vector2Int cell)
    {
        Vector2 body = Owner.transform.position;
        Vector2 to = _aim.PointerPosition - body;
        if (to.magnitude > _data.PlaceRange) to = to.normalized * _data.PlaceRange;
        Vector2 target = body + to;

        if (blocks.Grid.Raycast(body, target, out MapGrid.Hit hit))
            target = hit.Point - to.normalized * 0.05f;

        cell = blocks.Grid.WorldToCell(target);
        return blocks.Grid.Contains(cell);
    }

    private bool IsLocal() => PlayerPilot.LocalMecha != null && PlayerPilot.LocalMecha == Owner;

    private void ShowPreview(bool show, bool ok, Vector2 at)
    {
        if (!show)
        {
            if (_preview != null) _preview.enabled = false;
            return;
        }

        if (_preview == null)
        {
            GameObject go = new("PlacerPreview");
            _preview = go.AddComponent<SpriteRenderer>();
            _preview.sprite = Square();
            _preview.sortingOrder = 500;
        }

        _preview.enabled = true;
        _preview.transform.position = at;
        _preview.color = ok ? s_okColor : s_badColor;
    }

    private static Sprite Square()
    {
        if (s_square != null) return s_square;

        Texture2D tex = new(4, 4) { filterMode = FilterMode.Point };
        Color[] pixels = new Color[16];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        tex.SetPixels(pixels);
        tex.Apply();
        s_square = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        return s_square;
    }
}
