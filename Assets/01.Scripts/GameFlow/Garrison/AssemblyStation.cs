using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기체 조립기. 주둔지 건물. <b>코어를 골라 새 기체를 세운다</b>(타지 않는다 — 지휘 모드) — 코어 교체는 여기서만.
///
/// | 고르는 것 | 대가 |
/// |---|---|
/// | 창고의 코어 | 창고에서 빠진다. 코어는 제작소(<see cref="Fabricator"/>)에서 만든다 |
/// | 세워 둔 기체 | 그냥 탄다 |
/// | 보급 기체 | 무료 — 출격할 기체가 하나도 없을 때만 맨 위에(<see cref="SupplyMecha"/>). 갇히지 않는 길은 이것 하나 |
///
/// 무료 기본 코어·재료 구성으로 코어 제작은 10-3에서 뺐다 — 제작소 레시피(특수 부품)를 건너뛰는 공짜·싼 길이었다.
///
/// 새 기체는 <see cref="_buildPoint"/>에 선다(차 있으면 옆으로). 타고 있던 기체는 그 자리에 남는다(격납).
/// 화면은 <see cref="PanelAssembly"/>가 그린다 — 여기는 고를 것을 모으고 실행한다. 타고 있으면 E로, 지휘 모드에서는 건물 창의 열기 버튼으로(<see cref="PopupBuildingInfo"/>).
/// </summary>
public class AssemblyStation : MonoBehaviour, IInteractable, IBuildingActivity
{
    public enum OptionKind
    {
        Storage,
        Parked,
        Supply,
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

    [Tooltip("새 기체가 서는 자리. 비우면 이 오브젝트 아래쪽.")]
    [SerializeField] private Transform _buildPoint;

    [Tooltip("조립 창이 떠 있는 동안 카메라가 볼 곳. 비우면 이 오브젝트.")]
    [SerializeField] private Transform _cameraFocus;

    [Tooltip("상호작용 거리를 재는 곳(건물 앞쪽 가장자리). 비우면 이 오브젝트.")]
    [SerializeField] private Transform _interactPoint;

    [Tooltip("새 기체를 세울 때 다른 기체와 이만큼 떨어진 자리를 찾는다.")]
    [SerializeField, Min(0.5f)] private float _clearance = 2.5f;

    [Tooltip("세우거나 태운 뒤 작동 그림을 돌리는 시간(초). 표현 전용.")]
    [SerializeField, Min(0f)] private float _busySeconds = 1.5f;

    private float _busyUntil;

    /// <summary>
    /// 방금 세웠거나 태웠다(작동 그림). 세우기는 기체가 생긴 걸로 본다(<see cref="MechaSpawner.OnSpawnedEvent"/>, 세운 자리 근처) — 같이 하기에서 남이 세운 원격 기체도 같다.
    /// 태우기는 이 컴퓨터에서 탄 사람만(남의 탑승은 신호가 없다). 표현 전용이라 Time.time.
    /// </summary>
    public bool IsBusy => Time.time < _busyUntil;

    private void HandleMechaSpawned(Player mecha)
    {
        if (mecha == null) return;
        float reach = _clearance * 2f;
        if (((Vector2)mecha.transform.position - BuildOrigin).sqrMagnitude <= reach * reach) _busyUntil = Time.time + _busySeconds;
    }

    public Vector2 InteractPosition => _interactPoint != null ? (Vector2)_interactPoint.position : (Vector2)transform.position;
    public string InteractLabel => Localization.Get("ui.interact.assemble", "조립");
    public Transform CameraFocus => _cameraFocus != null ? _cameraFocus : transform;

    private void OnEnable()
    {
        if (!s_all.Contains(this)) s_all.Add(this);
        InteractableRegistry.Register(this);
        MechaSpawner.OnSpawnedEvent += HandleMechaSpawned;
    }

    private void OnDisable()
    {
        s_all.Remove(this);
        InteractableRegistry.Unregister(this);
        MechaSpawner.OnSpawnedEvent -= HandleMechaSpawned;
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

        if (SupplyMecha.IsAvailable())
            into.Add(new Option { kind = OptionKind.Supply, affordable = true });

        if (storage != null)
        {
            for (int i = 0; i < storage.Capacity; i++)
            {
                if (IsCore(storage[i].Resolve()))
                    into.Add(new Option { kind = OptionKind.Storage, core = storage[i].Resolve(), storageSlot = i, affordable = true });
            }
        }

        // 세워 둔 기체 — 탄 기체는 빼고.
        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (mecha == null || mecha.IsPiloted || mecha.IsDead || mecha.IsRemoteView) continue;
            into.Add(new Option { kind = OptionKind.Parked, parked = mecha, affordable = true });
        }
    }

    private static bool IsCore(ItemDataSO data) => data is EquipableItemDataSO equip && equip.CanEquipTo(EquipSlotType.Core);

    #endregion

    #region 실행

    /// <summary>고른 것을 실행한다. 새 기체를 세웠거나 탔으면 true.</summary>
    public bool Execute(Option option)
    {
        bool done = ExecuteOption(option);
        if (done) _busyUntil = Time.time + _busySeconds;
        return done;
    }

    private bool ExecuteOption(Option option)
    {
        PlayerPilot pilot = PlayerPilot.Local;
        if (pilot == null) return false;

        if (option.kind == OptionKind.Parked)
            return option.parked != null && pilot.Board(option.parked);

        if (option.kind == OptionKind.Supply)
            return SupplyMecha.Grant(BuildOrigin) != null;

        ItemStack core = TakeCore(pilot.Profile.Storage, option);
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

    // 창고의 코어 — 개인 창고에서 꺼낸다.
    private static ItemStack TakeCore(Inventory storage, Option option)
    {
        if (option.kind != OptionKind.Storage || storage == null || storage[option.storageSlot].Resolve() != option.core) return ItemStack.Empty;

        ItemStack taken = storage[option.storageSlot];
        storage.SetAt(option.storageSlot, ItemStack.Empty);
        return taken;
    }

    private Vector2 BuildOrigin => _buildPoint != null ? (Vector2)_buildPoint.position : (Vector2)transform.position + Vector2.down * 3f;

    /// <summary>세울 자리. 다른 기체와 겹치면 옆으로 비켜 찾는다.</summary>
    private Vector2 FindBuildPosition() => SupplyMecha.FindClearPosition(BuildOrigin, _clearance);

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
