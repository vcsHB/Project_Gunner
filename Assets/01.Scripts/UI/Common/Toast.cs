using System;
using UnityEngine;

/// <summary>토스트의 종류 — 색만 다르다.</summary>
public enum ToastType
{
    Info = 0,
    Warning = 1,
}

/// <summary>
/// <b>토스트</b> — 화면 가운데 위에 잠깐 뜨는 한 줄 알림(2026-12-08). 어디서나 <see cref="Show"/> 하나.
/// 받는 쪽은 캔버스 프리팹의 <see cref="ToastView"/>. 뷰가 없으면(씬에 캔버스가 없을 때) 로그로만 남는다.
/// </summary>
public static class Toast
{
    public static event Action<string, ToastType> OnShowEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => OnShowEvent = null;

    public static void Show(string message, ToastType type = ToastType.Info)
    {
        if (string.IsNullOrEmpty(message)) return;

        if (OnShowEvent != null) OnShowEvent.Invoke(message, type);
        else Debug.Log($"[Toast] {message}");
    }

    public static void Warn(string message) => Show(message, ToastType.Warning);
}
