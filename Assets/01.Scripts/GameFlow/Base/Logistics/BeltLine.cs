using System;
using System.Collections.Generic;

/// <summary>벨트 위에 있는 것 하나 — 떠난 시각과 닿을 시각만. 칸마다 움직이지 않는다.</summary>
[Serializable]
public sealed class BeltCargo
{
    public ItemStack stack;
    public long departMs;
    public long arriveMs;
}

/// <summary>
/// <b>벨트 한 줄</b>(1차) — 출고함이 있는 건물(채굴기·제작소) → 벨트 칸들 → 센터타워. 한 방향, 분기·합류 없음.
///
/// <b>속도 그래프 + 사건 시각.</b> 아이템을 칸마다 옮기지 않는다:
/// | 값 | 뜻 |
/// |---|---|
/// | <see cref="periodMs"/> | 한 개를 싣는 간격(처리량). 출고함에서 이 간격으로 하나씩 꺼낸다 |
/// | <see cref="TransitMs"/> | 칸 수 × 칸당 시간. 실은 것은 이만큼 뒤에 센터타워에 닿는다 |
/// | <see cref="nextPullMs"/> | 다음에 실을 수 있는 시각. 출고함이 비면 지금으로 당긴다(쉬는 동안 처리량을 쌓아 두지 않는다) |
///
/// 거두기는 <see cref="BaseState.SettleBelts"/> — 몇 번 불러도 같다. 꺼진 동안은 다음에 볼 때 한 번에(채굴기와 같은 식).
/// 줄의 모양(어느 칸이 어디로 이어지나)은 씬이 격자로 찾는다(<see cref="ConveyorNetwork"/>). 여기는 값과 시각만.
/// </summary>
[Serializable]
public sealed class BeltLine
{
    public int sourceId;
    public int sinkId;

    /// <summary>벨트 칸(건물 번호), 출발 쪽부터.</summary>
    public List<int> tileIds = new();

    public long msPerTile;
    public long periodMs;
    public long nextPullMs;

    public List<BeltCargo> cargo = new();

    public long TransitMs => Math.Max(1L, tileIds.Count * msPerTile);

    /// <summary>센터타워에 닿지 않은 줄 — 실은 것은 끝 칸부터 한 칸에 하나씩 쌓이고, 칸 수만큼 차면 싣기를 멈춘다.</summary>
    public bool IsDeadEnd => sinkId == 0;

    public bool Contains(int buildingId) => sourceId == buildingId || sinkId == buildingId || tileIds.Contains(buildingId);
}

/// <summary>
/// <b>합류 묶음</b> — 칸 하나라도 같이 지나는 줄들은 한 묶음(아래쪽 칸을 같이 쓴다). 싣기 처리량은 묶음 전체가 한 줄 몫(<see cref="BeltLine.periodMs"/>)을 나눠 쓴다.
/// 순수 계산(씬·싱글턴 없음) — <see cref="BaseState.SettleBelts"/>가 부르고 BeltTests가 본다. 저장할 것 없음(묶음은 칸에서 다시 나온다).
/// </summary>
public static class BeltMerge
{
    /// <summary>줄 순서를 지킨 묶음들(각 묶음 = 줄 번호 목록, 오름차순). 결정적.</summary>
    public static List<List<int>> Groups(IReadOnlyList<BeltLine> lines)
    {
        int n = lines.Count;
        int[] parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;

        Func<int, int> root = null;
        root = x => parent[x] == x ? x : (parent[x] = root(parent[x]));

        Dictionary<int, int> tileOwner = new();
        for (int i = 0; i < n; i++)
        {
            List<int> tiles = lines[i].tileIds;
            for (int t = 0; t < tiles.Count; t++)
            {
                if (!tileOwner.TryGetValue(tiles[t], out int other)) { tileOwner[tiles[t]] = i; continue; }
                int a = root(i), b = root(other);
                if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
            }
        }

        List<List<int>> groups = new();
        Dictionary<int, List<int>> byRoot = new();
        for (int i = 0; i < n; i++)
        {
            int r = root(i);
            if (!byRoot.TryGetValue(r, out List<int> g)) { g = new List<int>(); byRoot[r] = g; groups.Add(g); }
            g.Add(i);
        }

        return groups;
    }

    /// <summary>
    /// 묶음 하나의 싣기 — 실을 수 있는 줄 중 <see cref="BeltLine.nextPullMs"/>가 가장 이른 것(같으면 앞 줄)부터 하나씩.
    /// 실은 뒤: 그 줄은 출고함에 남은 줄 수만큼의 간격 뒤로(돌아가며), 나머지는 적어도 한 간격 뒤로 — 묶음 처리량이 한 줄 몫을 넘지 않는다.
    /// 막힌 묶음은 묶음이 지나는 칸 수만큼만 싣는다.
    /// </summary>
    /// <param name="members">묶음의 줄(쉬는 줄은 빼고 넘긴다).</param>
    /// <param name="hasItem">i번째 줄의 출고함에 꺼낼 것이 있나.</param>
    /// <param name="take">i번째 줄의 출고함에서 하나 꺼낸다.</param>
    /// <returns>실은 개수.</returns>
    public static int Pull(IReadOnlyList<BeltLine> members, long now, Func<int, bool> hasItem, Func<int, ItemStack> take)
    {
        if (members.Count == 0) return 0;

        int room = int.MaxValue;
        if (members[0].IsDeadEnd)
        {
            HashSet<int> tiles = new();
            int loaded = 0;
            for (int i = 0; i < members.Count; i++)
            {
                tiles.UnionWith(members[i].tileIds);
                loaded += members[i].cargo.Count;
            }

            room = tiles.Count - loaded;
        }

        int pulled = 0;
        while (room > 0)
        {
            int pick = -1;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].nextPullMs > now || !hasItem(i)) continue;
                if (pick < 0 || members[i].nextPullMs < members[pick].nextPullMs) pick = i;
            }

            if (pick < 0) break;

            BeltLine line = members[pick];
            long at = line.nextPullMs;
            long period = Math.Max(1L, line.periodMs);
            line.cargo.Add(new BeltCargo { stack = take(pick), departMs = at, arriveMs = at + line.TransitMs });
            room--;
            pulled++;

            int waiting = 0;
            for (int i = 0; i < members.Count; i++)
                if (hasItem(i)) waiting++;

            line.nextPullMs = at + period * Math.Max(1, waiting);
            for (int i = 0; i < members.Count; i++)
                if (i != pick) members[i].nextPullMs = Math.Max(members[i].nextPullMs, at + period);
        }

        return pulled;
    }
}
