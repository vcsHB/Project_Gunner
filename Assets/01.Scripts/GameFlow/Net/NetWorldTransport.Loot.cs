using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 전리품 — 잔해 적재함(<see cref="LootContainer"/>)과 바닥 아이템(<see cref="WorldItem"/>). <b>호스트 것이 정본</b>, 게스트는 거울.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Loot | 호스트 → 게스트 | <see cref="LootWire"/> — 적재함·바닥 아이템 <b>명단 통째</b>(내용·개체 상태째). 바뀌면 바로(최대 <see cref="LootSeconds"/>마다), 안 바뀌어도 <see cref="LootKeepAliveSeconds"/>마다. 없는 번호의 거울은 없앤다 |
/// | Drop | 게스트 → 호스트 | <see cref="DropWire"/> — 게스트가 떨궜다(버림·넘침). 호스트가 진짜를 만들고 명단에 꼬리표(<c>o</c>·<c>g</c>)를 달아 게스트가 제 것을 거울로 삼는다 |
/// | Pick → Granted / Denied | 게스트 ↔ 호스트 | <see cref="PickWire"/> — 거울을 주우려 함. 호스트가 진짜를 치우고 허락하면 그때 게스트 적재함으로 |
/// | View → ViewReply | 게스트 ↔ 호스트 | <see cref="ViewWire"/> — 열기 요청(허락이 와야 창이 열린다)·닫음·보는 중 알림. 한 번에 한 사람만(<see cref="LootContainer.RemoteBusy"/>) |
/// | Revoke | 호스트 → 게스트 | <see cref="CrateStateWire"/> — 차례를 거뒀다(틀린 칸 바꿈·알림 끊김). 게스트가 호스트 내용에 맞춰 되돌린다(<see cref="Reconcile"/>) |
/// | DropReject / DropCancel | 호스트 → 게스트 / 반대 | 떨굼 거절(호스트가 주둔지 밖) / 게스트가 거둔 떨굼(호스트가 치운다) |
/// | Edit | 게스트 → 호스트 | <see cref="EditWire"/> — 보던 거울 칸이 바뀌었다(꺼냄·넣음). 호스트가 그 칸을 같게. 번호(<c>q</c>)로 호스트가 따라올 때까지 명단 내용은 덮지 않는다 |
///
/// 잔해 적재함은 출처(적 번호·부위)를 달고 <b>부서짐 소식보다 먼저</b> 간다(<see cref="NoteCrateSource"/>) — 게스트가 부서짐 연출과 같은 프레임에
/// 거울을 내놓아(<see cref="WreckLoot.OfferSpawned"/>) 잔해 그림이 붙는다.
/// 협동 전제 — 호스트는 게스트 말(떨굼·칸 바꿈)을 믿는다. 개체는 컴퓨터마다 제 레지스트리에 새로(<see cref="InstanceSnapshot"/>).
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindLoot = 21;
    private const byte KindDrop = 22;
    private const byte KindPick = 23;
    private const byte KindGranted = 24;
    private const byte KindDenied = 25;
    private const byte KindView = 26;
    private const byte KindEdit = 27;
    private const byte KindViewReply = 28;
    private const byte KindRevoke = 29;
    private const byte KindDropReject = 30;
    private const byte KindDropCancel = 31;

    private const float LootSeconds = 0.1f;
    private const float LootKeepAliveSeconds = 1f;
    private const float PickTimeoutSeconds = 1.5f;
    private const float DropTimeoutSeconds = 5f;
    private const float ViewAskSeconds = 1.5f;     // 열기 요청 답을 기다리는 시간
    private const float ViewBeatSeconds = 1f;      // 게스트가 보는 중임을 알리는 간격
    private const float ViewTimeoutSeconds = 4f;   // 호스트: 이만큼 소식이 없으면 차례를 거둔다

    #region 선

    [Serializable]
    public sealed class ItemWire
    {
        public int i;        // 호스트가 붙인 번호(WorldItem.NetId)
        public uint d;       // 아이템 Id
        public int c;        // 개수
        public uint h;       // 호스트 개체 번호(0 = 없음)
        public float x, y;
        public long o = -1;  // 떨군 게스트(꼬리표) — 없으면 -1
        public int g;        // 그 게스트의 떨굼 번호
    }

    [Serializable]
    public sealed class CrateWire
    {
        public int i;
        public float x, y;
        public int cap;
        public long lk;      // 이 시각(WorldClock ms)까지 안 열림
        public int e;        // 출처 적 번호(0 = 없음)
        public int s = -1;   // 출처 부위(-1 = 기체 전체)
        public long w = -1;  // 보고 있는 사람(-1 = 없음)
        public int q;        // 그 게스트에게서 마지막으로 받은 칸 바꿈 번호
        public List<ItemStack> items = new();
    }

    [Serializable]
    public sealed class LootWire
    {
        public List<CrateWire> c = new();
        public List<ItemWire> w = new();
        public List<InstanceSnapshot> n = new();
    }

    [Serializable]
    public sealed class DropWire
    {
        public int t;
        public ItemStack st;
        public float x, y;
        public List<InstanceSnapshot> n = new();
    }

    [Serializable]
    public sealed class PickWire
    {
        public int i;
        public int c;
        public uint d;       // Granted: 아이템 Id — 거울이 이미 없어도 받을 수 있게
        public uint h;       // Granted: 호스트 개체 번호(0 = 없음)
        public List<InstanceSnapshot> n = new();
    }

    [Serializable]
    public sealed class ViewWire
    {
        public int i;
        public bool v;
        public bool b;       // 보는 중 알림(새 요청 아님)
    }

    /// <summary>ViewReply(v = 허락) · Revoke(v = 적재함이 아직 있다) — 호스트 칸 내용째.</summary>
    [Serializable]
    public sealed class CrateStateWire
    {
        public int i;
        public bool v;
        public List<ItemStack> items = new();
        public List<InstanceSnapshot> n = new();
    }

    [Serializable]
    public sealed class EditWire
    {
        public int i;
        public int q;
        public int s;
        public ItemStack st;
        public List<InstanceSnapshot> n = new();
    }

    #endregion

    #region 상태

    private struct DropTag
    {
        public ulong owner;
        public int tag;
    }

    private struct PendingDrop
    {
        public WorldItem item;
        public float at;
    }

    private struct PendingPick
    {
        public Inventory inventory;
        public float at;
    }

    private struct ViewAsk
    {
        public Agent who;
        public float at;
    }

    // 호스트
    private static readonly Dictionary<int, Vector2Int> s_crateSource = new();  // 적재함 → (적 번호, 부위)
    private static readonly Dictionary<int, ulong> s_crateViewer = new();       // 적재함 → 보는 게스트
    private static readonly Dictionary<int, float> s_viewBeat = new();          // 적재함 → 그 게스트의 마지막 소식
    private static readonly HashSet<(ulong, int)> s_cancelledDrops = new();     // 게스트가 거둔 떨굼(늦게 와도 만들지 않는다)
    private static readonly Dictionary<int, int> s_crateSeq = new();            // 적재함 → 받은 칸 바꿈 번호
    private static readonly Dictionary<int, DropTag> s_dropTags = new();        // 바닥 아이템 → 떨군 게스트 꼬리표
    private static readonly HashSet<int> s_liveScratch = new();
    private static readonly List<int> s_pruneScratch = new();
    private static readonly List<long> s_pruneScratchLong = new();
    private static int s_itemSeq;
    private static string s_lastLootJson;
    private static float s_nextLoot;
    private static float s_nextLootKeepAlive;
    private static bool s_lootDirty;

    // 게스트
    private static readonly Dictionary<int, LootContainer> s_mirrorCrates = new();
    private static readonly Dictionary<int, WorldItem> s_mirrorItems = new();
    private static readonly Dictionary<uint, uint> s_instMap = new();           // 호스트 개체 → 여기 개체
    private static readonly Dictionary<int, PendingDrop> s_pendingDrops = new();
    private static readonly Dictionary<int, PendingPick> s_picks = new();
    private static readonly Dictionary<int, int> s_editSeq = new();
    private static readonly Dictionary<int, ViewAsk> s_viewAsks = new();        // 열기 요청 — 호스트 답 기다림
    private static readonly HashSet<int> s_needReconcile = new();              // 차례 없이 칸이 바뀌었다 — 다음 명단에 맞춰 되돌린다
    private static readonly HashSet<int> s_revokedDrops = new();               // 내가 거둔 떨굼 번호 — 명단에 와도 거울로 만들지 않는다
    private static float s_nextViewBeat;
    private static readonly Dictionary<long, LootContainer> s_anchors = new();  // (적, 부위) → 잔해 그림을 붙일 거울
    private static readonly Dictionary<uint, InstanceSnapshot> s_snapScratch = new();
    private static int s_dropSeq;
    private static float s_lastLootAt = -1f;
    private static bool s_applyingLoot;
    private static bool s_spawningMirror;

    private static readonly Items s_items = new();

    private static long AnchorKey(int enemyId, int slot) => (long)enemyId * 64 + (slot + 1);

    private static void ClearLoot()
    {
        // 호스트 — 게스트가 보던 표시를 푼다
        foreach (KeyValuePair<int, ulong> kv in s_crateViewer)
        {
            LootContainer c = FindCrate(kv.Key);
            if (c != null) c.RemoteBusy = false;
        }
        s_crateSource.Clear();
        s_crateViewer.Clear();
        s_viewBeat.Clear();
        s_cancelledDrops.Clear();
        s_crateSeq.Clear();
        s_dropTags.Clear();
        s_lastLootJson = null;
        s_nextLoot = 0f;
        s_nextLootKeepAlive = 0f;
        s_nextViewBeat = 0f;
        s_itemSeq = 0;
        s_lootDirty = false;

        ClearMirrors();
        s_picks.Clear();
        s_revokedDrops.Clear();
        s_instMap.Clear();
        s_dropSeq = 0;
    }

    // 게스트 — 거울을 전부 걷는다. 보던 적재함은 호스트에 닫았다고 알린다.
    // 떨군 채 답을 못 받은 것: 주둔지에 남았으면(명단 끊김) 내 것으로 되돌리고 호스트에 거둔다고 알린다.
    // 주둔지를 떠났으면 씬과 함께 사라지고 호스트 것이 남는다.
    // 줍기 요청(s_picks)은 남긴다 — 거울이 없어도 Granted를 받아야 아이템을 잃지 않는다.
    private static void ClearMirrors()
    {
        NetworkManager nm = s_manager;
        bool guest = IsGuest;
        bool stay = guest && SharesWithHost;

        foreach (KeyValuePair<int, LootContainer> kv in s_mirrorCrates)
        {
            LootContainer c = kv.Value;
            if (c == null) continue;
            if (guest && c.ViewGranted) s_channel.Send(nm, NetworkManager.ServerClientId, KindView, JsonUtility.ToJson(new ViewWire { i = kv.Key, v = false }));
            c.ViewGranted = false;
            ReleaseHeldInstances(c.Inventory);
            UnityEngine.Object.Destroy(c.gameObject);
        }
        foreach (WorldItem item in s_mirrorItems.Values) ReleaseMirrorItem(item);
        foreach (KeyValuePair<int, PendingDrop> kv in s_pendingDrops)
        {
            PendingDrop pd = kv.Value;
            if (pd.item == null) continue;
            pd.item.IsMirror = false;
            pd.item.NetId = 0;
            if (stay) CancelDrop(nm, kv.Key);
        }

        s_mirrorCrates.Clear();
        s_mirrorItems.Clear();
        s_pendingDrops.Clear();
        s_editSeq.Clear();
        s_viewAsks.Clear();
        s_needReconcile.Clear();
        s_anchors.Clear();
        s_lastLootAt = -1f;
    }

    // 게스트: 떨굼을 거둔다 — 호스트가 이미 만들었으면 치우고, 아직이면 늦게 와도 만들지 않는다.
    private static void CancelDrop(NetworkManager nm, int tag)
    {
        s_revokedDrops.Add(tag);
        if (nm != null && IsGuest) s_channel.Send(nm, NetworkManager.ServerClientId, KindDropCancel, JsonUtility.ToJson(new PickWire { i = tag }));
    }

    private static void ReleaseMirrorItem(WorldItem item)
    {
        if (item == null || item.IsInPool || !item.IsMirror) return;
        if (item.Stack.HasInstance) ItemInstanceRegistry.Release(item.Stack.instanceId);
        item.Release();
    }

    private static void ReleaseHeldInstances(Inventory inventory)
    {
        if (inventory == null) return;
        for (int i = 0; i < inventory.Capacity; i++)
            if (inventory[i].HasInstance) ItemInstanceRegistry.Release(inventory[i].instanceId);
    }

    private static LootContainer FindCrate(int id)
    {
        IReadOnlyList<LootContainer> all = LootContainer.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].GetInstanceID() == id) return all[i];
        return null;
    }

    private static WorldItem FindItem(int netId)
    {
        IReadOnlyList<WorldItem> all = WorldItem.Active;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && !all[i].IsInPool && all[i].NetId == netId) return all[i];
        return null;
    }

    private static void AddSnapshot(List<InstanceSnapshot> into, ItemStack stack)
    {
        if (!stack.HasInstance || !ItemInstanceRegistry.TryGet(stack.instanceId, out ItemInstance inst)) return;
        into.Add(InstanceSnapshot.Of(stack.instanceId, inst));
    }

    /// <summary>받은 개체 상태로 이 컴퓨터에 새 개체를 만든다. 못 만들면 0.</summary>
    private static uint CreateFrom(InstanceSnapshot snap)
    {
        if (snap == null || ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(snap.itemId, out ItemDataSO data)) return 0;
        ItemInstance inst = ItemInstanceRegistry.Create(data);
        if (inst == null) return 0;
        snap.ApplyTo(inst);
        return inst.InstanceId;
    }

    private static InstanceSnapshot FindSnap(List<InstanceSnapshot> list, uint id)
    {
        if (list == null) return null;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].id == id) return list[i];
        return null;
    }

    /// <summary>남의 개체 번호를 이 컴퓨터 것으로. 개체가 없는 아이템은 그대로. 개체를 못 만들면 빈 칸.</summary>
    private static ItemStack LocalizeStack(ItemStack stack, InstanceSnapshot snap)
    {
        if (stack.IsEmpty) return ItemStack.Empty;
        if (!stack.HasInstance) return stack;
        uint local = CreateFrom(snap);
        return local != 0 ? new ItemStack(stack.itemId, 1, local) : ItemStack.Empty;
    }

    private static bool SameStack(ItemStack a, ItemStack b)
        => a.itemId == b.itemId && a.count == b.count && a.instanceId == b.instanceId;

    #endregion

    #region 호스트

    // 잔해 적재함이 생겼다(적의 WreckLoot/PartWreckLoot) — 출처를 적고 명단을 바로 보낸다(부서짐 소식보다 먼저).
    private static void NoteCrateSource(LootContainer container, int enemyId, int slot)
    {
        if (container == null) return;
        s_crateSource[container.GetInstanceID()] = new Vector2Int(enemyId, slot);
        if (HostActive(out NetworkManager nm)) SendLoot(nm, Time.unscaledTime, true);
    }

    private static void TickHostLoot(NetworkManager nm, float now)
    {
        if (!HostActive(out _))
        {
            s_lastLootJson = null;
            if (s_crateViewer.Count > 0) ReleaseAllViews(); // 주둔지를 떠났다·게스트가 다 나갔다
            return;
        }
        ExpireViews(nm, now);
        if (!s_lootDirty && now < s_nextLoot) return;
        SendLoot(nm, now, s_lootDirty);
    }

    private static void SendLoot(NetworkManager nm, float now, bool force)
    {
        s_nextLoot = now + LootSeconds;
        s_lootDirty = false;

        string json = JsonUtility.ToJson(CaptureLoot());
        if (!force && json == s_lastLootJson && now < s_nextLootKeepAlive) return;

        s_lastLootJson = json;
        s_nextLootKeepAlive = now + LootKeepAliveSeconds;
        SendToGuests(nm, KindLoot, json);
    }

    private static LootWire CaptureLoot()
    {
        LootWire wire = new();

        s_liveScratch.Clear();
        IReadOnlyList<LootContainer> crates = LootContainer.All;
        for (int i = 0; i < crates.Count; i++)
        {
            LootContainer c = crates[i];
            if (c == null || c.IsVanishing || c.IsMirror) continue;

            int id = c.GetInstanceID();
            s_liveScratch.Add(id);
            Vector2 at = c.transform.position;
            CrateWire cw = new() { i = id, x = at.x, y = at.y, cap = c.Inventory.Capacity, lk = c.LockedUntilMs };
            if (s_crateSource.TryGetValue(id, out Vector2Int source)) { cw.e = source.x; cw.s = source.y; }
            if (s_crateViewer.TryGetValue(id, out ulong viewer)) cw.w = (long)viewer;
            else if (c.IsViewed) cw.w = (long)NetworkManager.ServerClientId;
            if (s_crateSeq.TryGetValue(id, out int q)) cw.q = q;

            for (int s = 0; s < c.Inventory.Capacity; s++)
            {
                ItemStack stack = c.Inventory[s];
                cw.items.Add(stack);
                AddSnapshot(wire.n, stack);
            }
            wire.c.Add(cw);
        }
        Prune(s_crateSource, s_liveScratch);
        Prune(s_crateViewer, s_liveScratch);
        Prune(s_crateSeq, s_liveScratch);

        s_liveScratch.Clear();
        IReadOnlyList<WorldItem> items = WorldItem.Active;
        for (int i = 0; i < items.Count; i++)
        {
            WorldItem item = items[i];
            if (item == null || item.IsInPool || item.IsMirror || item.Stack.IsEmpty) continue;
            if (item.NetId == 0) item.NetId = ++s_itemSeq;

            s_liveScratch.Add(item.NetId);
            Vector2 at = item.transform.position;
            ItemStack stack = item.Stack;
            ItemWire iw = new() { i = item.NetId, d = stack.itemId, c = stack.count, h = stack.instanceId, x = at.x, y = at.y };
            if (s_dropTags.TryGetValue(item.NetId, out DropTag tag)) { iw.o = (long)tag.owner; iw.g = tag.tag; }
            AddSnapshot(wire.n, stack);
            wire.w.Add(iw);
        }
        Prune(s_dropTags, s_liveScratch);

        return wire;
    }

    private static void Prune<T>(Dictionary<int, T> map, HashSet<int> live)
    {
        s_pruneScratch.Clear();
        foreach (int key in map.Keys)
            if (!live.Contains(key)) s_pruneScratch.Add(key);
        for (int i = 0; i < s_pruneScratch.Count; i++) map.Remove(s_pruneScratch[i]);
    }

    // 호스트: 게스트가 다른 판으로 옮겼다 — 보던 적재함 차례를 풀고, 다음 묶음을 그 게스트에게 새로 보낸다(같은 판이면).
    private static void LootGuestMoved(ulong clientId)
    {
        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, ulong> kv in s_crateViewer)
            if (kv.Value == clientId) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++) ReleaseView(s_pruneScratch[i]);
        s_lastLootJson = null;
        s_lootDirty = true;
    }

    private static void LootClientLeft(ulong clientId)
    {
        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, ulong> kv in s_crateViewer)
            if (kv.Value == clientId) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++) ReleaseView(s_pruneScratch[i]);
        s_cancelledDrops.RemoveWhere(k => k.Item1 == clientId);
        s_lootDirty = true;
    }

    // 호스트: 그 적재함의 게스트 차례를 푼다.
    private static void ReleaseView(int id)
    {
        s_crateViewer.Remove(id);
        s_viewBeat.Remove(id);
        LootContainer c = FindCrate(id);
        if (c != null) c.RemoteBusy = false;
        s_lootDirty = true;
    }

    private static void ReleaseAllViews()
    {
        s_pruneScratch.Clear();
        s_pruneScratch.AddRange(s_crateViewer.Keys);
        for (int i = 0; i < s_pruneScratch.Count; i++) ReleaseView(s_pruneScratch[i]);
    }

    // 호스트: 보는 중 알림이 끊긴 차례를 거둔다(게스트가 주둔지를 떠났다·멈췄다). 게스트에게도 알린다 — 아직 보고 있으면 맞춰 되돌린다.
    private static void ExpireViews(NetworkManager nm, float now)
    {
        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, ulong> kv in s_crateViewer)
            if (!s_viewBeat.TryGetValue(kv.Key, out float at) || now - at > ViewTimeoutSeconds) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++)
        {
            int id = s_pruneScratch[i];
            ulong viewer = s_crateViewer[id];
            ReleaseView(id);
            SendCrateState(nm, viewer, KindRevoke, id, FindCrate(id));
        }
    }

    // 호스트 칸 내용째 답한다. v = 허락(ViewReply) · 적재함이 있다(Revoke).
    private static void SendCrateState(NetworkManager nm, ulong to, byte kind, int id, LootContainer c, bool granted = true)
    {
        CrateStateWire wire = new() { i = id, v = c != null && granted };
        if (c != null)
        {
            for (int s = 0; s < c.Inventory.Capacity; s++)
            {
                ItemStack stack = c.Inventory[s];
                wire.items.Add(stack);
                AddSnapshot(wire.n, stack);
            }
        }
        s_channel.Send(nm, to, kind, JsonUtility.ToJson(wire));
    }

    // 호스트: 받은 칸 바꿈이 틀렸다(차례 없음·없는 아이템·개수) — 차례를 거두고 호스트 내용을 보낸다. 게스트가 거기 맞춰 되돌린다.
    private static void RejectEdit(NetworkManager nm, ulong sender, int id, LootContainer c, string why)
    {
        Debug.LogWarning($"[NetWorld] {sender}의 적재함 {id} 칸 바꿈 거절 — {why}");
        if (s_crateViewer.TryGetValue(id, out ulong viewer) && viewer == sender) ReleaseView(id);
        SendCrateState(nm, sender, KindRevoke, id, c);
    }

    private static void HostReceiveDrop(NetworkManager nm, ulong sender, DropWire wire)
    {
        if (wire == null) return;
        if (s_cancelledDrops.Remove((sender, wire.t))) return; // 게스트가 이미 거뒀다

        // 주둔지가 아니면(호스트가 필드) 받지 않는다 — 게스트가 제 것으로 갖는다.
        bool valid = HostActive(out _) && HostSharesWith(sender) && !wire.st.IsEmpty && wire.st.count > 0 && wire.st.count <= 9999
                     && ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(wire.st.itemId, out _);
        ItemStack stack = valid ? LocalizeStack(wire.st, FindSnap(wire.n, wire.st.instanceId)) : ItemStack.Empty;
        WorldItem item = stack.IsEmpty ? null : WorldItemSpawner.Spawn(stack, new Vector2(wire.x, wire.y), 0f); // 떨군 쪽이 이미 흩었다
        if (item == null)
        {
            if (stack.HasInstance) ItemInstanceRegistry.Release(stack.instanceId);
            s_channel.Send(nm, sender, KindDropReject, JsonUtility.ToJson(new PickWire { i = wire.t }));
            return;
        }
        item.NetId = ++s_itemSeq;
        s_dropTags[item.NetId] = new DropTag { owner = sender, tag = wire.t };
        s_lootDirty = true;
    }

    // 호스트: 게스트가 떨굼을 거뒀다(답을 못 받아 제 것으로 되돌렸다) — 만들었으면 치운다, 아직이면 늦게 와도 만들지 않는다.
    private static void HostReceiveDropCancel(ulong sender, PickWire wire)
    {
        if (wire == null) return;
        foreach (KeyValuePair<int, DropTag> kv in s_dropTags)
        {
            if (kv.Value.owner != sender || kv.Value.tag != wire.i) continue;
            WorldItem item = FindItem(kv.Key);
            s_dropTags.Remove(kv.Key);
            if (item != null && !item.IsMirror)
            {
                if (item.Stack.HasInstance) ItemInstanceRegistry.Release(item.Stack.instanceId);
                item.Release();
            }
            s_lootDirty = true;
            return;
        }
        s_cancelledDrops.Add((sender, wire.i));
    }

    private static void HostReceivePick(NetworkManager nm, ulong sender, PickWire wire)
    {
        if (wire == null) return;
        WorldItem item = HostSharesWith(sender) ? FindItem(wire.i) : null; // 다른 판의 게스트 — 이 판의 아이템이 아니다
        if (item == null || item.IsMirror || item.Stack.IsEmpty)
        {
            s_channel.Send(nm, sender, KindDenied, JsonUtility.ToJson(new PickWire { i = wire.i }));
            return;
        }

        // 게스트는 제 거울(제 개체)을 갖는다 — 호스트 개체는 놓는다. 거울이 이미 사라졌을 때를 위해 아이템째 보낸다.
        ItemStack stack = item.Stack;
        PickWire granted = new() { i = wire.i, c = stack.count, d = stack.itemId, h = stack.instanceId };
        AddSnapshot(granted.n, stack);
        if (stack.HasInstance) ItemInstanceRegistry.Release(stack.instanceId);
        item.Release();
        s_lootDirty = true;
        s_channel.Send(nm, sender, KindGranted, JsonUtility.ToJson(granted));
    }

    private static void HostReceiveView(NetworkManager nm, ulong sender, ViewWire wire)
    {
        if (wire == null) return;
        LootContainer c = FindCrate(wire.i);
        bool mine = s_crateViewer.TryGetValue(wire.i, out ulong viewer) && viewer == sender;

        if (!wire.v)
        {
            if (mine) ReleaseView(wire.i);
            return;
        }

        if (wire.b)
        {
            // 보는 중 알림 — 차례가 이미 풀렸으면(시간 초과) 게스트를 맞춰 되돌린다.
            if (mine) s_viewBeat[wire.i] = Time.unscaledTime;
            else SendCrateState(nm, sender, KindRevoke, wire.i, c);
            return;
        }

        // 한 번에 한 사람만 — 늦은 쪽은 거절(창이 열리지 않는다).
        bool busy = !mine && (s_crateViewer.ContainsKey(wire.i) || (c != null && c.IsViewed));
        if (c == null || c.IsVanishing || busy || !HostActive(out _) || !HostSharesWith(sender))
        {
            SendCrateState(nm, sender, KindViewReply, wire.i, c, false);
            return;
        }

        s_crateViewer[wire.i] = sender;
        s_viewBeat[wire.i] = Time.unscaledTime;
        s_crateSeq.Remove(wire.i); // 새 차례 — 게스트도 번호를 0부터
        c.RemoteBusy = true;
        s_lootDirty = true;
        SendCrateState(nm, sender, KindViewReply, wire.i, c);
    }

    private static void HostReceiveEdit(NetworkManager nm, ulong sender, EditWire wire)
    {
        if (wire == null) return;
        LootContainer c = FindCrate(wire.i);
        if (c == null) { RejectEdit(nm, sender, wire.i, null, "적재함 없음"); return; }
        if (wire.s < 0 || wire.s >= c.Inventory.Capacity) { RejectEdit(nm, sender, wire.i, c, "칸 번호"); return; }
        if (!s_crateViewer.TryGetValue(wire.i, out ulong viewer) || viewer != sender) { RejectEdit(nm, sender, wire.i, c, "차례 없음"); return; }

        ItemStack next = ItemStack.Empty;
        if (!wire.st.IsEmpty)
        {
            if (ItemDatabaseSO.Instance == null || !ItemDatabaseSO.Instance.TryGet(wire.st.itemId, out ItemDataSO data))
            {
                RejectEdit(nm, sender, wire.i, c, $"모르는 아이템 {wire.st.itemId}");
                return;
            }
            if (wire.st.count <= 0 || wire.st.count > MaxStackIn(c.Inventory, data))
            {
                RejectEdit(nm, sender, wire.i, c, $"개수 {wire.st.count}");
                return;
            }
            next = LocalizeStack(wire.st, FindSnap(wire.n, wire.st.instanceId));
            if (next.IsEmpty)
            {
                RejectEdit(nm, sender, wire.i, c, "개체 상태 없음");
                return;
            }
        }

        ItemStack old = c.Inventory[wire.s];
        if (old.HasInstance && old.instanceId != next.instanceId) ItemInstanceRegistry.Release(old.instanceId); // 꺼낸 쪽이 제 개체를 갖는다
        c.Inventory.SetAt(wire.s, next);
        s_crateSeq[wire.i] = wire.q;
        s_viewBeat[wire.i] = Time.unscaledTime;
        s_lootDirty = true;
    }

    // Inventory.GetMaxStack과 같은 셈 — 9999를 넘지 않는다.
    private static int MaxStackIn(Inventory inventory, ItemDataSO data)
    {
        int max = data.MaxStackCount > 1 ? data.MaxStackCount * Mathf.Max(1, inventory.StackScale) : data.MaxStackCount;
        return Mathf.Clamp(max, 1, 9999);
    }

    #endregion

    #region 게스트

    // 거울 적재함은 바로 열지 않는다 — 호스트가 차례를 줘야(ViewReply) 연다. 그전엔 칸을 못 옮긴다.
    private sealed class Crates : LootContainer.INetCrates
    {
        public void RequestOpen(LootContainer container, Agent who)
        {
            NetworkManager nm = s_manager;
            if (container == null || who == null || nm == null || !IsGuest || !SharesWithHost) return;
            int id = MirrorId(container);
            if (id == 0) return;

            if (container.ViewGranted)
            {
                container.OpenGranted(who);
                return;
            }

            float now = Time.unscaledTime;
            if (s_viewAsks.TryGetValue(id, out ViewAsk ask) && now - ask.at < ViewAskSeconds) return;
            s_viewAsks[id] = new ViewAsk { who = who, at = now };
            s_channel.Send(nm, NetworkManager.ServerClientId, KindView, JsonUtility.ToJson(new ViewWire { i = id, v = true }));
        }
    }

    private static readonly Crates s_crates = new();

    private static int MirrorId(LootContainer c)
    {
        foreach (KeyValuePair<int, LootContainer> kv in s_mirrorCrates)
            if (kv.Value == c) return kv.Key;
        return 0;
    }

    private static Inventory LocalCargo()
    {
        Player mecha = PlayerPilot.LocalMecha;
        InventoryController cargo = mecha != null ? mecha.GetCompo<InventoryController>() : null;
        return cargo != null ? cargo.Inventory : null;
    }

    private static void FillSnapScratch(List<InstanceSnapshot> list)
    {
        s_snapScratch.Clear();
        if (list == null) return;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null) s_snapScratch[list[i].id] = list[i];
    }

    private static void GuestViewReply(NetworkManager nm, CrateStateWire wire)
    {
        if (wire == null) return;
        s_viewAsks.Remove(wire.i, out ViewAsk ask);
        if (!wire.v) return; // 다른 사람이 보는 중·없어졌다 — 열지 않는다

        bool ok = s_mirrorCrates.TryGetValue(wire.i, out LootContainer c) && c != null && ask.who != null && SharesWithHost;
        if (!ok)
        {
            s_channel.Send(nm, NetworkManager.ServerClientId, KindView, JsonUtility.ToJson(new ViewWire { i = wire.i, v = false }));
            return;
        }

        // 새 차례 — 번호를 0부터, 내용은 호스트 것 그대로.
        s_editSeq.Remove(wire.i);
        if (s_needReconcile.Remove(wire.i)) Reconcile(c, wire);
        else
        {
            FillSnapScratch(wire.n);
            ApplyCrateContents(c, wire.items);
        }
        c.ViewGranted = true;
        c.OpenGranted(ask.who);
    }

    // 호스트가 차례를 거뒀다(시간 초과·틀린 칸 바꿈) — 창을 닫고 호스트 내용에 맞춰 내 적재함까지 되돌린다.
    private static void GuestRevoke(CrateStateWire wire)
    {
        if (wire == null) return;
        s_viewAsks.Remove(wire.i);
        if (!s_mirrorCrates.TryGetValue(wire.i, out LootContainer c) || c == null) return;

        c.ViewGranted = false;
        s_editSeq.Remove(wire.i);
        s_needReconcile.Remove(wire.i);
        if (wire.v) Reconcile(c, wire); // 호스트에 적재함이 없으면 명단이 거울을 치운다
    }

    /// <summary>
    /// 거울 칸을 호스트 것(<paramref name="wire"/>)으로 맞추고, 그 차이를 내 적재함에서 되돌린다 —
    /// 이 차례의 칸 바꿈 중 호스트가 받지 않은 만큼(꺼낸 것은 다시 빼고, 넣은 것은 돌려준다). 못 빼면 경고, 못 넣으면 발밑에(떨굼으로 호스트에).
    /// 칸 바꿈 동안 적재함은 이 사람만 만지므로(차례) 차이는 전부 이 사람 것이다.
    /// </summary>
    private static void Reconcile(LootContainer c, CrateStateWire wire)
    {
        FillSnapScratch(wire.n);
        Inventory cargo = LocalCargo();
        int cap = c.Inventory.Capacity;

        List<ItemStack> local = new(cap);
        List<ItemStack> want = new(cap);
        for (int s = 0; s < cap; s++)
        {
            local.Add(c.Inventory[s]);
            want.Add(MapIn(s < wire.items.Count ? wire.items[s] : ItemStack.Empty));
        }

        List<ItemStack> giveBack = new();
        Dictionary<uint, int> counts = new(); // 아이템 Id → (거울 - 호스트) 개수

        for (int s = 0; s < cap; s++)
        {
            ItemStack l = local[s];
            if (l.IsEmpty) continue;
            if (l.HasInstance)
            {
                if (IndexOfInstance(want, l.instanceId) < 0) giveBack.Add(l); // 넣었는데 호스트가 안 받았다
            }
            else counts[l.itemId] = (counts.TryGetValue(l.itemId, out int n) ? n : 0) + l.count;
        }
        for (int s = 0; s < cap; s++)
        {
            ItemStack w = want[s];
            if (w.IsEmpty) continue;
            if (w.HasInstance)
            {
                if (IndexOfInstance(local, w.instanceId) >= 0) continue;
                // 꺼냈는데 호스트가 안 받았다 — 내 적재함에서 다시 뺀다(거울 칸으로 돌아간다)
                int at = cargo != null ? IndexOfInstance(cargo, w.instanceId) : -1;
                if (at >= 0) cargo.SetAt(at, ItemStack.Empty);
                else Debug.LogWarning($"[NetWorld] 되돌릴 개체 {w.instanceId}가 적재함에 없음 — 다른 곳으로 옮겼다");
            }
            else counts[w.itemId] = (counts.TryGetValue(w.itemId, out int n) ? n : 0) - w.count;
        }

        // 칸은 그대로 덮는다 — 돌려줄 개체는 내 적재함으로 가므로 놓지 않는다.
        s_applyingLoot = true;
        try
        {
            for (int s = 0; s < cap; s++)
            {
                ItemStack have = c.Inventory[s];
                if (SameStack(have, want[s])) continue;
                bool kept = have.HasInstance && (IndexOfInstance(want, have.instanceId) >= 0 || IndexOfInstance(giveBack, have.instanceId) >= 0);
                if (have.HasInstance && !kept) ForgetLocal(have.instanceId);
                c.Inventory.SetAt(s, want[s]);
            }
        }
        finally { s_applyingLoot = false; }

        for (int i = 0; i < giveBack.Count; i++)
            if (cargo == null || !cargo.AddStack(giveBack[i])) SpillLocal(giveBack[i]);

        foreach (KeyValuePair<uint, int> kv in counts)
        {
            if (kv.Value > 0)
            {
                int left = cargo != null ? cargo.Add(kv.Key, kv.Value) : kv.Value;
                if (left > 0) SpillLocal(new ItemStack(kv.Key, left));
            }
            else if (kv.Value < 0)
            {
                int left = cargo != null ? cargo.Remove(kv.Key, -kv.Value) : -kv.Value;
                if (left > 0) Debug.LogWarning($"[NetWorld] 되돌릴 아이템 {kv.Key} {left}개가 적재함에 없음 — 다른 곳으로 옮겼다");
            }
        }
    }

    private static int IndexOfInstance(List<ItemStack> list, uint instanceId)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].HasInstance && list[i].instanceId == instanceId) return i;
        return -1;
    }

    private static int IndexOfInstance(Inventory inventory, uint instanceId)
    {
        for (int i = 0; i < inventory.Capacity; i++)
            if (inventory[i].HasInstance && inventory[i].instanceId == instanceId) return i;
        return -1;
    }

    // 게스트: 내 것인데 넣을 곳이 없다 — 발밑에. 주둔지면 떨굼으로 호스트에 간다(Items.OnSpawned).
    private static void SpillLocal(ItemStack stack)
    {
        Player mecha = PlayerPilot.LocalMecha;
        if (mecha == null || WorldItemSpawner.Spawn(stack, mecha.transform.position) == null)
        {
            Debug.LogWarning($"[NetWorld] 아이템 {stack.itemId} x{stack.count}를 둘 곳이 없음 — 잃었다");
            if (stack.HasInstance) ItemInstanceRegistry.Release(stack.instanceId);
        }
    }

    private sealed class Items : WorldItem.INetItems
    {
        public void OnSpawned(WorldItem item)
        {
            if (s_spawningMirror || item == null || !IsGuest || !SharesWithHost) return;
            SendDrop(item);
        }

        public bool RequestPick(WorldItem item, Inventory inventory)
        {
            NetworkManager nm = s_manager;
            if (item == null || inventory == null || nm == null || !IsGuest) return false;
            if (item.NetId == 0) return false; // 떨군 것 — 호스트가 받아 주기 전

            float now = Time.unscaledTime;
            if (s_picks.TryGetValue(item.NetId, out PendingPick pending) && now - pending.at < PickTimeoutSeconds) return false;

            ItemStack stack = item.Stack;
            bool room = stack.HasInstance ? inventory.FindEmptySlot() >= 0 : inventory.CanAdd(stack.itemId, 1);
            if (!room || !inventory.Accepts(stack, out _)) return false;

            s_picks[item.NetId] = new PendingPick { inventory = inventory, at = now };
            s_channel.Send(nm, NetworkManager.ServerClientId, KindPick, JsonUtility.ToJson(new PickWire { i = item.NetId }));
            return false;
        }
    }

    // 게스트: 내가 떨군 것 — 보이기는 바로, 진짜는 호스트에. 명단에 꼬리표가 오면 이것을 그 번호의 거울로 삼는다.
    private static void SendDrop(WorldItem item)
    {
        NetworkManager nm = s_manager;
        if (nm == null || item == null || item.Stack.IsEmpty) return;

        int tag = ++s_dropSeq;
        item.IsMirror = true;
        item.NetId = 0;
        s_pendingDrops[tag] = new PendingDrop { item = item, at = Time.unscaledTime };

        Vector2 at = item.transform.position;
        DropWire wire = new() { t = tag, st = item.Stack, x = at.x, y = at.y };
        AddSnapshot(wire.n, item.Stack);
        s_channel.Send(nm, NetworkManager.ServerClientId, KindDrop, JsonUtility.ToJson(wire));
    }

    private static void TickGuestLoot(NetworkManager nm, float now)
    {
        bool stale = s_lastLootAt >= 0f && now - s_lastLootAt > StaleSeconds;
        if (!SharesWithHost || stale)
        {
            if (s_mirrorCrates.Count > 0 || s_mirrorItems.Count > 0 || s_pendingDrops.Count > 0) ClearMirrors();
            return;
        }

        // 답이 없던 떨굼 — 내 것으로 되돌린다(다시 주울 수 있게).
        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, PendingDrop> kv in s_pendingDrops)
            if (now - kv.Value.at > DropTimeoutSeconds) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++)
        {
            int tag = s_pruneScratch[i];
            PendingDrop pd = s_pendingDrops[tag];
            s_pendingDrops.Remove(tag);
            if (pd.item != null && pd.item.IsMirror && pd.item.NetId == 0) pd.item.IsMirror = false;
            CancelDrop(nm, tag); // 늦게 온 명단·호스트가 만든 것과 겹치지 않게
        }

        // 차례를 받은 거울 — 창을 닫았으면 알리고, 보는 중이면 가끔 알린다(호스트가 끊긴 차례를 거둔다).
        bool beat = now >= s_nextViewBeat;
        if (beat) s_nextViewBeat = now + ViewBeatSeconds;
        foreach (KeyValuePair<int, LootContainer> kv in s_mirrorCrates)
        {
            LootContainer c = kv.Value;
            if (c == null || !c.ViewGranted) continue;
            if (!c.IsViewed)
            {
                c.ViewGranted = false;
                s_channel.Send(nm, NetworkManager.ServerClientId, KindView, JsonUtility.ToJson(new ViewWire { i = kv.Key, v = false }));
            }
            else if (beat) s_channel.Send(nm, NetworkManager.ServerClientId, KindView, JsonUtility.ToJson(new ViewWire { i = kv.Key, v = true, b = true }));
        }
    }

    private static void GuestDropReject(PickWire wire)
    {
        if (wire == null || !s_pendingDrops.Remove(wire.i, out PendingDrop pd)) return;
        // 호스트가 받지 않았다(필드에 있다 등) — 내 것으로 둔다.
        if (pd.item != null && !pd.item.IsInPool && pd.item.IsMirror && pd.item.NetId == 0) pd.item.IsMirror = false;
    }

    private static void GuestApplyLoot(NetworkManager nm, LootWire wire)
    {
        if (wire == null || !SharesWithHost) return;
        s_lastLootAt = Time.unscaledTime;
        ulong me = nm.LocalClientId;

        FillSnapScratch(wire.n);

        // 적재함
        s_liveScratch.Clear();
        for (int i = 0; i < wire.c.Count; i++)
        {
            CrateWire cw = wire.c[i];
            if (cw == null) continue;
            s_liveScratch.Add(cw.i);

            if (!s_mirrorCrates.TryGetValue(cw.i, out LootContainer c) || c == null)
            {
                c = CreateMirrorCrate(cw);
                s_mirrorCrates[cw.i] = c;
                if (cw.e != 0) s_anchors[AnchorKey(cw.e, cw.s)] = c;
            }

            c.LockUntil(cw.lk);
            c.RemoteBusy = cw.w >= 0 && (ulong)cw.w != me;

            // 내가 바꾼 칸을 호스트가 아직 못 받았으면 내용은 덮지 않는다.
            if (s_editSeq.TryGetValue(cw.i, out int mine) && cw.q < mine) continue;
            if (s_needReconcile.Remove(cw.i)) Reconcile(c, new CrateStateWire { i = cw.i, v = true, items = cw.items, n = wire.n });
            else ApplyCrateContents(c, cw.items);
        }

        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, LootContainer> kv in s_mirrorCrates)
            if (!s_liveScratch.Contains(kv.Key)) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++)
        {
            int id = s_pruneScratch[i];
            LootContainer c = s_mirrorCrates[id];
            s_mirrorCrates.Remove(id);
            s_editSeq.Remove(id);
            s_viewAsks.Remove(id);
            s_needReconcile.Remove(id);
            DropAnchorsTo(c);
            if (c == null) continue;
            ReleaseHeldInstances(c.Inventory);
            UnityEngine.Object.Destroy(c.gameObject);
        }

        // 바닥 아이템
        s_liveScratch.Clear();
        for (int i = 0; i < wire.w.Count; i++)
        {
            ItemWire iw = wire.w[i];
            if (iw == null || iw.d == 0 || iw.c <= 0) continue;
            if (iw.o == (long)me && s_revokedDrops.Contains(iw.g)) continue; // 내가 거둔 떨굼 — 호스트가 곧 치운다
            s_liveScratch.Add(iw.i);

            if (s_mirrorItems.TryGetValue(iw.i, out WorldItem m) && m != null && !m.IsInPool && m.IsMirror && m.NetId == iw.i)
            {
                UpdateMirrorItem(m, iw);
                continue;
            }

            // 내가 떨군 것 — 보이던 그것을 거울로 삼는다.
            if (iw.o == (long)me && s_pendingDrops.TryGetValue(iw.g, out PendingDrop pd))
            {
                s_pendingDrops.Remove(iw.g);
                if (pd.item != null && !pd.item.IsInPool && pd.item.IsMirror && pd.item.NetId == 0)
                {
                    pd.item.NetId = iw.i;
                    if (iw.h != 0 && pd.item.Stack.HasInstance) s_instMap[iw.h] = pd.item.Stack.instanceId;
                    s_mirrorItems[iw.i] = pd.item;
                    continue;
                }
            }

            WorldItem spawned = SpawnMirrorItem(iw);
            if (spawned != null) s_mirrorItems[iw.i] = spawned;
        }

        s_pruneScratch.Clear();
        foreach (KeyValuePair<int, WorldItem> kv in s_mirrorItems)
            if (!s_liveScratch.Contains(kv.Key)) s_pruneScratch.Add(kv.Key);
        for (int i = 0; i < s_pruneScratch.Count; i++)
        {
            int id = s_pruneScratch[i];
            WorldItem m = s_mirrorItems[id];
            s_mirrorItems.Remove(id);
            if (m != null && m.NetId == id) ReleaseMirrorItem(m);
        }
    }

    private static LootContainer CreateMirrorCrate(CrateWire cw)
    {
        GameObject go = new("WreckMirror");
        go.transform.position = new Vector2(cw.x, cw.y);
        LootContainer c = go.AddComponent<LootContainer>();
        c.BecomeMirror(cw.cap);

        int id = cw.i;
        c.Inventory.OnSlotChangedEvent += slot => HandleMirrorSlot(id, c, slot);
        return c;
    }

    // 호스트 칸을 그대로. 같은 호스트 개체면 이미 만든 것을 다시 쓴다.
    private static void ApplyCrateContents(LootContainer c, List<ItemStack> items)
    {
        if (c == null || items == null) return;

        s_applyingLoot = true;
        try
        {
            for (int s = 0; s < c.Inventory.Capacity; s++)
            {
                ItemStack host = s < items.Count ? items[s] : ItemStack.Empty;
                ItemStack want = MapIn(host);
                ItemStack have = c.Inventory[s];
                if (SameStack(have, want)) continue;

                if (have.HasInstance && have.instanceId != want.instanceId) ForgetLocal(have.instanceId);
                c.Inventory.SetAt(s, want);
            }
        }
        finally { s_applyingLoot = false; }
    }

    private static ItemStack MapIn(ItemStack host)
    {
        if (host.IsEmpty) return ItemStack.Empty;
        if (!host.HasInstance) return host;

        if (s_instMap.TryGetValue(host.instanceId, out uint local) && ItemInstanceRegistry.TryGet(local, out _))
            return new ItemStack(host.itemId, 1, local);

        s_snapScratch.TryGetValue(host.instanceId, out InstanceSnapshot snap);
        local = CreateFrom(snap);
        if (local == 0) return ItemStack.Empty;
        s_instMap[host.instanceId] = local;
        return new ItemStack(host.itemId, 1, local);
    }

    // 거울이 쥐고 있던 이 컴퓨터 개체를 놓는다(남이 가져갔다).
    private static void ForgetLocal(uint local)
    {
        ItemInstanceRegistry.Release(local);
        uint hostKey = 0;
        foreach (KeyValuePair<uint, uint> kv in s_instMap)
            if (kv.Value == local) { hostKey = kv.Key; break; }
        if (hostKey != 0) s_instMap.Remove(hostKey);
    }

    private static WorldItem SpawnMirrorItem(ItemWire iw)
    {
        ItemStack stack = MapIn(new ItemStack(iw.d, iw.c, iw.h));
        if (stack.IsEmpty) return null;

        WorldItem m;
        s_spawningMirror = true;
        try { m = WorldItemSpawner.Spawn(stack, new Vector2(iw.x, iw.y), 0f); }
        finally { s_spawningMirror = false; }
        if (m == null) return null;

        m.IsMirror = true;
        m.NetId = iw.i;
        return m;
    }

    private static void UpdateMirrorItem(WorldItem m, ItemWire iw)
    {
        ItemStack want = MapIn(new ItemStack(iw.d, iw.c, iw.h));
        if (want.IsEmpty || SameStack(m.Stack, want)) return;
        if (m.Stack.HasInstance && m.Stack.instanceId != want.instanceId) ForgetLocal(m.Stack.instanceId);
        m.Setup(want);
    }

    // 게스트가 보던 거울 칸을 바꿨다(창에서 꺼냄·넣음) — 호스트에 같은 칸을 알린다.
    private static void HandleMirrorSlot(int id, LootContainer c, int slot)
    {
        if (s_applyingLoot || c == null) return;
        NetworkManager nm = s_manager;
        if (nm == null || !IsGuest) return;

        // 차례 없이 바뀌었다(거둔 직후 한 프레임 등) — 보내지 않고, 다음 명단에 맞춰 되돌린다.
        if (!c.ViewGranted)
        {
            s_needReconcile.Add(id);
            return;
        }

        int q = (s_editSeq.TryGetValue(id, out int last) ? last : 0) + 1;
        s_editSeq[id] = q;

        ItemStack stack = c.Inventory[slot];
        EditWire wire = new() { i = id, q = q, s = slot, st = stack };
        AddSnapshot(wire.n, stack);
        s_channel.Send(nm, NetworkManager.ServerClientId, KindEdit, JsonUtility.ToJson(wire));
    }

    private static void GuestGranted(NetworkManager nm, PickWire wire)
    {
        if (wire == null) return;
        s_picks.Remove(wire.i, out PendingPick pick);
        bool hasMirror = s_mirrorItems.Remove(wire.i, out WorldItem m) && m != null && !m.IsInPool && m.IsMirror && m.NetId == wire.i;
        if (!hasMirror)
        {
            // 거울이 먼저 사라졌다(주둔지를 떠남·명단 끊김) — 호스트는 이미 놓았으니 받은 아이템째 내 것으로.
            GrantWithoutMirror(wire, pick.inventory);
            return;
        }

        m.IsMirror = false;
        m.NetId = 0;
        if (!m.Stack.HasInstance && wire.c > 0 && wire.c != m.Stack.count) m.Setup(new ItemStack(m.Stack.itemId, wire.c));

        // 이제 내 것 — 들어가는 만큼 줍고, 남은 것은 다시 떨군다(호스트에 진짜를).
        if (pick.inventory != null) m.TryPickup(pick.inventory);
        if (!m.IsInPool && !m.Stack.IsEmpty) SendDrop(m);
    }

    private static void GrantWithoutMirror(PickWire wire, Inventory into)
    {
        if (wire.d == 0 || wire.c <= 0) return;
        ItemStack stack = wire.h != 0
            ? LocalizeStack(new ItemStack(wire.d, 1, wire.h), FindSnap(wire.n, wire.h))
            : new ItemStack(wire.d, wire.c);
        if (stack.IsEmpty)
        {
            Debug.LogWarning($"[NetWorld] 받은 아이템 {wire.d}의 개체를 못 만듦 — 잃었다");
            return;
        }

        if (into == null) into = LocalCargo();
        if (stack.HasInstance)
        {
            if (into == null || !into.AddStack(stack)) SpillLocal(stack);
            return;
        }
        int left = into != null ? into.Add(stack.itemId, stack.count) : stack.count;
        if (left > 0) SpillLocal(new ItemStack(stack.itemId, left));
    }

    /// <summary>게스트: 잔해(<paramref name="slot"/> -1) 또는 부위 잔해의 거울이 있으면 부서짐 연출에 내놓는다 — 잔해 그림이 거기 붙는다.</summary>
    private static void OfferAnchor(Enemy body, int enemyId, int slot)
    {
        long key = AnchorKey(enemyId, slot);
        if (!s_anchors.Remove(key, out LootContainer c) || c == null || body == null) return; // 몸이 없으면 그림 없이 — 표만 지운다

        if (slot < 0) body.GetCompo<WreckLoot>()?.OfferSpawned(c);
        else body.GetCompo<PartWreckLoot>()?.OfferSpawned((EquipSlotType)slot, c);
    }

    /// <summary>게스트: 그 적의 잔해 표를 전부 지운다(사라짐).</summary>
    private static void DropAnchors(int enemyId)
    {
        for (int slot = -1; slot < 32; slot++) s_anchors.Remove(AnchorKey(enemyId, slot));
    }

    private static void DropAnchorsTo(LootContainer c)
    {
        s_pruneScratchLong.Clear();
        foreach (KeyValuePair<long, LootContainer> kv in s_anchors)
            if (kv.Value == null || kv.Value == c) s_pruneScratchLong.Add(kv.Key);
        for (int i = 0; i < s_pruneScratchLong.Count; i++) s_anchors.Remove(s_pruneScratchLong[i]);
    }

    #endregion

    private static void ReceiveLoot(NetworkManager nm, ulong sender, bool fromHost, byte kind, string json)
    {
        bool fromGuest = nm.IsServer && sender != NetworkManager.ServerClientId;

        switch (kind)
        {
            case KindLoot: if (fromHost) GuestApplyLoot(nm, JsonUtility.FromJson<LootWire>(json)); break;
            case KindGranted: if (fromHost) GuestGranted(nm, JsonUtility.FromJson<PickWire>(json)); break;
            case KindDenied:
                if (fromHost)
                {
                    PickWire wire = JsonUtility.FromJson<PickWire>(json);
                    if (wire != null) s_picks.Remove(wire.i);
                }
                break;
            case KindViewReply: if (fromHost) GuestViewReply(nm, JsonUtility.FromJson<CrateStateWire>(json)); break;
            case KindRevoke: if (fromHost) GuestRevoke(JsonUtility.FromJson<CrateStateWire>(json)); break;
            case KindDropReject: if (fromHost) GuestDropReject(JsonUtility.FromJson<PickWire>(json)); break;
            case KindDrop: if (fromGuest) HostReceiveDrop(nm, sender, JsonUtility.FromJson<DropWire>(json)); break;
            case KindDropCancel: if (fromGuest) HostReceiveDropCancel(sender, JsonUtility.FromJson<PickWire>(json)); break;
            case KindPick: if (fromGuest) HostReceivePick(nm, sender, JsonUtility.FromJson<PickWire>(json)); break;
            case KindView: if (fromGuest) HostReceiveView(nm, sender, JsonUtility.FromJson<ViewWire>(json)); break;
            case KindEdit: if (fromGuest) HostReceiveEdit(nm, sender, JsonUtility.FromJson<EditWire>(json)); break;
            default: Debug.LogWarning($"[NetWorld] 모르는 종류 {kind}"); break;
        }
    }
}
