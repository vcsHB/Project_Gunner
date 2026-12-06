using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>출격 코어</b>의 기능 — 건물 프리팹에 <see cref="Building"/>과 같이 붙는다(2026-12-06). 플레이어마다 하나, 주인 = <see cref="BuildingRecord.ownerId"/>.
///
/// | 하는 일 | |
/// |---|---|
/// | 창고의 입구 | 들어온 것(벨트)은 주인의 창고로(<see cref="BaseState.Deposit"/>). 창고가 차면 코어의 출고함에 쌓인다 |
/// | 받기 [E] | 주인만. 코어 출고함 → 창고 |
/// | 시작 자리 | 주둔지에 들어오면 주인의 기체가 여기(<see cref="ArrivalPosition"/>)에 선다(<see cref="MechaSpawner.ArrivalPosition"/>) |
///
/// 1인 플레이에서는 처음부터 서 있다(<see cref="BaseBuilder"/> 미리 세울 건물). 철거·새로 짓기는 없다 — 여럿일 때 자리 정하기는 멀티(M8).
/// 들어오는 일은 기지 상태가 한다 — 씬이 없어도(필드에 있어도) 쌓인다. 이건 창구와 찾기다.
/// </summary>
[RequireComponent(typeof(Building))]
public class SortieCore : MonoBehaviour, IInteractable
{
    [Tooltip("주인의 기체가 서는 자리. 비우면 건물 가운데 아래.")]
    [SerializeField] private Transform _arrivalPoint;

    [Tooltip("받기 거리를 재는 곳. 비우면 건물 가운데.")]
    [SerializeField] private Transform _interactPoint;

    private static readonly List<SortieCore> s_all = new();

    private Building _building;

    public Building Building => _building;

    /// <summary>주인(<see cref="PlayerProfile.Id"/>). 기록이 아직 없으면 0.</summary>
    public int OwnerId => _building != null && _building.Record != null ? _building.Record.ownerId : 0;

    /// <summary>코어의 출고함(창고가 차서 남은 것). 없으면 null.</summary>
    public OutputBin Output => _building != null && _building.Record != null ? BaseState.Current.FindOutput(_building.Record.id) : null;

    public Vector2 ArrivalPosition => _arrivalPoint != null ? (Vector2)_arrivalPoint.position : (Vector2)transform.position + Vector2.down * 2f;

    public Vector2 InteractPosition => _interactPoint != null ? (Vector2)_interactPoint.position : (Vector2)transform.position;

    public string InteractLabel
    {
        get
        {
            OutputBin bin = Output;
            return Localization.Format("ui.core.collect", "받기 ({0})", bin != null ? bin.Count : 0);
        }
    }

    /// <summary>그 플레이어의 출격 코어(씬에 있을 때). 없으면 null.</summary>
    public static SortieCore FindOf(int ownerId)
    {
        for (int i = 0; i < s_all.Count; i++)
            if (s_all[i] != null && s_all[i].OwnerId == ownerId) return s_all[i];

        return null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => s_all.Clear();

    private void Awake() => _building = GetComponent<Building>();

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

    // 받을 것이 있을 때만 주인에게 뜬다 — 평소에는 지나가도 안내가 안 뜬다.
    public bool CanInteract(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null || mecha.Pilot != PlayerPilot.Local) return false;
        if (mecha.Pilot.Profile.Id != OwnerId) return false;

        OutputBin bin = Output;
        return bin != null && !bin.IsEmpty;
    }

    public void Interact(Agent who)
    {
        if (who is not Player mecha || mecha.Pilot == null || mecha.Pilot.Profile.Id != OwnerId) return;

        OutputBin bin = Output;
        if (bin != null && !bin.TakeInto(mecha.Pilot.Profile.Storage))
            Debug.Log("[SortieCore] 창고가 가득 차 일부만 받았다.", this);
    }
}
