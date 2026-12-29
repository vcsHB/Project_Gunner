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
    [Tooltip("적재함 창의 틀. 스캔(R-2b)으로 여럿 열 때 이걸 복제해 겹치지 않게 늘어놓는다.")]
    [SerializeField] private SectionLootingInventory _lootingInventory;
    [SerializeField] private SectionStorageInventory _storage;

    private PlayerInput _input;
    private Health _health;
    private Player _player;
    private Inventory _playerCargo;

    // 적재함 창들(R-2b) — [0] = 틀. 열린 수가 바뀌면 다시 늘어놓는다.
    private const float LootGap = 35f;
    private const float LootScaleMany = 0.7f; // 3~4개는 2×2로 줄여서(높이 870 → 609, 둘이면 1253 ≈ 화면 안)
    private readonly System.Collections.Generic.List<SectionLootingInventory> _lootWindows = new();
    private RectTransform _lootArea;
    private UnityEngine.UI.LayoutElement _lootAreaLayout;
    private Vector2 _lootSize;
    private int _lootLaidOut = -1;
    private Canvas _canvas;
    private SectionLootingInventory _lootHovered; // 마우스가 마지막으로 올라간 적재함 창 — Shift+클릭 대상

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

        BuildLootWindows();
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
        if (PanelGamePause.IsOpen || _lootWindows.Count == 0 || container == null) return;

        // 이미 열린 것은 그대로, 빈 창이 없으면 가장 먼 창을 바꾼다.
        SectionLootingInventory window = null;
        for (int i = 0; i < _lootWindows.Count; i++)
            if (_lootWindows[i].IsOpen && _lootWindows[i].Container == container) window = _lootWindows[i];
        if (window == null)
        {
            window = FreeLootWindow() ?? FarthestLootWindow(who.transform.position);
            window.Open(container, who);
        }

        LayoutLootWindows();
        Show();
    }

    // 틀을 칸 하나(LootWindows)로 감싸고 복제를 붙인다. HorizontalLayoutGroup에는 이 칸 하나만 보인다.
    private void BuildLootWindows()
    {
        if (_lootingInventory == null || _lootArea != null) return;

        RectTransform template = (RectTransform)_lootingInventory.transform;
        _lootSize = template.rect.size;

        GameObject area = new("LootWindows", typeof(RectTransform), typeof(UnityEngine.UI.LayoutElement));
        _lootArea = (RectTransform)area.transform;
        _lootArea.SetParent(template.parent, false);
        _lootArea.SetSiblingIndex(template.GetSiblingIndex());
        _lootAreaLayout = area.GetComponent<UnityEngine.UI.LayoutElement>();
        area.layer = template.gameObject.layer;

        template.SetParent(_lootArea, false);
        _lootWindows.Add(_lootingInventory);
        for (int i = 1; i < LootContainer.ScanMax; i++)
        {
            SectionLootingInventory copy = Instantiate(_lootingInventory, _lootArea);
            copy.name = _lootingInventory.name + "_" + i;
            copy.gameObject.SetActive(false);
            _lootWindows.Add(copy);
        }

        for (int i = 0; i < _lootWindows.Count; i++)
        {
            RectTransform rt = (RectTransform)_lootWindows[i].transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = _lootSize;
        }

        LayoutLootWindows();
    }

    private SectionLootingInventory FreeLootWindow()
    {
        for (int i = 0; i < _lootWindows.Count; i++)
            if (!_lootWindows[i].IsOpen) return _lootWindows[i];
        return null;
    }

    private SectionLootingInventory FarthestLootWindow(Vector2 from)
    {
        SectionLootingInventory far = _lootWindows[0];
        float best = -1f;
        for (int i = 0; i < _lootWindows.Count; i++)
        {
            LootContainer c = _lootWindows[i].Container;
            float d = c != null ? (c.InteractPosition - from).sqrMagnitude : float.MaxValue;
            if (d > best) { best = d; far = _lootWindows[i]; }
        }
        return far;
    }

    private int OpenLootCount()
    {
        int n = 0;
        for (int i = 0; i < _lootWindows.Count; i++)
            if (_lootWindows[i].IsOpen) n++;
        return n;
    }

    /// <summary>열린 창만 겹치지 않게 — 1개 원래 크기, 2개 나란히, 3~4개 2×2(×0.7). 순서 = 창 번호.</summary>
    private void LayoutLootWindows()
    {
        if (_lootArea == null) return;

        int count = OpenLootCount();
        _lootLaidOut = count;
        _lootArea.gameObject.SetActive(count > 0);
        if (count == 0) return;

        float scale = count <= 2 ? 1f : LootScaleMany;
        int cols = count == 1 ? 1 : 2;
        int rows = (count + cols - 1) / cols;
        Vector2 cell = _lootSize * scale;
        float width = cols * cell.x + (cols - 1) * LootGap;
        float height = rows * cell.y + (rows - 1) * LootGap;

        _lootAreaLayout.preferredWidth = width;
        _lootAreaLayout.preferredHeight = height;
        _lootArea.sizeDelta = new Vector2(width, height);

        int k = 0;
        for (int i = 0; i < _lootWindows.Count; i++)
        {
            if (!_lootWindows[i].IsOpen) continue;

            int col = k % cols, row = k / cols;
            RectTransform rt = (RectTransform)_lootWindows[i].transform;
            rt.localScale = new Vector3(scale, scale, 1f);
            rt.anchoredPosition = new Vector2(-width * 0.5f + cell.x * 0.5f + col * (cell.x + LootGap),
                                              height * 0.5f - cell.y * 0.5f - row * (cell.y + LootGap));
            k++;
        }
    }

    private SectionLootingInventory LootWindowOf(IItemSlotContainer inventory)
    {
        for (int i = 0; i < _lootWindows.Count; i++)
            if (_lootWindows[i].IsOpen && ReferenceEquals(inventory, _lootWindows[i].Inventory)) return _lootWindows[i];
        return null;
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

        if (LootWindowOf(from) != null) return _playerCargo;

        // 내 적재함 → 적재함: 마우스가 마지막으로 올라간 창, 없거나 꽉 찼으면 기체에서 가까운 순으로 자리 있는 창.
        // 다 꽉 찼으면 마지막 창(실패 깜빡임은 그 창에).
        if (ReferenceEquals(from, _playerCargo))
        {
            if (_lootHovered != null && _lootHovered.IsOpen && HasRoom(_lootHovered.Inventory, stack)) return _lootHovered.Inventory;

            Player mecha = PlayerPilot.LocalMecha;
            Vector2 at = mecha != null ? (Vector2)mecha.transform.position : Vector2.zero;
            SectionLootingInventory best = null, any = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < _lootWindows.Count; i++)
            {
                SectionLootingInventory w = _lootWindows[i];
                if (!w.IsOpen) continue;
                if (any == null) any = w;
                if (!HasRoom(w.Inventory, stack)) continue;
                float d = (w.Container.InteractPosition - at).sqrMagnitude;
                if (d < bestSqr) { bestSqr = d; best = w; }
            }

            if (best != null) return best.Inventory;
            if (_lootHovered != null && _lootHovered.IsOpen) return _lootHovered.Inventory;
            return any != null ? any.Inventory : null;
        }

        return null;
    }

    private static bool HasRoom(Inventory inventory, ItemStack stack)
    {
        if (inventory == null || !inventory.Accepts(stack, out _)) return false;
        return stack.HasInstance ? inventory.FindEmptySlot() >= 0 : inventory.CanAdd(stack.itemId, 1);
    }

    // 열린 적재함 창 중 마우스 아래 것을 기억한다(창 밖으로 나가도 마지막 것 유지).
    private void TrackLootHover()
    {
        if (_lootHovered != null && !_lootHovered.IsOpen) _lootHovered = null;
        if (UnityEngine.InputSystem.Pointer.current == null || OpenLootCount() == 0) return;

        Vector2 screen = UnityEngine.InputSystem.Pointer.current.position.ReadValue();
        if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
        Canvas canvas = _canvas;
        Camera camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        for (int i = 0; i < _lootWindows.Count; i++)
        {
            if (!_lootWindows[i].IsOpen) continue;
            if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_lootWindows[i].transform, screen, camera))
            {
                _lootHovered = _lootWindows[i];
                return;
            }
        }
    }

    private void HandleQuickMoveFailed(Inventory target, string reason)
    {
        SectionInventoryGrid grid = null;

        SectionLootingInventory window = LootWindowOf(target);
        if (window != null)
            grid = window.Grid;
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
        // 창이 스스로 닫혔다(멀어짐·차례 거둠·적재함 사라짐) — 남은 것을 다시 늘어놓는다.
        if (_lootArea != null && OpenLootCount() != _lootLaidOut) LayoutLootWindows();
        if (IsShown && _lootArea != null) TrackLootHover();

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

        for (int i = 0; i < _lootWindows.Count; i++) _lootWindows[i].Close();
        LayoutLootWindows();
        if (_storage != null) _storage.Close();

        InventoryOwner.Inspect(null);
    }

    private void HandleDead()
    {
        if (IsShown) Hide();
    }
}
