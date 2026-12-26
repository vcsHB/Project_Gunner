using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 행성 지도의 지역 하나. 출격 지도(<see cref="PanelPlanetMap"/>)가 그리고, 고르면 그 맵(<see cref="Map"/>)으로 나간다.
/// <b>Id는 1부터, 재사용 금지</b>(RULES 식별자) — 탐사 기록·의뢰가 Id로 가리킨다. 목록 = <see cref="RegionDatabaseSO"/>.
/// 맵이 없으면 잠긴 지역("미탐사")으로 그려진다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Map/Region")]
public class RegionDataSO : ScriptableObject
{
    [SerializeField, Min(1)] private int _id = 1;
    [SerializeField] private string _nameKey;
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;

    [Tooltip("이 지역의 맵 파일 이름(StreamingAssets/Maps/<이름>.gmap, 확장자 없이). 비거나 못 읽으면 잠긴 지역.")]
    [SerializeField] private string _mapFile;

    [Header("행성 위 자리")]
    [Tooltip("위도·경도(도). 지역 모양은 이 점에서 자란다.")]
    [SerializeField] private Vector2 _latLon;

    [Tooltip("자라는 무게 — 클수록 넓다.")]
    [SerializeField, Min(0.1f)] private float _size = 1f;

    [SerializeField] private Color _color = new(0.45f, 0.5f, 0.42f, 1f);

    [Header("위협")]
    [Tooltip("이 지역이 오를 수 있는 위협 상한(1~3). 대형 프로젝트가 올린다.")]
    [SerializeField, Range(1, RegionThreat.RegionMax)] private int _maxThreat = RegionThreat.RegionMax;

    [Tooltip("표시용 — 나오는 특수 부품 계열.")]
    [SerializeField] private List<SalvageFamilyType> _salvageFamilies = new();

    public int Id => _id;
    public string DisplayName => Localization.Get(_nameKey, string.IsNullOrEmpty(_displayName) ? name : _displayName);
    public string Description => string.IsNullOrEmpty(_nameKey) ? _description : Localization.Get(_nameKey + ".desc", _description);
    /// <summary>내장 맵 파일 이름(확장자 없이).</summary>
    public string MapFileName => _mapFile;
    /// <summary>지역 맵 — 내장 파일을 처음 볼 때 읽어 검사까지(<see cref="SortieMap.BuiltIn"/>, 캐시). 못 읽거나 검사 오류면 null. 무겁다 — 열렸는지는 <see cref="HasMap"/>.</summary>
    public MapDataSO Map => SortieMap.BuiltIn(_mapFile);
    /// <summary>출격할 수 있다 — 맵이 있고, 전진 게이트로 잠겼으면 밝혔다.</summary>
    public bool IsOpen => HasMap && ProjectService.IsReachable(_id);
    /// <summary>맵 파일이 있어 보인다(머리만, <see cref="SortieMap.HasBuiltIn"/>). 전체 읽기가 실패하면 그때부터 false.</summary>
    public bool HasMap => SortieMap.HasBuiltIn(_mapFile);
    public Vector2 LatLon => _latLon;
    public float Size => _size;
    public Color Color => _color;
    public int MaxThreat => _maxThreat;
    public IReadOnlyList<SalvageFamilyType> SalvageFamilies => _salvageFamilies;

    /// <summary>행성 위 방향(단위 벡터). 위도 = y, 경도 = x→z.</summary>
    public Vector3 Direction
    {
        get
        {
            float lat = _latLon.x * Mathf.Deg2Rad;
            float lon = _latLon.y * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
        }
    }
}
