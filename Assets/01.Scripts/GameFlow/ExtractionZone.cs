using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 탈출 지점. <b>안에서 버티면</b> 진행도가 차고, 다 차면 기체를 들고 주둔지로 간다(<see cref="SceneFlow.ReturnToGarrison"/>).
///
/// | | 진행도 |
/// |---|---|
/// | 안에 있다 | 찬다. <b>맞아도 끊기지 않는다</b> |
/// | 밖으로 나갔다 | 멈춘다 — 되돌아오면 이어서 찬다 |
/// | 죽었다 | 멈춘다 |
///
/// 떠 있어도(활공) 안이면 찬다. 판정은 거리 — 콜라이더를 쓰지 않는다.
/// 지금은 이 화면의 기체(<see cref="PlayerPilot.LocalMecha"/>) 하나만 본다. 파티 탈출(누가 남고 누가 나가나)은 멀티 때 정한다.
/// <see cref="FieldMap"/>이 맵 데이터의 자리마다 놓는다(<see cref="Index"/> = 맵 데이터 순번).
///
/// <b>닫힘</b> — 하이브 경계가 판 시계에 따라 닫는다(<see cref="HiveAlert"/>, R-3). 닫히면 진행도 0·차지 않음·그림 흐림. 안에 있는지(<see cref="IsInside"/>)는 계속 센다 — 신호기로 다시 열 때 쓴다.
/// </summary>
public class ExtractionZone : MonoBehaviour
{
    private static readonly List<ExtractionZone> s_all = new();

    /// <summary>씬의 탈출 지점들. HUD가 가장 가까운 것을 본다.</summary>
    public static IReadOnlyList<ExtractionZone> All => s_all;

    /// <summary>(진행도 0~1, 안에 있는가)</summary>
    public event Action<float, bool> OnProgressChangedEvent;

    [SerializeField, Min(0.5f)] private float _radius = 3f;

    [Tooltip("다 차는 데 걸리는 시간(초). 안에 있는 동안만 흐른다.")]
    [SerializeField, Min(0.1f)] private float _duration = 8f;

    [Tooltip("진행도가 차는 만큼 커지는 안쪽 원. 비우면 표시 없음.")]
    [SerializeField] private Transform _fillVisual;

    private float _progress;
    private bool _inside;
    private bool _done;
    private bool _open = true;
    private SpriteRenderer[] _renderers;
    private Color[] _colors;

    /// <summary>맵 데이터의 탈출 자리 순번(<see cref="FieldMap"/>이 매김). 닫는 순서가 이걸로 정해진다.</summary>
    public int Index { get; set; }

    /// <summary>열려 있나. 닫히면 안에 있어도 차지 않는다.</summary>
    public bool IsOpen => _open;

    /// <summary>(열렸나) — 미니맵·화살표·안내가 다시 그린다.</summary>
    public static event Action<ExtractionZone, bool> OnAnyOpenChangedEvent;

    public float Radius => _radius;
    public float Progress => _progress;
    public bool IsInside => _inside;
    public float Remaining => (1f - _progress) * _duration;

    private void OnEnable()
    {
        if (!s_all.Contains(this)) s_all.Add(this);
    }

    private void OnDisable() => s_all.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_all.Clear();
        OnAnyOpenChangedEvent = null;
    }

    /// <summary>열기·닫기. 닫으면 진행도를 버린다.</summary>
    public void SetOpen(bool open)
    {
        if (_open == open) return;
        _open = open;
        if (!open) _progress = 0f;
        ApplyVisual();
        OnProgressChangedEvent?.Invoke(_progress, _inside);
        OnAnyOpenChangedEvent?.Invoke(this, open);
    }

    private void Update()
    {
        if (_done) return;

        Player mecha = PlayerPilot.LocalMecha;
        bool inside = mecha != null && !mecha.IsDead
            && ((Vector2)mecha.transform.position - (Vector2)transform.position).sqrMagnitude <= _radius * _radius;

        float before = _progress;
        if (inside && _open) _progress = Mathf.Min(1f, _progress + Time.deltaTime / _duration);

        if (inside != _inside || !Mathf.Approximately(before, _progress))
        {
            _inside = inside;
            ApplyVisual();
            OnProgressChangedEvent?.Invoke(_progress, _inside);
        }

        if (_progress >= 1f)
        {
            _done = true;
            SceneFlow.ReturnToGarrison(withMecha: true);
        }
    }

    private void ApplyVisual()
    {
        if (_fillVisual != null)
            _fillVisual.localScale = Vector3.one * Mathf.Lerp(0.05f, 1f, _progress);

        // 닫힘 = 흐린 회색. 처음 색을 기억해 두고 열리면 되돌린다.
        if (_renderers == null)
        {
            _renderers = GetComponentsInChildren<SpriteRenderer>(true);
            _colors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++) _colors[i] = _renderers[i].color;
        }

        for (int i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] == null) continue;
            Color c = _colors[i];
            _renderers[i].color = _open ? c : new Color(0.45f, 0.45f, 0.48f, c.a * 0.35f);
        }
    }

    private void Start() => ApplyVisual();

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, _radius);
    }
#endif
}
