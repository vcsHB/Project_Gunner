using UnityEngine;

/// <summary><see cref="CursorMode"/>를 프레임마다 깨운다. 조준(Update)보다 먼저.</summary>
[DefaultExecutionOrder(-400)]
internal sealed class CursorModeDriver : MonoBehaviour
{
    private void Update() => CursorMode.Tick();

    private void OnDestroy() => CursorMode.Release();
}
