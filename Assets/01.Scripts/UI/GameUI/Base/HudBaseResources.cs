using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 주둔지 위쪽 자원 막대(2026-12-16) — 광석 6 + 가공재 4, 고정 순서, 기지 창고 수량. 0은 흐리게, 바뀌면 잠깐 강조, 1000 이상은 "1.2k".
/// 칸에 마우스를 올리면 이름(<see cref="_tooltip"/>). 칸은 견본(<see cref="_cellTemplate"/>: 자식 Icon(Image)·Count(TMP))을 복제.
/// <see cref="GarrisonUILoader"/>가 주둔지에 들어올 때 만든다.
/// </summary>
public class HudBaseResources : MonoBehaviour
{
    [SerializeField] private List<ItemDataSO> _items = new();
    [SerializeField] private RectTransform _cellTemplate;
    [SerializeField] private RectTransform _cellRoot;
    [SerializeField] private TextMeshProUGUI _tooltip;

    [Tooltip("가공재 앞에 둘 칸 간격(광석과 가공재 사이). 0이면 없음.")]
    [SerializeField, Min(0)] private int _groupBreakAfter = 6;

    [SerializeField, Min(0.05f)] private float _interval = 0.25f;
    [SerializeField, Min(0f)] private float _flashSeconds = 0.6f;

    private sealed class Cell
    {
        public RectTransform root;
        public Image icon;
        public TextMeshProUGUI count;
        public int last = -1;
        public float flashUntil;
    }

    private readonly List<Cell> _cells = new();
    private float _next;

    private void Start()
    {
        if (_cellTemplate == null || _cellRoot == null) return;
        _cellTemplate.gameObject.SetActive(false);
        if (_tooltip != null) _tooltip.gameObject.SetActive(false);

        for (int i = 0; i < _items.Count; i++)
        {
            ItemDataSO data = _items[i];
            if (data == null) continue;

            if (_groupBreakAfter > 0 && i == _groupBreakAfter)
            {
                GameObject gap = new("Gap", typeof(RectTransform), typeof(LayoutElement));
                gap.transform.SetParent(_cellRoot, false);
                gap.GetComponent<LayoutElement>().preferredWidth = 16f;
                ((RectTransform)gap.transform).sizeDelta = new Vector2(16f, 8f);
            }

            RectTransform root = Instantiate(_cellTemplate, _cellRoot);
            root.gameObject.SetActive(true);
            root.name = "Cell_" + data.name;

            Cell cell = new()
            {
                root = root,
                icon = root.Find("Icon") != null ? root.Find("Icon").GetComponent<Image>() : null,
                count = root.GetComponentInChildren<TextMeshProUGUI>(true),
            };
            if (cell.icon != null) cell.icon.sprite = data.IconSprite;

            AddHover(root.gameObject, data);
            _cells.Add(cell);
        }
    }

    private void AddHover(GameObject go, ItemDataSO data)
    {
        Graphic g = go.GetComponent<Graphic>();
        if (g == null) { g = go.AddComponent<Image>(); g.color = new Color(0f, 0f, 0f, 0f); }
        g.raycastTarget = true;

        EventTrigger trigger = go.AddComponent<EventTrigger>();
        EventTrigger.Entry enter = new() { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => ShowTooltip(data, (RectTransform)go.transform));
        EventTrigger.Entry exit = new() { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => { if (_tooltip != null) _tooltip.gameObject.SetActive(false); });
        trigger.triggers.Add(enter);
        trigger.triggers.Add(exit);
    }

    private void ShowTooltip(ItemDataSO data, RectTransform over)
    {
        if (_tooltip == null) return;
        _tooltip.text = data.DisplayName;
        _tooltip.gameObject.SetActive(true);
        _tooltip.transform.position = over.position + new Vector3(0f, -over.rect.height * over.lossyScale.y, 0f);
    }

    private void Update()
    {
        if (Time.unscaledTime < _next) { Flash(); return; }
        _next = Time.unscaledTime + _interval;

        Inventory storage = BaseState.Current.Storage;
        int c = 0;

        for (int i = 0; i < _items.Count; i++)
        {
            ItemDataSO data = _items[i];
            if (data == null || c >= _cells.Count) continue;

            Cell cell = _cells[c++];
            int n = storage.CountOf(data.Id);
            if (cell.last >= 0 && n != cell.last) cell.flashUntil = Time.unscaledTime + _flashSeconds;
            cell.last = n;

            if (cell.count != null) cell.count.text = Short(n);
            if (cell.icon != null) cell.icon.color = n > 0 ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        Flash();
    }

    private void Flash()
    {
        UIPaletteSO palette = UIPaletteSO.Current;
        for (int i = 0; i < _cells.Count; i++)
        {
            Cell cell = _cells[i];
            if (cell.count == null) continue;
            bool flash = Time.unscaledTime < cell.flashUntil;
            cell.count.color = flash ? palette.accent : cell.last > 0 ? palette.text : palette.textDim;
        }
    }

    public static string Short(int n)
    {
        if (n < 1000) return n.ToString();
        if (n < 10000) return (n / 1000f).ToString("0.0") + "k";
        if (n < 1000000) return (n / 1000) + "k";
        return (n / 1000000f).ToString("0.0") + "M";
    }
}
