using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 제작 창 — 제작소(<see cref="Fabricator"/>)에서 E. 세 구역(UI 임시 — 리스트형):
///
/// | 구역 | 줄 | 누르면 |
/// |---|---|---|
/// | 제작법 | 결과 · 시간 · 필요 레벨 + 재료 칸(<see cref="CostStrip"/>) | 제작을 건다. 줄의 "반복" = 끝날 때마다 다시 건다 |
/// | 대기열 | 결과 · 진행률·남은 시간 / 대기 | 취소(재료 돌려받음) |
/// | 출고함 | 다 만든 것 | 그 하나를 창고로. "모두 받기" 버튼 |
///
/// 멀어지면 닫힌다. 대기열은 시간에 따라 흐르니 떠 있는 동안 계속 다시 그린다.
/// </summary>
public class PanelFabricator : UIPanelBase
{
    [SerializeField] private TextMeshProUGUI _textTitle;
    [SerializeField] private TextMeshProUGUI _textMessage;

    [Tooltip("줄 견본. 꺼 둔다. Button + 자식 TextMeshProUGUI. 세 구역이 같이 쓴다.")]
    [SerializeField] private UnityEngine.UI.Button _rowTemplate;

    [SerializeField] private RectTransform _recipeRoot;
    [SerializeField] private RectTransform _queueRoot;
    [SerializeField] private RectTransform _outputRoot;

    [SerializeField] private UnityEngine.UI.Button _buttonCollectAll;


    [SerializeField, Min(1f)] private float _closeDistance = 5f;

    private readonly List<UnityEngine.UI.Button> _recipeRows = new();
    private readonly List<UnityEngine.UI.Button> _queueRows = new();
    private readonly List<UnityEngine.UI.Button> _outputRows = new();
    private readonly StringBuilder _sb = new();

    private Fabricator _fabricator;
    private Color _textColor = Color.white;
    private string _message;

    // 비용 = 기지 창고 + 내 개인 창고(StorageRoute.LocalWallet).
    private static CostWallet Storage => StorageRoute.LocalWallet;
    private static string FullText => Localization.Get("ui.fab.storageFull", "창고가 가득 찼습니다");

    // 줄 견본 안의 반복 버튼 이름. 대기열·출고함 줄에서는 끈다.
    private const string RepeatButtonName = "ButtonRepeat";

    protected override void Awake()
    {
        base.Awake();

        if (_rowTemplate != null)
        {
            TextMeshProUGUI text = _rowTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) _textColor = text.color;
            _rowTemplate.gameObject.SetActive(false);
        }

        if (_buttonCollectAll != null) _buttonCollectAll.onClick.AddListener(CollectAll);

        BaseState.OnFabricationChangedEvent += HandleChanged;
        BaseState.OnOutputChangedEvent += HandleChanged;
    }

    private void OnDestroy()
    {
        BaseState.OnFabricationChangedEvent -= HandleChanged;
        BaseState.OnOutputChangedEvent -= HandleChanged;
    }

    /// <summary>이 제작소로 연다. 여는 쪽은 <see cref="GarrisonUILoader"/>(제작소의 E → 처음이면 창을 만든다).</summary>
    public void Open(Fabricator fabricator)
    {
        _fabricator = fabricator;
        _message = null;

        if (IsShown) Render();
        else Show();
    }

    private void HandleChanged(int buildingId)
    {
        if (IsShown && _fabricator != null && _fabricator.Building.Record != null && _fabricator.Building.Record.id == buildingId) Render();
    }

    protected override void OnShow() => Render();

    private void Update()
    {
        if (!IsShown) return;

        // 지휘 모드(기체 없음)에서는 거리를 재지 않는다 — 건물 창에서 연다.
        Player mecha = PlayerPilot.LocalMecha;
        if (_fabricator == null || !_fabricator.Building.IsOperational
            || (mecha != null && ((Vector2)mecha.transform.position - _fabricator.InteractPosition).sqrMagnitude > _closeDistance * _closeDistance))
        {
            Hide();
            return;
        }

        RenderQueue(); // 진행률이 흐른다
    }

    private void Render()
    {
        if (_fabricator == null || _fabricator.State == null) return;

        if (_textTitle != null)
            _textTitle.text = $"{_fabricator.Building.Data.DisplayName}  Lv{_fabricator.Level}  ·  {Localization.Get("ui.fab.slots", "동시 제작")} {_fabricator.State.Slots}";

        RenderRecipes();
        RenderQueue();
        RenderOutput();

        if (_textMessage != null)
            _textMessage.text = string.IsNullOrEmpty(_message) ? "" : $"<color=#{ColorUtility.ToHtmlStringRGB(UIPaletteSO.Current.bad)}>{_message}</color>";
    }

    private void RenderRecipes()
    {
        IReadOnlyList<RecipeSO> recipes = _fabricator.Recipes;
        EnsureRows(_recipeRows, _recipeRoot, recipes.Count);
        CostWallet storage = Storage;

        for (int i = 0; i < _recipeRows.Count; i++)
        {
            RecipeSO recipe = i < recipes.Count ? recipes[i] : null;
            UnityEngine.UI.Button row = _recipeRows[i];
            row.gameObject.SetActive(recipe != null && recipe.Output != null);
            if (!row.gameObject.activeSelf) continue;

            bool can = _fabricator.CanEnqueue(recipe, storage, out _);
            bool researchLocked = TechEffects.IsLocked(recipe, out TechNodeSO tech);
            bool locked = researchLocked || _fabricator.Level < recipe.RequiredLevel;

            _sb.Clear();
            _sb.Append(recipe.Output.DisplayName);
            if (recipe.OutputCount > 1) _sb.Append(" ×").Append(recipe.OutputCount);
            _sb.Append("  ").Append(PanelBuild.FormatSeconds(TechEffects.ApplyCraftTime(WorldClock.SecondsToMs(recipe.Seconds)) * 0.001));
            if (researchLocked) _sb.Append("  ").Append(TechEffects.NeedText(tech));
            else if (locked) _sb.Append("  ").Append(string.Format(Localization.Get("ui.fab.needLevel", "{0} 레벨 {1} 필요"), _fabricator.Building.Data.DisplayName, recipe.RequiredLevel));

            FabricatorState state = _fabricator.State;
            bool repeating = state.RepeatRecipeId == recipe.Id;
            if (repeating)
                _sb.Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(state.RepeatStalled ? UIPaletteSO.Current.bad : UIPaletteSO.Current.info)).Append('>')
                   .Append(state.RepeatStalled ? Localization.Get("ui.fab.repeatStalled", "반복 · 재료 대기") : Localization.Get("ui.fab.repeating", "반복 중"))
                   .Append("</color>");

            SetRow(row, _sb.ToString(), can);
            SetCost(row, recipe.Inputs, storage);
            row.onClick.RemoveAllListeners();
            row.onClick.AddListener(() => Enqueue(recipe));

            // 줄 견본의 반복 버튼(있으면). 잠긴 제작법에는 보이지 않는다.
            UnityEngine.UI.Button repeat = FindRepeatButton(row);
            if (repeat != null)
            {
                repeat.gameObject.SetActive(!locked);
                TextMeshProUGUI label = repeat.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) label.text = repeating ? Localization.Get("ui.fab.repeatOff", "반복 끄기") : Localization.Get("ui.fab.repeatOn", "반복");
                repeat.onClick.RemoveAllListeners();
                repeat.onClick.AddListener(() => ToggleRepeat(recipe));
            }
        }
    }

    private static UnityEngine.UI.Button FindRepeatButton(UnityEngine.UI.Button row)
    {
        Transform child = row.transform.Find(RepeatButtonName);
        return child != null ? child.GetComponent<UnityEngine.UI.Button>() : null;
    }

    private void ToggleRepeat(RecipeSO recipe)
    {
        _message = BaseCommands.Run(BaseCommands.At(BaseCommandType.FabRepeat, _fabricator, recipe.Id), out string reason) ? null : reason;
        Render();
    }

    private void RenderQueue()
    {
        if (_fabricator == null || _fabricator.State == null) return;

        List<FabricationJob> queue = _fabricator.State.Queue;
        EnsureRows(_queueRows, _queueRoot, queue.Count);

        for (int i = 0; i < _queueRows.Count; i++)
        {
            FabricationJob job = i < queue.Count ? queue[i] : null;
            UnityEngine.UI.Button row = _queueRows[i];
            row.gameObject.SetActive(job != null);
            if (job == null) continue;

            RecipeSO recipe = _fabricator.FindRecipe(job.recipeId);
            string name = recipe != null && recipe.Output != null ? recipe.Output.DisplayName : $"#{job.outputItemId}";

            _sb.Clear();
            _sb.Append(name);
            if (job.IsWorking)
                _sb.Append("  ").Append((job.Progress * 100f).ToString("0")).Append("%  ")
                   .Append(PanelBuild.FormatSeconds(WorldClock.RemainingSeconds(job.endMs)));
            else
                _sb.Append("  ").Append(Localization.Get("ui.fab.waiting", "대기"));
            _sb.Append("   <size=80%>").Append(Localization.Get("ui.fab.clickCancel", "눌러서 취소")).Append("</size>");

            SetRow(row, _sb.ToString(), true);
            SetCost(row, null, null);
            row.onClick.RemoveAllListeners();
            row.onClick.AddListener(() => CancelJob(job));
        }
    }

    private void RenderOutput()
    {
        List<ItemStack> output = _fabricator.State.Output.Items;
        EnsureRows(_outputRows, _outputRoot, output.Count);

        for (int i = 0; i < _outputRows.Count; i++)
        {
            bool used = i < output.Count;
            UnityEngine.UI.Button row = _outputRows[i];
            row.gameObject.SetActive(used);
            if (!used) continue;

            ItemStack stack = output[i];
            ItemDataSO data = stack.Resolve();

            _sb.Clear();
            _sb.Append(data != null ? data.DisplayName : $"#{stack.itemId}");
            if (stack.count > 1) _sb.Append(" ×").Append(stack.count);

            SetRow(row, _sb.ToString(), true);
            SetCost(row, null, null);

            int index = i;
            row.onClick.RemoveAllListeners();
            row.onClick.AddListener(() => Collect(index));
        }

        if (_buttonCollectAll != null) _buttonCollectAll.interactable = output.Count > 0;
    }

    private void Enqueue(RecipeSO recipe)
    {
        _message = BaseCommands.Run(BaseCommands.At(BaseCommandType.FabEnqueue, _fabricator, recipe.Id), out string reason) ? null : reason;
        Render();
    }

    private void CancelJob(FabricationJob job)
    {
        _message = BaseCommands.Run(BaseCommands.At(BaseCommandType.FabCancel, _fabricator, job: job.order), out string reason) || !BaseCommands.IsRemote ? null : reason;
        Render();
    }

    private void Collect(int index)
    {
        _message = BaseCommands.Run(BaseCommands.Take(_fabricator, index), out string reason) ? null : BaseCommands.IsRemote ? reason : FullText;
        Render();
    }

    private void CollectAll()
    {
        _message = BaseCommands.Run(BaseCommands.Take(_fabricator), out string reason) ? null : BaseCommands.IsRemote ? reason : FullText;
        Render();
    }

    private void SetRow(UnityEngine.UI.Button row, string label, bool interactable)
    {
        row.interactable = interactable;

        TextMeshProUGUI text = row.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text == null) return;

        text.text = label;
        text.color = interactable ? _textColor : UIPaletteSO.Current.textDim;
    }

    // 줄 견본에 비용 칸이 있다 — 제작법 줄만 채우고 대기열·출고함 줄은 비운다.
    private static void SetCost(UnityEngine.UI.Button row, IReadOnlyList<ItemAmount> cost, CostWallet storage)
    {
        CostStrip strip = row.GetComponentInChildren<CostStrip>(true);
        if (strip == null) return;

        if (cost != null) strip.Set(cost, storage);
        else strip.Clear();
    }

    private void EnsureRows(List<UnityEngine.UI.Button> rows, RectTransform root, int count)
    {
        if (_rowTemplate == null || root == null) return;

        while (rows.Count < count)
        {
            UnityEngine.UI.Button row = Instantiate(_rowTemplate, root);
            row.gameObject.SetActive(true);

            UnityEngine.UI.Button repeat = FindRepeatButton(row);
            if (repeat != null) repeat.gameObject.SetActive(root == _recipeRoot);
            rows.Add(row);
        }
    }
}
