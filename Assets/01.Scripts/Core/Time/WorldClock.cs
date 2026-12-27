using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <b>절대 시각</b>(실제 세계의 UTC <b>밀리초, 정수</b>)과 그 위의 타이머. 건설·생산·쿨다운처럼 <b>게임을 꺼도 흐르는</b> 시간은 전부 이걸로 잰다.
/// <see cref="GameTime"/>(timeScale·멈춤)과 다르다 — 이쪽은 멈추지 않고, 게임 프레임과 무관하다.
///
/// <b>규칙: 절대 시각은 여기서만 읽는다.</b> <c>DateTime.Now</c>·<c>DateTime.UtcNow</c>를 직접 부르지 않는다.
/// 멀티에서 기준 시각이 호스트·서버로 바뀌면(<see cref="SetSource"/>) 그 한 줄만 바꾸면 되게.
/// <b>정수(밀리초 <c>long</c>)다</b>(RULES) — 같은 기록이면 모든 클라이언트가 같은 끝 시각을 계산해야 한다. 데이터의 실수 초는 <see cref="SecondsToMs"/>로 들어올 때 한 번만 바꾼다.
///
/// | 쓰는 법 | 무엇 |
/// |---|---|
/// | 끝나는 시각을 <b>데이터에 적는다</b> | 기록(예: <see cref="BuildingRecord.jobEndMs"/>)에 시작·끝 시각을 남긴다. 저장·불러오기·접속 끊김에도 그대로 맞다 |
/// | 끝날 때 알림이 필요하면 <see cref="Schedule"/> | 힙 하나에 모아 프레임마다 한 번만 맨 앞을 본다 — 타이머가 천 개여도 프레임당 비용은 끝난 것만큼 |
/// | 쌓이는 생산(시간당 N개) | 타이머를 쓰지 않는다. "마지막으로 거둔 시각"만 적고, 거둘 때 (지금 − 그때) × 속도로 계산한다 — 꺼진 동안의 몫도 같은 식 |
///
/// <b>꺼진 동안</b> — 접속을 끊은 시각(<see cref="BaseState.LastSeenMs"/>)과 다시 들어온 시각을 비교한다.
/// 끝 시각이 지난 타이머는 다시 걸 때(<see cref="Schedule"/>) 바로 다음 프레임에 끝난다 — 따로 따라잡는 코드가 없다.
/// 앱이 내려갔다 올라오면(<see cref="OnResumedEvent"/>) 쉰 초를 알린다. 끄고 켜는 경우는 저장이 마지막 시각을 넘겨준다.
///
/// <b>시계 되감기</b> — 한 실행 안에서는 뒤로 가지 않는다(<see cref="NowMs"/>는 단조). 실행 사이의 조작은 막지 못한다 — 서버 시각(멀티)에서 막는다.
/// 정적인 이유 — 시각은 프로세스에 하나다(<see cref="GameRandom"/>과 같은 판단).
/// </summary>
public static class WorldClock
{
    /// <summary>앱이 내려갔다가 돌아왔다(쉰 밀리초). 화면 갱신·알림용 — 계산은 시각 비교로 이미 맞다.</summary>
    public static event Action<long> OnResumedEvent;

    /// <summary>앱이 내려가거나 꺼지기 직전. 마지막 시각을 적을 기회(<see cref="BaseState.LastSeenMs"/>).</summary>
    public static event Action OnSuspendingEvent;

    private struct Entry
    {
        public long endMs;
        public int id;
    }

    private static readonly List<Entry> s_heap = new();
    private static readonly Dictionary<int, Action> s_pending = new();

    private static Func<long> s_source = SystemUtc;
    private static long s_offset;
    private static long s_last;
    private static long s_suspendedAt;
    private static int s_nextId = 1;

    /// <summary>지금(UTC 밀리초, 유닉스 기준). 한 실행 안에서 줄지 않는다.</summary>
    public static long NowMs
    {
        get
        {
            long now = s_source() + s_offset;
            if (now > s_last) s_last = now;
            return s_last;
        }
    }

    /// <summary>[개발용] 지금까지 감은 밀리초(<see cref="Skip"/>).</summary>
    public static long SkippedMs => s_offset;

    /// <summary>걸려 있는 타이머 수.</summary>
    public static int PendingCount => s_pending.Count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        s_heap.Clear();
        s_pending.Clear();
        s_source = SystemUtc;
        s_follow = 0;
        s_following = false;
        s_offset = 0;
        s_last = 0;
        s_suspendedAt = 0;
        s_nextId = 1;
        OnResumedEvent = null;
        OnSuspendingEvent = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDriver()
    {
        GameObject go = new("[WorldClock]") { hideFlags = HideFlags.HideInHierarchy };
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<WorldClockDriver>();
    }

    private static long SystemUtc() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>기준 시각을 바꾼다 — 멀티에서 호스트·서버 시각(UTC 밀리초). null이면 이 PC의 시각.</summary>
    public static void SetSource(Func<long> source) => s_source = source ?? SystemUtc;

    private static long s_follow;
    private static bool s_following;

    /// <summary>호스트를 따라간다 — 협동 게스트. <paramref name="hostNowMs"/> = 호스트의 <see cref="NowMs"/>(보낸 순간). 1초 넘게 어긋날 때만 고친다(앞으로만 — 단조).</summary>
    public static void FollowHost(long hostNowMs)
    {
        long delta = hostNowMs - SystemUtc() - s_offset;
        if (s_following && Math.Abs(delta - s_follow) < 1000) return;

        s_follow = delta;
        s_following = true;
        s_source = () => SystemUtc() + s_follow;
    }

    /// <summary>
    /// 호스트 따라가기를 그만둔다 — 이 PC 시각으로. 단조는 지킨다: 호스트가 앞서 있었으면 이 PC 시각이 따라잡을 때까지 멈춰 있다
    /// (1초 넘게 어긋났을 때만 따라가므로 보통 몇 초). 뒤로 가면 걸린 타이머 끝 시각이 어긋난다.
    /// </summary>
    public static void StopFollowing()
    {
        if (!s_following) return;
        s_following = false;
        s_follow = 0;
        s_source = SystemUtc;
    }

    /// <summary>
    /// 데이터의 실수 초(SO의 짓는 시간·제작 시간)를 밀리초로. <b>들어오는 경계에서 한 번만</b> 부른다 — 기록에는 결과(정수)만 적는다.
    /// 1ms 단위 반올림이라 같은 데이터면 어느 기기에서나 같은 값이다.
    /// </summary>
    public static long SecondsToMs(double seconds) => seconds <= 0 ? 0 : (long)Math.Round(seconds * 1000.0);

    /// <summary>[개발용] 시간을 앞으로 감는다(밀리초). 끝난 타이머는 다음 프레임에 끝난다.</summary>
    public static void Skip(long ms)
    {
        if (ms <= 0) return;

        s_offset += ms;
        OnResumedEvent?.Invoke(ms);
    }

    /// <summary>[개발용] 저장에서 읽은 감은 양을 되돌린다(켤 때 한 번, <see cref="SaveSystem"/>). 알림 없음 — 감은 시각으로 적힌 끝 시각이 어긋나지 않게.</summary>
    public static void RestoreSkip(long ms)
    {
        if (ms > s_offset) s_offset = ms;
    }

    /// <summary>[시작, 끝] 사이에서 지금의 진행률(0~1). 표시용.</summary>
    public static float Progress(long startMs, long endMs)
    {
        if (endMs <= startMs) return 1f;
        return Mathf.Clamp01((float)((double)(NowMs - startMs) / (endMs - startMs)));
    }

    /// <summary>끝까지 남은 밀리초(0 이상).</summary>
    public static long RemainingMs(long endMs) => Math.Max(0L, endMs - NowMs);

    /// <summary>끝까지 남은 초(0 이상). <b>표시용</b> — 계산에는 <see cref="RemainingMs"/>.</summary>
    public static double RemainingSeconds(long endMs) => RemainingMs(endMs) * 0.001;

    #region 타이머

    /// <summary><paramref name="endMs"/>(UTC 밀리초)가 되면 한 번 부른다. 이미 지났으면 다음 프레임에. 판정(완료 처리)은 데이터 쪽이 하고, 이건 깨우기만.</summary>
    public static TimerHandle Schedule(long endMs, Action onDone)
    {
        if (onDone == null) return default;

        int id = s_nextId++;
        s_pending[id] = onDone;
        Push(new Entry { endMs = endMs, id = id });

        return new TimerHandle(id, endMs);
    }

    /// <summary>걸어 둔 것을 거둔다. 힙에서는 꺼낼 때 버린다(지연 삭제) — 거두기가 O(1).</summary>
    public static void Cancel(TimerHandle handle)
    {
        if (handle.IsValid) s_pending.Remove(handle.Id);
    }

    public static bool IsPending(TimerHandle handle) => handle.IsValid && s_pending.ContainsKey(handle.Id);

    /// <summary>프레임마다 한 번(<see cref="WorldClockDriver"/>). 끝난 것만 꺼낸다.</summary>
    internal static void Tick()
    {
        if (s_heap.Count == 0) return;

        long now = NowMs;

        while (s_heap.Count > 0 && s_heap[0].endMs <= now)
        {
            Entry top = Pop();
            if (!s_pending.Remove(top.id, out Action onDone)) continue;

            try { onDone(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    internal static void Suspend()
    {
        s_suspendedAt = NowMs;
        OnSuspendingEvent?.Invoke();
    }

    /// <summary>[개발용] 앱이 내려갔다가 ms 뒤에 돌아온 것처럼 — 내려감(<see cref="OnSuspendingEvent"/>)과 돌아옴(<see cref="OnResumedEvent"/>)을 한 쌍으로. 감기 알림은 따로 안 낸다.</summary>
    public static void SimulateAway(long ms)
    {
        if (ms <= 0) return;

        Suspend();
        s_offset += ms;
        Resume();
    }

    internal static void Resume()
    {
        if (s_suspendedAt <= 0) return;

        long away = NowMs - s_suspendedAt;
        s_suspendedAt = 0;

        if (away > 0) OnResumedEvent?.Invoke(away);
    }

    private static void Push(Entry entry)
    {
        s_heap.Add(entry);

        int i = s_heap.Count - 1;
        while (i > 0)
        {
            int parent = (i - 1) / 2;
            if (s_heap[parent].endMs <= s_heap[i].endMs) break;

            (s_heap[parent], s_heap[i]) = (s_heap[i], s_heap[parent]);
            i = parent;
        }
    }

    private static Entry Pop()
    {
        Entry top = s_heap[0];
        int last = s_heap.Count - 1;

        s_heap[0] = s_heap[last];
        s_heap.RemoveAt(last);

        int i = 0;
        int count = s_heap.Count;
        while (true)
        {
            int left = i * 2 + 1;
            if (left >= count) break;

            int right = left + 1;
            int smallest = right < count && s_heap[right].endMs < s_heap[left].endMs ? right : left;
            if (s_heap[i].endMs <= s_heap[smallest].endMs) break;

            (s_heap[i], s_heap[smallest]) = (s_heap[smallest], s_heap[i]);
            i = smallest;
        }

        return top;
    }

    #endregion
}

/// <summary><see cref="WorldClock.Schedule"/>이 돌려주는 표. 거둘 때 쓴다. 저장하지 않는다 — 저장은 끝 시각(데이터)으로.</summary>
public readonly struct TimerHandle
{
    public readonly int Id;
    public readonly long EndMs;

    public TimerHandle(int id, long endMs)
    {
        Id = id;
        EndMs = endMs;
    }

    public bool IsValid => Id != 0;
}
