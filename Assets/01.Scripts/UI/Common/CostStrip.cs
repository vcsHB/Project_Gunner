using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <b>자원 표기 — 가로 칸</b>(2026-12-06 규칙, 2026-12-08 고침). 칸마다 아이콘 + 개수.
/// 요구량(가진 쪽 <c>have</c>을 넘김)은 늘 "가진/필요", 모자라면 붉게. 단순 표시(<c>have</c> = null)는 "×개수".
/// 건설 창·건물 창·제작 창·상호작용 안내(수리 시설)가 모두 이걸 쓴다 — <b>요구 자원을 글로 늘어놓지 않는다.</b>
///
/// 칸 견본(<see cref="_cellTemplate"/>)은 자식으로 두고 꺼 둔다. 견본 아래에 Image(아이콘)와 TextMeshProUGUI(개수).
/// 프리팹: <c>03.Prefabs/UI/Common/CostStrip</c> — 쓰는 곳에 중첩 프리팹으로 넣는다.
/// 칸은 필요한 만큼 늘리고 남는 것은 끈다(다시 만들지 않는다). 레이아웃은 이 오브젝트의 HorizontalLayoutGroup.
/// 아이콘을 누르면 그 아이템의 코덱스가 뜬다(<see cref="ItemIconLink"/>, 2026-12-08).
/// </summary>
public class CostStrip : MonoBehaviour
{
    [Tooltip("칸 견본. 꺼 둔다. 아래에 Image(아이콘) + TextMeshProUGUI(개수).")]
    [SerializeField] private RectTransform _cellTemplate;

    [Tooltip("모자란 재료의 개수 색.")]
    [SerializeField] private Color _lackColor = new(1f, 0.45f, 0.4f, 1f);

    [Tooltip("비용이 없을 때 보일 글(비우면 칸을 다 숨긴다).")]
    [SerializeField] private TextMeshProUGUI _emptyText;

    private struct Cell
    {
        public GameObject root;
        public Image icon;
        public ItemIconLink link;
        public TextMeshProUGUI count;
        public LayoutElement layout;
    }

    private const float IconGap = 4f;

    private readonly List<Cell> _cells = new();
    private Color _countColor = Color.white;
    private bool _ready;

    /// <summary>모자란 것이 하나라도 있었나(마지막 <c>Set</c>).</summary>
    public bool Lacking { get; private set; }

    private void Awake() => Prepare();

    private void Prepare()
    {
        if (_ready) return;
        _ready = true;

        if (_cellTemplate == null) return;

        TextMeshProUGUI text = _cellTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text != null) _countColor = text.color;
        _cellTemplate.gameObject.SetActive(false);
    }

    public void Set(IReadOnlyList<ItemAmount> cost, Inventory have)
    {
        Prepare();
        Lacking = false;

        int used = 0;
        if (cost != null)
        {
            for (int i = 0; i < cost.Count; i++)
            {
                if (!cost[i].IsValid) continue;
                Fill(used++, cost[i].item, cost[i].count, have);
            }
        }

        Finish(used);
    }

    public void Set(IReadOnlyList<ItemStack> cost, Inventory have)
    {
        Prepare();
        Lacking = false;

        int used = 0;
        if (cost != null)
        {
            for (int i = 0; i < cost.Count; i++)
            {
                if (cost[i].IsEmpty) continue;

                ItemDataSO data = ItemDatabaseSO.Instance != null ? ItemDatabaseSO.Instance.Get(cost[i].itemId) : null;
                Fill(used++, data, cost[i].count, have);
            }
        }

        Finish(used);
    }

    public void Clear()
    {
        Prepare();
        Lacking = false;
        Finish(0);
    }

    private void Fill(int index, ItemDataSO data, int need, Inventory have)
    {
        Cell cell = GetCell(index);
        if (cell.root == null) return;

        cell.root.SetActive(true);

        if (cell.icon != null)
        {
            cell.icon.sprite = data != null ? data.IconSprite : null;
            cell.icon.enabled = cell.icon.sprite != null;
            cell.icon.raycastTarget = true;
        }

        if (cell.link != null) cell.link.Item = data;

        if (cell.count == null) return;

        bool requirement = have != null;
        int owned = requirement && data != null ? have.CountOf(data.Id) : 0;
        bool lack = requirement && owned < need;
        Lacking |= lack;

        // 아이콘이 없으면 이름으로 대신한다(아이콘 없는 임시 아이템).
        string prefix = cell.icon != null && cell.icon.enabled ? "" : (data != null ? data.DisplayName + " " : "? ");
        cell.count.text = requirement ? $"{prefix}{owned}/{need}" : $"{prefix}×{need}";
        cell.count.color = lack ? _lackColor : _countColor;

        // 칸 너비 = 아이콘 + 글. 글 길이가 칸마다 달라 고정 폭이면 겹친다.
        float iconWidth = cell.icon != null && cell.icon.enabled ? cell.icon.rectTransform.rect.width + IconGap : 0f;
        cell.count.rectTransform.offsetMin = new Vector2(iconWidth, cell.count.rectTransform.offsetMin.y);
        if (cell.layout != null) cell.layout.preferredWidth = iconWidth + cell.count.GetPreferredValues(cell.count.text).x + 2f;
    }

    private void Finish(int used)
    {
        for (int i = used; i < _cells.Count; i++)
            if (_cells[i].root != null) _cells[i].root.SetActive(false);

        if (_emptyText != null) _emptyText.gameObject.SetActive(used == 0);
    }

    private Cell GetCell(int index)
    {
        while (_cells.Count <= index && _cellTemplate != null)
        {
            RectTransform rt = Instantiate(_cellTemplate, _cellTemplate.parent);
            Image icon = rt.GetComponentInChildren<Image>(true);
            ItemIconLink link = null;
            if (icon != null && !icon.TryGetComponent(out link)) link = icon.gameObject.AddComponent<ItemIconLink>();

            _cells.Add(new Cell
            {
                root = rt.gameObject,
                icon = icon,
                link = link,
                count = rt.GetComponentInChildren<TextMeshProUGUI>(true),
                layout = rt.GetComponent<LayoutElement>(),
            });
        }

        return index < _cells.Count ? _cells[index] : default;
    }
}
