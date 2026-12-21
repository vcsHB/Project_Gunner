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
