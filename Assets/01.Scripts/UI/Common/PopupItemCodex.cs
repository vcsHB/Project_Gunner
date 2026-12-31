using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <b>아이템 코덱스</b> — 아이템 하나의 정보 창. 자원 아이콘(<see cref="ItemIconLink"/>)을 누르면 뜬다.
///
/// | 칸 | |
/// |---|---|
/// | 머리 | 아이콘 · 이름 · 분류 · 창고에 가진 수 |
/// | 설명 | 아이템 설명 |
/// | 수치 | 장비면 수치 표(<see cref="ItemStatSheet"/>) |
/// | 쓰이는 곳 | 이 기지에서 짓는 건물·제작법 중 이 아이템이 드는 것 |
///
/// 처음 열 때 <c>Resources/UI/Common/PopupItemCodex</c>에서 만들어 게임 캔버스에 둔다(씬 동안 하나). ESC·닫기 버튼으로 닫힌다.
/// 나중에 도감(발견한 것 목록)이 생기면 그 창의 상세 칸이 된다.
/// </summary>
public class PopupItemCodex : UIPanelBase
{
    public const string ResourcePath = "UI/Common/PopupItemCodex";

    [SerializeField] private Image _icon;
    [SerializeField] private TextMeshProUGUI _textName;
    [SerializeField] private TextMeshProUGUI _textCategory;
    [SerializeField] private TextMeshProUGUI _textBody;
    [SerializeField] private UnityEngine.UI.Button _buttonClose;

    [SerializeField] private Color _headerColor = new(1f, 0.85f, 0.4f, 1f);

    private static PopupItemCodex s_instance;

    private readonly StringBuilder _sb = new();
    private readonly List<ItemStatLine> _lines = new();
    private ItemDataSO _item;

    /// <summary>그 아이템으로 연다. 창이 없으면 만든다.</summary>
    public static void Open(ItemDataSO item)
    {
        if (item == null) return;

        if (s_instance == null)
        {
            PopupItemCodex prefab = Resources.Load<PopupItemCodex>(ResourcePath);
            GameCanvas canvas = FindAnyObjectByType<GameCanvas>();
            if (prefab == null || canvas == null)
            {
                Debug.LogWarning($"[PopupItemCodex] Resources/{ResourcePath} 또는 GameCanvas가 없습니다.");
                return;
            }

            s_instance = Instantiate(prefab, canvas.transform, false);
            s_instance.name = prefab.name;
        }

        s_instance.transform.SetAsLastSibling();
        s_instance.Show(item);
    }

    protected override void Awake()
    {
        // 인벤토리·제작 창(모달) 위에서 연다 — 그 창을 닫지 않고 겹친다. 프리팹 대신 코드에서 정한다(창 하나뿐, 어디서 열든 같다).
        SetKind(UIWindowKind.Modal, overModal: true);
        base.Awake();
        if (_buttonClose != null) _buttonClose.onClick.AddListener(Hide);
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
    }

    public void Show(ItemDataSO item)
    {
        _item = item;
        Render();
        if (!IsShown) Show();
    }

    private void Render()
    {
        if (_item == null) return;

        if (_icon != null)
        {
            _icon.sprite = _item.IconSprite;
            _icon.enabled = _icon.sprite != null;
        }

        if (_textName != null) _textName.text = _item.DisplayName;

        Inventory storage = StorageRoute.For(_item.Id, PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null); // 그 아이템이 사는 창고
        if (_textCategory != null)
        {
            _textCategory.text = CategoryName(_item.ItemCategory)
                + (storage != null ? $"   ·   {Localization.Get("ui.codex.owned", "창고")} {storage.CountOf(_item.Id)}" : "");
        }

        if (_textBody == null) return;

        _sb.Clear();
        if (!string.IsNullOrEmpty(_item.Description)) _sb.Append(_item.Description).Append("\n\n");

        AppendStats();
        AppendUsage();

        _textBody.text = _sb.ToString().TrimEnd('\n');
    }

    private void AppendStats()
    {
        ItemStatSheet.Collect(new ItemStack(_item.Id, 1), _lines);
        if (_lines.Count == 0) return;

        Header(Localization.Get("ui.codex.stats", "수치"));
        for (int i = 0; i < _lines.Count; i++)
        {
            ItemStatLine line = _lines[i];
            _sb.Append(line.label).Append("<pos=55%>")
               .Append(line.IsText ? line.text : ItemStatSheet.Format(line.value, line.format)).Append('\n');
        }

        _sb.Append('\n');
    }

    // 이 기지에서 — 건물의 레벨별 비용, 제작소의 제작법 재료.
    private void AppendUsage()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        int start = _sb.Length;
        Header(Localization.Get("ui.codex.usedIn", "쓰이는 곳"));
        int headerEnd = _sb.Length;

        IReadOnlyList<BuildingDataSO> catalog = builder.Catalog;
        for (int i = 0; i < catalog.Count; i++)
        {
            BuildingDataSO data = catalog[i];
            if (data == null) continue;

            for (int lv = 1; lv <= data.MaxLevel; lv++)
            {
                int count = CountIn(data.GetLevel(lv).cost);
                if (count > 0) _sb.Append("· ").Append(data.DisplayName).Append(" Lv").Append(lv).Append("  ×").Append(count).Append('\n');
            }

            Fabricator fab = data.Prefab != null ? data.Prefab.GetComponent<Fabricator>() : null;
            if (fab == null) continue;

            for (int r = 0; r < fab.Recipes.Count; r++)
            {
                RecipeSO recipe = fab.Recipes[r];
                int count = recipe != null ? CountIn(recipe.Inputs) : 0;
                if (count > 0 && recipe.Output != null)
                    _sb.Append("· ").Append(Localization.Get("ui.codex.recipe", "제작")).Append(": ").Append(recipe.Output.DisplayName).Append("  ×").Append(count).Append('\n');
            }
        }

        // 아무 데도 안 쓰이면 머리까지 지운다.
        if (_sb.Length == headerEnd) _sb.Length = start;
    }

    private int CountIn(IReadOnlyList<ItemAmount> list)
    {
        int n = 0;
        for (int i = 0; i < list.Count; i++)
            if (list[i].IsValid && list[i].item.Id == _item.Id) n += list[i].count;
        return n;
    }

    private void Header(string title) =>
        _sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(_headerColor)).Append('>').Append(title).Append("</color>\n");

    private static string CategoryName(ItemCategoryType type) => type switch
    {
        ItemCategoryType.Resources => Localization.Get("ui.codex.cat.resources", "자원"),
        ItemCategoryType.UseableItem => Localization.Get("ui.codex.cat.useable", "소모품"),
        ItemCategoryType.PlayerWeapon => Localization.Get("ui.codex.cat.weapon", "무기"),
        ItemCategoryType.WeaponModule => Localization.Get("ui.codex.cat.module", "모듈"),
        ItemCategoryType.MechaPart => Localization.Get("ui.codex.cat.part", "기체 파츠"),
        _ => Localization.Get("ui.codex.cat.etc", "기타"),
    };
}
