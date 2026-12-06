using UnityEngine;

/// <summary>
/// 커서 잠금 — <b>마우스 시점</b>(마우스 좌우 = 회전, <see cref="PlayerAimController"/>)일 때 게임 중에는 커서를 잠그고 숨긴다(2026-12-06).
/// 잠그지 않으면 커서가 화면 끝에 닿는 순간 회전이 멈춘다.
///
/// <b>매 프레임 조건으로 정한다</b> — 창이 열리고 닫히는 이벤트를 하나하나 따라가면 그 경계에서 잠긴 채 남는 버그가 난다.
/// 풀리는 조건: 게임플레이 입력이 막혔다(인벤토리·건설 모드 등, <see cref="UIInputBlocker"/>) / ESC로 닫히는 창이 떠 있다 /
/// 일시정지 / 탄 기체가 없다(조립기) / 창이 포커스를 잃었다.
/// </summary>
public static class CursorMode
{
    /// <summary>지금 마우스 이동을 시점 회전으로 쓰는가. 잠겨 있을 때만 — 풀린 동안의 이동은 UI 커서다.</summary>
    public static bool IsLooking { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDriver()
    {
        IsLooking = false;

        GameObject go = new("[CursorMode]") { hideFlags = HideFlags.HideInHierarchy };
        Object.DontDestroyOnLoad(go);
        go.AddComponent<CursorModeDriver>();
    }

    internal static void Tick()
    {
        Player mecha = PlayerPilot.LocalMecha;
        PlayerAimController aim = mecha != null ? mecha.GetCompo<PlayerAimController>() : null;

        bool look = aim != null && aim.MouseLook
            && Application.isFocused
            && !UIInputBlocker.IsBlocked
            && !UIPanelBase.HasCancelable
            && !PanelGamePause.IsOpen
            && (mecha.AgentHealth == null || !mecha.AgentHealth.IsDead);

        if (look == IsLooking && Cursor.lockState == (look ? CursorLockMode.Locked : CursorLockMode.None)) return;

        IsLooking = look;
        Cursor.lockState = look ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !look;
    }

    internal static void Release()
    {
        IsLooking = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
