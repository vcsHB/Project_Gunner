using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>테크트리 페이지. 에셋에 박히니 재사용 금지·뒤에만 추가.</summary>
public enum TechPageType
{
    Construction = 0,
    Weapon = 1,
    Augment = 2,
}

/// <summary>노드 효과 종류. 에셋에 박히니 재사용 금지·뒤에만 추가.</summary>
public enum TechEffectType
{
    None = 0,
    Recipe = 1,      // 제작법 열기
    Building = 2,    // 건물(레벨 1) 또는 그 업그레이드(2~) 열기
    Upgrade = 3,     // 개량 경로를 n단계까지 열기(upgrade 비우면 전부)
    AgentStat = 4,   // 기체 수치 — 모든 플레이어 기체
    WeaponStat = 5,  // 무기 수치 — 플레이어 기체의 모든 무기
    CraftTime = 6,   // 제작·가공 시간 −‰(정수)
}

[Serializable]
public struct TechEffect
{
    public TechEffectType type;
    public RecipeSO recipe;
    public BuildingDataSO building;
    [Min(1)] public int buildingLevel;
    public UpgradeSO upgrade;
    [Min(1)] public int upgradeLevel;
    public AgentStatDelta agent;
    public WeaponStatDelta weapon;
    [Tooltip("천분율. 50 = 5%.")]
    public int permille;
}

[Serializable]
public struct TechPrereq
{
    public TechNodeSO node;
    [Min(1)] public int level;
}

[Serializable]
public class TechLevel
{
    [Tooltip("이 단계로 올리는 비용 — 지갑(가공재 = 기지 창고, 특수 부품 = 개인 창고).")]
    public List<ItemAmount> cost = new();

    [Tooltip("연구소에서 걸리는 실제 초. 꺼도 흐른다.")]
    [Min(0f)] public float seconds = 60f;

    [Tooltip("이 레벨 이상의 연구소가 있어야.")]
    [Min(1)] public int requiredLabLevel = 1;

    [Tooltip("이 단계에서 더해지는 효과. 단계 n이면 1~n단계 효과가 전부 붙는다(누적).")]
    public List<TechEffect> effects = new();
}

/// <summary>
/// 테크트리 노드 하나. 편집은 <c>Tools/Tech Tree</c> 창(위치·잇기), 값은 인스펙터.
///
/// | | |
/// |---|---|
/// | 선행 | (노드, 단계). 다른 페이지 노드도 된다 |
/// | 배리어 | N &gt; 0이면 같은 페이지에서 이 노드보다 앞 줄(tier) 노드를 N개 이상 연 뒤에만 |
/// | 단계 | 단계마다 비용·시간·연구소 레벨·효과. 효과는 누적(단계 n = 1~n) |
/// | 무한 | <see cref="IsRepeatable"/>면 마지막 단계를 끝없이 되풀이 — 비용 ×1.5씩(정수, 올림), 효과는 그대로 한 번 더 |
///
/// <b>Id는 재사용 금지</b>(RULES 식별자) — 연구 상태(<see cref="ResearchState.Levels"/>)·스냅샷이 Id로 적는다.
/// 전역 조회 = <see cref="Find"/>/<see cref="All"/>(<c>Resources/Tech</c>). 효과 계산은 <see cref="TechEffects"/>.
/// </summary>
[CreateAssetMenu(menuName = "SO/Base/TechNode")]
public class TechNodeSO : ScriptableObject
{
    public const string ResourcesFolder = "Tech";

    [Tooltip("재사용 금지. 1부터.")]
    [SerializeField, Min(1)] private int _id = 1;

    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;

    [SerializeField] private TechPageType _page;

    [Tooltip("줄. 0부터, 아래로 깊어진다. 배리어가 세는 기준.")]
    [SerializeField, Min(0)] private int _tier;

    [Tooltip("편집기·연구 창에서의 자리(단위 = 픽셀, 위가 0).")]
    [SerializeField] private Vector2 _position;

    [SerializeField] private List<TechPrereq> _prereqs = new();

    [Tooltip("0 = 일반. N = 같은 페이지 앞 줄 노드를 N개 열어야 연구할 수 있다.")]
    [SerializeField, Min(0)] private int _barrierCount;

    [SerializeField] private List<TechLevel> _levels = new() { new TechLevel() };

    [Tooltip("무한 연구 — 마지막 단계를 끝없이 되풀이한다. 비용은 한 번마다 ×1.5.")]
    [SerializeField] private bool _repeatable;

    /// <summary>무한 연구 비용 증가(천분율). 1500 = ×1.5.</summary>
    public const int RepeatGrowthPermille = 1500;

    // 마지막 단계 너머(무한) — 비용만 키운 사본. 매 프레임 그리는 창이 있어 단계별로 한 번만 만든다.
    [System.NonSerialized] private Dictionary<int, TechLevel> _repeatCache;

    public int Id => _id;
    public TechPageType Page => _page;
    public int Tier => _tier;
    public Vector2 Position => _position;
    public IReadOnlyList<TechPrereq> Prereqs => _prereqs;
    public int BarrierCount => _barrierCount;
    public bool IsBarrier => _barrierCount > 0;
    /// <summary>에셋에 적힌 단계 수. 무한 연구면 그 너머도 된다(<see cref="IsMaxed"/>).</summary>
    public int MaxLevel => _levels.Count;
    public bool IsRepeatable => _repeatable && _levels.Count > 0;

    /// <summary>더 올릴 수 없다. 무한 연구는 끝이 없다.</summary>
    public bool IsMaxed(int level) => !IsRepeatable && level >= MaxLevel;

    /// <summary>"n / 최대" — 무한이면 ∞.</summary>
    public string MaxText => IsRepeatable ? "∞" : MaxLevel.ToString();
    public IReadOnlyList<TechLevel> Levels => _levels;

    public string NameKey => $"tech.{_id}.name";
    public string DisplayName => Localization.Get(NameKey, string.IsNullOrEmpty(_displayName) ? name : _displayName);
    public string Description => Localization.Get($"tech.{_id}.desc", _description);

    /// <summary>단계는 1부터. 범위를 벗어나면 null — 무한 연구는 마지막 단계 너머도 준다(<see cref="RepeatCost"/>).</summary>
    public TechLevel GetLevel(int level)
    {
        if (level >= 1 && level <= _levels.Count) return _levels[level - 1];
        if (level <= _levels.Count || !IsRepeatable) return null;

        _repeatCache ??= new Dictionary<int, TechLevel>();
        if (_repeatCache.TryGetValue(level, out TechLevel cached)) return cached;

        TechLevel last = _levels[_levels.Count - 1];
        TechLevel made = new()
        {
            seconds = last.seconds,
            requiredLabLevel = last.requiredLabLevel,
            effects = last.effects,
        };
        int steps = level - _levels.Count;
        for (int i = 0; i < last.cost.Count; i++)
            made.cost.Add(new ItemAmount { item = last.cost[i].item, count = RepeatCost(last.cost[i].count, steps) });
        _repeatCache[level] = made;
        return made;
    }

    /// <summary>마지막 단계 비용에서 steps번 ×1.5(올림) — 정수 계산(RULES).</summary>
    public static int RepeatCost(int baseCount, int steps)
    {
        long c = baseCount;
        for (int i = 0; i < steps && c < int.MaxValue; i++) c = (c * RepeatGrowthPermille + 999) / 1000;
        return (int)System.Math.Min(c, int.MaxValue);
    }

    private void OnValidate() => _repeatCache = null;

#if UNITY_EDITOR
    // 편집기 창만 쓴다.
    public void EditorSetPosition(Vector2 position) => _position = position;
    public void EditorSetId(int id) => _id = id;
    public List<TechPrereq> EditorPrereqs => _prereqs;
#endif

    #region 전역 조회

    private static Dictionary<int, TechNodeSO> s_byId;
    private static List<TechNodeSO> s_all;

    public static TechNodeSO Find(int id)
    {
        if (id <= 0) return null;
        EnsureTable();
        return s_byId.TryGetValue(id, out TechNodeSO node) ? node : null;
    }

    /// <summary>전부(Id 순).</summary>
    public static IReadOnlyList<TechNodeSO> All
    {
        get { EnsureTable(); return s_all; }
    }

    private static void EnsureTable()
    {
        if (s_byId != null) return;

        s_byId = new Dictionary<int, TechNodeSO>();
        s_all = new List<TechNodeSO>();

        TechNodeSO[] all = Resources.LoadAll<TechNodeSO>(ResourcesFolder);
        for (int i = 0; i < all.Length; i++)
        {
            if (s_byId.TryGetValue(all[i]._id, out TechNodeSO other))
            {
                Debug.LogWarning($"[TechNodeSO] Id {all[i]._id} 중복 — {other.name} / {all[i].name}. 뒤의 것은 조회되지 않는다.", all[i]);
                continue;
            }

            s_byId[all[i]._id] = all[i];
            s_all.Add(all[i]);
        }

        s_all.Sort((a, b) => a._id.CompareTo(b._id));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_byId = null;
        s_all = null;
    }

#if UNITY_EDITOR
    /// <summary>편집기가 노드를 만들거나 지웠다.</summary>
    public static void EditorInvalidate() => ResetStatics();
#endif

    #endregion
}
