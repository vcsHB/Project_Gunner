using UnityEngine;

/// <summary>
/// 로컬 기체가 방금 피해를 주고받았나 — 확보 지역에서 교전 중 저장으로 빠져나가지 못하게(<see cref="SaveSystem.CapturedSaveLosesMecha"/>).
/// 게임 시간(<see cref="Time.time"/>) 기준 — 일시정지로 창을 흘려보내지 못한다. 저장되지 않는다(이 실행만).
/// <see cref="Health.OnAnyDamagedEvent"/>를 듣는다 — 시각 한 줄만 적고 판정은 하지 않는다.
/// </summary>
public static class CombatWindow
{
    /// <summary>마지막 교전 뒤 이만큼(초) 지나야 확보 지역 저장이 "안전"이다.</summary>
    public const float Seconds = 10f;

    private static float s_lastHit = float.NegativeInfinity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_lastHit = float.NegativeInfinity;

    // Health가 SubsystemRegistration에서 이벤트를 비운 뒤에 붙는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        Health.OnAnyDamagedEvent -= HandleDamaged;
        Health.OnAnyDamagedEvent += HandleDamaged;
    }

    private static void HandleDamaged(Health target, DamageData data)
    {
        Player local = PlayerPilot.LocalMecha;
        if (local == null || target == null) return;

        Agent self = local;
        if (target.Owner == self || data.origin == self) Mark();
    }

    /// <summary>지금 교전했다고 적는다(검증·치트에서도).</summary>
    public static void Mark() => s_lastHit = Time.time;

    /// <summary>마지막 교전에서 <see cref="Seconds"/>가 안 지났다.</summary>
    public static bool IsActive => Time.time - s_lastHit < Seconds;

    /// <summary>창이 닫히기까지 남은 초(올림). 닫혔으면 0.</summary>
    public static int LeftSeconds => IsActive ? Mathf.CeilToInt(Seconds - (Time.time - s_lastHit)) : 0;
}
