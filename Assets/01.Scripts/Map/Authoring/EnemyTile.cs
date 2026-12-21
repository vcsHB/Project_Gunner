using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>표시 층의 타일 — 적 자리. 종류와 수마다 타일 에셋 하나. 한 자리의 적은 한 무리가 된다.</summary>
[CreateAssetMenu(fileName = "Tile_Enemy_", menuName = "SO/Map/Enemy Tile")]
public class EnemyTile : Tile
{
    public UnitDataSO unit;
    [Min(1)] public int count = 1;
}
