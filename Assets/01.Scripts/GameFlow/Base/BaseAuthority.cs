using System;
using UnityEngine;

/// <summary>
/// 기지를 누가 돌리나 — 넷코드를 모른다. 혼자·호스트 = 여기서 돌린다(<see cref="CanSimulate"/>). 게스트 = 호스트 것을 비춰 보기만(<see cref="IsMirror"/>).
///
/// | 게스트(비춤)에서 막히는 것 | 어디서 |
/// |---|---|
/// | 타이머(공사·제작·연구·수리 끝) | <see cref="BaseState.ResumeTimers"/> |
/// | 쌓기 정산(채굴·벨트·센터타워 추출) | <see cref="BaseState"/>의 Settle·SetBeltLines |
/// | 자동 수리 계획·처음 서 있는 건물 만들기 | <see cref="BaseBuilder"/> |
/// | 반복 제작 다시 걸기·게이트 공사 정산·습격 | <see cref="Fabricator"/>·<see cref="ProjectService"/>·<see cref="RaidDirector"/> |
/// | 기지 창고 끌어 옮기기 | <see cref="BaseState.Storage"/>.IsReadOnly |
///
/// 조작(짓기·연구·제작…)은 <c>BaseCommands</c>가 호스트로 보낸다. 상태는 호스트 스냅샷이 덮는다(<see cref="BaseState.ApplyMirror"/>).
/// </summary>
public static class BaseAuthority
{
    /// <summary>이 실행의 기지는 호스트 것을 비춘 것 — 계산·타이머를 돌리지 않는다.</summary>
    public static bool IsMirror { get; private set; }

    /// <summary>기지 계산(정산·타이머·자동 계획)을 여기서 돌려도 된다.</summary>
    public static bool CanSimulate => !IsMirror;

    /// <summary>비춤이 켜지고 꺼질 때.</summary>
    public static event Action OnChangedEvent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        IsMirror = false;
        OnChangedEvent = null;
    }

    public static void BeginMirror()
    {
        if (IsMirror) return;
        IsMirror = true;
        OnChangedEvent?.Invoke();
    }

    public static void EndMirror()
    {
        if (!IsMirror) return;
        IsMirror = false;
        OnChangedEvent?.Invoke();
    }
}
