using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>주둔지 상태</b> — 플레이어 한 명의 것이 아니라 <b>기지 하나의 것</b>(2026-11-30, 공유 기지).
/// 판 밖 상태(<see cref="PlayerProfile"/>)에서 떼어 냈다. 플레이어마다 다른 것(창고·격납고·탄 기체)은 그쪽에 남는다.
///
/// | | 무엇 |
/// |---|---|
/// | <see cref="Seed"/> | 기지 맵의 시드. 자원 블록 배치, 나중에는 적 전초기지 자리까지 |
/// | <see cref="Nodes"/> | 캔 자원 블록(생성 순번 → 남은 개수) |
/// | <see cref="Buildings"/> | 지은 건물 — 자리·레벨·짓는 중이면 끝 시각 |
/// | <see cref="LastSeenUtc"/> | 마지막으로 본 시각. 다시 들어올 때 꺼진 동안을 잰다(<see cref="WorldClock"/>) |
///
/// <b>건설은 씬과 무관하게 흐른다.</b> 타이머는 이 상태가 건다 — 필드에 나가 있어도 끝나면 레벨이 오른다.
/// 기지 씬의 표현(<see cref="BaseBuilder"/>)은 <see cref="OnBuildingChangedEvent"/>를 듣기만 한다.
///
/// 지금은 프로세스에 하나(<see cref="Current"/>). 멀티에서는 호스트가 들고 손님은 받아 본다 — 플레이어별 상태가 아니라 정적이어도 된다(RULES).
/// 저장은 M7 — 모양은 그대로 저장할 수 있게 둔다(값과 시각만).
/// </summary>
public sealed class BaseState
{
    /// <summary>건물이 바뀌었다 — 생김·레벨 오름·짓기 시작·헐림.</summary>
    public static event Action<BuildingRecord> OnBuildingChangedEvent;

    /// <summary>건물이 헐렸다.</summary>
    public static event Action<BuildingRecord> OnBuildingRemovedEvent;

    private static BaseState s_current;

    public static BaseState Current => s_current ??= new BaseState(Environment.TickCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_current = null;
        OnBuildingChangedEvent = null;
        OnBuildingRemovedEvent = null;
    }

    private readonly Dictionary<int, TimerHandle> _timers = new();
    private int _nextBuildingId = 1;

    public BaseState(int seed)
    {
        Seed = seed;
        LastSeenUtc = WorldClock.Now;
        WorldClock.OnSuspendingEvent += () => LastSeenUtc = WorldClock.Now;
    }

    public int Seed { get; }

    /// <summary>캔 자원 블록(생성 순번 → 남은 개수). 캔 것만 적힌다. 다 캔 것은 0 — 잔해로 다시 선다.</summary>
    public Dictionary<int, int> Nodes { get; } = new();

    public List<BuildingRecord> Buildings { get; } = new();

    public double LastSeenUtc { get; set; }

    public BuildingRecord Find(int id)
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].id == id) return Buildings[i];

        return null;
    }

    /// <summary>새 건물을 적는다(아직 짓기 전 — 레벨 0). 값 확인·지불은 부르는 쪽(<see cref="BaseBuilder"/>).</summary>
    public BuildingRecord Add(int dataId, Vector2Int cell)
    {
        BuildingRecord record = new() { id = _nextBuildingId++, dataId = dataId, cell = cell };
        Buildings.Add(record);
        return record;
    }

    public void Remove(BuildingRecord record)
    {
        if (record == null || !Buildings.Remove(record)) return;

        CancelTimer(record.id);
        OnBuildingRemovedEvent?.Invoke(record);
    }

    /// <summary>다음 레벨을 짓기 시작한다. 0초면 바로 끝난다.</summary>
    public void BeginConstruction(BuildingRecord record, double seconds)
    {
        if (record == null || record.IsPending) return;

        double now = WorldClock.Now;
        record.pendingStartUtc = now;
        record.pendingEndUtc = now + Math.Max(0, seconds);

        if (seconds <= 0)
        {
            Complete(record);
            return;
        }

        Arm(record);
        OnBuildingChangedEvent?.Invoke(record);
    }

    /// <summary>불러온 뒤(M7) 짓는 중인 것들의 타이머를 다시 건다. 이미 지난 것은 다음 프레임에 끝난다.</summary>
    public void ResumeTimers()
    {
        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].IsPending) Arm(Buildings[i]);
    }

    /// <summary>[개발용] 짓는 중인 것을 바로 끝낸다.</summary>
    public void FinishNow(BuildingRecord record)
    {
        if (record != null && record.IsPending) Complete(record);
    }

    private void Arm(BuildingRecord record)
    {
        CancelTimer(record.id);

        int id = record.id;
        _timers[id] = WorldClock.Schedule(record.pendingEndUtc, () =>
        {
            _timers.Remove(id);
            BuildingRecord target = Find(id);
            if (target != null && target.IsPending) Complete(target);
        });
    }

    private void Complete(BuildingRecord record)
    {
        CancelTimer(record.id);

        record.level++;
        record.pendingStartUtc = 0;
        record.pendingEndUtc = 0;

        OnBuildingChangedEvent?.Invoke(record);
    }

    private void CancelTimer(int id)
    {
        if (_timers.Remove(id, out TimerHandle handle)) WorldClock.Cancel(handle);
    }
}
