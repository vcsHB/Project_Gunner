using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 필드 — 자원 블록(<see cref="ResourceNode"/>, <see cref="ResourceFieldGenerator.Field"/>) 남은 개수. 호스트가 정본.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Nodes | 호스트 → 게스트 | <see cref="NodesWire"/> — (순번, 남은 개수) 짝. 같은 판에 들어오면 전체(f), 그 뒤 바뀐 것만 |
/// | Mine | 게스트 → 호스트 | <see cref="MineWire"/> — 게스트 드릴이 채운 개수. 호스트가 남은 만큼 깎고 자원을 Granted로 |
///
/// 게스트는 캐도 스스로 줄이지 않는다 — 남은 개수는 Nodes로만(<see cref="ResourceNode.SetRemaining"/>, 늘지 않음).
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindNodes = 36;
    private const byte KindMine = 37;

    // 한 번에 묻는 개수 상한(드릴 한 프레임) — 넘으면 자른다.
    private const int MaxMinePerRequest = 10;

    [Serializable]
    public sealed class NodesWire
    {
        public List<int> c = new(); // 순번, 남은 개수
        public bool f;
    }

    [Serializable]
    public sealed class MineWire
    {
        public int i, n;
    }

    private static readonly Mines s_mines = new();
    private static readonly Dictionary<int, int> s_nodesSent = new();
    private static readonly HashSet<ulong> s_nodesFresh = new();
    private static ResourceFieldGenerator s_nodesSource;

    private static void ClearOre()
    {
        s_nodesSent.Clear();
        s_nodesFresh.Clear();
        s_nodesSource = null;
    }

    private static void OreGuestMoved(ulong clientId) => s_nodesFresh.Add(clientId);

    private static void OreClientLeft(ulong clientId) => s_nodesFresh.Remove(clientId);

    // 필드에 있을 때의 자원 블록 배치.
    private static ResourceFieldGenerator FieldNodes(bool host)
        => FieldBlocks(host) != null ? ResourceFieldGenerator.Field : null;

    private static void TickHostOre(NetworkManager nm)
    {
        ResourceFieldGenerator field = FieldNodes(true);
        if (field != s_nodesSource)
        {
            s_nodesSource = field;
            s_nodesSent.Clear();
        }
        if (field == null || !HostActive(out _)) return;

        // 같은 판에 막 들어온 게스트 — 전체. 못 보냈으면 다음 틱에 다시.
        s_fieldScratch.Clear();
        foreach (ulong id in s_nodesFresh) if (HostSharesWith(id)) s_fieldScratch.Add(id);
        if (s_fieldScratch.Count > 0)
        {
            NodesWire full = new() { f = true };
            foreach (KeyValuePair<int, ResourceNode> kv in field.ByIndex)
                if (kv.Value != null) { full.c.Add(kv.Key); full.c.Add(kv.Value.Remaining); }
            string json = JsonUtility.ToJson(full);
            for (int i = 0; i < s_fieldScratch.Count; i++)
                if (s_channel.Send(nm, s_fieldScratch[i], KindNodes, json)) s_nodesFresh.Remove(s_fieldScratch[i]);
            s_fieldScratch.Clear();
        }

        NodesWire delta = null;
        foreach (KeyValuePair<int, ResourceNode> kv in field.ByIndex)
        {
            if (kv.Value == null) continue;
            int remaining = kv.Value.Remaining;
            if (s_nodesSent.TryGetValue(kv.Key, out int sent) && sent == remaining) continue;
            s_nodesSent[kv.Key] = remaining;
            delta ??= new NodesWire();
            delta.c.Add(kv.Key);
            delta.c.Add(remaining);
        }
        if (delta != null) SendToGuests(nm, KindNodes, JsonUtility.ToJson(delta));
    }

    private static void GuestReceiveNodes(NodesWire wire)
    {
        if (wire == null || wire.c == null || !InHostRun) return;
        ResourceFieldGenerator field = FieldNodes(false);
        if (field == null) return;

        for (int i = 0; i + 2 <= wire.c.Count; i += 2)
            if (field.TryGetNode(wire.c[i], out ResourceNode node) && node != null) node.SetRemaining(wire.c[i + 1]);
    }

    private static void HostReceiveMine(NetworkManager nm, ulong sender, MineWire wire)
    {
        if (wire == null || sender == NetworkManager.ServerClientId || !HostSharesWith(sender)) return;
        ResourceFieldGenerator field = FieldNodes(true);
        if (field == null || !field.TryGetNode(wire.i, out ResourceNode node) || node == null || node.Ore == null) return;

        int take = Mathf.Min(Mathf.Clamp(wire.n, 0, MaxMinePerRequest), node.Remaining);
        if (take <= 0) return; // 이미 다 캤다 — Nodes가 게스트를 멈춘다

        node.SetRemaining(node.Remaining - take); // 바뀐 것 → 다음 틱 Nodes
        GrantToGuest(nm, sender, new ItemStack(node.Ore.Id, take));
    }

    // 필드 자원 메시지면 받고 true.
    private static bool ReceiveOre(NetworkManager nm, ulong sender, bool fromHost, byte kind, string json)
    {
        switch (kind)
        {
            case KindNodes:
                if (fromHost && !nm.IsServer) GuestReceiveNodes(JsonUtility.FromJson<NodesWire>(json));
                return true;
            case KindMine:
                if (nm.IsServer) HostReceiveMine(nm, sender, JsonUtility.FromJson<MineWire>(json));
                return true;
            default: return false;
        }
    }

    // 합류 게스트의 제 기체가 호스트 필드 블록을 캔다 — 호스트에 묻는다.
    private sealed class Mines : ResourceNode.INetMine
    {
        public bool IsRemote(ResourceNode node, Agent miner)
        {
            if (s_manager == null || !IsGuest || !InHostRun || miner == null || miner != PlayerPilot.LocalMecha) return false;
            ResourceFieldGenerator field = FieldNodes(false);
            return field != null && field.IndexOf(node) >= 0;
        }

        public void RequestMine(ResourceNode node, int count)
        {
            ResourceFieldGenerator field = FieldNodes(false);
            int index = field != null ? field.IndexOf(node) : -1;
            if (index < 0 || count <= 0) return;
            s_channel.Send(s_manager, NetworkManager.ServerClientId, KindMine, JsonUtility.ToJson(new MineWire { i = index, n = count }));
        }
    }
}
