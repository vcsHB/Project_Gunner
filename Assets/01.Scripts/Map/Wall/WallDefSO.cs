using System;
using UnityEngine;

/// <summary>
/// 벽 모양 하나 — 그림만. 판정은 <see cref="Terrain"/>(외벽·약한 벽 중 하나)의 <see cref="TerrainType"/> 그대로 — 모양은 "어느 판정을 따르는가"만 고른다.
/// 맵 데이터는 벽 칸마다 <see cref="Id"/> 바이트. 새 벽 = 이 에셋 하나 만들어 <see cref="WallDatabaseSO"/> 목록에 넣기(Id는 표가 커서에서 준다). <b>Id 재사용·변경 금지.</b>
/// <see cref="Key"/> = 맵 파일 형식에서 쓸 이름 키(바꾸지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Wall_", menuName = "SO/Map/Wall Def")]
public class WallDefSO : ScriptableObject, IMapDefId
{
    [Tooltip("맵 칸 바이트. 0 = 기본 외벽, 1 = 기본 약한 벽(모르는 Id·판정이 다른 Id도 이 둘로 그린다). 표가 준다 — 손으로 바꾸지 않는다.")]
    [SerializeField, ReadOnly] private byte _id;

    [Tooltip("Id를 받을 때의 이 에셋 GUID. 실제 GUID와 다르면 복제본(Ctrl+D) — 표가 새 Id를 준다.")]
    [SerializeField, HideInInspector] private string _idGuid;

    [Tooltip("이름 키(영문, 맵 파일용). 바꾸지 않는다.")]
    [SerializeField] private string _key;

    [SerializeField] private string _displayName;

    [Tooltip("판정 — 외벽(안 부서짐) 또는 약한 벽(드릴). 그 밖의 값은 외벽으로 읽는다.")]
    [SerializeField] private TerrainType _terrain = TerrainType.OuterWall;

    [Tooltip("그림. 비우면 지형 묶음(MapTileSetSO)의 판정 지형 스프라이트에 색만 곱한다. 넣으면 Floor 스프라이트와 같은 크기·Full Rect여야 한다(FloorAtlas가 텍스처 배열로 복사) — 아니면 경고 후 무시.")]
    [SerializeField] private Sprite[] _sprites = Array.Empty<Sprite>();

    [Tooltip("스프라이트에 곱하는 색(임시 그림). 아트 슬롯 Wall_<키>.")]
    [SerializeField] private Color _tint = Color.white;

    [Tooltip("칸마다 밝기를 이만큼 ± 흔든다(칸 좌표 해시).")]
    [SerializeField, Range(0f, 0.3f)] private float _noise;

    [Tooltip("미니맵 색.")]
    [SerializeField] private Color _mapColor = Color.gray;

    public byte Id => _id;
    public string Key => _key;
    public string DisplayName => _displayName;

    /// <summary>판정 지형 — 늘 OuterWall 또는 WeakWall.</summary>
    public TerrainType Terrain => _terrain == TerrainType.WeakWall ? TerrainType.WeakWall : TerrainType.OuterWall;

    public Sprite[] Sprites => _sprites;
    public Color Tint => _tint;
    public float Noise => _noise;
    public Color MapColor => _mapColor;

#if UNITY_EDITOR
    string IMapDefId.IdGuid => _idGuid;

    void IMapDefId.AssignId(byte id, string guid)
    {
        _id = id;
        _idGuid = guid;
    }

    void IMapDefId.RecordGuid(string guid) => _idGuid = guid;

    private void OnValidate()
    {
        if (_terrain != TerrainType.OuterWall && _terrain != TerrainType.WeakWall)
        {
            Debug.LogWarning($"[WallDef] {name}: 판정은 외벽·약한 벽만 — {_terrain} → OuterWall", this);
            _terrain = TerrainType.OuterWall;
        }
    }
#endif
}
