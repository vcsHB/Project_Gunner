using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 자원 블록을 흩어 놓는다. 씬에 하나(필드·주둔지 각각).
///
/// <b>시드</b>로 정한다 — 같은 시드면 같은 자리, 같은 양. 개수는 시드에 따라 조금씩 다르고(<see cref="_countVariance"/>),
/// <b>종류별 비율은 무게(<see cref="Entry.weight"/>)로 일정</b>하다(2026-11-27 결정).
///
/// | | 시드 | 캔 상태 |
/// |---|---|---|
/// | 주둔지(<see cref="_persistInProfile"/>) | 판 밖 상태의 주둔지 시드 — 늘 같은 배치 | 판 밖 상태에 남는다 — 다시 와도 캔 블록은 잔해 |
/// | 필드 | 그 판의 월드 시드(<see cref="GameRandom.World"/>) — 판마다 다름 | 판과 함께 사라진다 |
///
/// 맵 생성(M6)이 생기면 이 자리를 맵 생성기가 대신한다 — 같은 시드 규칙으로.
/// </summary>
public class ResourceFieldGenerator : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public MaterialDataSO ore;

        [Tooltip("비율. 무게의 합에 대한 몫만큼 블록이 생긴다.")]
        [Min(0f)] public float weight = 1f;

        [Tooltip("블록 하나에 든 개수 범위.")]
        public Vector2Int amount = new(4, 8);

        [Tooltip("하나를 캐는 데 드는 양. 도구의 초당 캐는 양으로 나눈 만큼 걸린다.")]
        [Min(0.01f)] public float hardness = 1f;

        public Color color = Color.white;
    }

    [SerializeField] private ResourceNode _prefab;
    [SerializeField] private List<Entry> _entries = new();

    [Header("개수")]
    [SerializeField, Min(0)] private int _baseCount = 20;

    [Tooltip("시드에 따라 ±이만큼 달라진다.")]
    [SerializeField, Min(0)] private int _countVariance = 4;

    [Header("자리")]
    [Tooltip("흩어 놓을 영역(이 오브젝트 기준, 가로·세로).")]
    [SerializeField] private Vector2 _area = new(40f, 30f);

    [SerializeField, Min(0.5f)] private float _minSpacing = 2f;

    [Tooltip("이 둘레는 비워 둔다(건물·출격구·도착 지점).")]
    [SerializeField] private List<Transform> _keepClear = new();

    [SerializeField, Min(0f)] private float _keepClearRadius = 4f;

    [Header("저장")]
    [Tooltip("주둔지 — 판 밖 상태의 시드를 쓰고, 캔 상태를 판 밖 상태에 남긴다.")]
    [SerializeField] private bool _persistInProfile;

    private readonly List<ResourceNode> _nodes = new();

    public IReadOnlyList<ResourceNode> Nodes => _nodes;

    // 필드는 기체가 씬에 들어올 때(sceneLoaded) 월드 시드를 다시 정한다. Start는 그 뒤라 그 판의 시드를 쓴다.
    private void Start() => Generate();

    private void Generate()
    {
        if (_prefab == null || _entries.Count == 0) return;

        PlayerProfile profile = PlayerPilot.Local != null ? PlayerPilot.Local.Profile : null;
        bool persist = _persistInProfile && profile != null;

        int seed = persist ? profile.GarrisonSeed : GameRandom.World.Range(int.MinValue, int.MaxValue);
        SeededRandomSource random = new(seed);

        int total = Mathf.Max(0, _baseCount + random.Range(-_countVariance, _countVariance + 1));
        int[] counts = Distribute(total);

        int index = 0;
        for (int e = 0; e < _entries.Count; e++)
        {
            Entry entry = _entries[e];
            if (entry.ore == null) continue;

            for (int k = 0; k < counts[e]; k++, index++)
            {
                if (!TryPickPosition(random, out Vector2 position)) continue;

                int amount = random.Range(Mathf.Min(entry.amount.x, entry.amount.y), Mathf.Max(entry.amount.x, entry.amount.y) + 1);
                int remaining = amount;

                if (persist && profile.GarrisonNodes.TryGetValue(index, out int saved))
                    remaining = saved;

                ResourceNode node = Instantiate(_prefab, position, Quaternion.identity, transform);
                node.name = $"Node_{entry.ore.EditorName}_{index}";
                node.Setup(entry.ore, amount, remaining, entry.hardness, entry.color);
                _nodes.Add(node);

                if (persist)
                {
                    int key = index;
                    node.OnRemainingChangedEvent += left => profile.GarrisonNodes[key] = left;
                }
            }
        }
    }

    /// <summary>개수를 무게대로 나눈다. 큰 나머지부터 하나씩 더 준다 — 합이 정확히 맞고 비율이 일정하다.</summary>
    private int[] Distribute(int total)
    {
        int[] counts = new int[_entries.Count];
        float sum = 0f;

        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i].ore != null) sum += _entries[i].weight;

        if (sum <= 0f) return counts;

        float[] remainders = new float[_entries.Count];
        int given = 0;

        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].ore == null) continue;

            float exact = total * _entries[i].weight / sum;
            counts[i] = Mathf.FloorToInt(exact);
            remainders[i] = exact - counts[i];
            given += counts[i];
        }

        for (; given < total; given++)
        {
            int best = -1;
            for (int i = 0; i < remainders.Length; i++)
                if (_entries[i].ore != null && (best < 0 || remainders[i] > remainders[best])) best = i;

            if (best < 0) break;

            counts[best]++;
            remainders[best] = -1f;
        }

        return counts;
    }

    private bool TryPickPosition(IRandomSource random, out Vector2 position)
    {
        Vector2 center = transform.position;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            position = center + new Vector2(random.Range(-_area.x, _area.x) * 0.5f, random.Range(-_area.y, _area.y) * 0.5f);
            if (IsClear(position)) return true;
        }

        position = default;
        return false;
    }

    private bool IsClear(Vector2 position)
    {
        for (int i = 0; i < _nodes.Count; i++)
            if (((Vector2)_nodes[i].transform.position - position).sqrMagnitude < _minSpacing * _minSpacing) return false;

        for (int i = 0; i < _keepClear.Count; i++)
            if (_keepClear[i] != null && ((Vector2)_keepClear[i].position - position).sqrMagnitude < _keepClearRadius * _keepClearRadius) return false;

        return true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.75f, 0.3f, 0.5f);
        Gizmos.DrawWireCube(transform.position, _area);
    }
#endif
}
