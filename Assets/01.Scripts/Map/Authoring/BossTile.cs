using UnityEngine;

/// <summary>
/// 표시 층의 타일 — 보스 자리(<see cref="MarkerTile.MarkerType.Boss"/>). 보스마다 타일 에셋 하나.
/// 싸움터 반경·입구 닫기는 보스 프리팹(<see cref="BossController"/>)이 정한다 — 보스마다 다르다.
/// </summary>
[CreateAssetMenu(fileName = "Tile_Boss_", menuName = "SO/Map/Boss Tile")]
public class BossTile : MarkerTile
{
    public UnitDataSO boss;

    private void Reset() => marker = MarkerType.Boss;
}
