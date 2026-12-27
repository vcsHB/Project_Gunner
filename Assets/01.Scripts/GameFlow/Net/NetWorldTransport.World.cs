using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 세계 — 시드. 종류 값 <see cref="KindSeed"/>부터는 적이 아닌 월드 소식(전리품은 <c>NetWorldTransport.Loot.cs</c>).
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Seed | 호스트 → 게스트 | <see cref="SeedWire"/> — 호스트의 마지막 판 시드(<see cref="RunSession.CurrentSeed"/>). 들어오자마자 한 번, 호스트 판 리셋마다 다시 |
///
/// 게스트는 받은 시드를 <see cref="HostSeed"/>에만 둔다 — 같이 출격할 때(D-7) 그것으로 판을 연다. 혼자 나가는 판은 제 시드
/// (<see cref="RunSession.SeedOverride"/>는 건드리지 않는다).
/// 판 리셋(적·적재함·바닥 아이템 지우기)은 거울을 비추는 동안 호스트만 — <see cref="RunController"/>가 <see cref="MirrorsWorld"/>면 건너뛴다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindSeed = 20;

    [Serializable]
    public sealed class SeedWire
    {
        public int s;
    }

    /// <summary>게스트: 호스트의 마지막 판 시드. 없으면 null. 같이 출격(D-7)할 때 쓴다.</summary>
    public static int? HostSeed { get; private set; }

    /// <summary>게스트로 주둔지에 있다 — 적·적재함·바닥 아이템은 호스트 것(비춤·거울). 판 리셋이 지우지 않는다.</summary>
    public static bool MirrorsWorld => IsGuest && InGarrison;

    // 호스트: 마지막으로 게스트 전원에게 보낸 시드.
    private static int s_seedSent;

    private static void ClearSession()
    {
        HostSeed = null;
        s_seedSent = 0;
        ClearLoot();
    }

    // 호스트: 판 리셋으로 시드가 바뀌었으면 다시 보낸다(주둔지 밖에서도).
    private static void TickHostSeed(NetworkManager nm)
    {
        int seed = RunSession.CurrentSeed;
        if (seed == 0 || seed == s_seedSent || nm.ConnectedClientsIds.Count <= 1) return;
        s_seedSent = seed;
        SendToGuests(nm, KindSeed, JsonUtility.ToJson(new SeedWire { s = seed }));
    }

    private static void SendSeed(ulong clientId)
    {
        NetworkManager nm = s_manager;
        if (nm == null || !s_channel.IsRegistered || !nm.IsServer) return;
        if (RunSession.CurrentSeed == 0) return; // 이 세션에서 아직 판 리셋이 없었다(주둔지로 바로 시작) — 필드 판을 열 때 보낸다(D-7)
        s_channel.Send(nm, clientId, KindSeed, JsonUtility.ToJson(new SeedWire { s = RunSession.CurrentSeed }));
    }

    private static void ReceiveWorld(NetworkManager nm, ulong sender, byte kind, string json)
    {
        bool fromHost = !nm.IsServer && sender == NetworkManager.ServerClientId;

        if (kind == KindSeed)
        {
            if (!fromHost) return;
            SeedWire wire = JsonUtility.FromJson<SeedWire>(json);
            if (wire == null) return;
            HostSeed = wire.s;
            return;
        }

        ReceiveLoot(nm, sender, fromHost, kind, json);
    }
}
