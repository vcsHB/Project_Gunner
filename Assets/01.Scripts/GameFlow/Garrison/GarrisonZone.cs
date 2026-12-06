using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주둔지 규칙. 주둔지 씬에 하나.
///
/// | 하는 일 | 언제 |
/// |---|---|
/// | 세워 둔 기체(<see cref="PlayerProfile.Hangar"/>)를 다시 세운다 | 씬이 열리고 처음 |
/// | 탄 기체의 장비 잠금을 푼다 — <b>코어만 잠근다</b>(조립기에서만) | 탈 때마다 |
/// | 기체가 없으면 조립기를 연다(<see cref="AssemblyStation"/>) | 씬이 열릴 때·내렸을 때 |
///
/// 세워 둔 기체를 <b>적는</b> 쪽은 씬을 떠날 때의 조종권이다(<see cref="PlayerPilot.LeaveScene"/>) — 여기는 다시 세우기만.
/// </summary>
public class GarrisonZone : MonoBehaviour
{
    public static GarrisonZone Current { get; private set; }

    private void Awake() => Current = this;

    private void OnDestroy()
    {
        PlayerPilot.OnLocalMechaChangedEvent -= HandleMechaChanged;
        if (Current == this) Current = null;
    }

    // 조종권이 이 씬의 기체에 타는 건 씬이 열린 직후(sceneLoaded)다 — Start는 그 뒤.
    private void Start()
    {
        RestoreHangar();

        PlayerPilot.OnLocalMechaChangedEvent += HandleMechaChanged;
        HandleMechaChanged(PlayerPilot.LocalMecha);
    }

    private static void RestoreHangar()
    {
        PlayerPilot pilot = PlayerPilot.Local;
        MechaSpawner spawner = MechaSpawner.Current;
        if (pilot == null || spawner == null || pilot.Profile.Hangar.Count == 0) return;

        List<MechaRecord> hangar = pilot.Profile.Hangar;
        List<ItemStack> leftover = new();

        // 다 세운 뒤에 비운다 — 세우는 중에 기록을 빼면 판 밖 상태가 붙잡던 인스턴스가 잠깐 풀린다.
        for (int i = 0; i < hangar.Count; i++)
            spawner.Spawn(hangar[i], hangar[i].Position, leftover);

        hangar.Clear();

        for (int i = 0; i < leftover.Count; i++)
            pilot.Profile.Storage.AddStack(leftover[i]);
    }

    private static void HandleMechaChanged(Player mecha)
    {
        if (mecha != null)
        {
            ApplyEquipmentRules(mecha);
            return;
        }

        // 기체 없음 — 조립기로.
        AssemblyStation station = AssemblyStation.Nearest(Vector2.zero);
        if (station != null) station.Open();
    }

    /// <summary>
    /// 주둔지 기체의 장비 잠금 — 팔·추진체는 풀고 코어만 잠근다. <b>수리 중인 기체는 전부 잠근다</b>(수리비를 낸 파츠를 빼 가지 못하게).
    /// 탈 때와 수리 시설이 묶고 풀 때 부른다.
    /// </summary>
    public static void ApplyEquipmentRules(Player mecha)
    {
        EquipmentController equipment = mecha != null ? mecha.GetCompo<EquipmentController>() : null;
        if (equipment == null) return;

        equipment.SetLocked(RepairBay.IsUnderRepair(mecha));
        equipment.SetSlotLocked(EquipSlotType.Core, true);
    }
}
