using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 바닥 종류 전부. <c>Resources/Map/FloorDatabase</c> 하나. 맵 칸의 바닥 바이트 → <see cref="FloorDefSO"/>.
/// Id: <see cref="_default"/> = 0. 목록의 나머지는 Id 0이면 <see cref="_nextId"/>에서 받는다(커서는 줄지 않는다 — 지운 Id 재사용 금지).
/// 모르는 Id(지운 바닥·다른 판 맵) = 기본으로 그린다.
/// </summary>
[CreateAssetMenu(menuName = "SO/Map/Floor Database")]
public class FloorDatabaseSO : ScriptableObject
{
    public const string ResourcePath = "Map/FloorDatabase";

    [Tooltip("Id 0 — 바닥 층 없는 맵·모르는 Id도 이것.")]
    [SerializeField] private FloorDefSO _default;

    [SerializeField] private List<FloorDefSO> _floors = new();

    [Tooltip("다음에 줄 Id. 줄이지 않는다.")]
    [SerializeField, Min(1)] private int _nextId = 1;

    private FloorDefSO[] _byId;

    public FloorDefSO Default => _default;
    public IReadOnlyList<FloorDefSO> Floors => _floors;

    private static FloorDatabaseSO s_instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_instance = null;

    public static FloorDatabaseSO Instance => s_instance != null ? s_instance : s_instance = Resources.Load<FloorDatabaseSO>(ResourcePath);

    /// <summary>Id의 바닥. 모르는 Id = 기본. 표가 없으면 null.</summary>
    public FloorDefSO Find(byte id)
    {
        if (_byId == null) BuildLookup();
        return _byId[id] != null ? _byId[id] : _default;
    }

    /// <summary>이름 키로 — 맵 파일 읽기용. 없으면 null.</summary>
    public FloorDefSO FindByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (_default != null && _default.Key == key) return _default;
        for (int i = 0; i < _floors.Count; i++)
            if (_floors[i] != null && _floors[i].Key == key) return _floors[i];
        return null;
    }

    private void BuildLookup()
    {
        _byId = new FloorDefSO[256];
        for (int i = 0; i < _floors.Count; i++)
        {
            FloorDefSO f = _floors[i];
            if (f != null && f.Id != 0 && _byId[f.Id] == null) _byId[f.Id] = f;
        }
    }

    private void OnEnable() => _byId = null;

#if UNITY_EDITOR
    private void OnValidate()
    {
        _byId = null;
        ReconcileIds(f => UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(f)));
    }

    /// <summary>
    /// Id 정리(에디터). 복제본 = 적어 둔 GUID ≠ 실제 GUID(Ctrl+D는 GUID 기록까지 복사된다) <b>이고</b> 같은 Id가 목록에 또 있음 → 목록 순서와 상관없이 복제본만 커서에서 새 Id. 원본 Id는 안 바뀐다.
    /// GUID만 다르고 Id가 안 겹치면(원본 .meta 재생성) Id 그대로 GUID만 다시 적는다.
    /// GUID 기록이 없는 항목(옛 에셋·메모리 인스턴스)끼리 Id가 겹치면 목록 앞쪽이 유지. Id 0 항목도 새 Id. 커서는 목록 최대 Id + 1 아래로 안 내려간다.
    /// 한계: 원본 .meta 재생성과 복제가 동시면(둘 다 GUID 불일치) 원본·복제본을 못 가린다 — 목록 앞쪽이 Id를 지킨다.
    /// <paramref name="guidOf"/> = 에셋 GUID(에셋 아니면 빈 문자열). 테스트가 대신 넣는다.
    /// </summary>
    public void ReconcileIds(System.Func<FloorDefSO, string> guidOf)
    {
        _byId = null;
        if (_default != null)
        {
            if (_default.Id != 0) Debug.LogWarning($"[FloorDatabase] 기본 바닥 {_default.name}의 Id가 0이 아니다({_default.Id})", this);
            string g = guidOf(_default);
            if (!string.IsNullOrEmpty(g) && _default.IdGuid != g) { _default.RecordGuid(g); UnityEditor.EditorUtility.SetDirty(_default); }
        }

        int max = 0;
        foreach (FloorDefSO f in _floors)
            if (f != null && f != _default && f.Id > max) max = f.Id;
        if (_nextId <= max) { _nextId = max + 1; UnityEditor.EditorUtility.SetDirty(this); }

        // 1) GUID가 맞는(또는 기록 없는) 항목이 먼저 자기 Id를 잡는다 — GUID 다른 쪽은 앞에 있어도 미룸
        HashSet<byte> seen = new() { 0 };
        HashSet<FloorDefSO> visited = new();
        List<FloorDefSO> mismatched = new();
        List<FloorDefSO> pending = new();
        foreach (FloorDefSO f in _floors)
        {
            if (f == null || f == _default || !visited.Add(f)) continue;
            string actual = guidOf(f) ?? string.Empty;
            if (!string.IsNullOrEmpty(f.IdGuid) && actual.Length > 0 && f.IdGuid != actual) { mismatched.Add(f); continue; }
            if (f.Id != 0 && seen.Add(f.Id))
            {
                if (actual.Length > 0 && f.IdGuid != actual) { f.RecordGuid(actual); UnityEditor.EditorUtility.SetDirty(f); }
                continue;
            }
            pending.Add(f);
        }

        // 1b) GUID가 다른 쪽: 같은 Id가 이미 있으면 복제본 → 새 Id. 안 겹치면(.meta 재생성 등) Id 그대로 GUID만 다시 적는다
        foreach (FloorDefSO f in mismatched)
        {
            if (f.Id != 0 && seen.Add(f.Id))
            {
                f.RecordGuid(guidOf(f));
                UnityEditor.EditorUtility.SetDirty(f);
                continue;
            }
            pending.Add(f);
        }

        // 2) 복제본·새 항목·겹친 것에 커서 Id
        foreach (FloorDefSO f in pending)
        {
            if (_nextId > byte.MaxValue) { Debug.LogError($"[FloorDatabase] Id 255까지 다 썼다 — {f.name}에 줄 수 없다", this); continue; }
            if (f.Id != 0) Debug.LogWarning($"[FloorDatabase] 바닥 Id {f.Id}가 겹친다(복제본) — {f.name}에 새 Id {_nextId}", f);
            f.AssignId((byte)_nextId++, guidOf(f) ?? string.Empty);
            seen.Add(f.Id);
            UnityEditor.EditorUtility.SetDirty(f);
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif
}
