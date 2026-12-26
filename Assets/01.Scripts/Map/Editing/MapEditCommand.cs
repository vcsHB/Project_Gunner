using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 되돌리기 한 칸 — 획 하나·선·사각형·채우기·크기 바꾸기 하나. 칸 편집은 층마다 바뀐 칸의 (색인, 전, 후)만,
/// 크기 바꾸기는 전후 통째(<see cref="MapDocument.Snapshot"/>). 칸 색인은 그 명령 때의 폭 기준 — 기록 순서대로만 되돌리므로 맞는다.
/// </summary>
public class MapEditCommand
{
    internal readonly CellDiff<byte> Terrain = new();
    internal readonly CellDiff<byte> Floor = new();
    internal readonly CellDiff<byte> Wall = new();
    internal readonly CellDiff<uint> Ores = new();
    internal readonly CellDiff<MapMarker> Markers = new();

    internal MapDocument.Snapshot ResizeBefore;
    internal MapDocument.Snapshot ResizeAfter;

    // 이름·원점·순찰 바꾸기.
    internal bool HasProps;
    internal MapDocProperties PropsBefore;
    internal MapDocProperties PropsAfter;

    /// <summary>바뀐 칸을 감싼 사각형(칸 좌표). 크기 바꾸기는 새 맵 전체.</summary>
    public RectInt Bounds { get; private set; }

    public bool IsResize => ResizeBefore != null;
    public bool IsEmpty => !IsResize && !HasProps && Terrain.CountOf == 0 && Floor.CountOf == 0 && Wall.CountOf == 0 && Ores.CountOf == 0 && Markers.CountOf == 0;

    /// <summary>기록 예산 계산용 — 든 칸 수.</summary>
    public long CellCost => IsResize
        ? ResizeBefore.CellCost + ResizeAfter.CellCost
        : 1L + Terrain.CountOf + Floor.CountOf + Wall.CountOf + Ores.CountOf + Markers.CountOf;

    internal void Close(MapDocument doc)
    {
        if (IsResize) { Bounds = new RectInt(0, 0, doc.Width, doc.Height); return; }
        if (HasProps) { Bounds = new RectInt(0, 0, 0, 0); return; }

        Terrain.Close(doc.RawTerrain);
        Floor.Close(doc.RawFloor);
        Wall.Close(doc.RawWall);
        Ores.Close(doc.OreAt);
        Markers.Close(doc.MarkerAt);

        int w = doc.Width, minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        Action<List<int>> grow = idx =>
        {
            for (int k = 0; k < idx.Count; k++)
            {
                int x = idx[k] % w, y = idx[k] / w;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        };
        grow(Terrain.Idx);
        grow(Floor.Idx);
        grow(Wall.Idx);
        grow(Ores.Idx);
        grow(Markers.Idx);
        Bounds = minX == int.MaxValue ? new RectInt(0, 0, 0, 0) : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    internal void Undo(MapDocument doc)
    {
        if (IsResize) { doc.Restore(ResizeBefore); return; }
        if (HasProps) { doc.SetPropertiesRaw(PropsBefore); return; }
        Apply(doc, true);
    }

    internal void Redo(MapDocument doc)
    {
        if (IsResize) { doc.Restore(ResizeAfter); return; }
        if (HasProps) { doc.SetPropertiesRaw(PropsAfter); return; }
        Apply(doc, false);
    }

    private void Apply(MapDocument doc, bool before)
    {
        Terrain.Apply(before, doc.SetTerrainRaw);
        Floor.Apply(before, doc.SetFloorRaw);
        Wall.Apply(before, doc.SetWallRaw);
        Ores.Apply(before, doc.SetOreRaw);
        Markers.Apply(before, doc.SetMarkerRaw);
    }

    /// <summary>층 하나의 칸 변경. 같은 칸을 여러 번 칠해도 처음 값만 전으로 남는다.</summary>
    internal class CellDiff<T> where T : IEquatable<T>
    {
        public readonly List<int> Idx = new();
        private readonly List<T> _before = new();
        private readonly List<T> _after = new();
        private HashSet<int> _touched; // 처음 겹침 검사 때 만든다 — 채우기처럼 칸이 겹치지 않는 명령은 안 만든다
        private bool _closed;

        public int CountOf => Idx.Count;

        /// <summary>unique = 부른 쪽이 이 칸을 이 명령에서 한 번만 칠한다고 보장(겹침 집합 생략). 같은 명령에서 섞어 쓰지 않는다.</summary>
        public void Record(int index, T before, bool unique = false)
        {
            if (_closed) return;
            if (!unique)
            {
                _touched ??= new HashSet<int>();
                if (!_touched.Add(index)) return;
            }
            Idx.Add(index);
            _before.Add(before);
        }

        /// <summary>후 값을 채우고 전 = 후인 칸(칠했다 되돌린 칸)을 뺀다.</summary>
        public void Close(Func<int, T> current)
        {
            _touched = null;
            _closed = true;
            int n = 0;
            for (int k = 0; k < Idx.Count; k++)
            {
                T after = current(Idx[k]);
                if (after.Equals(_before[k])) continue;
                Idx[n] = Idx[k];
                _before[n] = _before[k];
                _after.Add(after);
                n++;
            }
            Idx.RemoveRange(n, Idx.Count - n);
            _before.RemoveRange(n, _before.Count - n);
            Idx.TrimExcess();
            _before.TrimExcess();
            _after.TrimExcess();
        }

        public void Apply(bool before, Action<int, T> set)
        {
            List<T> values = before ? _before : _after;
            for (int k = 0; k < Idx.Count; k++) set(Idx[k], values[k]);
        }
    }
}

/// <summary>
/// 되돌리기/다시 쌓기. 상한 = 명령 <see cref="MaxCommands"/>개, 칸 <see cref="MaxCells"/>개(2048² 채우기 몇 번이면 차므로) — 넘으면 오래된 것부터 버린다.
/// 새 명령이 들어오면 다시 쌓기는 비운다.
/// </summary>
public class MapEditHistory
{
    public const int MaxCommands = 200;
    public const long MaxCells = 32L * 1024 * 1024;

    private readonly List<MapEditCommand> _undo = new();
    private readonly List<MapEditCommand> _redo = new();
    private long _cells;

    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    internal void Push(MapEditCommand command)
    {
        _redo.Clear();
        _undo.Add(command);
        _cells += command.CellCost;
        // 마지막 하나는 아무리 커도 남긴다 — 방금 한 것을 되돌릴 수는 있어야 한다.
        while (_undo.Count > 1 && (_undo.Count > MaxCommands || _cells > MaxCells))
        {
            _cells -= _undo[0].CellCost;
            _undo.RemoveAt(0);
        }
    }

    internal MapEditCommand PopUndo()
    {
        if (_undo.Count == 0) return null;
        MapEditCommand c = _undo[_undo.Count - 1];
        _undo.RemoveAt(_undo.Count - 1);
        _cells -= c.CellCost;
        _redo.Add(c);
        return c;
    }

    internal MapEditCommand PopRedo()
    {
        if (_redo.Count == 0) return null;
        MapEditCommand c = _redo[_redo.Count - 1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(c);
        _cells += c.CellCost;
        return c;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _cells = 0;
    }
}
