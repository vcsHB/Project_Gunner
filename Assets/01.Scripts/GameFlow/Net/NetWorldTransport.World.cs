using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 세계 — 시드. 종류 값 <see cref="KindSeed"/>부터는 적이 아닌 월드 소식(전리품은 <c>NetWorldTransport.Loot.cs</c>).
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Seed | 호스트 → 게스트 | <see cref="SeedWire"/> — 호스트의 마지막 판 시드(<see cref="RunSession.CurrentSeed"/>). 들어오자마자 한 번 |
///
/// 게스트는 받은 시드를 <see cref="RunSession.SeedOverride"/>에 둔다(다음 판 리셋이 같은 시드로 — 필드 합류 D-7). 세션이 끝나면 되돌린다.
/// 판 리셋(적·적재함·바닥 아이템 지우기)은 호스트만 — <see cref="RunController"/>가 <see cref="IsGuest"/>면 건너뛴다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindSeed = 20;

    [Serializable]
    public sealed class SeedWire
    {
        public int s;
    }

    // 게스트: 우리가 넣은 시드인지(세션 끝에 그것만 되돌린다 — 시험이 넣은 값은 두고).
    private static bool s_seedApplied;
    private static int s_seedValue;

    private static void ClearSession()
    {
        if (s_seedApplied && RunSession.SeedOverride == s_seedValue) RunSession.SeedOverride = null;
        s_seedApplied = false;
        s_seedValue = 0;
        ClearLoot();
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
            s_seedApplied = true;
            s_seedValue = wire.s;
            RunSession.SeedOverride = wire.s;
            return;
        }

        ReceiveLoot(nm, sender, fromHost, kind, json);
    }
}
