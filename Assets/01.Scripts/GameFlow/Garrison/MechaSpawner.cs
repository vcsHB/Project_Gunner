using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기록(<see cref="MechaRecord"/>)으로 기체 오브젝트를 세운다. 씬에 하나. 주둔지가 쓴다 — 도착한 기체, 세워 둔 기체, 조립기가 만든 기체.
/// 필드 씬에도 하나 — 원격 기체(<see cref="NetMechaView"/>) 세우기 전용. 세워 두기(<see cref="PlayerPilot"/> 진입)는 주둔지에서만.
///
/// 세우는 순서가 중요하다 — <c>Instantiate</c> 직후(기체의 Start 전)에 <see cref="MechaPartController.BeginFromRecord"/>를 불러야
/// 기본 구성이 덮지 않는다. 세운 기체에는 아무도 타지 않는다. 타는 건 부르는 쪽(<see cref="PlayerPilot.Board"/>).
/// </summary>
public class MechaSpawner : MonoBehaviour
{
    [Tooltip("플레이어 기체 프리팹. 장비 없이 서고 기록이 입힌다.")]
    [SerializeField] private Player _mechaPrefab;

    [Tooltip("센터타워가 없을 때 돌아온 기체가 서는 자리. 비우면 이 오브젝트 자리.")]
    [SerializeField] private Transform _arrivalPoint;

    public static MechaSpawner Current { get; private set; }

    /// <summary>기체를 세웠다(이 컴퓨터 — 원격 기체 포함). 표현이 듣는다(조립기 작동 그림).</summary>
    public static event System.Action<Player> OnSpawnedEvent;

    /// <summary>주둔지에 들어온 기체가 서는 자리 — <b>센터타워 앞</b>. 타워가 없으면 이 씬의 도착 지점.</summary>
    public Vector2 ArrivalPosition
    {
        get
        {
            CenterTower core = CenterTower.Current;
            if (core != null) return core.ArrivalPosition;

            return _arrivalPoint != null ? _arrivalPoint.position : transform.position;
        }
    }

    private void Awake() => Current = this;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => OnSpawnedEvent = null;

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    /// <summary>세우기만 한다 — 월드 리셋은 하지 않는다(씬 진입이면 부르는 쪽이 먼저 <see cref="RunSession.ResetWorld"/>).</summary>
    public Player Spawn(MechaRecord record, Vector2 position, List<ItemStack> leftover = null)
    {
        if (_mechaPrefab == null)
        {
            Debug.LogError("[MechaSpawner] 기체 프리팹이 없습니다.", this);
            return null;
        }

        Player mecha = Instantiate(_mechaPrefab, position, Quaternion.identity);

        MechaPartController parts = mecha.GetCompo<MechaPartController>();
        if (parts != null) parts.BeginFromRecord(record, leftover);
        if (GarrisonZone.Current != null) GarrisonZone.Protect(mecha);

        OnSpawnedEvent?.Invoke(mecha);
        return mecha;
    }
}
