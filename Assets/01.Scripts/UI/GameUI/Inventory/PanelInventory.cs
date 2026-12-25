using UnityEngine;

/// <summary>
/// 인벤토리 화면 전체(Tab으로 여닫는 Panel). 플레이어 인벤토리 / 루팅 컨테이너 두 구역(Section)을 묶는다.
///
/// <b>죽어 있는 동안은 열리지 않는다.</b> 열려 있었으면 닫는다 — 기체를 잃기 전에 안전 슬롯으로 옮겨 담는 걸 막는다(<see cref="RunController"/>).
///
/// <b>루팅</b> — 잔해에서 E를 누르면(<see cref="LootContainer.OnOpenRequestedEvent"/>) 이 패널이 열리며 오른쪽에 잔해 구역이 붙는다.
/// Tab으로 열면 내 것만. 패널을 닫으면 잔해 구역도 닫힌다. Shift+클릭의 "반대편"도 여기서 정한다(<see cref="ItemQuickMove"/>).
///
/// <b>창고</b> — 주둔지에서 열면 오른쪽에 창고가 같이 열린다. 기지 창고(공용)·개인 창고 둘을 제목으로 바꿔 본다. Shift+클릭은 적재함 ↔ 창고.
/// 기체가 없어도(조립 전) 열린다 — 창고만 보인다.
/// </summary>
public class PanelInventory : UIPanelBase
{
    /// <summary>(열림). 건설 창이 듣고 비킨다.</summary>
    public static event System.Action<bool> OnShownChangedEvent;

    [SerializeField] private SectionPlayerInventory _playerInventory;
    [SerializeField] private SectionLootingInventory _lootingInventory;
    [SerializeField] private SectionStorageInventory _storage;

    private PlayerInput _input;
    private Health _health;
    private Player _player;
    private Inventory _playerCargo;

    // Awake가 아니라 Start에서 붙는다. Agent의 컴포넌트 초기화가 Awake에서 끝나기 때문이다.
    private void Start()
    {
        _input = PlayerPilot.Local != null ? PlayerPilot.Local.Input : null; // 입력은 조종권의 것 — 갈아타도 그대로다

        if (_input != null)
        {
            _input.OnInventoryToggleEvent += HandleToggle;
            _input.OnDropEvent += HandleDropKey;
        }

        InventoryOwner.OnChangedEvent += BindMecha; // 탄 기체, 또는 지휘 모드에서 들여다보는 기체
        BindMecha(InventoryOwner.Current);

        LootContainer.OnOpenRequestedEvent += HandleLootRequested;
        ItemQuickMove.Resolver = ResolveQuickMoveTarget;
        ItemQuickMove.OnFailedEvent += HandleQuickMoveFailed;
    }

    private void BindMecha(Player player)
    {
        if (_health != null)
            _health.OnDeadEvent -= HandleDead;

        _player = player;
        _health = player != null ? player.GetCompo<Health>() : null;

        InventoryController cargo = player != null ? player.GetCompo<InventoryController>() : null;
        _playerCargo = cargo != null ? cargo.Inventory : null;

        if (_health != null)
            _health.OnDeadEvent += HandleDead;
    }

    private void OnDestroy()
    {
        if (_input != null)
        {
            _input.OnInventoryToggleEvent -= HandleToggle;
            _input.OnDropEvent -= HandleDropKey;
        }

        InventoryOwner.OnChangedEvent -= BindMecha;

        if (_health != null)
            _health.OnDeadEvent -= HandleDead;

        LootContainer.OnOpenRequestedEvent -= HandleLootRequested;
        ItemQuickMove.OnFailedEvent -= HandleQuickMoveFailed;
        if (ItemQuickMove.Resolver == ResolveQuickMoveTarget) ItemQuickMove.Resolver = null;
    }

    // X — 커서 밑(없으면 고른) 칸을 버린다. 주인 = 탄 기체 또는 들여다보는 기체.
    // 패널은 CanvasGroup으로 숨어서 칸의 OnDisable이 안 돈다 — 닫힌 창·죽은 뒤엔 여기서 막는다(OnHide가 선택·커서 칸도 비운다).
    private void HandleDropKey()
    {
        if (!IsShown) return;
        if (_health != null && _health.IsDead) return;
        ItemContextActions.TryDiscard(InventoryOwner.Current);
    }

    #region 루팅

    private void HandleLootRequested(LootContainer container, Agent who)
    {
        // 내 화면은 내가 연 것만 띄운다(멀티에서 남이 연 잔해가 내 화면에 뜨지 않게).
        if (who == null || who != _player) return;
        if (_health != null && _health.IsDead) return;
        if (PanelGamePause.IsOpen || _lootingInventory == null) return;

        _lootingInventory.Open(container, who);
        Show();
    }

    /// <summary>
    /// Shift+클릭의 반대편. 루팅 중이면 내 적재함 ↔ 잔해, 주둔지면 내 적재함 ↔ 창고.
    /// 적재함 → 창고는 <b>보이는 창고가 아니라 그 아이템이 사는 창고</b>로(재료는 기지, 장비는 개인 — <see cref="StorageRoute"/>).
    /// </summary>
    private Inventory ResolveQuickMoveTarget(IItemSlotContainer from, ItemStack stack)
    {
        if (!IsShown) return null;

        if (_storage != null && _storage.IsOpen)
        {
            if (_storage.Holds(from)) return _playerCargo;
            if (ReferenceEquals(from, _playerCargo))
                return StorageRoute.For(stack.itemId, PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null);
        }

        if (_lootingInventory == null || !_lootingInventory.IsOpen) return null;

        Inventory loot = _lootingInventory.Inventory;
        if (ReferenceEquals(from, loot)) return _playerCargo;
        if (ReferenceEquals(from, _playerCargo)) return loot;

        return null;
    }

    private void HandleQuickMoveFailed(Inventory target, string reason)
    {
        SectionInventoryGrid grid = null;

        if (_lootingInventory != null && ReferenceEquals(target, _lootingInventory.Inventory))
            grid = _lootingInventory.Grid;
        else if (_storage != null && _storage.Holds(target))
            grid = _storage.Grid;
        else if (_playerInventory != null)
            grid = _playerInventory.GetComponentInChildren<SectionInventoryGrid>();

        if (grid != null) grid.FlashFull();
    }

    #endregion

    /// <summary>
    /// 지휘 모드에서 세워 둔 기체를 타지 않고 연다 — 장비 칸·적재함이 그 기체, 오른쪽은 창고(기체 창의 '장비', <see cref="MechaDetailView"/>).
    /// 끄거나 그 기체가 사라지면(<see cref="MechaDetailView.IsShowable"/>) 들여다보기도 끝난다.
    /// </summary>
    public static bool OpenFor(Player mecha)
    {
        if (mecha == null || PlayerPilot.LocalMecha != null || PanelGamePause.IsOpen) return false;

        PanelInventory panel = FindAnyObjectByType<PanelInventory>(FindObjectsInactive.Include);
        if (panel == null) return false;

        InventoryOwner.Inspect(mecha);
        if (!panel.IsShown) panel.Show();
        return true;
    }

    private void Update()
    {
        if (InventoryOwner.IsInspecting && IsShown && !MechaDetailView.IsShowable(InventoryOwner.Current)) Hide();
    }

    private void HandleToggle()
    {
        if (_health != null && _health.IsDead && !IsShown) return;

        // 일시정지 밑에서 열리면 ESC 한 번에 둘 중 무엇이 닫힐지 헷갈린다.
        if (PanelGamePause.IsOpen) return;

        Toggle();
    }

    // 칸에서 띄운 작은 창들은 이 패널 안에 있다. 패널이 투명해져도 저들은 "떠 있는" 채로 남아 ESC 한 번을 먹는다.
    protected override void OnShow()
    {
        OnShownChangedEvent?.Invoke(true);

        PlayerPilot pilot = PlayerPilot.Local;
        if (_storage != null && pilot != null && SceneFlow.IsInGarrison)
            _storage.Open(BaseState.Current.Storage, pilot.Profile.Storage);
    }

    protected override void OnHide()
    {
        OnShownChangedEvent?.Invoke(false);
        PopupItemContext.HideIfOpen();
        PopupItemSplit.HideIfOpen();
        if (ItemSelectionController.HasInstance) ItemSelectionController.Instance.Clear();
        CellInventorySlot.ClearHovered();

        if (_lootingInventory != null) _lootingInventory.Close();
        if (_storage != null) _storage.Close();

        InventoryOwner.Inspect(null);
    }

    private void HandleDead()
    {
        if (IsShown) Hide();
    }
}
