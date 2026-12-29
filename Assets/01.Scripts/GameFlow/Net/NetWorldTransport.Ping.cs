using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 — 지도 핑(<see cref="MapPings"/>, U-4). 잠깐 뜨는 것이라 저장·정본 없음. 같은 판끼리만.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Ping | 호스트 → 같은 판 게스트 / 게스트 → 호스트(→ 다른 같은 판 게스트로 넘김) | <see cref="PingWire"/> — 정수 칸·글·색 번호·남은 ms |
///
/// 남은 시간으로 보낸다 — 컴퓨터마다 <see cref="WorldClock"/>이 달라 끝 시각은 안 맞는다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindPing = 38;

    [Serializable]
    public sealed class PingWire
    {
        public int x, y, c, l; // 칸, 색 번호, 남은 ms
        public string t;
    }

    private static readonly Pings s_pings = new();

    /// <summary>확인용 — 핑 몸 JSON 왕복.</summary>
    public static string PingToJson(Vector2Int cell, string text, int color, int lifeMs)
        => JsonUtility.ToJson(new PingWire { x = cell.x, y = cell.y, t = text, c = color, l = lifeMs });

    private static void ApplyPing(PingWire wire)
    {
        if (wire == null) return;
        MapPings.Receive(new Vector2Int(wire.x, wire.y), wire.t ?? string.Empty, wire.c, wire.l);
    }

    private static bool ReceivePing(NetworkManager nm, ulong sender, bool fromHost, byte kind, string json)
    {
        if (kind != KindPing) return false;

        if (fromHost)
        {
            if (SharesWithHost) ApplyPing(JsonUtility.FromJson<PingWire>(json));
            return true;
        }

        // 호스트 — 같은 판 게스트가 찍었다. 보이고 다른 같은 판 게스트에게 넘긴다.
        if (!nm.IsServer || sender == NetworkManager.ServerClientId || !HostSharesWith(sender)) return true;
        PingWire wire = JsonUtility.FromJson<PingWire>(json);
        if (wire == null) return true;
        ApplyPing(wire);
        SendToGuestsExcept(nm, sender, KindPing, JsonUtility.ToJson(wire));
        return true;
    }

    private sealed class Pings : MapPings.INet
    {
        public void Send(Vector2Int cell, string text, int color, int lifeMs)
        {
            NetworkManager nm = s_manager;
            if (nm == null || !s_channel.IsRegistered) return;

            string json = PingToJson(cell, text, color, lifeMs);
            if (nm.IsServer)
            {
                if (HostActive(out _)) SendToGuests(nm, KindPing, json);
            }
            else if (SharesWithHost) s_channel.Send(nm, NetworkManager.ServerClientId, KindPing, json);
        }
    }
}
