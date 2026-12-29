using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>지도 핑 하나. 자리 = 월드 칸(정수, 칸 가운데에 선다). 저장하지 않는다.</summary>
public readonly struct MapPing
{
    public readonly int Id;          // 이 컴퓨터 안 번호(선에 안 실림)
    public readonly Vector2Int Cell; // 월드 좌표 내림 — 주둔지·필드 모두 칸 크기 1
    public readonly string Text;
    public readonly int Color;       // MapPings.ColorOf 번호
    public readonly long EndMs;      // WorldClock 시각

    public MapPing(int id, Vector2Int cell, string text, int color, long endMs)
    {
        Id = id;
        Cell = cell;
        Text = text;
        Color = color;
        EndMs = endMs;
    }

    public Vector2 World => MapPings.WorldOf(Cell);
}

/// <summary>
/// 지도 핑(U-4) — 지도에서 휠클릭 → 월드에 표식. 이 판 안의 공유 상태(플레이어별 아님), 저장 안 함.
/// 보이기(월드 표식·화면 가장자리 표시)는 <see cref="HudMapPings"/>가 이벤트로. 협동은 <see cref="Net"/>(<c>NetWorldTransport.Ping.cs</c>).
/// </summary>
public static class MapPings
{
    public const int LifeMs = 20000;
    public const int MaxText = 24;
    public const int MaxActive = 8;   // 넘으면 가장 오래된 것부터
    public const int ColorCount = 5;

    public interface INet { void Send(Vector2Int cell, string text, int color, int lifeMs); }

    /// <summary>협동 선. 혼자면 null.</summary>
    public static INet Net;

    public static event Action<MapPing> OnPlacedEvent;
    public static event Action<int> OnRemovedEvent;

    private static readonly List<MapPing> s_active = new();
    private static int s_nextId;

    public static IReadOnlyList<MapPing> Active => s_active;

    /// <summary>마지막에 고른 색 — 입력 창이 다시 열 때 쓴다.</summary>
    public static int LastColor { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Net = null;
        OnPlacedEvent = null;
        OnRemovedEvent = null;
        s_active.Clear();
        s_nextId = 0;
        LastColor = 0;
    }

    /// <summary>색 번호 → 팔레트(강조·정보·좋음·주의·나쁨).</summary>
    public static Color ColorOf(int index)
    {
        UIPaletteSO p = UIPaletteSO.Current;
        switch (Mathf.Clamp(index, 0, ColorCount - 1))
        {
            case 1: return p.info;
            case 2: return p.good;
            case 3: return p.warn;
            case 4: return p.bad;
            default: return p.accent;
        }
    }

    public static Vector2Int CellOf(Vector2 world) => new(Mathf.FloorToInt(world.x), Mathf.FloorToInt(world.y));

    public static Vector2 WorldOf(Vector2Int cell) => new(cell.x + 0.5f, cell.y + 0.5f);

    /// <summary>글 정리 — 줄바꿈·탭 등 제어 문자는 칸, 서식 꺾쇠는 뺀다, <see cref="MaxText"/>자까지.</summary>
    public static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        System.Text.StringBuilder sb = new(Math.Min(text.Length, MaxText * 2));
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '<' || ch == '>') continue;
            sb.Append(char.IsControl(ch) ? ' ' : ch);
        }
        text = sb.ToString().Trim();
        return text.Length > MaxText ? text.Substring(0, MaxText) : text;
    }

    /// <summary>지금 판의 땅 안인가 — 주둔지·필드 격자(<see cref="BaseGrid.Current"/>, 없으면 <see cref="MapGrid.Current"/>). 격자가 없으면 통과.</summary>
    public static bool InBounds(Vector2Int cell)
    {
        Vector2 world = WorldOf(cell);
        BuildGrid grid = BaseGrid.Current != null ? BaseGrid.Current.Grid : null;
        if (grid != null) return grid.IsInside(grid.WorldToCell(world));

        MapGrid map = MapGrid.Current;
        return map == null || map.Contains(map.WorldToCell(world));
    }

    public static bool InBounds(Vector2 world) => InBounds(CellOf(world));

    /// <summary>이 컴퓨터에서 찍었다 — 보이고, 협동이면 보낸다. 땅 밖이면 안 찍는다(false).</summary>
    public static bool Place(Vector2 world, string text, int color)
    {
        Vector2Int cell = CellOf(world);
        if (!InBounds(cell)) return false;

        color = Mathf.Clamp(color, 0, ColorCount - 1);
        LastColor = color;
        MapPing ping = Add(cell, Clean(text), color, WorldClock.NowMs + LifeMs);
        if (Net != null) Net.Send(ping.Cell, ping.Text, ping.Color, LifeMs);
        return true;
    }

    /// <summary>
    /// 선에서 왔다 — 남은 시간(ms) 기준(컴퓨터마다 시계가 달라 끝 시각을 안 보낸다). 끝난 것·땅 밖은 버린다.
    /// 넘길 값(<paramref name="cleaned"/>) = 정리한 것 — 호스트가 받은 그대로 넘기지 않게.
    /// </summary>
    public static bool Receive(Vector2Int cell, string text, int color, int lifeMs, out PingValues cleaned)
    {
        cleaned = new PingValues(cell, Clean(text), Mathf.Clamp(color, 0, ColorCount - 1), Math.Min(lifeMs, LifeMs));
        if (cleaned.LifeMs <= 0 || !InBounds(cell)) return false;

        Add(cell, cleaned.Text, cleaned.Color, WorldClock.NowMs + cleaned.LifeMs);
        return true;
    }

    public static bool Receive(Vector2Int cell, string text, int color, int lifeMs) => Receive(cell, text, color, lifeMs, out _);

    /// <summary>정리한 선 값(<see cref="Receive(Vector2Int, string, int, int, out PingValues)"/>).</summary>
    public readonly struct PingValues
    {
        public readonly Vector2Int Cell;
        public readonly string Text;
        public readonly int Color;
        public readonly int LifeMs;

        public PingValues(Vector2Int cell, string text, int color, int lifeMs)
        {
            Cell = cell;
            Text = text;
            Color = color;
            LifeMs = lifeMs;
        }
    }

    private static MapPing Add(Vector2Int cell, string text, int color, long endMs)
    {
        while (s_active.Count >= MaxActive) RemoveAt(0);
        MapPing ping = new(++s_nextId, cell, text, color, endMs);
        s_active.Add(ping);
        OnPlacedEvent?.Invoke(ping);
        return ping;
    }

    /// <summary>끝난 것 지우기 — 보이는 쪽이 매 프레임.</summary>
    public static void Tick()
    {
        long now = WorldClock.NowMs;
        for (int i = s_active.Count - 1; i >= 0; i--)
            if (s_active[i].EndMs <= now) RemoveAt(i);
    }

    /// <summary>판이 바뀌었다(씬 로드).</summary>
    public static void Clear()
    {
        for (int i = s_active.Count - 1; i >= 0; i--) RemoveAt(i);
    }

    private static void RemoveAt(int i)
    {
        int id = s_active[i].Id;
        s_active.RemoveAt(i);
        OnRemovedEvent?.Invoke(id);
    }
}
