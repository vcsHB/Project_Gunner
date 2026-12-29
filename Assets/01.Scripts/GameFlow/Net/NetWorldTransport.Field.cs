using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 필드 — 블럭 차이·의뢰 진행. 같은 필드 판(<see cref="HostSharesWith"/>·<see cref="InHostRun"/>)에서만.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Blocks | 양쪽 | <see cref="BlocksWire"/> — <see cref="MapBlockDiff"/> 정수 줄. 호스트 → 게스트: 같은 판에 들어오면 전체(f), 그 뒤 바뀐 칸만. 게스트 → 호스트: 게스트 설치기로 바뀐 칸(호스트가 검사해 쓰고 <b>보낸 게스트 빼고</b> 돌린다, 거절한 칸은 호스트 상태를 보낸 게스트에게) |
/// | Dig | 게스트 → 호스트 | <see cref="DigWire"/> — 게스트 드릴이 깬 칸(게스트는 먼저 바꿔 둔다). 호스트가 아직 그 칸이면 깨고 재료를 Granted로, 아니면 호스트 상태를 돌려준다 |
/// | Progress | 호스트 → 게스트 | <see cref="ProgressWire"/> — 호스트 판의 처치 비율 ‰·다 잡은 적 자리 순번. 바뀌면, 같은 판에 들어오면 |
///
/// 블럭 판정(적 탄·폭발이 깎기)은 호스트. 게스트 탄·적 비춤은 보이기만이라 게스트 쪽 블럭은 제 도구로만 바뀐다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindBlocks = 33;
    private const byte KindProgress = 34;
    private const byte KindDig = 35;

    private const float ProgressInterval = 0.5f;

    [Serializable]
    public sealed class BlocksWire
    {
        public List<int> c = new();
        public bool f; // 전체 — 목록에 없는 바뀐 칸은 처음 맵으로
    }

    [Serializable]
    public sealed class DigWire
    {
        public int x, y;
        public int t; // 깰 때 게스트 칸 지형 — 호스트 칸이 같을 때만 깬다
    }

    [Serializable]
    public sealed class ProgressWire
    {
        public int k = -1;          // 처치 비율 ‰
        public List<int> s = new(); // 다 잡은 적 자리 순번(MapDataSO.Enemies)
        public long h = -1;         // 하이브 경계 판 시계(ms) — R-3, -1 없음
        public List<int> b = new(); // 보스 투하 예고 칸 (x, y) 짝
        public bool c;              // 호스트가 확보 지역에 있다 — 탈출구 다 열림·시계 멈춤(게스트는 자기 기지에 그 터가 없다)

        public bool Equal(ProgressWire other)
        {
            if (other == null || k != other.k || h != other.h || c != other.c || s.Count != other.s.Count || b.Count != other.b.Count) return false;
            for (int i = 0; i < s.Count; i++) if (s[i] != other.s[i]) return false;
            for (int i = 0; i < b.Count; i++) if (b[i] != other.b[i]) return false;
            return true;
        }
    }

    // 지켜보는 블럭과 바뀐 칸.
    private static MapBlocks s_blocksSource;
    private static readonly HashSet<Vector2Int> s_dirtyCells = new();
    private static readonly List<int> s_blockScratch = new();
    private static readonly List<int> s_blockReject = new();
    private static readonly Digs s_digs = new();
    private static bool s_applyingBlocks;

    // 호스트: 전체 블럭·진행을 아직 안 받은 게스트(같은 판에 들어오면 보낸다).
    private static readonly HashSet<ulong> s_fieldFresh = new();
    private static readonly List<ulong> s_fieldScratch = new();
    private static ProgressWire s_progressSent;
    private static float s_nextProgress;

    // 게스트: 호스트 판의 의뢰 진행.
    private static ProgressWire s_hostProgress;

    /// <summary>합류 게스트: 호스트 판의 처치 비율 ‰. 아직 못 받았으면 -1.</summary>
    public static int HostKillPermille => IsJoined && s_hostProgress != null ? s_hostProgress.k : -1;

    /// <summary>합류 게스트: 호스트 판에서 그 적 자리(맵 자리 번호, <see cref="FieldEnemySpawner.MapIndexOf"/>)를 다 잡았다.</summary>
    public static bool HostSiteCleared(int index) => IsJoined && s_hostProgress != null && s_hostProgress.s.Contains(index);

    /// <summary>합류 게스트: 호스트가 확보 지역에서 판을 연다(<see cref="SceneFlow.IsInCapturedRegion"/>의 호스트 값).</summary>
    public static bool HostCaptured => IsJoined && s_hostProgress != null && s_hostProgress.c;

    /// <summary>합류 게스트: 호스트 판의 하이브 경계 시계(ms). 아직 못 받았으면 -1.</summary>
    public static long HostHiveMs => IsJoined && s_hostProgress != null ? s_hostProgress.h : -1;

    /// <summary>합류 게스트: 호스트가 예고한 보스 투하 칸 (x, y) 짝. 없으면 null.</summary>
    public static IReadOnlyList<int> HostBossSpots => IsJoined && s_hostProgress != null ? s_hostProgress.b : null;

    private static void ClearField()
    {
        HookBlocks(null);
        s_fieldFresh.Clear();
        s_progressSent = null;
        s_nextProgress = 0f;
        s_hostProgress = null;
    }

    private static void FieldGuestMoved(ulong clientId) => s_fieldFresh.Add(clientId);

    private static void FieldClientLeft(ulong clientId) => s_fieldFresh.Remove(clientId);

    #region 블럭

    private static void HookBlocks(MapBlocks blocks)
    {
        if (s_blocksSource == blocks) return;
        if (s_blocksSource != null)
        {
            s_blocksSource.Grid.OnCellChangedEvent -= HandleCellChanged;
            s_blocksSource.OnBlockHealthChangedEvent -= HandleBlockHealthChanged;
        }

        s_blocksSource = blocks;
        s_dirtyCells.Clear();
        if (blocks == null) return;
        blocks.Grid.OnCellChangedEvent += HandleCellChanged;
        blocks.OnBlockHealthChangedEvent += HandleBlockHealthChanged;
    }

    private static void HandleCellChanged(Vector2Int cell, TerrainType before, TerrainType after)
    {
        if (!s_applyingBlocks) s_dirtyCells.Add(cell);
    }

    private static void HandleBlockHealthChanged(Vector2Int cell, int health, int max)
    {
        if (!s_applyingBlocks) s_dirtyCells.Add(cell);
    }

    // 필드에 있을 때만 지켜본다 — 주둔지·불러오는 중엔 MapBlocks가 없거나 지난 판 것.
    private static MapBlocks FieldBlocks(bool host)
    {
        if (LocalPlace(host).p != PlaceField) return null;
        FieldMap map = FieldMap.Current;
        return map != null && map.Blocks != null && map.Data != null ? map.Blocks : null;
    }

    private static string DirtyJson(MapBlocks blocks, bool full = false)
    {
        BlocksWire wire = new() { f = full };
        foreach (Vector2Int cell in s_dirtyCells) MapBlockDiff.Pack(wire.c, blocks, cell);
        s_dirtyCells.Clear();
        return JsonUtility.ToJson(wire);
    }

    private static void TickHostField(NetworkManager nm, float now)
    {
        MapBlocks blocks = FieldBlocks(true);
        HookBlocks(blocks);
        if (blocks == null || !HostActive(out _))
        {
            s_dirtyCells.Clear();
            return;
        }

        // 같은 판에 막 들어온 게스트 — 전체 블럭과 지금 진행.
        s_fieldScratch.Clear();
        foreach (ulong id in s_fieldFresh) if (HostSharesWith(id)) s_fieldScratch.Add(id);
        if (s_fieldScratch.Count > 0)
        {
            BlocksWire full = new() { f = true };
            MapBlockDiff.CaptureFull(blocks, FieldMap.Current.Data.Terrain, full.c);
            string fullJson = JsonUtility.ToJson(full);
            string progressJson = JsonUtility.ToJson(CaptureProgress());
            for (int i = 0; i < s_fieldScratch.Count; i++)
            {
                // 못 보냈으면 남겨 다음 틱에 다시.
                ulong id = s_fieldScratch[i];
                if (s_channel.Send(nm, id, KindBlocks, fullJson) && s_channel.Send(nm, id, KindProgress, progressJson))
                    s_fieldFresh.Remove(id);
            }
            s_fieldScratch.Clear();
        }

        if (s_dirtyCells.Count > 0) SendToGuests(nm, KindBlocks, DirtyJson(blocks));

        if (now < s_nextProgress) return;
        s_nextProgress = now + ProgressInterval;
        ProgressWire progress = CaptureProgress();
        if (progress.Equal(s_progressSent)) return;
        s_progressSent = progress;
        SendToGuests(nm, KindProgress, JsonUtility.ToJson(progress));
    }

    private static void TickGuestField(NetworkManager nm)
    {
        MapBlocks blocks = FieldBlocks(false);
        HookBlocks(blocks); // 필드를 떠나면(blocks null·새 판) 여기서 비운다
        if (blocks == null || !InHostRun || s_dirtyCells.Count == 0) return; // 호스트 판 자리를 잠깐 못 받았으면 쥐고 있는다

        string json = DirtyJson(blocks, false);
        if (!s_channel.Send(nm, NetworkManager.ServerClientId, KindBlocks, json)) RestoreDirty(json);
    }

    // 못 보낸 줄의 칸을 다시 바뀐 칸으로.
    private static void RestoreDirty(string json)
    {
        BlocksWire wire = JsonUtility.FromJson<BlocksWire>(json);
        for (int i = 0; wire != null && i + MapBlockDiff.Stride <= wire.c.Count; i += MapBlockDiff.Stride)
            s_dirtyCells.Add(new Vector2Int(wire.c[i], wire.c[i + 1]));
    }

    private static void ReceiveBlocks(NetworkManager nm, ulong sender, bool fromHost, BlocksWire wire)
    {
        if (wire == null || wire.c == null) return;

        if (nm.IsServer)
        {
            if (sender != NetworkManager.ServerClientId && HostSharesWith(sender) && !wire.f) HostReceiveGuestBlocks(nm, sender, wire.c);
            return;
        }

        if (!fromHost || !InHostRun) return;
        MapBlocks blocks = FieldBlocks(false);
        if (blocks == null) return;

        s_applyingBlocks = true;
        try { MapBlockDiff.Apply(blocks, wire.f ? FieldMap.Current.Data.Terrain : null, wire.c, wire.f, KnownItem); }
        finally { s_applyingBlocks = false; }
    }

    private static bool KnownItem(uint id) => ItemDatabaseSO.Instance != null && ItemDatabaseSO.Instance.TryGet(id, out _);

    // 게스트 설치기가 바꾼 칸 — 검사해 쓰고(가드 안 — 호스트 바뀐 칸으로 안 셈) 보낸 게스트 빼고 돌린다. 거절한 칸은 호스트 상태를 보낸 게스트에게.
    private static void HostReceiveGuestBlocks(NetworkManager nm, ulong sender, List<int> list)
    {
        MapBlocks host = FieldBlocks(true);
        if (host == null) return;

        s_blockScratch.Clear();
        s_blockReject.Clear();
        for (int i = 0; i + MapBlockDiff.Stride <= list.Count; i += MapBlockDiff.Stride)
        {
            if (GuestCellOk(host, list, i))
                for (int k = 0; k < MapBlockDiff.Stride; k++) s_blockScratch.Add(list[i + k]);
            else if (host.Grid.Contains(new Vector2Int(list[i], list[i + 1])))
                MapBlockDiff.Pack(s_blockReject, host, new Vector2Int(list[i], list[i + 1]));
        }

        if (s_blockScratch.Count > 0)
        {
            s_applyingBlocks = true;
            try { MapBlockDiff.Apply(host, null, s_blockScratch, false, KnownItem); }
            finally { s_applyingBlocks = false; }

            BlocksWire forward = new();
            forward.c.AddRange(s_blockScratch);
            SendToGuestsExcept(nm, sender, KindBlocks, JsonUtility.ToJson(forward));
        }

        if (s_blockReject.Count > 0)
        {
            BlocksWire back = new();
            back.c.AddRange(s_blockReject);
            s_channel.Send(nm, sender, KindBlocks, JsonUtility.ToJson(back));
        }

        s_blockScratch.Clear();
        s_blockReject.Clear();
    }

    /// <summary>
    /// 게스트가 바꿀 수 있는 것 — 바닥 → 블록(설치, 재료 검사), 블록·약한 벽 → 바닥. 그 밖(외벽·같은 칸 내구도 고침·알 수 없는 값)은 거절.
    /// </summary>
    private static bool GuestCellOk(MapBlocks host, List<int> list, int i)
    {
        if (!MapBlockDiff.IsValidEntry(host.Grid, list, i, KnownItem)) return false;

        TerrainType now = host.Grid.Get(new Vector2Int(list[i], list[i + 1]));
        TerrainType want = (TerrainType)list[i + 2];
        if (want == TerrainType.Block) return now == TerrainType.Floor;
        if (want == TerrainType.Floor) return now is TerrainType.Block or TerrainType.WeakWall;
        return false;
    }

    // 같은 판 게스트 중 except 빼고.
    private static void SendToGuestsExcept(NetworkManager nm, ulong except, byte kind, string json)
    {
        IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] != NetworkManager.ServerClientId && ids[i] != except && HostSharesWith(ids[i])) s_channel.Send(nm, ids[i], kind, json);
    }

    // 게스트 드릴 — 칸은 먼저 바꾸고(바뀐 칸으로 안 셈) 호스트에 묻는다. 재료는 호스트가 그 칸이 아직 있을 때만 준다.
    private sealed class Digs : MapBlocks.INetDig
    {
        public bool RequestDig(MapBlocks blocks, Vector2Int cell)
        {
            NetworkManager nm = s_manager;
            if (nm == null || !IsGuest || !InHostRun || blocks != FieldBlocks(false)) return false;

            DigWire wire = new() { x = cell.x, y = cell.y, t = (int)blocks.Grid.Get(cell) };
            if (!s_channel.Send(nm, NetworkManager.ServerClientId, KindDig, JsonUtility.ToJson(wire))) return false; // 못 보냄 — 혼자처럼(바뀐 칸으로 간다)

            s_applyingBlocks = true;
            try { blocks.ApplyRemote(cell, TerrainType.Floor, 0, ItemStack.Empty); }
            finally { s_applyingBlocks = false; }
            return true;
        }
    }

    private static void HostReceiveDig(NetworkManager nm, ulong sender, DigWire wire)
    {
        if (wire == null || sender == NetworkManager.ServerClientId || !HostSharesWith(sender)) return;
        MapBlocks host = FieldBlocks(true);
        var cell = new Vector2Int(wire.x, wire.y);
        if (host == null || !host.Grid.Contains(cell)) return;

        if (!host.IsDiggable(cell) || (int)host.Grid.Get(cell) != wire.t)
        {
            // 이미 깨졌거나 바뀌었다 — 재료 없이, 호스트 칸을 돌려준다(게스트 예측 고침).
            BlocksWire back = new();
            MapBlockDiff.Pack(back.c, host, cell);
            s_channel.Send(nm, sender, KindBlocks, JsonUtility.ToJson(back));
            return;
        }

        ItemStack refund = host.Dig(cell); // 바뀐 칸으로 셈 → 다음 틱에 모두에게(보낸 게스트엔 같은 값)
        if (!refund.IsEmpty) GrantToGuest(nm, sender, refund);
    }

    /// <summary>호스트가 정한 아이템을 그 게스트에게 — 줍기 허락(Granted) 길, 거울 없이 받는다(i 0).</summary>
    private static void GrantToGuest(NetworkManager nm, ulong guest, ItemStack stack)
    {
        if (stack.IsEmpty || stack.HasInstance) return;
        s_channel.Send(nm, guest, KindGranted, JsonUtility.ToJson(new PickWire { i = 0, c = stack.count, d = stack.itemId }));
    }

    // 필드 메시지면 받고 true.
    private static bool ReceiveField(NetworkManager nm, ulong sender, bool fromHost, byte kind, string json)
    {
        switch (kind)
        {
            case KindBlocks: ReceiveBlocks(nm, sender, fromHost, JsonUtility.FromJson<BlocksWire>(json)); return true;
            case KindProgress: ReceiveProgress(fromHost, JsonUtility.FromJson<ProgressWire>(json)); return true;
            case KindDig:
                if (nm.IsServer) HostReceiveDig(nm, sender, JsonUtility.FromJson<DigWire>(json));
                return true;
            default: return false;
        }
    }

    #endregion

    #region 의뢰 진행

    private static ProgressWire CaptureProgress()
    {
        ProgressWire wire = new() { c = SceneFlow.IsInCapturedRegion };
        HiveAlert alert = HiveAlert.Current;
        if (alert != null)
        {
            wire.h = alert.ElapsedMs;
            alert.CopyPendingBossCells(wire.b);
        }

        ContractTracker tracker = ContractTracker.Current;
        if (tracker == null) return wire;

        wire.k = tracker.KillPermille;
        FieldEnemySpawner spawner = tracker.Spawner;
        if (spawner != null)
            for (int i = 0; i < spawner.SiteCount; i++)
                if (spawner.IsSiteCleared(i)) wire.s.Add(spawner.MapIndexOf(i)); // 맵 자리 번호 — 호스트만 확보 지역이라 목록이 달라도 맞는다
        return wire;
    }

    private static void ReceiveProgress(bool fromHost, ProgressWire wire)
    {
        if (!fromHost || wire == null || !InHostRun) return;
        if (wire.s == null) wire.s = new List<int>();
        if (wire.b == null) wire.b = new List<int>();
        s_hostProgress = wire;
    }

    #endregion
}
