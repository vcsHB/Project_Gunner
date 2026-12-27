using System;
using UnityEngine;

/// <summary>
/// 플레이어가 탈 수 있는 기체. 조종하는 쪽은 <see cref="PlayerPilot"/>이다.
///
/// 입력은 기체에 없다 — 탄 조종권의 것을 빌린다(<see cref="Input"/>). 아무도 안 타면 null이고 기체는 서 있는다.
/// 입력을 구독하는 컴포넌트는 <see cref="OnInputChangedEvent"/>로 갈아 끼운다 — 초기화 때 한 번 붙이고 끝내면 갈아탄 뒤에 안 움직인다.
/// </summary>
public class Player : Agent
{
    /// <summary>입력이 바뀌었다(탔다·내렸다). (이전, 지금) — 어느 쪽이든 null일 수 있다.</summary>
    public event Action<PlayerInput, PlayerInput> OnInputChangedEvent;

    /// <summary>순간이동했다(리스폰·맵 교체·치트). 이 기체를 따라가는 카메라(<see cref="CameraFollowEffector"/>)가 듣고 바로 옮긴다.</summary>
    public event Action OnTeleportedEvent;

    /// <summary>자리를 옮긴 쪽이 다 옮긴 뒤 부른다(<see cref="RunController"/>·<see cref="FieldMap"/>).</summary>
    public void NotifyTeleported() => OnTeleportedEvent?.Invoke();

    /// <summary>탄 조종권. 없으면 null.</summary>
    public PlayerPilot Pilot { get; private set; }

    public PlayerInput Input => Pilot != null ? Pilot.Input : null;

    public bool IsPiloted => Pilot != null;

    /// <summary>
    /// 협동: 다른 사람 기체를 이 컴퓨터에서 비추는 것(<see cref="NetMechaView"/>). 조종권이 없고, 저장·세워 두기·고르기·탑승에서 빠진다.
    /// 혼자면 늘 false.
    /// </summary>
    public bool IsRemoteView { get; internal set; }

    /// <summary>
    /// 비춤 기체를 세우는 중(<see cref="NetMechaTransport"/>가 Spawn 앞뒤로 켜고 끈다) — Awake부터 <see cref="IsRemoteView"/>가 켜져 있게.
    /// 조립(BeginFromRecord)·보호 중에 비춤 거르기가 이미 먹는다.
    /// </summary>
    internal static bool SpawningRemoteView;

    protected override void Awake()
    {
        if (SpawningRemoteView) IsRemoteView = true;
        base.Awake();
    }

    /// <summary>비춤 기체의 주인 클라 번호(<see cref="NetMechaView.Begin"/>). 내 기체면 뜻 없음.</summary>
    public ulong RemoteOwner { get; internal set; }

    /// <summary>
    /// 같은 사람의 기체인가 — 내 것끼리, 또는 같은 주인의 비춤끼리. 사람 사이 아군 사격을 막는다(<see cref="CasterBase"/>, D-5).
    /// 혼자면 비춤이 없어 늘 true.
    /// </summary>
    public static bool SamePerson(Player a, Player b)
    {
        if (a == null || b == null) return true;
        if (a.IsRemoteView != b.IsRemoteView) return false;
        return !a.IsRemoteView || a.RemoteOwner == b.RemoteOwner;
    }

    /// <summary>비추는 기체를 주인이 타고 있다(조준점을 쓴다). 내 기체면 <see cref="IsPiloted"/>.</summary>
    public bool RemotePiloted { get; internal set; }

    /// <summary>누가 타고 있다 — 여기서든 주인 쪽에서든.</summary>
    public bool IsControlled => IsPiloted || RemotePiloted;

    /// <summary>씬에 내 기체(비춤 아님)가 하나라도 있나.</summary>
    public static bool AnyLocal()
    {
        foreach (Player mecha in FindObjectsByType<Player>(FindObjectsSortMode.None))
            if (mecha != null && !mecha.IsRemoteView) return true;
        return false;
    }

    /// <summary><see cref="PlayerPilot.Board"/>만 부른다.</summary>
    internal void SetPilot(PlayerPilot pilot)
    {
        if (Pilot == pilot) return;

        PlayerInput previous = Input;
        Pilot = pilot;

        if (previous != Input)
            OnInputChangedEvent?.Invoke(previous, Input);
    }
}
