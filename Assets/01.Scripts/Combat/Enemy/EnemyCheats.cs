using System.Text;
using UnityEngine;

/// <summary>전투 치트 — 방어 유형 적(단계 4.5). 정식 경로(<see cref="EnemyManager.SpawnAt"/>)로 부른다.</summary>
internal static class EnemyCheats
{
    private const string Category = "전투";

    // 방어 유형 테스트 적 — 유닛 데이터 에셋 이름 접두사(Item_Unit_Def_*).
    private const string DefensePrefix = "Item_Unit_Def_";

    [CheatInfo(Category)]
    private static string Info()
    {
        EnemyManager manager = Object.FindFirstObjectByType<EnemyManager>();
        return manager != null ? $"살아 있는 적 {manager.AliveCount}" : "적 관리자 없음(필드에서만)";
    }

    [Cheat(Category, "방어 유형 적 소환", Order = 1, Tooltip = "실드형·중장갑·내화·반사 실드 넷을 화면 가운데 위쪽에 한 줄로")]
    private static void SpawnDefenseTypes(float distance = 8f)
    {
        EnemyManager manager = Object.FindFirstObjectByType<EnemyManager>();
        if (manager == null) { Debug.LogWarning("[Cheat] 적 관리자가 없다(필드에서만)."); return; }
        if (ItemDatabaseSO.Instance == null) return;

        Camera cam = Camera.main;
        Vector2 center = cam != null ? (Vector2)cam.transform.position : Vector2.zero;

        int index = 0;
        StringBuilder names = new();
        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
        {
            if (item is not UnitDataSO unit || !unit.name.StartsWith(DefensePrefix)) continue;

            Vector2 at = center + new Vector2((index - 1.5f) * 4f, distance);
            if (manager.SpawnAt(unit, at) != null) names.Append(unit.DisplayName).Append(' ');
            index++;
        }

        Debug.Log($"[Cheat] 방어 유형 적: {names}");
    }

    [Cheat(Category, "시험 상대 소환 (갑각·떼)", Order = 2, Tooltip = "쥐며느리 장갑병 1 + 각다귀 돌격 드론 6을 화면 위쪽에")]
    private static void SpawnTestFoes(float distance = 10f)
    {
        EnemyManager manager = Object.FindFirstObjectByType<EnemyManager>();
        if (manager == null) { Debug.LogWarning("[Cheat] 적 관리자가 없다(필드에서만)."); return; }
        if (ItemDatabaseSO.Instance == null) return;

        Camera cam = Camera.main;
        Vector2 center = cam != null ? (Vector2)cam.transform.position : Vector2.zero;

        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
        {
            if (item is not UnitDataSO unit) continue;
            if (unit.name == "Item_Unit_Pillbug") manager.SpawnAt(unit, center + new Vector2(-4f, distance));
            else if (unit.name == "Item_Unit_Gnat") manager.SpawnGroup(unit, center + new Vector2(4f, distance), 6);
        }
    }

    [Cheat(Category, "새 적 소환 (방패·포병·수선·매복)", Order = 3, Tooltip = "방패벌레·폭탄먼지벌레·진딧물 수선충·개미귀신(숨은 채)을 화면 위쪽에 한 줄로")]
    private static void SpawnRoleFoes(float distance = 10f)
    {
        EnemyManager manager = Object.FindFirstObjectByType<EnemyManager>();
        if (manager == null) { Debug.LogWarning("[Cheat] 적 관리자가 없다(필드에서만)."); return; }
        if (ItemDatabaseSO.Instance == null) return;

        Camera cam = Camera.main;
        Vector2 center = cam != null ? (Vector2)cam.transform.position : Vector2.zero;
        string[] order = { "Item_Unit_Shieldbug", "Item_Unit_Bombardier", "Item_Unit_Aphid", "Item_Unit_Antlion" };

        foreach (ItemDataSO item in ItemDatabaseSO.Instance.All)
        {
            if (item is not UnitDataSO unit) continue;
            int index = System.Array.IndexOf(order, unit.name);
            if (index >= 0) manager.SpawnAt(unit, center + new Vector2((index - 1.5f) * 4f, distance));
        }
    }

    [Cheat(Category, "적 전부 치우기", Order = 4)]
    private static void ClearEnemies()
    {
        EnemyManager manager = Object.FindFirstObjectByType<EnemyManager>();
        if (manager != null) manager.ClearAll();
    }
}
