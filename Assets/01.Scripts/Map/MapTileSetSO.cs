using System;
using UnityEngine;

/// <summary>
/// 지형 그림. 스프라이트는 <b>한 텍스처</b>에서 가져온다(청크가 메시 하나). 아트 교체 = 여기 스프라이트만 바꾼다.
/// 여러 장이면 칸 좌표로 고른다 — 늘 같은 칸에 같은 그림.
/// </summary>
[CreateAssetMenu(fileName = "TileSet_", menuName = "SO/Map/Tile Set")]
public class MapTileSetSO : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public TerrainType terrain;
        public Sprite[] sprites = Array.Empty<Sprite>();
        [Tooltip("미니맵 색.")]
        public Color mapColor = Color.gray;
    }

    [SerializeField] private Material _material;
    [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

    [Tooltip("벽에 닿은 바닥 모서리의 밝기 — 벽이 솟아 보이게.")]
    [SerializeField, Range(0f, 1f)] private float _wallShade = 0.55f;

    public Material Material => _material;
    public float WallShade => _wallShade;

    public Texture Texture
    {
        get
        {
            for (int i = 0; i < _entries.Length; i++)
                if (_entries[i].sprites.Length > 0 && _entries[i].sprites[0] != null) return _entries[i].sprites[0].texture;
            return null;
        }
    }

    public Entry Find(TerrainType terrain)
    {
        for (int i = 0; i < _entries.Length; i++)
            if (_entries[i].terrain == terrain) return _entries[i];
        return null;
    }

    public Sprite Pick(TerrainType terrain, int x, int y)
    {
        Entry entry = Find(terrain);
        if (entry == null || entry.sprites.Length == 0) return null;

        uint hash = (uint)(x * 73856093) ^ (uint)(y * 19349663);
        hash ^= hash >> 13;
        return entry.sprites[hash % (uint)entry.sprites.Length];
    }
}
