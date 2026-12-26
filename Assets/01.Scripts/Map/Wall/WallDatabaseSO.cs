using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 벽 모양 전부. <c>Resources/Map/WallDatabase</c> 하나. 맵 벽 칸의 모양 바이트 → <see cref="WallDefSO"/>.
/// Id: <see cref="DefaultOuterId"/> 0 = 기본 외벽, <see cref="DefaultWeakId"/> 1 = 기본 약한 벽. 목록의 나머지는 <see cref="_nextId"/>에서(줄지 않는다 — 지운 Id 재사용 금지).
/// 모르는 Id·칸 판정과 다른 모양 = 그 판정의 기본으로(<see cref="Resolve"/>). 벽 아닌 칸의 모양 바이트는 0(뜻 없음).
/// </summary>
[CreateAssetMenu(menuName = "SO/Map/Wall Database")]
public class WallDatabaseSO : ScriptableObject
{
    public const string ResourcePath = "Map/WallDatabase";
    public const byte DefaultOuterId = 0;
    public const byte DefaultWeakId = 1;

    [Tooltip("Id 0 — 판정 OuterWall. 벽 층 없는 맵의 외벽.")]
    [SerializeField] private WallDefSO _defaultOuter;

    [Tooltip("Id 1 — 판정 WeakWall. 벽 층 없는 맵의 약한 벽.")]
    [SerializeField] private WallDefSO _defaultWeak;

    [SerializeField] private List<WallDefSO> _walls = new();

    [Tooltip("다음에 줄 Id. 줄이지 않는다.")]
    [SerializeField, Min(2)] private int _nextId = 2;

    private WallDefSO[] _byId;

    public WallDefSO DefaultOuter => _defaultOuter;
    public WallDefSO DefaultWeak => _defaultWeak;
    public IReadOnlyList<WallDefSO> Walls => _walls;

    private static WallDatabaseSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static WallDatabaseSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<WallDatabaseSO>(ResourcePath);

    /// <summary>벽 판정(OuterWall·WeakWall)인가 — 모양 바이트가 뜻 있는 칸.</summary>
    public static bool IsStyled(TerrainType t) => t == TerrainType.OuterWall || t == TerrainType.WeakWall;

    /// <summary>판정의 기본 모양 Id. 벽 아닌 지형 = 0(뜻 없음).</summary>
    public static byte DefaultIdFor(TerrainType t) => t == TerrainType.WeakWall ? DefaultWeakId : DefaultOuterId;

    /// <summary>표 없이도 — 칸에 넣을 모양 Id. 벽 아닌 칸 0, 모르는 Id·판정 다른 Id는 판정 기본.</summary>
    public static byte ResolveId(WallDatabaseSO db, byte id, TerrainType terrain)
    {
        if (!IsStyled(terrain)) return 0;
        if (db == null) return DefaultIdFor(terrain);
        WallDefSO def = db.Find(id);
        return def != null && def.Terrain == terrain ? id : DefaultIdFor(terrain);
    }

    /// <summary>Id의 모양(기본 둘 포함). 모르는 Id = null.</summary>
    public WallDefSO Find(byte id)
    {
        if (_byId == null) BuildLookup();
        return _byId[id];
    }

    /// <summary>칸 판정에 맞는 모양 — 모르는 Id·판정 다른 Id = 판정 기본. 벽 아닌 지형 = null.</summary>
    public WallDefSO Resolve(byte id, TerrainType terrain)
    {
        if (!IsStyled(terrain)) return null;
        WallDefSO def = Find(id);
        return def != null && def.Terrain == terrain ? def : DefaultFor(terrain);
    }

    public WallDefSO DefaultFor(TerrainType terrain) => terrain == TerrainType.WeakWall ? _defaultWeak : _defaultOuter;

    /// <summary>이름 키로 — 맵 파일 읽기용. 없으면 null.</summary>
    public WallDefSO FindByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (_defaultOuter != null && _defaultOuter.Key == key) return _defaultOuter;
        if (_defaultWeak != null && _defaultWeak.Key == key) return _defaultWeak;
        for (int i = 0; i < _walls.Count; i++)
            if (_walls[i] != null && _walls[i].Key == key) return _walls[i];
        return null;
    }

    private void BuildLookup()
    {
        _byId = new WallDefSO[256];
        _byId[DefaultOuterId] = _defaultOuter;
        _byId[DefaultWeakId] = _defaultWeak;
        for (int i = 0; i < _walls.Count; i++)
        {
            WallDefSO w = _walls[i];
            if (w != null && w.Id > DefaultWeakId && _byId[w.Id] == null) _byId[w.Id] = w;
        }
    }

    private void OnEnable() => _byId = null;

#if UNITY_EDITOR
    private void OnValidate()
    {
        _byId = null;
        if (_defaultOuter != null && _defaultOuter.Terrain != TerrainType.OuterWall) Debug.LogWarning($"[WallDatabase] 기본 외벽 {_defaultOuter.name}의 판정이 OuterWall이 아니다", this);
        if (_defaultWeak != null && _defaultWeak.Terrain != TerrainType.WeakWall) Debug.LogWarning($"[WallDatabase] 기본 약한 벽 {_defaultWeak.name}의 판정이 WeakWall이 아니다", this);
        ReconcileIds(w => UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(w)));
    }

    /// <summary>Id 정리(에디터) — 바닥 표와 같은 규칙(<see cref="FloorDatabaseSO.ReconcileIds"/>), 고정 Id가 0·1 둘.</summary>
    public void ReconcileIds(System.Func<WallDefSO, string> guidOf)
    {
        _byId = null;
        MapDefIds.Reconcile(new[] { _defaultOuter, _defaultWeak }, _walls, ref _nextId, guidOf, this, "WallDatabase");
    }
#endif
}
