using System;

// 작업 일시정지 — 켜진 터의 드론 공사(짓기·올리기·헐기·고치기) 전부를 멈춘다. 터마다(SiteState.WorkPausedMs), 저장에 남는다.
// 멈춘 동안: 타이머 없음, 새로 맡기지 않음. 표시용 "지금" = 멈춘 시각(WorkNowMs).
// 풀 때: 멈춘 길이만큼 하는 중인 공사·날던 드론의 시각을 미룬다 → 이어서 Arm·Dispatch.
public sealed partial class BaseState
{
    /// <summary>켜진 터의 공사가 멈춰 있다.</summary>
    public bool IsWorkPaused => ActiveSite.WorkPausedMs > 0;

    /// <summary>공사 시각을 읽는 "지금" — 멈춰 있으면 멈춘 시각. 진행률·남은 시간·드론 위치 표시는 이걸로.</summary>
    public long WorkClockMs => ActiveSite.WorkPausedMs > 0 ? ActiveSite.WorkPausedMs : WorldClock.NowMs;

    /// <summary><see cref="WorkClockMs"/> — 상태가 아직 없으면 <see cref="WorldClock.NowMs"/>.</summary>
    public static long WorkNowMs => s_current != null ? s_current.WorkClockMs : WorldClock.NowMs;

    /// <summary>켜진 터의 공사를 멈추거나 잇는다. 바뀌었으면 true. 호스트·혼자만(손님은 명령 <see cref="BaseCommandType.WorkPause"/>).</summary>
    public bool SetWorkPaused(bool paused)
    {
        if (paused == IsWorkPaused) return false;

        long now = WorldClock.NowMs;
        if (paused)
        {
            ActiveSite.WorkPausedMs = Math.Max(1L, now);
            foreach (TimerHandle h in _timers.Values) WorldClock.Cancel(h);
            _timers.Clear();
        }
        else
        {
            long shift = Math.Max(0L, now - ActiveSite.WorkPausedMs);
            ActiveSite.WorkPausedMs = 0;

            for (int i = 0; i < Buildings.Count; i++)
            {
                BuildingRecord r = Buildings[i];
                if (!r.IsWorking) continue;
                r.jobDepartMs += shift;
                r.jobStartMs += shift;
                r.jobEndMs += shift;
            }

            for (int i = 0; i < Drones.Count; i++)
            {
                DroneState d = Drones[i];
                if (d.IsBusy)
                {
                    d.departMs += shift;
                    d.arriveMs += shift;
                }
                else d.freeMs = Math.Max(d.freeMs, now); // 멈춘 동안 쉰 몫으로 앞당겨 떠나지 않게
            }

            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].IsWorking) Arm(Buildings[i]);
            Dispatch(now);
        }

        for (int i = 0; i < Buildings.Count; i++)
            if (Buildings[i].HasJob) OnBuildingChangedEvent?.Invoke(Buildings[i]);
        return true;
    }
}
