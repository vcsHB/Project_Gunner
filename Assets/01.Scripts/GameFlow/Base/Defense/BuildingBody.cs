using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 다 지은 건물의 <b>맞는 몸</b> — 충돌체 + 대상(<see cref="TargetBase"/>) + 체력(<see cref="Health"/>). 프리팹에 없고 다 지을 때 코드로 붙인다(<see cref="Building"/>).
/// 플레이어 편·지상·중장갑. 탄과 걷는 몸을 막고, 나는 것(드론·활공)은 위로 지나간다.
///
/// 내구도의 원본은 기록(정수)이다. 여기 체력은 피해 계산을 빌리는 다리 — 바뀌면 올림해서 적고(<see cref="BaseState.SetBuildingHealth"/>), 고치면 기록에서 다시 읽는다(<see cref="Sync"/>).
/// 부서지면 몸을 끈다 — 그 자리는 지나갈 수 있다. 같은 편의 피해는 받지 않는다(탄은 막힌다).
/// </summary>
public class BuildingBody : MonoBehaviour
{
    // 칸 경계에서 줄이는 폭 — 한 칸 틈으로 지름 1짜리 기체가 지나갈 여유.
    private const float Inset = 0.05f;

    private static readonly List<BuildingBody> s_all = new();

    /// <summary>씬에 선 건물 몸 전부(부서진 것 포함).</summary>
    public static IReadOnlyList<BuildingBody> All => s_all;

    public Building Building { get; private set; }
    public TargetBase Target { get; private set; }

    /// <summary>포탑인가 — 습격이 먼저 노린다.</summary>
    public bool IsTurret { get; private set; }

    private Health _health;
    private Collider2D _collider;
    private DurabilityBar _bar;
    private bool _syncing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_all.Clear();

    internal static BuildingBody Create(Building building)
    {
        float cell = BaseGrid.Current != null ? BaseGrid.Current.Grid.CellSize : 1f;
        float size = building.Data.Size * cell;

        BuildingRecord record = building.Record;
        Health health = StructureBody.Build(building.transform, size - Inset * 2f, FactionType.Player, record.maxHealth, record.health);

        BuildingBody body = health.gameObject.AddComponent<BuildingBody>();
        body.Building = building;
        body._health = health;
        body._collider = health.GetComponent<Collider2D>();
        body.Target = health.GetComponent<TargetBase>();
        body.IsTurret = building.GetComponentInChildren<DefenseTurret>(true) != null;
        body._bar = DurabilityBar.Create(building.transform, size);

        health.Ignores = IsFriendly;
        health.IncomingScale = () => RaidDirector.CurrentStructureDamageScale;
        health.OnHealthChangedEvent += body.HandleHealthChanged;
        return body;
    }

    private static bool IsFriendly(DamageData data)
    {
        TargetBase origin = data.origin != null ? data.origin.GetCompo<TargetBase>() : null;
        return origin != null && origin.Faction == FactionType.Player;
    }

    private void OnEnable() => s_all.Add(this);
    private void OnDisable() => s_all.Remove(this);

    #region 걷는 몸 막기

    // 기체·적은 Kinematic이라 충돌체가 몸을 막지 않는다(MapGrid 벽과 같은 사정) — 사각형 계산으로 막는다.
    private const float SlideStep = 0.25f;
    private const int PushIterations = 3;

    /// <summary>
    /// 원 몸이 서 있는 건물(안 부서진 것)을 뚫지 않게 속도를 고친다. 들어가는 성분만 사라져 모서리를 따라 미끄러진다.
    /// 걷는 몸만 부른다 — 활공은 위로 지나간다.
    /// </summary>
    public static Vector2 ClampVelocity(Vector2 position, Vector2 velocity, float deltaTime, float radius)
    {
        if (s_all.Count == 0 || deltaTime <= 0f) return velocity;

        Vector2 delta = velocity * deltaTime;
        float reach = radius + delta.magnitude;
        if (!AnyNear(position, reach)) return velocity;

        int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / SlideStep));
        Vector2 step = delta / steps;
        Vector2 p = position;
        for (int i = 0; i < steps; i++) p = PushOut(p + step, radius);

        // 건물이 몸 위에 다 지어졌을 때 한 번에 튕기지 않게.
        float limit = Mathf.Max(velocity.magnitude, 6f) * deltaTime;
        return Vector2.ClampMagnitude(p - position, limit) / deltaTime;
    }

    /// <summary>반지름 radius인 원 몸이 이 자리에 서면 건물(안 부서진 것)과 겹치는가. 걷는 적이 갈 쪽을 고를 때.</summary>
    public static bool Overlaps(Vector2 p, float radius)
    {
        for (int i = 0; i < s_all.Count; i++)
        {
            if (!s_all[i].Blocks(out Vector2 min, out Vector2 max)) continue;
            Vector2 closest = new(Mathf.Clamp(p.x, min.x, max.x), Mathf.Clamp(p.y, min.y, max.y));
            if ((p - closest).sqrMagnitude < radius * radius) return true;
        }
        return false;
    }

    private static bool AnyNear(Vector2 p, float reach)
    {
        for (int i = 0; i < s_all.Count; i++)
        {
            if (!s_all[i].Blocks(out Vector2 min, out Vector2 max)) continue;
            if (p.x + reach > min.x && p.x - reach < max.x && p.y + reach > min.y && p.y - reach < max.y) return true;
        }
        return false;
    }

    private static Vector2 PushOut(Vector2 p, float radius)
    {
        for (int it = 0; it < PushIterations; it++)
        {
            bool moved = false;
            for (int i = 0; i < s_all.Count; i++)
            {
                if (!s_all[i].Blocks(out Vector2 min, out Vector2 max)) continue;

                Vector2 closest = new(Mathf.Clamp(p.x, min.x, max.x), Mathf.Clamp(p.y, min.y, max.y));
                Vector2 away = p - closest;
                float distance = away.magnitude;
                if (distance >= radius) continue;

                if (distance > 1e-5f)
                {
                    p = closest + away / distance * radius;
                }
                else
                {
                    // 중심이 사각형 안 — 가장 가까운 변으로 낸다.
                    float left = p.x - min.x, right = max.x - p.x, down = p.y - min.y, up = max.y - p.y;
                    float best = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
                    if (best == left) p.x = min.x - radius;
                    else if (best == right) p.x = max.x + radius;
                    else if (best == down) p.y = min.y - radius;
                    else p.y = max.y + radius;
                }
                moved = true;
            }
            if (!moved) break;
        }
        return p;
    }

    // 막는 사각형(월드). 부서졌으면(충돌체 꺼짐) 지나간다.
    private bool Blocks(out Vector2 min, out Vector2 max)
    {
        min = max = Vector2.zero;
        if (_collider == null || !_collider.enabled) return false;

        Bounds b = _collider.bounds;
        min = b.min;
        max = b.max;
        return true;
    }

    #endregion

    private void HandleHealthChanged(float current, float max)
    {
        if (_syncing) return;

        BaseState.Current.SetBuildingHealth(Building.Record, Mathf.CeilToInt(current));
        RefreshView();
    }

    /// <summary>기록대로 맞춘다 — 레벨업·고치기·부서짐 뒤.</summary>
    internal void Sync()
    {
        BuildingRecord record = Building.Record;
        if (Mathf.CeilToInt(_health.CurrentHealth) != record.health || Mathf.RoundToInt(_health.MaxHealth) != record.maxHealth)
        {
            _syncing = true;
            _health.SetRange(record.maxHealth, record.health);
            _syncing = false;
        }

        RefreshView();
    }

    private void RefreshView()
    {
        BuildingRecord record = Building.Record;
        _collider.enabled = !record.IsBroken;
        _bar.Set(record.health, record.maxHealth);
    }
}

/// <summary>Agent 없이 맞는 구조물(우리 건물·전초기지 본체)의 몸을 세운다. 정사각형·지상·중장갑.</summary>
public static class StructureBody
{
    public static Health Build(Transform parent, float size, FactionType faction, int maxHealth, int health)
    {
        // 꺼 둔 채 붙인다 — TargetBase·Health의 Awake가 설정을 읽게.
        GameObject go = new("Body");
        go.SetActive(false);
        go.transform.SetParent(parent, false);

        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.size = Vector2.one * size;
        box.excludeLayers = TargetLayerTableSO.MaskOf(TargetType.Air);

        Health hp = go.AddComponent<Health>();
        TargetBase target = go.AddComponent<TargetBase>();
        target.Setup(faction, TargetType.Ground, hp, size * 0.5f);
        go.AddComponent<HitBox>();

        go.SetActive(true);

        hp.SetDefense(new ArmorTraits { armorClass = ArmorClass.Heavy }, default);
        hp.SetRange(maxHealth, health);
        hp.OnDamagedEvent += PlayHit;
        return hp;
    }

    private static void PlayHit(DamageData data)
    {
        if (!data.hasHitPoint) return;

        Vector2 incoming = data.direction.sqrMagnitude > Mathf.Epsilon ? data.direction.normalized : Vector2.down;
        Vector2 outward = data.ricocheted && data.surfaceNormal.sqrMagnitude > Mathf.Epsilon ? Vector2.Reflect(incoming, data.surfaceNormal.normalized) : -incoming;
        EffectPlayer.Play(PoolType.FX_DefaultHit, data.hitPoint, outward);
    }
}
