using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 판 중에 부수고 쌓는 칸 — 약한 벽 파괴, 설치 블록의 내구도(정수)와 거둘 때 돌려줄 재료. <see cref="FieldMap"/>이 격자와 같이 만든다(새 판 = 처음 상태, 저장 없음).
///
/// | 칸 | 무엇으로 |
/// |---|---|
/// | 약한 벽 | 드릴만(<see cref="Dig"/>). 탄·폭발은 막히기만 한다 |
/// | 설치 블록 | 적의 탄·폭발(<see cref="Damage"/>) 또는 드릴(거두면 재료 일부) |
/// | 외벽 | 안 부서진다 |
///
/// 내 편의 공격은 블록에 막히되 깎지 않는다(건물과 같다).
/// </summary>
public sealed class MapBlocks
{
    private struct Block
    {
        public int health;
        public ItemStack refund;
    }

    /// <summary>(칸, 남은 내구도, 최대). 0이면 부서졌다.</summary>
    public event Action<Vector2Int, int, int> OnBlockHealthChangedEvent;

    public static MapBlocks Current { get; private set; }

    /// <summary>협동 — 합류 게스트의 드릴은 깨기를 호스트에 묻는다(재료는 호스트가 준다). 혼자·호스트는 null이거나 false.</summary>
    public interface INetDig
    {
        /// <summary>호스트로 보냈으면 true — 칸은 보내는 쪽이 이미 바꿨고, 재료는 호스트 답으로 온다.</summary>
        bool RequestDig(MapBlocks blocks, Vector2Int cell);
    }

    public static INetDig Net;

    /// <summary>드릴 단단함(초 × 드릴 속도). 드릴(1.5)로 약한 벽 1.5초, 블록 0.8초.</summary>
    public const float WeakWallHardness = 2.25f;
    public const float BlockHardness = 1.2f;

    public MapGrid Grid { get; }
    public int BlockHealth { get; }

    private readonly Dictionary<Vector2Int, Block> _blocks = new();

    public MapBlocks(MapGrid grid, int blockHealth)
    {
        Grid = grid;
        BlockHealth = Mathf.Max(1, blockHealth);
    }

    public static void SetCurrent(MapBlocks blocks) => Current = blocks;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => Current = null;

    public int Count => _blocks.Count;

    public int HealthOf(Vector2Int cell) => _blocks.TryGetValue(cell, out Block b) ? b.health : 0;

    /// <summary>드릴이 깰 수 있는 칸인가.</summary>
    public bool IsDiggable(Vector2Int cell)
    {
        TerrainType t = Grid.Get(cell);
        return t is TerrainType.WeakWall or TerrainType.Block;
    }

    #region 놓기

    /// <summary>놓을 수 있나. 바닥이고, 기체·적·자원 블록이 걸치지 않은 칸만.</summary>
    public bool CanPlace(Vector2Int cell)
    {
        if (!Grid.Contains(cell) || Grid.Get(cell) != TerrainType.Floor) return false;

        Vector2 min = Grid.CellCenter(cell) - Vector2.one * 0.5f;
        for (int i = 0; i < TargetBase.Active.Count; i++)
        {
            TargetBase target = TargetBase.Active[i];
            if (target == null || target.Owner == null || !target.IsAlive) continue;
            if (Overlaps(min, target.transform.position, Mathf.Max(0.6f, target.BodyHalfSize))) return false;
        }

        ResourceFieldGenerator ores = ResourceFieldGenerator.Field;
        if (ores != null)
            for (int i = 0; i < ores.Nodes.Count; i++)
                if (ores.Nodes[i] != null && Grid.WorldToCell(ores.Nodes[i].transform.position) == cell) return false;

        // 확보 지역 — 기지 격자(맵과 칸 1:1)에 주인이 있는 칸(건물·벨트·예약)에는 못 놓는다
        if (SceneFlow.IsInCapturedRegion && BaseGrid.Current != null && BaseGrid.Current.Grid != null
            && BaseGrid.Current.Grid[cell] != BuildGrid.Empty) return false;

        return true;
    }

    private static bool Overlaps(Vector2 min, Vector2 center, float radius)
    {
        Vector2 closest = new(Mathf.Clamp(center.x, min.x, min.x + 1f), Mathf.Clamp(center.y, min.y, min.y + 1f));
        return (center - closest).sqrMagnitude < radius * radius;
    }

    /// <summary>블록을 세운다. 비용은 부르는 쪽(설치기)이 먼저 낸다. <paramref name="refund"/> = 드릴로 거두면 돌려줄 것.</summary>
    public bool Place(Vector2Int cell, ItemStack refund)
    {
        if (!CanPlace(cell)) return false;

        _blocks[cell] = new Block { health = BlockHealth, refund = refund };
        Grid.Set(cell, TerrainType.Block);
        OnBlockHealthChangedEvent?.Invoke(cell, BlockHealth, BlockHealth);
        return true;
    }

    #endregion

    #region 부수기

    /// <summary>드릴로 깼다. 설치 블록이면 돌려줄 재료를 준다(없으면 빈 것).</summary>
    public ItemStack Dig(Vector2Int cell)
    {
        if (!IsDiggable(cell)) return ItemStack.Empty;
        if (Net != null && Net.RequestDig(this, cell)) return ItemStack.Empty;

        ItemStack refund = _blocks.TryGetValue(cell, out Block b) ? b.refund : ItemStack.Empty;
        Remove(cell);
        return refund;
    }

    /// <summary>공격이 설치 블록을 깎는다. 내 편(<paramref name="attacker"/>가 플레이어 편)이면 깎지 않는다.</summary>
    public void Damage(Vector2Int cell, float amount, Agent attacker)
    {
        if (amount <= 0f || IsFriendly(attacker) || !_blocks.TryGetValue(cell, out Block b)) return;

        b.health -= Mathf.Max(1, Mathf.RoundToInt(amount));
        if (b.health <= 0)
        {
            Remove(cell);
            return;
        }

        _blocks[cell] = b;
        OnBlockHealthChangedEvent?.Invoke(cell, b.health, BlockHealth);
    }

    private static readonly List<Vector2Int> s_hits = new();

    /// <summary>폭발·근접 — 반경 안에서 중심이 트인(또는 그 블록이 처음 막는) 설치 블록 전부.</summary>
    public void DamageCircle(Vector2 center, float radius, float amount, Agent attacker)
    {
        if (amount <= 0f || radius <= 0f || _blocks.Count == 0 || IsFriendly(attacker)) return;

        s_hits.Clear();
        foreach (KeyValuePair<Vector2Int, Block> pair in _blocks)
        {
            Vector2 at = Grid.CellCenter(pair.Key);
            Vector2 min = at - Vector2.one * 0.5f;
            if (!Overlaps(min, center, radius)) continue;

            // 벽 너머 블록은 안 맞는다 — 처음 막는 칸이 그 블록이면 맞는다.
            if (Grid.Raycast(center, at, out MapGrid.Hit hit) && hit.Cell != pair.Key) continue;
            s_hits.Add(pair.Key);
        }

        for (int i = 0; i < s_hits.Count; i++) Damage(s_hits[i], amount, attacker);
        s_hits.Clear();
    }

    private void Remove(Vector2Int cell)
    {
        bool wasBlock = _blocks.Remove(cell);
        Grid.Set(cell, TerrainType.Floor);
        if (wasBlock) OnBlockHealthChangedEvent?.Invoke(cell, 0, BlockHealth);
    }

    #endregion

    #region 협동

    /// <summary>설치 블록이면 그 내구도·돌려줄 재료.</summary>
    public bool TryGetBlock(Vector2Int cell, out int health, out ItemStack refund)
    {
        bool found = _blocks.TryGetValue(cell, out Block b);
        health = found ? b.health : 0;
        refund = found ? b.refund : ItemStack.Empty;
        return found;
    }

    /// <summary>설치 블록 칸을 모은다(순서 없음).</summary>
    public void CollectBlocks(List<Vector2Int> into)
    {
        into.Clear();
        foreach (Vector2Int cell in _blocks.Keys) into.Add(cell);
    }

    /// <summary>
    /// 다른 컴퓨터가 정한 칸 상태를 그대로 쓴다(협동 블럭 맞춤, <see cref="MapBlockDiff"/>). 놓기 조건·비용은 보지 않는다 — 판정은 보낸 쪽.
    /// 블록이면 내구도(1..최대)·재료, 아니면 블록 기록을 지운다.
    /// </summary>
    public void ApplyRemote(Vector2Int cell, TerrainType terrain, int health, ItemStack refund)
    {
        if (!Grid.Contains(cell)) return;

        if (terrain == TerrainType.Block)
        {
            int hp = Mathf.Clamp(health, 1, BlockHealth);
            bool same = _blocks.TryGetValue(cell, out Block old) && old.health == hp;
            _blocks[cell] = new Block { health = hp, refund = refund };
            Grid.Set(cell, TerrainType.Block);
            if (!same) OnBlockHealthChangedEvent?.Invoke(cell, hp, BlockHealth);
            return;
        }

        bool wasBlock = _blocks.Remove(cell);
        Grid.Set(cell, terrain);
        if (wasBlock) OnBlockHealthChangedEvent?.Invoke(cell, 0, BlockHealth);
    }

    #endregion

    #region 판정

    private static bool IsFriendly(Agent attacker)
    {
        TargetBase target = attacker != null ? attacker.GetCompo<TargetBase>() : null;
        return target != null && target.Faction == FactionType.Player;
    }

    #endregion
}
