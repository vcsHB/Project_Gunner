using UnityEngine;

/// <summary>습격·전초기지 치트. 전부 정식 경로를 부른다.</summary>
internal static class RaidCheats
{
    private const string Category = "습격";

    [CheatInfo(Category)]
    private static string Info()
    {
        RaidDirector raid = RaidDirector.Current;
        if (raid == null) return "주둔지에서만";

        OutpostState outpost = BaseState.Current.Outpost;
        string site = !outpost.placed ? "없음"
            : outpost.destroyed && OutpostSite.Current != null ? $"부서짐 · 재건까지 {TimeCheats.Format(OutpostSite.Current.RebuildLeftMs * 0.001)}"
            : $"본체 {outpost.health}";

        return $"규모 점수 {RaidDirector.Score}   상태 {raid.Phase}   남은 시간 {TimeCheats.Format(raid.RemainingMs * 0.001)}   끝난 습격 {BaseState.Current.Raid.count}"
            + $"\n파도 {raid.Wave}/{raid.WaveCount} · 남은 적 {raid.EnemiesLeft}\n전초기지 {outpost.stage}단계 · {site}";
    }

    private static RaidDirector Raid
    {
        get
        {
            if (RaidDirector.Current == null) Debug.LogWarning("[Cheat] 주둔지에서만.");
            return RaidDirector.Current;
        }
    }

    [Cheat(Category, "습격 지금", Order = 0)]
    private static void BeginNow() { if (Raid != null) Raid.Begin(); }

    [Cheat(Category, "예고로 감기", Order = 1)]
    private static void Wind() { if (Raid != null) Raid.WindToWarning(); }

    [Cheat(Category, "습격 끝내기", Order = 2)]
    private static void End() { if (Raid != null) Raid.EndNow(); }

    [Cheat(Category, "모든 건물 고치기", Order = 3)]
    private static void RepairAll() => BaseState.Current.RepairAllNow();

    [Cheat(Category, "전초기지 부수기", Order = 10)]
    private static void DestroyOutpost() { if (OutpostSite.Current != null) OutpostSite.Current.DestroyNow(); }

    [Cheat(Category, "전초기지 재건", Order = 11, Tooltip = "부서져 있을 때 한 단계 올려 다시 세운다")]
    private static void RebuildOutpost() { if (OutpostSite.Current != null) OutpostSite.Current.Rebuild(); }
}
