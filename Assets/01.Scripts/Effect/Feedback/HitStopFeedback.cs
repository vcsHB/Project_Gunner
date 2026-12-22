using UnityEngine;

/// <summary>
/// 부위가 떨어지면 <b>잠깐 멈칫</b>(히트스톱). <see cref="PartBreakFeedback.OnAnyBrokenEvent"/>를 듣고 <see cref="GameTime.RequestHitStop"/>.
/// 화면에서 먼 곳(카메라에서 <see cref="Range"/> 밖)은 무시. 멀티에서는 GameTime이 무시한다.
///
/// 씬에 놓지 않는다 — 플레이 시작 때 스스로 생긴다(<see cref="WorldClock"/>의 드라이버와 같은 방식). 시간은 실시간으로 잰다(멈칫 중에는 게임 시간이 거의 안 간다).
/// </summary>
public class HitStopFeedback : MonoBehaviour
{
    public const float PartDuration = 0.05f;
    public const float WreckDuration = 0.08f;
    public const float Range = 22f;

    private float _until = -1f;
    private bool _active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new("[HitStop]") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        go.AddComponent<HitStopFeedback>();
    }

    private void OnEnable() => PartBreakFeedback.OnAnyBrokenEvent += HandleBroken;

    private void OnDisable()
    {
        PartBreakFeedback.OnAnyBrokenEvent -= HandleBroken;
        End();
    }

    private void HandleBroken(Vector2 position, bool wreck)
    {
        Camera cam = Camera.main;
        if (cam != null && ((Vector2)cam.transform.position - position).sqrMagnitude > Range * Range) return;

        _until = Mathf.Max(_until, Time.unscaledTime + (wreck ? WreckDuration : PartDuration));
        if (_active) return;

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
        GameTime.ReleaseHitStop(this);
    }
}
