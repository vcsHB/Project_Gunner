using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기체 조립기. 주둔지 건물. <b>코어를 골라 새 기체를 세운다</b>(타지 않는다 — 지휘 모드) — 코어 교체는 여기서만.
///
/// | 고르는 것 | 대가 |
/// |---|---|
/// | 기본 코어 | 무료 — 자원이 0이어도 갇히지 않게. <b>코어만</b> 준다(팔·추진체는 창고에서 끼운다) |
/// | 창고의 코어 | 창고에서 빠진다 |
/// | 코어 제작 | 재료(기지 창고) — 레시피는 지금 <b>임시로 코어의 재료 구성(<see cref="ItemDataSO.Composition"/>)</b>. 작업장 기획이 나오면 바뀐다 |
/// | 세워 둔 기체 | 그냥 탄다 |
///
/// 새 기체는 <see cref="_buildPoint"/>에 선다(차 있으면 옆으로). 타고 있던 기체는 그 자리에 남는다(격납).
/// 화면은 <see cref="PanelAssembly"/>가 그린다 — 여기는 고를 것을 모으고 실행한다. 타고 있으면 E로, 지휘 모드에서는 건물 창의 열기 버튼으로(<see cref="PopupBuildingInfo"/>).
/// </summary>
public class AssemblyStation : MonoBehaviour, IInteractable
{
    public enum OptionKind
    {
        Free,
        Storage,
        Craft,
        Parked,
    }

    public struct Option
    {
        public OptionKind kind;
        public ItemDataSO core;
        public int storageSlot;
        public Player parked;
        public bool affordable;
    }

    private static readonly List<AssemblyStation> s_all = new();

    /// <summary>열어 달라. 이 화면의 조립 창이 듣는다.</summary>
    public static event Action<AssemblyStation> OnOpenRequestedEvent;

    [Tooltip("무료로 주는 기본 코어.")]
    [SerializeField] private EquipableItemDataSO _freeCore;

    [Tooltip("새 기체가 서는 자리. 비우면 이 오브젝트 아래쪽.")]
    [SerializeField] private Transform _buildPoint;

    [Tooltip("조립 창이 떠 있는 동안 카메라가 볼 곳. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _cameraFocus;

    [Tooltip("상호작용 거리를 재는 곳(건물 앞쪽 가장자리). 비우면 이 오브젝트.")]
    [SerializeField] private Transform _interactPoint;

    [Tooltip("새 기체를 세울 때 다른 기체와 이만큼 떨어진 자리를 찾는다.")]
    [SerializeField, Min(0.5f)] private float _clearance = 2.5f;

    public Vector2 InteractPosition => _interactPoint != null ? (Vector2)_interactPoint.position : (Vector2)transform.position;
    public string InteractLabel => Localization.Get("ui.interact.assemble", "조립");
    public Transform CameraFocus => _cameraFocus != null ? _cameraFocus : transform;

    private void OnEnable()
    {
        if (!s_all.Contains(this)) s_all.Add(this);
        InteractableRegistry.Register(this);
    }

    private void OnDisable()
    {
        s_all.Remove(this);
        InteractableRegistry.Unregister(this);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_all.Clear();
        OnOpenRequestedEvent = null;
    }

    public static AssemblyStation Nearest(Vector2 from)
    {
        AssemblyStation best = null;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < s_all.Count; i++)
        {
            float sqr = ((Vector2)s_all[i].transform.position - from).sqrMagnitude;
            if (sqr >= bestSqr) continue;

            bestSqr = sqr;
            best = s_all[i];
        }

        return best;
    }

    public bool CanInteract(Agent who) => who is Player mecha && mecha.Pilot == PlayerPilot.Local;

    public void Interact(Agent who)
    {
        if (CanInteract(who)) Open();
    }

    public void Open() => OnOpenRequestedEvent?.Invoke(this);

    #region 고를 것

    public void CollectOptions(List<Option> into)
    {
        into.Clear();

        PlayerPilot pilot = PlayerPilot.Local;
        Inventory storage = pilot != null ? pilot.Profile.Storage : null;

        if (_freeCore != null)
            into.Add(new Option { kind = OptionKind.Free, core = _freeCore, affordable = true });

        if (storage != null)
        {
            for (int i = 0; i < storage.Capacity; i++)
            {
                if (IsCore(storage[i].Resolve()))
                    into.Add(new Option { kind = OptionKind.Storage, core = storage[i].Resolve(), storageSlot = i, affordable = true });
            }
        }

        ItemDatabaseSO database = ItemDatabaseSO.Instance;
        if (database != null)
        {
            for (int i = 0; i < database.All.Count; i++)
            {
                ItemDataSO data = database.All[i];
                if (data == null || data == _freeCore || !data.IsRegistered || !IsCore(data) || data.Composition.Count == 0) continue;
                if (data is CoreDataSO core && core.EnemyOnly) continue; // 구성 재료가 잔해용이라 적혀 있을 뿐

                into.Add(new Option { kind = OptionKind.Craft, core = data, affordable = CanAfford(StorageRoute.LocalWallet, data) });
            }
        }

        // 세워 둔 기체 — 탄 기체는 빼고.
        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsPiloted || mecha.IsDead) continue;
            into.Add(new Option { kind = OptionKind.Parked, parked = mecha, affordable = true });
        }
    }

    private static bool IsCore(ItemDataSO data) => data is EquipableItemDataSO equip && equip.CanEquipTo(EquipSlotType.Core);

    private static bool CanAfford(CostWallet storage, ItemDataSO core)
    {
        if (storage == null) return false;

        IReadOnlyList<ItemAmount> cost = core.Composition;
        for (int i = 0; i < cost.Count; i++)
        {
            if (!cost[i].IsValid) continue;
            if (!storage.Has(cost[i].item.Id, cost[i].count)) return false;
        }

        return true;
    }

    #endregion

    #region 실행

    /// <summary>고른 것을 실행한다. 새 기체를 세웠거나 탔으면 true.</summary>
    public bool Execute(Option option)
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return false;

        if (option.kind == OptionKind.Parked)
            return option.parked != null && pilot.Board(option.parked);

        ItemStack core = TakeCore(pilot.Profile.Storage, StorageRoute.LocalWallet, option);
        if (core.IsEmpty) return false;

        MechaSpawner spawner = MechaSpawner.Current;
        if (spawner == null)
        {
            Debug.LogError("[AssemblyStation] 씬에 MechaSpawner가 없습니다.", this);
            pilot.Profile.Storage.AddStack(core); // 꺼낸 코어를 돌려 놓는다
            return false;
        }

        // 지휘 모드 — 세우기만 한다. 타는 건 기체를 눌러서(PopupMechaInfo).
        return spawner.Spawn(MechaRecord.WithCore(core), FindBuildPosition()) != null;
    }

    // 창고의 코어는 개인 창고에서, 제작 비용은 지갑(기지 창고 + 개인 창고)에서.
    private static ItemStack TakeCore(Inventory storage, CostWallet payer, Option option)
    {
        switch (option.kind)
        {
            case OptionKind.Free:
                return ItemInstanceRegistry.CreateStack(option.core);

            case OptionKind.Storage:
                if (storage == null || storage[option.storageSlot].Resolve() != option.core) return ItemStack.Empty;
                ItemStack taken = storage[option.storageSlot];
                storage.SetAt(option.storageSlot, ItemStack.Empty);
                return taken;

            case OptionKind.Craft:
                if (!CanAfford(payer, option.core)) return ItemStack.Empty;

                IReadOnlyList<ItemAmount> cost = option.core.Composition;
                for (int i = 0; i < cost.Count; i++)
                    if (cost[i].IsValid) payer.Remove(cost[i].item.Id, cost[i].count);

                return ItemInstanceRegistry.CreateStack(option.core);
        }

        return ItemStack.Empty;
    }

    /// <summary>세울 자리. 다른 기체와 겹치면 옆으로 비켜 찾는다.</summary>
    private Vector2 FindBuildPosition()
    {
        Vector2 origin = _buildPoint != null ? (Vector2)_buildPoint.position : (Vector2)transform.position + Vector2.down * 3f;
        Player[] mechas = FindObjectsByType<Player>(FindObjectsSortMode.None);

        for (int step = 0; step < 12; step++)
        {
            float side = step % 2 == 0 ? 1f : -1f;
            Vector2 candidate = origin + Vector2.right * (side * ((step + 1) / 2) * _clearance);

            bool clear = true;
            for (int i = 0; i < mechas.Length && clear; i++)
                clear = ((Vector2)mechas[i].transform.position - candidate).sqrMagnitude >= _clearance * _clearance;

            if (clear) return candidate;
        }

        return origin;
    }

    #endregion

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        Vector3 build = _buildPoint != null ? _buildPoint.position : transform.position + Vector3.down * 3f;
        Gizmos.DrawWireCube(build, Vector3.one * 2f);
    }
#endif
}
