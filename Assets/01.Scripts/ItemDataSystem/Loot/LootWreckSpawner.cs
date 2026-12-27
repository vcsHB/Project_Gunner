using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 잔해 적재함(게임 상태)을 만든다. <see cref="PartWreckLoot"/>(부위 조각)·<see cref="WreckLoot"/>(기체 전체)가 부른다.
///
/// 오브젝트 = <see cref="LootContainer"/> 하나, 그림 없음. 자리는 <b>멈출 자리</b>(굴러가 멈춘 곳)로 처음부터 고정 — 상호작용 판정 위치라
/// 튕기는 방향·거리는 <see cref="GameRandom.World"/>(부르는 쪽)로, 벽은 <see cref="MapGrid.ClampVelocity"/>로 미리 굴려 본다.
/// 그림(떨어져 나간 조각)은 연출 쪽(<see cref="PartBreakFeedback"/>)이 만들어 이 오브젝트에 붙인다(<see cref="PartDebris.AnchorTo"/>) — 여기는 연출을 모른다.
/// 그림이 안 붙으면(연출이 없는 유닛) <see cref="LootWreckVisualCheck"/>가 경고한다 — 안 보이는 적재함이 남지 않게.
/// 조각이 끌려와 닿을 때까지(<see cref="ArriveMs"/>) 열 수 없다 — 그림보다 먼저 [E]가 뜨지 않게.
/// </summary>
public static class LootWreckSpawner
{
    // PartDebris와 같은 끌림·몸 반지름 — 그림이 멈추는 곳과 판정 자리가 같게.
    public const float Drag = 3f;
    public const float WallRadius = 0.5f;

    // 튕기는 속도 — 게임 쪽(판정 자리)과 연출 쪽(적재함 없는 조각)이 같이 쓴다. 한 곳에서만.
    public const float PartSpeedMin = 3f;   // 부위 조각(유닛/초)
    public const float PartSpeedMax = 6f;
    public const float WreckDrift = 0.6f;   // 기체 전체 잔해(원 안 무작위의 최대)

    /// <summary>조각이 멈출 자리에 거의 닿는 시간(끌림 3 → 1초에 95%). 그때까지 열지 않는다.</summary>
    public const long ArriveMs = 800;

    private const float SimStep = 1f / 30f;
    private const int SimSteps = 60; // 2초 — e^-6, 거의 다 멈춘다

    /// <summary><paramref name="items"/>가 비면 만들지 않는다(null).</summary>
    public static LootContainer Spawn(string name, Vector2 start, Vector2 velocity, IReadOnlyList<ItemStack> items)
    {
        if (items == null || items.Count == 0) return null;

        GameObject go = new(name);
        go.transform.position = RestPoint(start, velocity);

        LootContainer container = go.AddComponent<LootContainer>();
        container.Fill(items);
        container.LockUntil(WorldClock.NowMs + ArriveMs);
        go.AddComponent<LootWreckVisualCheck>();
        return container;
    }

    /// <summary>처음 속도로 끌리며 미끄러져 멈추는 자리. 벽은 미끄러진다.</summary>
    public static Vector2 RestPoint(Vector2 start, Vector2 velocity)
    {
        Vector2 position = start;
        float damping = Mathf.Exp(-Drag * SimStep);

        for (int i = 0; i < SimSteps; i++)
        {
            velocity *= damping;
            velocity = MapGrid.ClampVelocity(position, velocity, SimStep, WallRadius);
            position += velocity * SimStep;
        }

        return position;
    }

    public static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
