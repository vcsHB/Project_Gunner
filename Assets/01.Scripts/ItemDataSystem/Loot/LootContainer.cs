using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 월드에 놓인 적재함. <b>부서진 적의 잔해</b>(<see cref="WreckLoot"/>)와 <b>필드 상자</b>(<see cref="FieldCrate"/>)가 이걸 들고 있다.
///
/// <b>비지 않은 동안은 남는다.</b> 다 비면 더는 열 수 없고(<see cref="CanInteract"/>), <b>보던 사람이 창을 닫은 뒤</b>
/// 잠깐(<see cref="_emptyLinger"/>) 있다가 잔해째 흐려져 사라진다. 마지막 것을 꺼내는 순간 창이 닫히면 무슨 일이 났는지 헷갈린다.
/// 새 판이 오면 전부 사라진다(<see cref="ClearAll"/>).
///
/// <b>탐색</b> — 처음 연 사람에게는 안의 아이템이 가려져 있다가 하나씩 드러난다(등급이 높을수록 오래).
/// 진행은 <b>보는 사람마다</b> 따로다(멀티에서 남이 뒤진 걸 내가 공짜로 보지 않는다). 상태는 여기(월드 오브젝트)에 둔다 — 싱글턴에 두지 않는다(RULES).
/// 창을 닫았다 다시 열면 이어서 뒤진다. 사람이 칸에 넣은 아이템은 가려지지 않는다.
///
/// 여는 일은 직접 UI를 부르지 않고 <see cref="OnOpenRequestedEvent"/>로 알린다 — 인벤토리 패널이 듣는다.
/// </summary>
public class LootContainer : MonoBehaviour, IInteractable
{
    /// <summary>누가 이 적재함을 열려고 한다. 그 사람의 화면이 듣고 연다.</summary>
    public static event Action<LootContainer, Agent> OnOpenRequestedEvent;

    /// <summary>누가 이 적재함의 가려진 칸을 다 드러냈다(그 사람에게 한 번). 의뢰 "뒤지기"가 센다.</summary>
    public static event Action<LootContainer, Agent> OnAnySearchedEvent;

    /// <summary>비었다(true) / 다시 뭔가 들어갔다(false).</summary>
    public event Action<bool> OnEmptyChangedEvent;

    /// <summary>비어서 사라지기 시작한다(흐려지는 초). 붙은 그림(<see cref="PartDebris"/>)이 듣고 흐려진다 — 게임 쪽은 그림을 모른다.</summary>
    public event Action<float> OnVanishingEvent;

    private static readonly List<LootContainer> s_all = new();

    [SerializeField, Min(1)] private int _capacity = 12;

    [Header("탐색")]
    [Tooltip("한 칸이 드러나는 데 걸리는 기본 시간(초).")]
    [SerializeField, Min(0f)] private float _searchBase = 0.5f;

    [Tooltip("등급 하나마다 더 걸리는 시간(초).")]
    [SerializeField, Min(0f)] private float _searchPerGrade = 0.35f;

    [Header("비었을 때")]
    [Tooltip("비고 나서 아무도 보고 있지 않으면 이만큼 뒤에 사라지기 시작한다(초).")]
    [SerializeField, Min(0f)] private float _emptyLinger = 2f;

    [Tooltip("사라질 때 흐려지는 시간(초).")]
    [SerializeField, Min(0f)] private float _fadeDuration = 0.8f;

    [Tooltip("끄면 비어도 남는다(상자 — 맵에 놓인 것). 더는 열리지 않을 뿐.")]
    [SerializeField] private bool _vanishWhenEmpty = true;

    [SerializeField] private string _labelKey = "ui.interact.search";
    [SerializeField] private string _labelFallback = "탐색";

    [Tooltip("열었을 때 창 제목.")]
    [SerializeField] private string _titleKey = "ui.loot.wreck";
    [SerializeField] private string _titleFallback = "잔해";

    private readonly Dictionary<Agent, SearchState> _search = new();
    private readonly HashSet<Agent> _viewers = new();
    private bool _empty;
    private bool _vanishing;
    private float _emptyTimer;
    private long _lockedUntilMs; // 이 시각(WorldClock) 전엔 열지 않는다 — 잔해 그림이 아직 날아오는 중

    private class SearchState
    {
        public readonly List<int> hidden = new();
        public float progress;
    }

    public Inventory Inventory { get; private set; }

    public bool IsEmpty => _empty;

    /// <summary>사라지는 중(흐려짐) — 협동 호스트는 이때부터 게스트에게 없다고 알린다.</summary>
    public bool IsVanishing => _vanishing;

    /// <summary>이 컴퓨터에서 누가 창을 열고 있다.</summary>
    public bool IsViewed
    {
        get
        {
            _viewers.RemoveWhere(v => v == null);
            return _viewers.Count > 0;
        }
    }

    /// <summary>다른 컴퓨터의 사람이 보고 있다(협동) — 그동안 여기선 열지 않고, 비어도 사라지지 않는다. 한 번에 한 사람만 뒤진다.</summary>
    public bool RemoteBusy { get; set; }

    /// <summary>협동 게스트의 거울 — 내용은 호스트가 정하고, 스스로 사라지지 않는다(<see cref="NetWorldTransport"/>).</summary>
    public bool IsMirror { get; private set; }

    public long LockedUntilMs => _lockedUntilMs;

    public static IReadOnlyList<LootContainer> All => s_all;

    public Vector2 InteractPosition => transform.position;
    public string InteractLabel => Localization.Get(_labelKey, _labelFallback);

    /// <summary>창 제목(잔해 / 상자).</summary>
    public string Title => Localization.Get(_titleKey, _titleFallback);

    private void Awake()
    {
        Inventory = new Inventory(_capacity) { IsLootBox = true };
        Inventory.OnSlotChangedEvent += HandleSlotChanged;
    }

    private void OnEnable()
    {
        s_all.Add(this);
        InteractableRegistry.Register(this);
    }

    private void OnDisable()
    {
        s_all.Remove(this);
        InteractableRegistry.Unregister(this);
    }

    /// <summary>내용을 채운다. 다 못 넣은 건 버린다(로그). 비어 있으면 바로 사라진다.</summary>
    public void Fill(IReadOnlyList<ItemStack> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].IsEmpty) continue;

            bool added = items[i].HasInstance
                ? Inventory.AddStack(items[i])
                : Inventory.Add(items[i].itemId, items[i].count) == 0;

            if (!added)
                Debug.LogWarning($"[Loot] {name}에 자리가 없어 {items[i].itemId}를 넣지 못했습니다. 칸 수({_capacity})를 늘릴 것.", this);
        }

        RefreshEmpty();
    }

    #region 상호작용

    /// <summary>빈 적재함은 열지 않는다 — 열어 봐야 아무것도 없다.</summary>
    public bool CanInteract(Agent who) => who != null && !_empty && !_vanishing && !RemoteBusy && WorldClock.NowMs >= _lockedUntilMs;

    /// <summary>이 시각(<see cref="WorldClock"/> ms)까지 열지 않는다. 잔해 적재함이 그림이 닿기 전에 열리지 않게(<see cref="LootWreckSpawner"/>).</summary>
    public void LockUntil(long ms) => _lockedUntilMs = ms;

    /// <summary>협동 게스트의 거울로 바꾼다 — 칸 수를 호스트 것에 맞추고, 비어도 스스로 사라지지 않는다.</summary>
    public void BecomeMirror(int capacity)
    {
        IsMirror = true;
        _vanishWhenEmpty = false;
        if (capacity > 0 && capacity != Inventory.Capacity) Inventory.Resize(capacity);
    }

    /// <summary>협동 게스트의 거울 열기 — 호스트가 허락해야 연다(<see cref="NetWorldTransport"/>가 단다).</summary>
    public interface INetCrates
    {
        void RequestOpen(LootContainer container, Agent who);
    }

    public static INetCrates Net { get; set; }

    /// <summary>거울: 호스트가 이 컴퓨터에 뒤질 차례를 줬다. 풀리면 창이 닫힌다(<see cref="SectionLootingInventory"/>).</summary>
    public bool ViewGranted { get; set; }

    public void Interact(Agent who)
    {
        if (IsMirror && Net != null)
        {
            Net.RequestOpen(this, who);
            return;
        }
        OnOpenRequestedEvent?.Invoke(this, who);
    }

    #region 주변 스캔 (R-2b)

    /// <summary>상호작용 한 번에 같이 여는 반경(월드). 창은 이 반경 + 여유 밖으로 멀어지면 닫힌다.</summary>
    public const float ScanRadius = 4f;

    /// <summary>한 번에 띄우는 창 수(가까운 것부터).</summary>
    public const int ScanMax = 4;

    private static readonly List<LootContainer> s_scan = new();

    /// <summary>
    /// <paramref name="first"/>(고른 것)를 먼저, 그 둘레 <see cref="ScanRadius"/> 안 열 수 있는 적재함을 가까운 순으로 <see cref="ScanMax"/>개까지 연다.
    /// 거울은 하나씩 호스트 허락을 받는다(각자 <see cref="Interact"/>) — 창은 허락이 오는 대로 붙는다.
    /// </summary>
    public static void InteractAround(LootContainer first, Agent who)
    {
        if (first == null || who == null) return;

        Collect(first, who, s_scan, false);
        // Interact가 이벤트로 다시 Collect(안내 글 ×N)를 부를 수 있다 — 지역 버퍼에 옮겨 돈다.
        int count = s_scan.Count;
        LootContainer[] open = new LootContainer[count];
        s_scan.CopyTo(open);
        s_scan.Clear();
        for (int i = 0; i < count; i++) open[i].Interact(who);
    }

    /// <summary>한 번에 새로 열릴 수(<paramref name="first"/> 포함, 이미 창이 열린 것 빼고). 안내 글 "×N".</summary>
    public static int CountAround(LootContainer first, Agent who)
    {
        if (first == null || who == null) return 0;

        Collect(first, who, s_scan, true);
        int count = s_scan.Count;
        s_scan.Clear();
        return count;
    }

    private static void Collect(LootContainer first, Agent who, List<LootContainer> into, bool skipViewed)
    {
        into.Clear();
        if (first.CanInteract(who) && !(skipViewed && first.IsViewed)) into.Add(first);

        Vector2 center = who.transform.position;
        float r2 = ScanRadius * ScanRadius;
        int start = into.Count;
        for (int i = 0; i < s_all.Count; i++)
        {
            LootContainer c = s_all[i];
            if (c == null || c == first || !c.CanInteract(who)) continue;
            if (skipViewed && c.IsViewed) continue;
            if ((c.InteractPosition - center).sqrMagnitude > r2) continue;
            into.Add(c);
        }

        if (into.Count - start > 1)
        {
            s_distanceOrder.Center = center;
            into.Sort(start, into.Count - start, s_distanceOrder);
        }

        if (into.Count > ScanMax) into.RemoveRange(ScanMax, into.Count - ScanMax);
    }

    // 하나를 돌려 쓴다(구조체를 IComparer로 넘기면 박싱).
    private static readonly DistanceOrder s_distanceOrder = new();

    private sealed class DistanceOrder : IComparer<LootContainer>
    {
        public Vector2 Center;
        public int Compare(LootContainer a, LootContainer b)
            => (a.InteractPosition - Center).sqrMagnitude.CompareTo((b.InteractPosition - Center).sqrMagnitude);
    }

    #endregion

    /// <summary>거울: 허락이 왔다 — 창을 연다.</summary>
    public void OpenGranted(Agent who) => OnOpenRequestedEvent?.Invoke(this, who);

    /// <summary>창이 열렸다/닫혔다. 보는 사람이 있는 동안은 비어도 사라지지 않는다.</summary>
    public void SetViewing(Agent viewer, bool viewing)
    {
        if (viewer == null) return;

        if (viewing) _viewers.Add(viewer);
        else _viewers.Remove(viewer);
    }

    #endregion

    #region 탐색

    /// <summary>이 사람이 처음 열었다. 지금 들어 있는 것을 전부 가린다. 이미 시작했으면 그대로 이어간다.</summary>
    public void BeginSearch(Agent viewer)
    {
        if (viewer == null || _search.ContainsKey(viewer)) return;

        SearchState state = new();
        for (int i = 0; i < Inventory.Capacity; i++)
        {
            if (!Inventory[i].IsEmpty) state.hidden.Add(i);
        }

        _search.Add(viewer, state);
    }

    /// <summary>창이 열려 있는 동안 매 프레임. 맨 앞의 가려진 칸부터 하나씩 드러낸다.</summary>
    public void TickSearch(Agent viewer, float deltaTime)
    {
        if (viewer == null || !_search.TryGetValue(viewer, out SearchState state) || state.hidden.Count == 0) return;

        state.progress += deltaTime;

        float needed = SearchTimeOf(state.hidden[0]);
        if (state.progress < needed) return;

        state.progress = 0f;
        state.hidden.RemoveAt(0);
        if (state.hidden.Count == 0) OnAnySearchedEvent?.Invoke(this, viewer);
    }

    public bool IsConcealed(Agent viewer, int slot)
        => viewer != null && _search.TryGetValue(viewer, out SearchState state) && state.hidden.Contains(slot);

    /// <summary>지금 뒤지고 있는 칸과 그 진행(0~1). 없으면 -1.</summary>
    public int GetSearching(Agent viewer, out float progress01)
    {
        progress01 = 0f;
        if (viewer == null || !_search.TryGetValue(viewer, out SearchState state) || state.hidden.Count == 0) return -1;

        int slot = state.hidden[0];
        float needed = SearchTimeOf(slot);
        progress01 = needed > 0f ? Mathf.Clamp01(state.progress / needed) : 1f;
        return slot;
    }

    public bool IsFullySearched(Agent viewer)
        => viewer != null && _search.TryGetValue(viewer, out SearchState state) && state.hidden.Count == 0;

    private float SearchTimeOf(int slot)
    {
        ItemDataSO data = Inventory[slot].Resolve();
        int grade = data != null ? (int)data.ItemGrade : 0;
        return _searchBase + _searchPerGrade * grade;
    }

    #endregion

    private void HandleSlotChanged(int slot)
    {
        // 비워진 칸은 더 가릴 게 없다. 누가 칸에 넣은 것은 넣은 사람이 이미 안다 — 가리지 않는다.
        if (Inventory[slot].IsEmpty)
        {
            foreach (SearchState state in _search.Values)
                state.hidden.Remove(slot);
        }

        RefreshEmpty();
    }

    private void RefreshEmpty()
    {
        bool empty = true;
        for (int i = 0; i < Inventory.Capacity; i++)
        {
            if (Inventory[i].IsEmpty) continue;

            empty = false;
            break;
        }

        if (empty == _empty) return;

        _empty = empty;
        _emptyTimer = 0f;
        OnEmptyChangedEvent?.Invoke(empty);
    }

    // 비었고 아무도 보고 있지 않을 때만 시간이 간다. 보는 중에 다시 넣으면(RefreshEmpty) 처음부터.
    private void Update()
    {
        if (!_empty || _vanishing || !_vanishWhenEmpty) return;

        _viewers.RemoveWhere(v => v == null);
        if (_viewers.Count > 0 || RemoteBusy)
        {
            _emptyTimer = 0f;
            return;
        }

        _emptyTimer += Time.deltaTime;
        if (_emptyTimer >= _emptyLinger) Vanish();
    }

    /// <summary>흐려지며 사라진다. 그림이 붙어 있으면(<see cref="OnVanishingEvent"/> — 잔해 조각) 흐려질 시간만큼 뒤에 지운다.</summary>
    private void Vanish()
    {
        _vanishing = true;
        InteractableRegistry.Unregister(this);

        if (OnVanishingEvent == null)
        {
            Destroy(gameObject);
            return;
        }

        OnVanishingEvent.Invoke(_fadeDuration);
        Destroy(gameObject, _fadeDuration);
    }

    /// <summary>새 판. 남은 적재함(잔해·상자)을 전부 치운다. 상자는 맵이 다시 깔며 새로 놓는다(<see cref="FieldMap"/>).</summary>
    public static void ClearAll()
    {
        for (int i = s_all.Count - 1; i >= 0; i--)
        {
            if (s_all[i] != null) Destroy(s_all[i].gameObject);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_all.Clear();
        OnOpenRequestedEvent = null;
        OnAnySearchedEvent = null;
    }
}
