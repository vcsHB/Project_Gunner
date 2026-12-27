using System;
using UnityEngine;

/// <summary>
/// 바닥 종류 하나 — 그림만(판정 없음, 판정은 <see cref="TerrainType"/>). 맵 데이터는 <see cref="Id"/> 바이트를 칸마다 담는다.
/// 새 바닥 = 이 에셋 하나 만들어 <see cref="FloorDatabaseSO"/> 목록에 넣기(Id는 표가 커서에서 준다). <b>Id 재사용·변경 금지.</b>
/// <see cref="Key"/> = 맵 파일 형식에서 쓸 이름 키(바꾸지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Floor_", menuName = "SO/Map/Floor Def")]
public class FloorDefSO : ScriptableObject, IMapDefId
{
    [Tooltip("맵 칸 바이트. 0 = 기본 바닥(모르는 Id도 이걸로 그린다). 표가 준다 — 손으로 바꾸지 않는다.")]
    [SerializeField, ReadOnly] private byte _id;

    [Tooltip("Id를 받을 때의 이 에셋 GUID. 실제 GUID와 다르면 복제본(Ctrl+D) — 표가 새 Id를 준다.")]
    [SerializeField, HideInInspector] private string _idGuid;

    [Tooltip("이름 키(영문, 맵 파일용). 바꾸지 않는다.")]
    [SerializeField] private string _key;

    [SerializeField] private string _displayName;

    [Tooltip("그림. 비우면 지형 묶음(MapTileSetSO)의 Floor 스프라이트에 색만 곱한다. 넣으면 Floor 스프라이트와 같은 크기(칸 하나 px)·같은 텍스처 형식이어야 한다(FloorAtlas가 텍스처 배열로 복사) — 아니면 경고 후 무시. 텍스처는 달라도 된다.")]
    [SerializeField] private Sprite[] _sprites = Array.Empty<Sprite>();

    [Tooltip("테두리 판(선택). 넣으면 이 바닥은 테두리 바닥 — 이웃 8칸이 같은 바닥인지로 조각을 고르고(FloorBorder), 경계를 흐리지 않는다. _sprites는 안 쓴다.\n" +
             "시트 한 장 = 칸 3×2(16px 칸이면 48×32): 윗줄 [판 왼쪽 위][판 오른쪽 위][안쪽 모서리], 아랫줄 [판 왼쪽 아래][판 오른쪽 아래][빈칸]. Full Rect. 크기가 안 맞으면 경고 후 보통 바닥.")]
    [SerializeField] private Sprite _borderSheet;

    [Tooltip("스프라이트에 곱하는 색(임시 그림). 아트 슬롯 Floor_<키>.")]
    [SerializeField] private Color _tint = Color.white;

    [Tooltip("칸마다 밝기를 이만큼 ± 흔든다(칸 좌표 해시 — 늘 같은 칸에 같은 값).")]
    [SerializeField, Range(0f, 0.3f)] private float _noise = 0.04f;

    [Tooltip("미니맵 색.")]
    [SerializeField] private Color _mapColor = Color.gray;

    public byte Id => _id;
    public string Key => _key;
    public string DisplayName => _displayName;
    public Sprite[] Sprites => _sprites;
    public Sprite BorderSheet => _borderSheet;
    public bool HasBorder => _borderSheet != null;
    public Color Tint => _tint;
    public float Noise => _noise;
    public Color MapColor => _mapColor;

#if UNITY_EDITOR
    string IMapDefId.IdGuid => _idGuid;

    /// <summary>표만 부른다(<see cref="MapDefIds"/>). guid = 지금 이 에셋의 GUID.</summary>
    void IMapDefId.AssignId(byte id, string guid)
    {
        _id = id;
        _idGuid = guid;
    }

    /// <summary>Id는 그대로, GUID만 적는다(GUID 기록 전 에셋).</summary>
    void IMapDefId.RecordGuid(string guid) => _idGuid = guid;
#endif
}
