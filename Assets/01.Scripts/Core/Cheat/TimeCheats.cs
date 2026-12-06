using System;
using System.Text;

/// <summary>시간 치트 — 절대 시각(<see cref="WorldClock"/>)을 앞으로 감는다. 감은 만큼은 실제로 그 시간이 지난 것과 똑같이 처리된다.</summary>
internal static class TimeCheats
{
    private const string Category = "시간";

    [CheatInfo(Category)]
    private static string Info()
    {
        long now = WorldClock.NowMs;
        StringBuilder sb = new();

        sb.Append("지금  ").Append(DateTimeOffset.FromUnixTimeMilliseconds(now).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
        sb.Append("\n감은 시간  ").Append(Format(WorldClock.SkippedMs * 0.001));
        sb.Append("\n걸린 타이머  ").Append(WorldClock.PendingCount);
        return sb.ToString();
    }

    [Cheat(Category, "1분 감기", Order = 0)] private static void Skip1m() => WorldClock.Skip(60_000L);
    [Cheat(Category, "10분 감기", Order = 1)] private static void Skip10m() => WorldClock.Skip(600_000L);
    [Cheat(Category, "1시간 감기", Order = 2)] private static void Skip1h() => WorldClock.Skip(3_600_000L);
    [Cheat(Category, "1일 감기", Order = 3)] private static void Skip1d() => WorldClock.Skip(86_400_000L);

    [Cheat(Category, "초만큼 감기", Order = 10, Tooltip = "입력한 초만큼 앞으로")]
    private static void Skip(double seconds = 30) => WorldClock.Skip(WorldClock.SecondsToMs(seconds));

    [Cheat(Category, "오프라인 흉내", Order = 20, Tooltip = "앱이 내려갔다가 입력한 초 뒤에 돌아온 것처럼 — 마지막 본 시각이 찍히고 그만큼 흐른다")]
    private static void SimulateOffline(double seconds = 3600)
    {
        WorldClock.Suspend();
        WorldClock.Skip(WorldClock.SecondsToMs(seconds));
    }

    public static string Format(double seconds)
    {
        if (seconds < 0) seconds = 0;
        TimeSpan t = TimeSpan.FromSeconds(seconds);

        if (t.TotalDays >= 1) return $"{(int)t.TotalDays}일 {t.Hours}시간 {t.Minutes}분";
        if (t.TotalHours >= 1) return $"{t.Hours}시간 {t.Minutes}분 {t.Seconds}초";
        if (t.TotalMinutes >= 1) return $"{t.Minutes}분 {t.Seconds}초";
        return $"{seconds:0.0}초";
    }
}
