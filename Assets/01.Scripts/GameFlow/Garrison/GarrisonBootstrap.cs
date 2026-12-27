using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주둔지 시작 구성(<see cref="GarrisonLoadoutSO"/>)을 입힌다. 주둔지 씬에 하나.
/// 구성은 <b>새 게임 구성 하나</b>(<see cref="GarrisonLoadoutSO.NewGame"/>) — 타이틀의 새 게임과 에디터에서 주둔지를 바로 켠 첫 실행이 같다.
/// 개발용 구성(창고 가득)은 에디터 메뉴 <c>Tools/Save/새 게임 (개발 구성)</c>이 한 번만 갈아 끼운다(<see cref="UseOnce"/>).
///
/// <b>판 밖 상태가 새것일 때 한 번만</b> — 창고·격납고가 비었고, 건너온 기체가 없고, 이 실행에서 아직 안 입혔을 때.
/// 필드에서 돌아오거나 씬을 다시 열어도 다시 입히지 않는다.
///
/// 순서: <see cref="BaseBuilder"/>의 Awake(조립기) 뒤, 자원 블록(Start)과 주둔지 규칙(<see cref="GarrisonZone"/>.Start) 앞.
/// 건물이 블록보다 먼저 칸을 잡는다. 기체는 세우기만 한다(지휘 모드).
/// </summary>
[DefaultExecutionOrder(-100)]
public class GarrisonBootstrap : MonoBehaviour
{
    [Tooltip("끄면 빈 손으로 시작(실제 흐름 확인용).")]
    [SerializeField] private bool _enabled = true;

    private static bool s_applied;
    private static GarrisonLoadoutSO s_once;

    private GarrisonLoadoutSO _loadout;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_applied = false;
        s_once = null;
    }

    /// <summary>[개발] 다음 한 번만 새 게임 구성 대신 이것을 입힌다 — 에디터 메뉴의 개발 구성.</summary>
    public static void UseOnce(GarrisonLoadoutSO loadout) => s_once = loadout;

    /// <summary>새 게임(<see cref="SaveSystem.NewGame"/>) — 다음에 주둔지가 열리면 다시 입힌다.</summary>
    public static void AllowAgain() => s_applied = false;

    private void Start()
    {
        // 저장을 이어 하는 중이면 입히지 않는다 — 비어 보여도(다 써 버린 기지) 그게 진행 상태다.
        if (!_enabled || s_applied || SaveSystem.Continued) return;
        // 남의 주둔지(거울)에는 입히지 않는다 — 시작 물자가 호스트 창고로 넘어가고 건물이 겹친다.
        if (BaseAuthority.IsMirror) return;

        _loadout = s_once != null ? s_once : GarrisonLoadoutSO.NewGame;
        if (_loadout == null)
        {
            Debug.LogError("[GarrisonBootstrap] 새 게임 구성(Resources/Base/GarrisonLoadout_NewGame)이 없다 — 빈 기지로 시작한다.");
            return;
        }

        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null || !IsFresh(pilot)) return;

        s_applied = true;
        s_once = null;

        ApplyStorage(pilot.Profile);
        ApplyBuildings();
        if (_loadout.DroneCount > 0) BaseState.Current.SetDroneCount(_loadout.DroneCount);
        ApplyMecha(pilot);
        if (_loadout.StartsTutorial) pilot.Profile.Tutorial.Begin();
        else pilot.Profile.Tutorial.Reset();

        // 안내가 도는 새 게임 — 평소 습격 시계를 세워 두고 정해진 첫 습격(안내 단계)이 끝나면 푼다(RaidDirector).
        BaseState.Current.Raid.held = _loadout.StartsTutorial;
        BaseState.Current.Raid.scripted = false;

        Debug.Log($"[GarrisonBootstrap] 시작 구성 '{_loadout.name}'을 입혔다.", _loadout);
    }

    private static bool IsFresh(PlayerPilot pilot)
    {
        PlayerProfile profile = pilot.Profile;
        if (PlayerPilot.LocalMecha != null || profile.Sortie != null || profile.Hangar.Count > 0) return false;
        if (FindAnyObjectByType<Player>() != null) return false; // 귀환해 세워 둔 기체(지휘 모드는 타지 않는다)

        for (int i = 0; i < profile.Storage.Capacity; i++)
            if (!profile.Storage[i].IsEmpty) return false;

        Inventory shared = BaseState.Current.Storage;
        for (int i = 0; i < shared.Capacity; i++)
            if (!shared[i].IsEmpty) return false;

        return true;
    }

    // 재료·탄약은 기지 창고, 장비는 개인 창고(StorageRoute).
    private void ApplyStorage(PlayerProfile profile)
    {
        foreach (GarrisonLoadoutSO.ItemEntry entry in _loadout.Storage)
        {
            if (!entry.IsValid) continue;

            // 파츠(개체 상태)는 하나씩 새 인스턴스로 — Add는 개수만 다루고 거절한다(RULES 데이터). 칸이 모자라면 들어간 만큼만.
            if (entry.item.RequiresInstance)
            {
                for (int i = 0; i < entry.count; i++)
                {
                    ItemStack stack = ItemInstanceRegistry.CreateStack(entry.item);
                    if (!StorageRoute.Store(stack, profile, markNew: false).IsEmpty)
                    {
                        ItemInstanceRegistry.Release(stack.instanceId);
                        break;
                    }
                }
            }
            else
            {
                StorageRoute.Store(new ItemStack(entry.item.Id, entry.count), profile, markNew: false);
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
        spawner.Spawn(MechaRecord.FromLoadout(_loadout.Mecha), spawner.ArrivalPosition, leftover);

        for (int i = 0; i < leftover.Count; i++)
            StorageRoute.Store(leftover[i], pilot.Profile, markNew: false);
    }
}
