using System;
using UnityEngine;

/// <summary>
/// 인벤토리 창이 보여 줄 기체 — 장비 칸·적재함 격자·우클릭 '장착'·툴팁 비교의 주인.
/// 보통은 탄 기체(<see cref="PlayerPilot.LocalMecha"/>). 주둔지 지휘 모드에서 기체 창의 '장비'를 누르면 타지 않고 그 세워 둔 기체(<see cref="Inspect"/>).
/// 이 화면만의 값(로컬 UI) — 동기화·저장 안 함. 갈아타면 비운다.
/// </summary>
public static class InventoryOwner
{
    /// <summary>(새 주인). 탄 기체가 바뀌거나 들여다보는 기체가 바뀌면.</summary>
    public static event Action<Player> OnChangedEvent;

    private static Player s_inspected;

    /// <summary>들여다보는 기체가 있으면 그것, 없으면 탄 기체.</summary>
    public static Player Current => s_inspected != null ? s_inspected : PlayerPilot.LocalMecha;

    /// <summary>타지 않고 들여다보는 중인가.</summary>
    public static bool IsInspecting => s_inspected != null;

    /// <summary>세워 둔 기체를 들여다본다. 타고 있으면 무시(탄 기체가 주인). null = 그만.</summary>
    public static void Inspect(Player mecha)
    {
        if (mecha != null && PlayerPilot.LocalMecha != null) mecha = null;
        // ReferenceEquals — 들여다보던 기체가 파괴됐으면 Unity == 는 null과 같다고 해서 비우기·알림이 빠진다.
        if (ReferenceEquals(s_inspected, mecha)) return;

        s_inspected = mecha;
        if (mecha != null) GarrisonZone.ApplyEquipmentRules(mecha); // 코어 잠금·수리 중 잠금 — 탈 때와 같은 규칙
        OnChangedEvent?.Invoke(Current);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_inspected = null;
        OnChangedEvent = null;
    }

    // PlayerPilot이 SubsystemRegistration에서 제 이벤트를 비운 뒤에 붙는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook() => PlayerPilot.OnLocalMechaChangedEvent += HandleLocalMechaChanged;

    private static void HandleLocalMechaChanged(Player mecha)
    {
        s_inspected = null;
        OnChangedEvent?.Invoke(Current);
    }
}
