using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 협동 필드 — 블럭 차이·의뢰 진행. 같은 필드 판(<see cref="HostSharesWith"/>·<see cref="InHostRun"/>)에서만.
///
/// | 종류 | 방향 | 몸 |
/// |---|---|---|
/// | Blocks | 양쪽 | <see cref="BlocksWire"/> — <see cref="MapBlockDiff"/> 정수 줄. 호스트 → 게스트: 같은 판에 들어오면 전체(f), 그 뒤 바뀐 칸만. 게스트 → 호스트: 게스트 드릴·설치기로 바뀐 칸(호스트가 쓰고 다른 게스트에게 다시 돈다) |
/// | Progress | 호스트 → 게스트 | <see cref="ProgressWire"/> — 호스트 판의 처치 비율 ‰·다 잡은 적 자리 순번. 바뀌면, 같은 판에 들어오면 |
///
/// 블럭 판정(적 탄·폭발이 깎기)은 호스트. 게스트 탄·적 비춤은 보이기만이라 게스트 쪽 블럭은 제 도구로만 바뀐다.
/// </summary>
public static partial class NetWorldTransport
{
    private const byte KindBlocks = 33;
    private const byte KindProgress = 34;

    private const float ProgressInterval = 0.5f;

    [Serializable]
    public sealed class BlocksWire
    {
        public List<int> c = new();
        public bool f; // 전체 — 목록에 없는 바뀐 칸은 처음 맵으로
    }

    [Serializable]
    public sealed class ProgressWire
    {
        public int k = -1;          // 처치 비율 ‰
        public List<int> s = new(); // 다 잡은 적 자리 순번(MapDataSO.Enemies)

        public bool Equal(ProgressWire other)
        {
            if (other == null || k != other.k || s.Count != other.s.Count) return false;
            for (int i = 0; i < s.Count; i++) if (s[i] != other.s[i]) return false;
            return true;
        }
    }

    // 지켜보는 블럭과 바뀐 칸.
    private static MapBlocks s_blocksSource;
    private static readonly HashSet<Vector2Int> s_dirtyCells = new();
    private static readonly List<int> s_blockScratch = new();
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

    /// <summary>합류 게스트: 호스트 판에서 그 적 자리를 다 잡았다.</summary>
    public static bool HostSiteCleared(int index) => IsJoined && s_hostProgress != null && s_hostProgress.s.Contains(index);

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

    private static string DirtyJson(MapBlocks blocks)
    {
        BlocksWire wire = new();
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
                s_channel.Send(nm, s_fieldScratch[i], KindBlocks, fullJson);
                s_channel.Send(nm, s_fieldScratch[i], KindProgress, progressJson);
                s_fieldFresh.Remove(s_fieldScratch[i]);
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
        HookBlocks(blocks);
        if (blocks == null || !InHostRun)
        {
            s_dirtyCells.Clear();
            return;
        }

        if (s_dirtyCells.Count > 0) s_channel.Send(nm, NetworkManager.ServerClientId, KindBlocks, DirtyJson(blocks));
    }

    private static void ReceiveBlocks(NetworkManager nm, ulong sender, bool fromHost, BlocksWire wire)
    {
        if (wire == null || wire.c == null) return;

        if (nm.IsServer)
        {
            // 게스트 도구가 바꾼 칸 — 믿고 쓴다(협동). 쓰면 이벤트로 다른 게스트에게 돈다.
            if (sender == NetworkManager.ServerClientId || !HostSharesWith(sender)) return;
            MapBlocks host = FieldBlocks(true);
            if (host != null) MapBlockDiff.Apply(host, null, wire.c, false);
            return;
        }

        if (!fromHost || !InHostRun) return;
        MapBlocks blocks = FieldBlocks(false);
        if (blocks == null) return;

        s_applyingBlocks = true;
        try { MapBlockDiff.Apply(blocks, wire.f ? FieldMap.Current.Data.Terrain : null, wire.c, wire.f); }
        finally { s_applyingBlocks = false; }
    }

    #endregion

    #region 의뢰 진행

    private static ProgressWire CaptureProgress()
    {
        ProgressWire wire = new();
        ContractTracker tracker = ContractTracker.Current;
        if (tracker == null) return wire;

        wire.k = tracker.KillPermille;
        FieldEnemySpawner spawner = tracker.Spawner;
        if (spawner != null)
            for (int i = 0; i < spawner.SiteCount; i++)
                if (spawner.IsSiteCleared(i)) wire.s.Add(i);
        return wire;
    }

    private static void ReceiveProgress(bool fromHost, ProgressWire wire)
    {
        if (!fromHost || wire == null || !InHostRun) return;
        if (wire.s == null) wire.s = new List<int>();
        s_hostProgress = wire;
    }

    #endregion
}
