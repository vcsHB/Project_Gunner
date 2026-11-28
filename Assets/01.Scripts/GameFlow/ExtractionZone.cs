using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 탈출 지점. <b>안에서 버티면</b> 진행도가 차고, 다 차면 기체를 들고 주둔지로 간다(<see cref="SceneFlow.ReturnToGarrison"/>).
///
/// | | 진행도 |
/// |---|---|
/// | 안에 있다 | 찬다. <b>맞아도 끊기지 않는다</b>(2026-11-27) |
/// | 밖으로 나갔다 | 멈춘다 — 되돌아오면 이어서 찬다 |
/// | 죽었다 | 멈춘다 |
///
/// 떠 있어도(활공) 안이면 찬다. 판정은 거리 — 콜라이더를 쓰지 않는다.
/// 지금은 이 화면의 기체(<see cref="PlayerPilot.LocalMecha"/>) 하나만 본다. 파티 탈출(누가 남고 누가 나가나)은 멀티 때 정한다.
/// 위치는 맵이 없어 씬에 손으로 놓는다 — 맵 생성이 생기면 생성기가 놓는다.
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
    private static void ResetOnPlay() => s_all.Clear();

    private void Update()
    {
        if (_done) return;

        Player mecha = PlayerPilot.LocalMecha;
        bool inside = mecha != null && !mecha.IsDead
            && ((Vector2)mecha.transform.position - (Vector2)transform.position).sqrMagnitude <= _radius * _radius;

        float before = _progress;
        if (inside) _progress = Mathf.Min(1f, _progress + Time.deltaTime / _duration);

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
