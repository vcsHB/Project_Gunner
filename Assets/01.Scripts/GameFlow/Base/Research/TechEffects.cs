using System.Collections.Generic;

/// <summary>
/// 연구가 지금 여는 것·더하는 것 — 노드 에셋(<see cref="TechNodeSO"/>) × 기지 연구 단계(<see cref="ResearchState"/>).
/// 결과는 캐시하고 연구 단계가 바뀌면 지운다(<see cref="Invalidate"/>).
///
/// | 잠금 규칙 | |
/// |---|---|
/// | 제작법·건물(레벨) | 어느 노드 효과가 가리키면 그 노드를 그 단계까지 열기 전까지 잠김. 아무 노드도 가리키지 않으면 처음부터 열림 |
/// | 개량 | 단계 상한 = max(<see cref="UpgradeSO.FreeLevel"/>, 연 노드의 Upgrade 효과). upgrade 비운 효과 = 모든 경로 |
///
/// 수치(기체·무기·제작 시간)는 연 단계까지의 효과를 전부 더한다(단계 누적). 적용은 <see cref="MechaBonusController"/>·<see cref="Fabricator"/>.
/// </summary>
public static class TechEffects
{
    // 무엇이 어느 (노드, 단계)에 묶였나 — 에셋만으로 정해진다(연구 상태와 무관).
    private struct Unlocker
    {
        public TechNodeSO node;
        public int level;
    }

    private static Dictionary<RecipeSO, Unlocker> s_recipeLocks;
    private static Dictionary<(BuildingDataSO, int), Unlocker> s_buildingLocks;

    // 지금 연구 상태로 계산한 것.
    private static bool s_dirty = true;
    private static readonly Dictionary<UpgradeSO, int> s_upgradeCaps = new();
    private static int s_upgradeCapAll;
    private static readonly List<AgentStatDelta> s_agent = new();
    private static readonly List<WeaponStatDelta> s_weapon = new();
    private static int s_craftPermille;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_recipeLocks = null;
        s_buildingLocks = null;
        s_dirty = true;
    }

    /// <summary>연구 단계가 바뀌었다 — 다음에 읽을 때 다시 계산.</summary>
    public static void Invalidate() => s_dirty = true;

    /// <summary>[편집기] 노드 에셋이 바뀌었다.</summary>
    public static void InvalidateAssets()
    {
        s_recipeLocks = null;
        s_buildingLocks = null;
        s_dirty = true;
    }

    private static ResearchState State => BaseState.Current.Research;

    #region 잠금

    /// <summary>이 제작법이 연구로 잠겼나. 잠겼으면 여는 노드.</summary>
    public static bool IsLocked(RecipeSO recipe, out TechNodeSO node)
    {
        node = null;
        if (recipe == null) return false;
        EnsureLocks();

        if (!s_recipeLocks.TryGetValue(recipe, out Unlocker u)) return false;
        if (State.LevelOf(u.node) >= u.level) return false;

        node = u.node;
        return true;
    }

    /// <summary>이 건물의 이 레벨(1 = 짓기)이 연구로 잠겼나.</summary>
    public static bool IsLocked(BuildingDataSO building, int level, out TechNodeSO node)
    {
        node = null;
        if (building == null) return false;
        EnsureLocks();

        if (!s_buildingLocks.TryGetValue((building, level), out Unlocker u)) return false;
        if (State.LevelOf(u.node) >= u.level) return false;

        node = u.node;
        return true;
    }

    /// <summary>"연구 필요: 노드 이름".</summary>
    public static string NeedText(TechNodeSO node)
        => string.Format(Localization.Get("ui.research.need", "연구 필요: {0}"), node != null ? node.DisplayName : "?");

    /// <summary>이 개량 경로를 걸 수 있는 최대 단계.</summary>
    public static int UpgradeCap(UpgradeSO upgrade)
    {
        if (upgrade == null) return 0;
        EnsureComputed();

        int cap = System.Math.Max(upgrade.FreeLevel, s_upgradeCapAll);
        if (s_upgradeCaps.TryGetValue(upgrade, out int own)) cap = System.Math.Max(cap, own);
        return System.Math.Min(cap, upgrade.MaxLevel);
    }

    /// <summary>이 개량 단계를 여는 노드(가장 낮은 단계로 여는 것 하나). 없으면 null.</summary>
    public static TechNodeSO UpgradeUnlocker(UpgradeSO upgrade, int level)
    {
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int n = 0; n < all.Count; n++)
        {
            TechNodeSO node = all[n];
            for (int l = 1; l <= node.MaxLevel; l++)
            {
                List<TechEffect> effects = node.GetLevel(l).effects;
                for (int e = 0; e < effects.Count; e++)
                {
                    TechEffect fx = effects[e];
                    if (fx.type == TechEffectType.Upgrade && (fx.upgrade == null || fx.upgrade == upgrade) && fx.upgradeLevel >= level)
                        return node;
                }
            }
        }

        return null;
    }

    private static void EnsureLocks()
    {
        if (s_recipeLocks != null) return;

        s_recipeLocks = new Dictionary<RecipeSO, Unlocker>();
        s_buildingLocks = new Dictionary<(BuildingDataSO, int), Unlocker>();

        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int n = 0; n < all.Count; n++)
        {
            TechNodeSO node = all[n];
            for (int l = 1; l <= node.MaxLevel; l++)
            {
                List<TechEffect> effects = node.GetLevel(l).effects;
                for (int e = 0; e < effects.Count; e++)
                {
                    TechEffect fx = effects[e];
                    Unlocker u = new() { node = node, level = l };

                    // 둘 이상이 같은 것을 열면 먼저 찾은 것(Id 순)만 — 편집기 검사가 경고한다.
                    if (fx.type == TechEffectType.Recipe && fx.recipe != null) s_recipeLocks.TryAdd(fx.recipe, u);
                    else if (fx.type == TechEffectType.Building && fx.building != null) s_buildingLocks.TryAdd((fx.building, System.Math.Max(1, fx.buildingLevel)), u);
                }
            }
        }
    }

    #endregion

    #region 수치

    /// <summary>연구가 모든 플레이어 기체에 더하는 기체 수치.</summary>
    public static IReadOnlyList<AgentStatDelta> AgentDeltas
    {
        get { EnsureComputed(); return s_agent; }
    }

    /// <summary>연구가 플레이어 기체의 모든 무기에 더하는 무기 수치.</summary>
    public static IReadOnlyList<WeaponStatDelta> WeaponDeltas
    {
        get { EnsureComputed(); return s_weapon; }
    }

    /// <summary>제작·가공 시간 감소(천분율, 0~500).</summary>
    public static int CraftTimePermille
    {
        get { EnsureComputed(); return s_craftPermille; }
    }

    /// <summary>제작 시간(ms)에 연구 감소를 건다 — 정수 계산(RULES).</summary>
    public static long ApplyCraftTime(long ms) => ms * (1000 - CraftTimePermille) / 1000;

    private static void EnsureComputed()
    {
        if (!s_dirty) return;
        s_dirty = false;

        s_upgradeCaps.Clear();
        s_upgradeCapAll = 0;
        s_agent.Clear();
        s_weapon.Clear();
        s_craftPermille = 0;

        ResearchState state = State;
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int n = 0; n < all.Count; n++)
        {
            TechNodeSO node = all[n];
            int reached = node.IsRepeatable ? state.LevelOf(node) : System.Math.Min(state.LevelOf(node), node.MaxLevel);

            for (int l = 1; l <= reached; l++)
            {
                List<TechEffect> effects = node.GetLevel(l).effects;
                for (int e = 0; e < effects.Count; e++)
                {
                    TechEffect fx = effects[e];
                    switch (fx.type)
                    {
                        case TechEffectType.Upgrade:
                            if (fx.upgrade == null) s_upgradeCapAll = System.Math.Max(s_upgradeCapAll, fx.upgradeLevel);
                            else s_upgradeCaps[fx.upgrade] = System.Math.Max(s_upgradeCaps.TryGetValue(fx.upgrade, out int c) ? c : 0, fx.upgradeLevel);
                            break;
                        case TechEffectType.AgentStat:
                            if (fx.agent.IsValid) s_agent.Add(fx.agent);
                            break;
                        case TechEffectType.WeaponStat:
                            if (fx.weapon.IsValid) s_weapon.Add(fx.weapon);
                            break;
                        case TechEffectType.CraftTime:
                            s_craftPermille += fx.permille;
                            break;
                    }
                }
            }
        }

        s_craftPermille = System.Math.Clamp(s_craftPermille, 0, 500);
    }

    #endregion

    #region 연구 가능

    /// <summary>앞 줄에서 연 노드 수(배리어 세기) — 같은 페이지, 이 노드보다 작은 줄, 단계 ≥ 1.</summary>
    public static int CountOpenedBefore(TechNodeSO barrier)
    {
        if (barrier == null) return 0;

        ResearchState state = State;
        int count = 0;
        IReadOnlyList<TechNodeSO> all = TechNodeSO.All;
        for (int i = 0; i < all.Count; i++)
        {
            TechNodeSO n = all[i];
            if (n.Page == barrier.Page && n.Tier < barrier.Tier && state.LevelOf(n) >= 1) count++;
        }

        return count;
    }

    /// <summary>선행·배리어를 다 채웠나(비용·연구소는 보지 않는다).</summary>
    public static bool PrereqsMet(TechNodeSO node)
    {
        if (node == null) return false;

        ResearchState state = State;
        IReadOnlyList<TechPrereq> prereqs = node.Prereqs;
        for (int i = 0; i < prereqs.Count; i++)
            if (prereqs[i].node != null && state.LevelOf(prereqs[i].node) < System.Math.Max(1, prereqs[i].level)) return false;

        return !node.IsBarrier || CountOpenedBefore(node) >= node.BarrierCount;
    }

    #endregion
}
