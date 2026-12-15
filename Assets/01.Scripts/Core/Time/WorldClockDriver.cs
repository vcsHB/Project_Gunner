using UnityEngine;

/// <summary>
/// <see cref="WorldClock"/>을 프레임마다 깨우고, 앱이 내려가고 올라오는 것을 알린다.
/// 씬에 두지 않는다 — 플레이가 시작되면 <see cref="WorldClock"/>이 숨긴 오브젝트로 하나 만든다.
/// </summary>
[DefaultExecutionOrder(-500)]
internal sealed class WorldClockDriver : MonoBehaviour
{
    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // [개발] F1 = 1분 감기(2026-12-16).
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame)
        {
            WorldClock.Skip(60_000);
            Toast.Show("+1분");
        }
#endif
        WorldClock.Tick();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) WorldClock.Suspend();
        else WorldClock.Resume();
    }

    private void OnApplicationQuit() => WorldClock.Suspend();
}
