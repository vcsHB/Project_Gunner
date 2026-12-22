using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>표시 층의 타일 — 소대 자리. 편성마다 타일 에셋 하나(<see cref="EnemyTile"/>와 같은 방식). 위협별 규모는 편성이 정한다.</summary>
[CreateAssetMenu(fileName = "Tile_Squad_", menuName = "SO/Map/Squad Tile")]
public class SquadTile : Tile
{
    public SquadDataSO squad;
}
