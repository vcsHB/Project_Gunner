using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>벨트 줄 찾기(<see cref="BeltTracer"/>) — 다 지은 칸만, 앞을 뺀 세 변에서 받기. 씬·싱글턴을 건드리지 않는다.</summary>
public class BeltTests
{
    private const int Belt = 1, Miner = 2, Tower = 3;

    private List<BuildingRecord> _records;
    private Dictionary<Vector2Int, BuildingRecord> _cells;

    [SetUp]
    public void SetUp()
    {
        _records = new List<BuildingRecord>();
        _cells = new Dictionary<Vector2Int, BuildingRecord>();
    }

    private BuildingRecord Add(int kind, int x, int y, int dir = 0, int size = 1, bool built = true)
    {
        BuildingRecord r = new() { id = _records.Count + 1, dataId = kind, cell = new Vector2Int(x, y), dir = dir, size = size, level = built ? 1 : 0 };
        _records.Add(r);
        for (int dx = 0; dx < size; dx++)
            for (int dy = 0; dy < size; dy++)
                _cells[new Vector2Int(x + dx, y + dy)] = r;
        return r;
    }

    private List<BeltLine> Trace() => BeltTracer.Trace(_records, c => _cells.TryGetValue(c, out BuildingRecord r) ? r : null, r => (BeltNodeKind)r.dataId);

    [Test]
    public void PlannedBelt_NextToSource_MakesNoLine()
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1, built: false);
        Add(Tower, 2, 0);

        Assert.AreEqual(0, Trace().Count);
    }

    [Test]
    public void PlannedBelt_MidLine_EndsLineBeforeIt()
    {
        Add(Miner, 0, 0);
        BuildingRecord first = Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1, built: false);
        Add(Tower, 3, 0);

        List<BeltLine> lines = Trace();
        Assert.AreEqual(1, lines.Count);
        CollectionAssert.AreEqual(new[] { first.id }, lines[0].tileIds);
        Assert.IsTrue(lines[0].IsDeadEnd);

        _records[2].level = 1; // 다 지었다
        lines = Trace();
        Assert.AreEqual(2, lines[0].tileIds.Count);
        Assert.IsFalse(lines[0].IsDeadEnd);
    }

    [TestCase(5, 4, true)]  // 등 뒤
    [TestCase(4, 5, true)]  // 왼쪽
    [TestCase(6, 5, true)]  // 오른쪽
    [TestCase(5, 6, false)] // 앞 — 나가는 변
    public void SourceSides_AllButFront(int mx, int my, bool accepted)
    {
        Add(Belt, 5, 5, dir: 0); // 위를 가리킨다
        Add(Miner, mx, my);

        Assert.AreEqual(accepted ? 1 : 0, Trace().Count);
    }

    [TestCase(1, 5, 1, true)]  // 왼쪽에서 오른쪽으로 — 옆
    [TestCase(9, 5, 3, true)]  // 오른쪽에서 왼쪽으로 — 옆
    [TestCase(5, 1, 0, true)]  // 아래에서 위로 — 등 뒤
    [TestCase(5, 9, 2, false)] // 위에서 아래로 — 앞(마주 봄)
    public void BeltSides_AllButFront(int sx, int sy, int dir, bool accepted)
    {
        BuildingRecord target = Add(Belt, 5, 5, dir: 0);

        // 출발 건물 → 4칸 → (5,5) 칸으로.
        Vector2Int step = BuildingRecord.DirStep(dir);
        BuildingRecord miner = Add(Miner, sx - step.x, sy - step.y);
        for (int i = 0; i < 4; i++)
        {
            Vector2Int c = new Vector2Int(sx, sy) + step * i;
            if (_cells.ContainsKey(c)) break;
            Add(Belt, c.x, c.y, dir);
        }

        List<BeltLine> lines = Trace();
        BeltLine fromMiner = lines.Find(l => l.sourceId == miner.id);
        Assert.IsNotNull(fromMiner);
        Assert.AreEqual(accepted, fromMiner.tileIds.Contains(target.id));
    }

    [Test]
    public void SourceBesideMiddleTile_FeedsFromThere()
    {
        Add(Belt, 0, 0, dir: 1);
        BuildingRecord mid = Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Tower, 3, 0);
        Add(Miner, 1, 1); // 가운데 칸의 왼쪽(칸이 오른쪽을 가리키니 위가 왼쪽)

        List<BeltLine> lines = Trace();
        Assert.AreEqual(1, lines.Count);
        Assert.AreEqual(mid.id, lines[0].tileIds[0]);
        Assert.AreEqual(2, lines[0].tileIds.Count);
        Assert.IsFalse(lines[0].IsDeadEnd);
    }

    [Test]
    public void BeltAlongSource_OneLineFromUpstream()
    {
        Add(Miner, 0, 1, size: 2); // (0..1, 1..2)
        BuildingRecord a = Add(Belt, 0, 0, dir: 1);
        Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Tower, 3, 0);

        List<BeltLine> lines = Trace();
        Assert.AreEqual(1, lines.Count);
        Assert.AreEqual(a.id, lines[0].tileIds[0]);
        Assert.AreEqual(3, lines[0].tileIds.Count);
    }

    [Test]
    public void TwoSources_MergeIntoOneBelt()
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Tower, 3, 0);
        Add(Miner, 2, -1); // 둘째 칸의 오른쪽

        List<BeltLine> lines = Trace();
        Assert.AreEqual(2, lines.Count);
        Assert.IsFalse(lines[0].IsDeadEnd);
        Assert.IsFalse(lines[1].IsDeadEnd);
    }

    /// <summary>줄들을 묶음별로 <paramref name="ms"/> 동안 거두고 실은 개수(줄마다). 출고함은 끝없이 찼다고 본다(<paramref name="empty"/> 줄만 비었다).</summary>
    private static int[] PullFor(List<BeltLine> lines, long ms, long step, int empty = -1)
    {
        int[] pulled = new int[lines.Count];
        for (int i = 0; i < lines.Count; i++) { lines[i].periodMs = 100; lines[i].msPerTile = 50; lines[i].nextPullMs = 1; }

        List<List<int>> groups = BeltMerge.Groups(lines);
        for (long t = step; t < ms + step; t += step)
        {
            long now = System.Math.Min(t, ms);
            foreach (List<int> g in groups)
            {
                List<BeltLine> members = g.ConvertAll(i => lines[i]);
                BeltMerge.Pull(members, now, i => g[i] != empty, i => { pulled[g[i]]++; return new ItemStack(1, 1); });
            }

            foreach (BeltLine l in lines) l.cargo.Clear(); // 닿았다고 본다
        }

        return pulled;
    }

    [TestCase(1L)]
    [TestCase(1000L)] // 한 번에 몰아 거둬도 같다
    public void Merge_SharesDownstreamCapacity(long step)
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Tower, 3, 0);
        Add(Miner, 2, -1);

        List<BeltLine> lines = Trace();
        Assert.AreEqual(1, BeltMerge.Groups(lines).Count);

        int[] pulled = PullFor(lines, 10_000, step);
        Assert.AreEqual(100, pulled[0] + pulled[1], 1); // 한 줄 몫 — 100ms에 하나
        Assert.AreEqual(pulled[0], pulled[1], 1);       // 돌아가며
    }

    [Test]
    public void Merge_OneSourceEmpty_OtherGetsFullCapacity()
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Tower, 3, 0);
        Add(Miner, 2, -1);

        List<BeltLine> lines = Trace();
        int[] pulled = PullFor(lines, 10_000, 1, empty: 1);
        Assert.AreEqual(0, pulled[1]);
        Assert.AreEqual(100, pulled[0], 1);
    }

    [Test]
    public void SeparateLines_KeepOwnCapacity()
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1);
        Add(Tower, 2, 0, size: 2);
        Add(Miner, 0, 1);
        Add(Belt, 1, 1, dir: 1);

        List<BeltLine> lines = Trace();
        Assert.AreEqual(2, BeltMerge.Groups(lines).Count);

        int[] pulled = PullFor(lines, 10_000, 1);
        Assert.AreEqual(100, pulled[0], 1);
        Assert.AreEqual(100, pulled[1], 1);
    }

    [Test]
    public void Merge_DeadEnd_FillsSharedTilesOnce()
    {
        Add(Miner, 0, 0);
        Add(Belt, 1, 0, dir: 1);
        Add(Belt, 2, 0, dir: 1);
        Add(Miner, 2, -1); // 센터타워 없음

        List<BeltLine> lines = Trace();
        Assert.IsTrue(lines[0].IsDeadEnd);
        foreach (BeltLine l in lines) { l.periodMs = 100; l.msPerTile = 50; l.nextPullMs = 1; }

        BeltMerge.Pull(lines, 10_000, _ => true, _ => new ItemStack(1, 1));
        Assert.AreEqual(2, lines[0].cargo.Count + lines[1].cargo.Count); // 두 칸
    }
}
