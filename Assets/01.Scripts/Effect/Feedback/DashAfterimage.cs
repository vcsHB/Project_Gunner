using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대시 잔상 — <see cref="PlayerMoveController.OnDashEvent"/>를 듣고 대시 동안 몇 번, 그 순간의 스프라이트를 복사해 남기고 흐려 없앤다.
/// 파츠는 조립 때 바뀌므로 찍을 때마다 렌더러를 다시 모은다. 그림자(<see cref="Shadow"/>) 밑은 뺀다.
/// 복사본 오브젝트는 이 컴포넌트가 들고 재사용한다(월드에 둔다 — 기체를 따라가지 않게).
/// </summary>
[RequireComponent(typeof(PlayerMoveController))]
public class DashAfterimage : MonoBehaviour
{
    [SerializeField, Min(1)] private int _count = 3;
    [Tooltip("잔상 사이 간격(초). 대시 0.15초에 3장이면 0.05.")]
    [SerializeField, Min(0.01f)] private float _interval = 0.05f;
    [SerializeField, Min(0.05f)] private float _fadeTime = 0.25f;
    [SerializeField] private Color _tint = new(0.45f, 0.9f, 1f, 0.55f);

    private sealed class Ghost
    {
        public GameObject root;
        public readonly List<SpriteRenderer> renderers = new();
        public float bornAt;
        public bool alive;
    }

    private PlayerMoveController _move;
    private readonly List<Ghost> _ghosts = new();
    private readonly List<SpriteRenderer> _scratch = new();
    private int _pending;
    private float _nextAt;

    private void Awake() => _move = GetComponent<PlayerMoveController>();

    private void OnEnable() { if (_move != null) _move.OnDashEvent += HandleDash; }

    private void OnDisable()
    {
        if (_move != null) _move.OnDashEvent -= HandleDash;
        _pending = 0;
        for (int i = 0; i < _ghosts.Count; i++) Hide(_ghosts[i]);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _ghosts.Count; i++)
            if (_ghosts[i].root != null) Destroy(_ghosts[i].root);
        _ghosts.Clear();
    }

    private void HandleDash(Vector2 direction)
    {
        _pending = _count;
        _nextAt = Time.time;
    }

    private void Update()
    {
        if (_pending > 0 && Time.time >= _nextAt)
        {
            Snapshot();
            _pending--;
            _nextAt = Time.time + _interval;
        }

        for (int i = 0; i < _ghosts.Count; i++)
        {
            Ghost g = _ghosts[i];
            if (!g.alive) continue;
            if (g.root == null) { g.alive = false; continue; } // 씬이 바뀌어 같이 사라졌다(기체는 넘어감)

            float t = (Time.time - g.bornAt) / _fadeTime;
            if (t >= 1f) { Hide(g); continue; }

            Color c = _tint;
            c.a *= 1f - t;
            for (int r = 0; r < g.renderers.Count; r++) g.renderers[r].color = c;
        }
    }

    private void Snapshot()
    {
        _scratch.Clear();
        GetComponentsInChildren(false, _scratch);

        Ghost ghost = Take();
        int used = 0;
        for (int i = 0; i < _scratch.Count; i++)
        {
            SpriteRenderer src = _scratch[i];
            if (src.sprite == null || !src.enabled || src.GetComponentInParent<Shadow>() != null) continue;

            SpriteRenderer dst = used < ghost.renderers.Count ? ghost.renderers[used] : NewRenderer(ghost);
            used++;

            Transform t = dst.transform;
            t.SetPositionAndRotation(src.transform.position, src.transform.rotation);
            t.localScale = src.transform.lossyScale;
            ArtSlotSprite.CopyShape(src, dst); // 그림 + Sliced 크기
            dst.flipX = src.flipX;
            dst.flipY = src.flipY;
            dst.sortingLayerID = src.sortingLayerID;
            dst.sortingOrder = src.sortingOrder - 1;
            dst.color = _tint;
            dst.gameObject.SetActive(true);
        }

        for (int i = used; i < ghost.renderers.Count; i++) ghost.renderers[i].gameObject.SetActive(false);

        ghost.root.SetActive(true);
        ghost.bornAt = Time.time;
        ghost.alive = true;
    }

    private Ghost Take()
    {
        _ghosts.RemoveAll(g => g.root == null);
        for (int i = 0; i < _ghosts.Count; i++)
            if (!_ghosts[i].alive) return _ghosts[i];

        var ghost = new Ghost { root = new GameObject($"{name} DashGhost") };
        _ghosts.Add(ghost);
        return ghost;
    }

    private static SpriteRenderer NewRenderer(Ghost ghost)
    {
        var go = new GameObject("Part");
        go.transform.SetParent(ghost.root.transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        ghost.renderers.Add(sr);
        return sr;
    }

    private static void Hide(Ghost g)
    {
        g.alive = false;
        if (g.root != null) g.root.SetActive(false);
    }
}
