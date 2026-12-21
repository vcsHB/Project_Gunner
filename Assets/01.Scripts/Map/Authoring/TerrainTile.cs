using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>지형 층의 타일. 그림은 에디터에서만 보인다 — 게임 그림은 <see cref="MapTileSetSO"/>.</summary>
[CreateAssetMenu(fileName = "Tile_Terrain_", menuName = "SO/Map/Terrain Tile")]
public class TerrainTile : Tile
{
    public TerrainType terrain = TerrainType.Floor;
}
