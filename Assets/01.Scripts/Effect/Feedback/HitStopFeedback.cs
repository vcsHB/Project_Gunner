using UnityEngine;

/// <summary>
/// 부위가 떨어지면 <b>잠깐 멈칫</b>(히트스톱). <see cref="PartBreakFeedback.OnAnyBrokenEvent"/>를 듣고 <see cref="GameTime.RequestHitStop"/>.
/// 화면에서 먼 곳(카메라에서 <see cref="Range"/> 밖)은 무시. 멀티에서는 GameTime이 무시한다.
///
/// 씬에 놓지 않는다 — 플레이 시작 때 스스로 생긴다(<see cref="WorldClock"/>의 드라이버와 같은 방식). 시간은 실시간으로 잰다(멈칫 중에는 게임 시간이 거의 안 간다).
/// </summary>
public class HitStopFeedback : MonoBehaviour
{
    public const float PartDuration = 0.035f;
    public const float WreckDuration = 0.05f;
    public const float Range = 22f;

    /// <summary>멈칫이 끝난 뒤 이 시간(실시간) 안의 파괴는 멈칫 없이 넘긴다 — 연사로 줄줄이 부술 때 툭툭 끊기지 않게.</summary>
    public const float Cooldown = 0.35f;

    private float _until = -1f;
    private float _readyAt = -1f;
    private bool _active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[HitStop]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<HitStopFeedback>();
    }

    private void OnEnable()
    {
        s_instance = this;
        PartBreakFeedback.OnAnyBrokenEvent += HandleBroken;
    }

    private void OnDisable()
    {
        PartBreakFeedback.OnAnyBrokenEvent -= HandleBroken;
        if (s_instance == this) s_instance = null;
        End();
    }

    private static HitStopFeedback s_instance;

    /// <summary>처치 멈칫(<see cref="KillFeedback"/>) — 부위 파괴와 같은 멈칫·쿨을 나눈다(겹쳐 길어지지 않게).</summary>
    public static void Request(Vector2 position, float duration)
    {
        if (s_instance != null) s_instance.TryStop(position, duration);
    }

    private void HandleBroken(Vector2 position, bool wreck) => TryStop(position, wreck ? WreckDuration : PartDuration);

    private void TryStop(Vector2 position, float duration)
    {
        Camera cam = Camera.main;
        if (cam != null && ((Vector2)cam.transform.position - position).sqrMagnitude > Range * Range) return;

        // 멈칫 중에 또 부서져도 늘리지 않는다 — 쌓이면 답답하다.
        if (_active || Time.unscaledTime < _readyAt) return;

        _until = Time.unscaledTime + duration;

        _active = true;
        GameTime.RequestHitStop(this);
    }

    private void Update()
    {
        if (_active && Time.unscaledTime >= _until) End();
    }

    private void End()
    {
        if (!_active) return;

        _active = false;
        _readyAt = Time.unscaledTime + Cooldown;
        GameTime.ReleaseHitStop(this);
    }
}
