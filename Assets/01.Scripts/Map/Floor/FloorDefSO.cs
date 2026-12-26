using System;
using UnityEngine;

/// <summary>
/// 바닥 종류 하나 — 그림만(판정 없음, 판정은 <see cref="TerrainType"/>). 맵 데이터는 <see cref="Id"/> 바이트를 칸마다 담는다.
/// 새 바닥 = 이 에셋 하나 만들어 <see cref="FloorDatabaseSO"/> 목록에 넣기(Id는 표가 커서에서 준다). <b>Id 재사용·변경 금지.</b>
/// <see cref="Key"/> = 맵 파일 형식에서 쓸 이름 키(바꾸지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Floor_", menuName = "SO/Map/Floor Def")]
public class FloorDefSO : ScriptableObject
{
    [Tooltip("맵 칸 바이트. 0 = 기본 바닥(모르는 Id도 이걸로 그린다). 표가 준다 — 손으로 바꾸지 않는다.")]
    [SerializeField, ReadOnly] private byte _id;

    [Tooltip("이름 키(영문, 맵 파일용). 바꾸지 않는다.")]
    [SerializeField] private string _key;

    [SerializeField] private string _displayName;

    [Tooltip("그림. 비우면 지형 묶음(MapTileSetSO)의 Floor 스프라이트에 색만 곱한다. 넣으면 지형 묶음과 같은 텍스처여야 한다(청크 메시 하나) — 아니면 무시.")]
    [SerializeField] private Sprite[] _sprites = Array.Empty<Sprite>();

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
    public Color Tint => _tint;
    public float Noise => _noise;
    public Color MapColor => _mapColor;

    /// <summary>칸 (x, y)에 곱할 색 — 색 × (1 ± 노이즈).</summary>
    public Color TintAt(int x, int y)
    {
        uint hash = (uint)(x * 83492791) ^ (uint)(y * 19349669);
        hash ^= hash >> 15;
        float jitter = 1f + _noise * ((hash & 1023u) / 511.5f - 1f);
        Color c = _tint * jitter;
        c.a = 1f;
        return c;
    }

    /// <summary>이 칸의 스프라이트. 없으면 null(지형 묶음 것을 쓴다).</summary>
    public Sprite Pick(int x, int y)
    {
        if (_sprites.Length == 0) return null;
        uint hash = (uint)(x * 73856093) ^ (uint)(y * 19349663);
        hash ^= hash >> 13;
        return _sprites[hash % (uint)_sprites.Length];
    }

#if UNITY_EDITOR
    /// <summary><see cref="FloorDatabaseSO"/>만 부른다.</summary>
    internal void AssignId(byte id) => _id = id;
#endif
}
