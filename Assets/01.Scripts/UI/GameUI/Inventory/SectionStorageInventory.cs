using TMPro;
using UnityEngine;

/// <summary>
/// 인벤토리 화면 오른쪽, <b>창고</b> 구역. 주둔지에서 인벤토리를 열면 같이 열린다(<see cref="PanelInventory"/>).
/// 잔해 구역(<see cref="SectionLootingInventory"/>)과 같은 자리·같은 격자를 쓰되 탐색·거리 제한이 없다.
///
/// 창고는 둘이다(<see cref="StorageRoute"/>) — <b>기지 창고</b>(공용, 재료·탄약)와 <b>개인 창고</b>(장비). 한 번에 하나를 보여 주고
/// 제목(버튼)을 누르면 바꾼다. 둘 다 판 밖 상태라 기체가 없어도 열린다.
/// </summary>
public class SectionStorageInventory : MonoBehaviour
{
    [SerializeField] private SectionInventoryGrid _grid;
    [SerializeField] private TextMeshProUGUI _textTitle;

    [Tooltip("누르면 기지 창고 ↔ 개인 창고. 비우면 바꿀 수 없다(첫 창고만).")]
    [SerializeField] private UnityEngine.UI.Button _switchButton;

    private Inventory _shared;
    private Inventory _personal;
    private static bool s_lastShared;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_lastShared = false;

    /// <summary>지금 보여 주는 창고.</summary>
    public Inventory Inventory { get; private set; }
    public bool IsOpen => Inventory != null;
    public SectionInventoryGrid Grid => _grid;

    /// <summary>두 창고 중 하나인가 — Shift+클릭의 반대편을 정할 때.</summary>
    public bool Holds(IItemSlotContainer container)
        => container != null && (ReferenceEquals(container, _shared) || ReferenceEquals(container, _personal));

    private void Awake()
    {
        if (_switchButton != null) _switchButton.onClick.AddListener(Switch);
        Localization.OnChangedEvent += RefreshTitle;
    }

    private void OnDestroy() => Localization.OnChangedEvent -= RefreshTitle;

    public void Open(Inventory shared, Inventory personal)
    {
        _shared = shared;
        _personal = personal;

        // 처음엔 개인 창고(무기·파츠를 다는 곳 — 튜토리얼 1·7단계). 바꾼 뒤엔 이번 실행 동안 마지막에 본 쪽.
        Inventory first = Inventory != null && (Inventory == shared || Inventory == personal) ? Inventory
            : s_lastShared ? shared ?? personal : personal ?? shared;
        if (first == null) return;

        gameObject.SetActive(true);
        Show(first);
    }

    /// <summary>기지 창고 ↔ 개인 창고.</summary>
    public void Switch()
    {
        if (_shared == null || _personal == null) return;
        Show(Inventory == _shared ? _personal : _shared);
    }

    private void Show(Inventory storage)
    {
        if (_grid != null && Inventory != null) _grid.Unbind();

        Inventory = storage;
        if (_shared != null && _personal != null) s_lastShared = storage == _shared;

        RefreshTitle();

        if (_grid != null) _grid.Bind(storage);
    }

    private void RefreshTitle()
    {
        Inventory storage = Inventory;
        if (_textTitle != null && storage != null)
        {
            string name = storage == _shared
                ? Localization.Get("ui.storage.shared", "기지 창고")
                : Localization.Get("ui.storage.personal", "개인 창고");
            string other = _shared != null && _personal != null
                ? (storage == _shared ? Localization.Get("ui.storage.toPersonal", "  > 개인") : Localization.Get("ui.storage.toShared", "  > 기지"))
                : string.Empty;
            _textTitle.text = name + other;
        }
    }

    public void Close()
    {
        if (_grid != null && Inventory != null) _grid.Unbind();

        Inventory = null;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }
}
