using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주둔지 규칙. 주둔지 씬에 하나.
///
/// | 하는 일 | 언제 |
/// |---|---|
/// | 세워 둔 기체(<see cref="PlayerProfile.Hangar"/>)를 다시 세운다 | 씬이 열리고 처음 |
/// | 탄 기체의 장비 잠금을 푼다 — <b>코어만 잠근다</b>(조립기에서만) | 탈 때마다 |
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
            StorageRoute.Store(leftover[i], pilot.Profile, markNew: false);
    }

    // 기체 없음은 이제 보통 상태다 — 지휘 모드(BuildPlacementController). 조립기는 건물을 눌러 연다.
    private static void HandleMechaChanged(Player mecha)
    {
        if (mecha != null) ApplyEquipmentRules(mecha);
    }

    /// <summary>
    /// 주둔지에서 부서지는 기체는 잃지 않는다 — 체력 1·부위 파괴(대파)로 그 자리에 남고, 타고 있었으면 지휘 시점으로 돌아간다. 수리 시설로 고친다.
    /// 필드의 기체는 씬이 바뀌며 새로 만들어지니 이 규칙이 따라가지 않는다.
    /// </summary>
    public static void Protect(Player mecha)
    {
        MechaPartHealth parts = mecha.GetCompo<MechaPartHealth>();
        Health health = mecha.GetCompo<Health>();
        if (health == null) return;

        if (parts != null) parts.KeepBrokenParts = true;
        health.DeathGuard = () =>
        {
            if (parts != null) parts.BreakAll();
            if (mecha.Pilot != null)
            {
                Toast.Warn(Localization.Get("ui.mecha.wrecked", "기체 대파 — 수리 시설에서 고칠 수 있습니다"));
                mecha.Pilot.Disembark();
            }

            return true;
        };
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
