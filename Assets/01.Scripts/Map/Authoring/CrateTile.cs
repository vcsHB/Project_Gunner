using UnityEngine;

/// <summary>
/// 표시 층의 타일 — 필드 상자 자리(<see cref="MarkerTile.MarkerType.Crate"/>). 상자 종류마다 타일 에셋 하나.
/// 무엇이 들었는지는 상자 프리팹(<see cref="FieldCrate"/>)이 정한다.
/// </summary>
[CreateAssetMenu(fileName = "Tile_Crate_", menuName = "SO/Map/Crate Tile")]
public class CrateTile : MarkerTile
{
    public FieldCrate crate;

    private void Reset() => marker = MarkerType.Crate;
}
