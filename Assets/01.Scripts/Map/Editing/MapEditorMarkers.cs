using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 맵 에디터 표시·광석 그림 — 칸 위에 종류별 기호. 슬롯(<see cref="ArtSlotTableSO"/> <c>MapMarker_*</c>)에 그림이 있으면 스프라이트, 없으면 임시 도형(정점 색 메시 하나).
/// 적 수 2 이상 = "×N" 글자, 보스 = 바깥 고리. 칸이 바뀌면(<see cref="MapEditorController.OnCellsChangedEvent"/>) 다음 LateUpdate에 통째로 다시 만든다(표시·광석 각 최대 <see cref="MapFile.MaxSpots"/>개라 싸다).
/// </summary>
public class MapEditorMarkers : MonoBehaviour
{
    public const string SlotSpawn = "MapMarker_Spawn";
    public const string SlotExtraction = "MapMarker_Extraction";
    public const string SlotStronghold = "MapMarker_Stronghold";
    public const string SlotInteract = "MapMarker_Interact";
    public const string SlotEnemy = "MapMarker_Enemy";
    public const string SlotSquad = "MapMarker_Squad";
    public const string SlotBoss = "MapMarker_Boss";
    public const string SlotCrate = "MapMarker_Crate";
    public const string SlotOre = "MapMarker_Ore";

    [SerializeField] private MapEditorController _controller;
    [SerializeField] private TMP_FontAsset _font;
    [Tooltip("Default는 배경(Background) 뒤라 안 보인다")]
    [SerializeField] private string _sortingLayer = "Effect_Front";
    [SerializeField] private int _sortingOrder = 90;
    [Tooltip("지금 층이 아니면 이 알파로 흐리게")]
    [SerializeField, Range(0f, 1f)] private float _dimAlpha = 0.45f;

    private static readonly Color Outline = new(0.05f, 0.05f, 0.07f, 0.9f);

    private Mesh _mesh;
    private Material _material;
    private bool _dirty = true;
    private MapLayerType _builtLayer = (MapLayerType)255;

    private readonly List<Vector3> _verts = new();
    private readonly List<Color> _colors = new();
    private readonly List<int> _indices = new();
    private readonly List<TextMeshPro> _labels = new();
    private readonly List<SpriteRenderer> _sprites = new();
    private int _labelsUsed, _spritesUsed;

    private void Awake()
    {
        _material = new Material(Shader.Find("Sprites/Default")) { name = "MapEditorMarkers" };
        _mesh = new Mesh { name = "MapEditorMarkers", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        var go = new GameObject("Shapes", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = _mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _material;
        r.sortingLayerName = _sortingLayer;
        r.sortingOrder = _sortingOrder;
    }

    private void OnEnable()
    {
        if (_controller != null) _controller.OnCellsChangedEvent += HandleCellsChanged;
        _dirty = true;
    }

    private void OnDisable()
    {
        if (_controller != null) _controller.OnCellsChangedEvent -= HandleCellsChanged;
    }

    private void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
    }

    private void HandleCellsChanged(RectInt rect) => _dirty = true;

    private void LateUpdate()
    {
        MapDocument doc = _controller != null ? _controller.Document : null;
        if (doc == null) return;
        if (!_dirty && _builtLayer == _controller.Layer) return;
        _dirty = false;
        _builtLayer = _controller.Layer;
        Rebuild(doc);
    }

    /// <summary>표시 수(검증용) — 마지막으로 그린 도형·스프라이트·글자.</summary>
    public int SpriteCount => _spritesUsed;
    public int LabelCount => _labelsUsed;
    public int ShapeVertexCount => _verts.Count;

    private void Rebuild(MapDocument doc)
    {
        _verts.Clear();
        _colors.Clear();
        _indices.Clear();
        _labelsUsed = 0;
        _spritesUsed = 0;

        float oreAlpha = _builtLayer == MapLayerType.Ore ? 1f : _dimAlpha;
        float markerAlpha = _builtLayer == MapLayerType.Marker ? 1f : Mathf.Max(_dimAlpha, 0.75f);

        doc.ForEachOre((cell, ore) =>
        {
            Color c = OreColor(ore);
            c.a = oreAlpha;
            Vector2 at = Center(cell);
            if (!TrySprite(SlotOre, at, 0.7f, c))
            {
                AddPolygon(at, 0.3f, 6, 0f, WithAlpha(Outline, oreAlpha));
                AddPolygon(at, 0.22f, 6, 0f, c);
            }
        });

        doc.ForEachMarker((cell, m) =>
        {
            Vector2 at = Center(cell);
            if (m.Kind == MapMarkerType.Enemy && m.Boss && !TrySprite(SlotBoss, at, 1.1f, WithAlpha(Color.white, markerAlpha)))
            {
                AddRing(at, 0.62f, 0.5f, 12, WithAlpha(new Color(0.85f, 0.25f, 1f), markerAlpha));
            }

            string slot = SlotOf(m);
            if (!TrySprite(slot, at, 0.9f, WithAlpha(Color.white, markerAlpha)))
            {
                ShapeOf(m, out int sides, out float rot, out Color color);
                AddPolygon(at, 0.46f, sides, rot, WithAlpha(Outline, markerAlpha));
                AddPolygon(at, 0.34f, sides, rot, WithAlpha(color, markerAlpha));
            }

            if (m.Kind == MapMarkerType.Enemy && m.Count > 1) Label(at + new Vector2(0.35f, -0.35f), "×" + m.Count, markerAlpha);
        });

        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_indices, 0);

        for (int i = _labelsUsed; i < _labels.Count; i++) _labels[i].gameObject.SetActive(false);
        for (int i = _spritesUsed; i < _sprites.Count; i++) _sprites[i].gameObject.SetActive(false);
    }

    public static string SlotOf(in MapMarker m) => m.Kind switch
    {
        MapMarkerType.Spawn => SlotSpawn,
        MapMarkerType.Extraction => SlotExtraction,
        MapMarkerType.Stronghold => SlotStronghold,
        MapMarkerType.Interact => SlotInteract,
        MapMarkerType.Enemy => string.IsNullOrEmpty(m.Squad) ? SlotEnemy : SlotSquad,
        MapMarkerType.Crate => SlotCrate,
        _ => null,
    };

    /// <summary>임시 도형 — 종류마다 모양·색이 달라 그림 없이도 구분된다. 미니맵 점 색도 이것.</summary>
    public static void ShapeOf(in MapMarker m, out int sides, out float rotation, out Color color)
    {
        switch (m.Kind)
        {
            case MapMarkerType.Spawn: sides = 3; rotation = 90f; color = new Color(0.35f, 0.95f, 0.45f); return;
            case MapMarkerType.Extraction: sides = 4; rotation = 0f; color = new Color(0.3f, 0.85f, 1f); return;
            case MapMarkerType.Stronghold: sides = 4; rotation = 45f; color = new Color(1f, 0.6f, 0.2f); return;
            case MapMarkerType.Interact: sides = 8; rotation = 22.5f; color = new Color(1f, 0.92f, 0.35f); return;
            case MapMarkerType.Crate: sides = 4; rotation = 45f; color = new Color(0.72f, 0.5f, 0.28f); return;
            case MapMarkerType.CoreSite: sides = 6; rotation = 0f; color = new Color(0.4f, 1f, 0.85f); return;
            case MapMarkerType.Enemy when !string.IsNullOrEmpty(m.Squad): sides = 3; rotation = -90f; color = new Color(1f, 0.35f, 0.55f); return;
            case MapMarkerType.Enemy: sides = 10; rotation = 0f; color = new Color(1f, 0.28f, 0.22f); return;
            default: sides = 4; rotation = 45f; color = Color.white; return;
        }
    }

    /// <summary>광석 색 — 재료에 지도 색이 없어 Id로 색조를 고른다(에디터 표시 전용, 같은 Id는 늘 같은 색).</summary>
    public static Color OreColor(uint ore) => Color.HSVToRGB(ore * 0.618034f % 1f, 0.6f, 1f);

    private static Vector2 Center(Vector2Int cell) => new(cell.x + 0.5f, cell.y + 0.5f);

    private static Color WithAlpha(Color c, float a) { c.a *= a; return c; }

    #region 그리기

    private void AddPolygon(Vector2 center, float radius, int sides, float rotationDeg, Color color)
    {
        int start = _verts.Count;
        _verts.Add(center);
        _colors.Add(color);
        for (int i = 0; i < sides; i++)
        {
            float a = (rotationDeg + 360f * i / sides) * Mathf.Deg2Rad;
            _verts.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            _colors.Add(color);
        }
        for (int i = 0; i < sides; i++)
        {
            _indices.Add(start);
            _indices.Add(start + 1 + (i + 1) % sides);
            _indices.Add(start + 1 + i);
        }
    }

    private void AddRing(Vector2 center, float outer, float inner, int sides, Color color)
    {
        int start = _verts.Count;
        for (int i = 0; i < sides; i++)
        {
            float a = 360f * i / sides * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            _verts.Add(center + dir * outer);
            _verts.Add(center + dir * inner);
            _colors.Add(color);
            _colors.Add(color);
        }
        for (int i = 0; i < sides; i++)
        {
            int o0 = start + i * 2, i0 = o0 + 1;
            int o1 = start + (i + 1) % sides * 2, i1 = o1 + 1;
            _indices.Add(o0); _indices.Add(i0); _indices.Add(o1);
            _indices.Add(o1); _indices.Add(i0); _indices.Add(i1);
        }
    }

    private bool TrySprite(string slot, Vector2 at, float size, Color tint)
    {
        Sprite art = ArtSlotTableSO.GetArt(slot);
        if (art == null) return false;

        if (_spritesUsed == _sprites.Count)
        {
            var go = new GameObject("Sprite");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = _sortingLayer;
            sr.sortingOrder = _sortingOrder;
            _sprites.Add(sr);
        }

        SpriteRenderer r = _sprites[_spritesUsed++];
        r.gameObject.SetActive(true);
        r.sprite = art;
        r.color = tint;
        r.transform.localPosition = at;
        float extent = Mathf.Max(art.bounds.size.x, art.bounds.size.y);
        r.transform.localScale = Vector3.one * (extent > 0f ? size / extent : 1f);
        return true;
    }

    private void Label(Vector2 at, string text, float alpha)
    {
        if (_labelsUsed == _labels.Count)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMeshPro>();
            if (_font != null) t.font = _font;
            t.fontSize = 6f;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.outlineWidth = 0.25f;
            t.outlineColor = Color.black;
            t.rectTransform.sizeDelta = new Vector2(2f, 1f);
            t.sortingLayerID = SortingLayer.NameToID(_sortingLayer);
            t.sortingOrder = _sortingOrder + 2;
            _labels.Add(t);
        }

        TextMeshPro label = _labels[_labelsUsed++];
        label.gameObject.SetActive(true);
        label.text = text;
        label.color = new Color(1f, 1f, 1f, alpha);
        label.transform.localPosition = at;
    }

    #endregion
}
