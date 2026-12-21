using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>자원 층의 타일 — 이 칸에 광석 블록 하나.</summary>
[CreateAssetMenu(fileName = "Tile_Ore_", menuName = "SO/Map/Resource Tile")]
public class ResourceTile : Tile
{
    public MaterialDataSO ore;
}
