using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>표시 층의 타일 — 출격 자리·탈출 지점·적 거점·통신 지점(의뢰 목표).</summary>
[CreateAssetMenu(fileName = "Tile_Marker_", menuName = "SO/Map/Marker Tile")]
public class MarkerTile : Tile
{
    public enum MarkerType
    {
        Spawn = 0,
        Extraction = 1,
        Stronghold = 2,
        Interact = 3,
        Boss = 4,
    }

    public MarkerType marker;
}
