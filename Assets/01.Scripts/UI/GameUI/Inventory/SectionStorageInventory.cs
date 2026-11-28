using TMPro;
using UnityEngine;

/// <summary>
/// 인벤토리 화면 오른쪽, <b>창고</b> 구역. 주둔지에서 인벤토리를 열면 같이 열린다(<see cref="PanelInventory"/>).
/// 잔해 구역(<see cref="SectionLootingInventory"/>)과 같은 자리·같은 격자를 쓰되 탐색·거리 제한이 없다.
/// 창고는 판 밖 상태(<see cref="PlayerProfile.Storage"/>)라 기체가 없어도 열린다.
/// </summary>
public class SectionStorageInventory : MonoBehaviour
{
    [SerializeField] private SectionInventoryGrid _grid;
    [SerializeField] private TextMeshProUGUI _textTitle;

    public Inventory Inventory { get; private set; }
    public bool IsOpen => Inventory != null;
    public SectionInventoryGrid Grid => _grid;

    public void Open(Inventory storage)
    {
        if (storage == null) return;

        Inventory = storage;
        gameObject.SetActive(true);

        if (_textTitle != null)
            _textTitle.text = Localization.Get("ui.storage.title", "창고");

        if (_grid != null) _grid.Bind(storage);
    }

    public void Close()
    {
        if (_grid != null && Inventory != null) _grid.Unbind();

        Inventory = null;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }
}
