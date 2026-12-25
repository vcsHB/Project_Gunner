using System;
using UnityEngine;

/// <summary>
/// 역할별 임시 표시 — 적 테두리(<see cref="HostileLook"/>의 HostileRim) 색과 굵기.
/// 그림이 오기 전까지 적끼리 구별하려고 쓴다. 그림이 생기면 <see cref="_enabled"/>를 끄거나 줄을 고친다.
/// Resources/<see cref="ResourcePath"/>. 없으면 모두 기본 테두리.
/// </summary>
[CreateAssetMenu(menuName = "SO/Enemy/RoleLook")]
public class EnemyRoleLookSO : ScriptableObject
{
    public const string ResourcePath = "EnemyRoleLookTable";

    [Serializable]
    public struct Entry
    {
        public EnemyRole role;
        public Color rimColor;
        [Tooltip("그림자보다 이만큼 크게(HostileLook 기본 1.25).")]
        [Min(1f)] public float rimScale;
    }

    [SerializeField] private bool _enabled = true;
    [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

    public bool TryGet(EnemyRole role, out Entry entry)
    {
        entry = default;
        if (!_enabled || role == EnemyRole.None || _entries == null) return false;

        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].role != role) continue;
            entry = _entries[i];
            return true;
        }

        return false;
    }

    private static EnemyRoleLookSO s_current;
    private static bool s_loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_current = null;
        s_loaded = false;
    }

    /// <summary>쓰는 표. 에셋이 없으면 null.</summary>
    public static EnemyRoleLookSO Current
    {
        get
        {
            if (s_loaded) return s_current;

            s_loaded = true;
            s_current = Resources.Load<EnemyRoleLookSO>(ResourcePath);
            return s_current;
        }
    }
}
