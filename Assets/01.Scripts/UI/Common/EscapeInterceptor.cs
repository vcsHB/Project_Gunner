using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ESC를 창 닫기·일시정지보다 <b>먼저</b> 가로챈다(2026-12-08). 하던 조작(건설 모드의 끌어 고르기 등)을 거둘 때.
/// 나중에 등록한 것부터 묻고, true를 돌려준 것에서 끝난다. 받는 쪽은 <see cref="PanelGamePause"/> 하나.
/// </summary>
public static class EscapeInterceptor
{
    private static readonly List<Func<bool>> s_handlers = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_handlers.Clear();

    public static void Register(Func<bool> handler)
    {
        if (handler != null && !s_handlers.Contains(handler)) s_handlers.Add(handler);
    }

    public static void Unregister(Func<bool> handler) => s_handlers.Remove(handler);

    /// <summary>누가 ESC를 썼으면 true — 창 닫기·일시정지는 하지 않는다.</summary>
    public static bool TryConsume()
    {
        for (int i = s_handlers.Count - 1; i >= 0; i--)
            if (s_handlers[i]()) return true;

        return false;
    }
}
