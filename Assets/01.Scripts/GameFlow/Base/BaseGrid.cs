using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 씬의 격자. 기지 씬에 하나 — 이 오브젝트 위치가 격자의 <b>가운데</b>다.
/// 칸 데이터는 <see cref="BuildGrid"/>(int 배열). 이 컴포넌트는 크기·비워 둘 자리를 들고, 처음 쓸 때 격자를 만든다.
///
/// 처음 쓸 때(<see cref="Grid"/>) 만드는 이유 — 자원 블록 생성기·건물 배치가 Awake 순서와 무관하게 같은 격자를 받게.
/// 순서: 비워 둘 자리 → 자원 블록(<see cref="ResourceFieldGenerator"/>, 시드로 늘 같은 칸) → 건물(<see cref="BaseBuilder"/>).
/// </summary>
public class BaseGrid : MonoBehaviour
{
    public static BaseGrid Current { get; private set; }

    [Tooltip("칸 수(가로·세로).")]
    [SerializeField] private Vector2Int _size = new(50, 36);

    [SerializeField, Min(0.25f)] private float _cellSize = 1f;

    [Tooltip("이 둘레의 칸은 비워 둔다(출격구·도착 지점·조립기).")]
    [SerializeField] private List<Transform> _reserved = new();

    [SerializeField, Min(0f)] private float _reservedRadius = 3f;

    private BuildGrid _grid;

    public BuildGrid Grid
    {
        get
        {
            if (_grid == null) Build();
            return _grid;
        }
    }

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    private void Build()
    {
        Vector2 origin = (Vector2)transform.position - (Vector2)_size * (_cellSize * 0.5f);
        _grid = new BuildGrid(origin, _size.x, _size.y, _cellSize);

        for (int i = 0; i < _reserved.Count; i++)
            if (_reserved[i] != null) _grid.ReserveCircle(_reserved[i].position, _reservedRadius);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position;
        Vector3 extent = new(_size.x * _cellSize, _size.y * _cellSize, 0f);

        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Gizmos.DrawWireCube(center, extent);

        // 칸 선은 가로·세로 줄 수만큼만 — 칸마다 그리지 않는다.
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.12f);
        Vector3 min = center - extent * 0.5f;
        for (int x = 1; x < _size.x; x++)
            Gizmos.DrawLine(min + new Vector3(x * _cellSize, 0f), min + new Vector3(x * _cellSize, extent.y));
        for (int y = 1; y < _size.y; y++)
            Gizmos.DrawLine(min + new Vector3(0f, y * _cellSize), min + new Vector3(extent.x, y * _cellSize));

        if (_grid == null) return;

        // 플레이 중 — 주인 있는 칸을 칠한다.
        for (int y = 0; y < _grid.Height; y++)
        for (int x = 0; x < _grid.Width; x++)
        {
            int owner = _grid[new Vector2Int(x, y)];
            if (owner == BuildGrid.Empty) continue;

            Gizmos.color = owner == BuildGrid.Reserved ? new Color(1f, 0.3f, 0.3f, 0.25f)
                : owner > 0 ? new Color(0.3f, 1f, 0.4f, 0.3f)
                : new Color(1f, 0.8f, 0.3f, 0.3f);
            Gizmos.DrawCube(_grid.FootprintCenter(new Vector2Int(x, y), 1), Vector3.one * (_cellSize * 0.9f));
        }
    }
#endif
}
