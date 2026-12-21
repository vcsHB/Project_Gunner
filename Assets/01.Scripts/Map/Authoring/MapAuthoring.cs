using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 맵을 그리는 프리팹(<c>03.Prefabs/Map/</c>)의 루트. 층 셋 — 지형·자원·표시.
/// 인스펙터의 "굽기"나 <c>Tools/Map/Bake</c>가 <see cref="Output"/>에 쓴다. <b>게임에는 놓지 않는다.</b>
/// </summary>
[RequireComponent(typeof(Grid))]
public class MapAuthoring : MonoBehaviour
{
    [SerializeField] private string _displayName;
    [SerializeField] private Tilemap _terrain;
    [SerializeField] private Tilemap _resources;
    [SerializeField] private Tilemap _markers;
    [SerializeField] private MapDataSO _output;

    public string DisplayName => _displayName;
    public Tilemap Terrain => _terrain;
    public Tilemap Resources => _resources;
    public Tilemap Markers => _markers;
    public MapDataSO Output => _output;
}
