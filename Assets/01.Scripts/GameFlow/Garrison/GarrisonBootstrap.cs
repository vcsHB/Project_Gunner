using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주둔지 시작 구성(<see cref="GarrisonLoadoutSO"/>)을 입힌다. 주둔지 씬에 하나.
///
/// <b>판 밖 상태가 새것일 때 한 번만</b> — 창고·격납고가 비었고, 건너온 기체가 없고, 이 실행에서 아직 안 입혔을 때.
/// 필드에서 돌아오거나 씬을 다시 열어도 다시 입히지 않는다.
///
/// 순서: <see cref="BaseBuilder"/>의 Awake(조립기) 뒤, 자원 블록(Start)과 주둔지 규칙(<see cref="GarrisonZone"/>.Start) 앞.
/// 건물이 블록보다 먼저 칸을 잡고, 기체가 있으면 조립기가 열리지 않는다.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GarrisonBootstrap : MonoBehaviour
{
    [SerializeField] private GarrisonLoadoutSO _loadout;

    [Tooltip("끄면 빈 손으로 시작(실제 흐름 확인용).")]
    [SerializeField] private bool _enabled = true;

    private static bool s_applied;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_applied = false;

    private void Start()
    {
        if (!_enabled || _loadout == null || s_applied) return;

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null || !IsFresh(pilot)) return;

        s_applied = true;

        ApplyStorage(pilot.Profile.Storage);
        ApplyBuildings();
        if (_loadout.DroneCount > 0) BaseState.Current.SetDroneCount(_loadout.DroneCount);
        ApplyMecha(pilot);

        Debug.Log($"[GarrisonBootstrap] 시작 구성 '{_loadout.name}'을 입혔다.", _loadout);
    }

    private static bool IsFresh(PlayerPilot pilot)
    {
        PlayerProfile profile = pilot.Profile;
        if (PlayerPilot.LocalMecha != null || profile.Sortie != null || profile.Hangar.Count > 0) return false;

        for (int i = 0; i < profile.Storage.Capacity; i++)
            if (!profile.Storage[i].IsEmpty) return false;

        return true;
    }

    private void ApplyStorage(Inventory storage)
    {
        foreach (GarrisonLoadoutSO.ItemEntry entry in _loadout.Storage)
        {
            if (!entry.IsValid) continue;

            // 파츠(개체 상태)는 하나씩 새 인스턴스로 — Add는 개수만 다루고 거절한다(RULES 데이터). 칸이 모자라면 들어간 만큼만.
            if (entry.item.RequiresInstance)
            {
                for (int i = 0; i < entry.count; i++)
                    if (!storage.AddStack(ItemInstanceRegistry.CreateStack(entry.item))) break;
            }
            else
            {
                storage.Add(entry.item.Id, entry.count);
            }
        }
    }

    private void ApplyBuildings()
    {
        BaseBuilder builder = BaseBuilder.Current;
        if (builder == null) return;

        foreach (GarrisonLoadoutSO.BuildingEntry entry in _loadout.Buildings)
        {
            if (entry.data == null) continue;

            if (!builder.AddBuilt(entry.data, entry.position, Mathf.Max(1, entry.level), out string reason))
                Debug.LogWarning($"[GarrisonBootstrap] {entry.data.name}: {reason}", this);
        }
    }

    private void ApplyMecha(PlayerPilot pilot)
    {
        MechaSpawner spawner = MechaSpawner.Current;
        if (_loadout.Mecha == null || spawner == null) return;

        List<ItemStack> leftover = new();
        Player mecha = spawner.Spawn(MechaRecord.FromLoadout(_loadout.Mecha), spawner.ArrivalPosition, leftover);

        for (int i = 0; i < leftover.Count; i++)
            pilot.Profile.Storage.AddStack(leftover[i]);

        if (mecha != null) pilot.Board(mecha);
    }
}
