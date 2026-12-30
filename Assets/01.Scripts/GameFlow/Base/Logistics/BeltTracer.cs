using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>벨트 줄 찾기에서 건물 하나가 맡는 역할. 저장하지 않는다.</summary>
public enum BeltNodeKind
{
    None = 0,
    Belt = 1,   // 벨트 칸(Conveyor)
    Source = 2, // 출고함 있는 건물(IBeltSource)
    Sink = 3,   // 센터타워
}

/// <summary>
/// <b>벨트 줄 찾기</b>(정수 격자, 씬·싱글턴 없이) — <see cref="ConveyorNetwork"/>가 격자·데이터를 넘겨 부른다. 테스트도 여기를 본다.
///
/// | 규칙 | |
/// |---|---|
/// | 다 지은 칸만 | 계획·공사 중(레벨 0) 칸은 없는 칸. 줄은 그 앞에서 막힌 줄로 끝나고, 그 칸에서 시작하지도 않는다 |
/// | 받는 변 | 칸은 나가는 변(앞)을 뺀 세 변(등·왼쪽·오른쪽)에서 받는다 — 출고함 건물도, 다른 벨트도. 앞에서 들어오는 것(마주 보는 칸·앞에 닿은 건물)은 안 받는다 |
/// | 출발 | 출고함 건물에 받는 변이 닿은 칸마다. 같은 건물에서 이미 위쪽(먼저) 칸으로 시작한 줄이 지나가는 칸이면 그 줄로 충분 — 겹쳐 세우지 않는다 |
/// | 따라가기 | 칸 방향으로 한 칸씩. 센터타워에 닿으면 도착, 고리·막힘·마주 봄은 끝 |
/// </summary>
public static class BeltTracer
{
    /// <param name="records">기지 건물 전부(순서가 줄 순서 — 결정적).</param>
    /// <param name="at">칸의 주인 건물(없으면 null).</param>
    /// <param name="kindOf">건물의 역할.</param>
    /// <returns>줄들. 칸·출발·도착 번호만 채운다(수치는 부르는 쪽이).</returns>
    public static List<BeltLine> Trace(IReadOnlyList<BuildingRecord> records, Func<Vector2Int, BuildingRecord> at, Func<BuildingRecord, BeltNodeKind> kindOf)
    {
        List<BeltLine> candidates = new();
        HashSet<int> visited = new();

        for (int i = 0; i < records.Count; i++)
        {
            BuildingRecord start = records[i];
            if (!IsBelt(start, kindOf)) continue;

            // 등 뒤 먼저, 그다음 왼쪽·오른쪽. 앞(나가는 변)은 받지 않는다.
            for (int k = 0; k < 3; k++)
            {
                int side = InputSide(start.dir, k);
                BuildingRecord source = at(start.cell + BuildingRecord.DirStep(side));
                if (source == null || kindOf(source) != BeltNodeKind.Source) continue;

                candidates.Add(Follow(start, source.id, at, kindOf, visited));
            }
        }

        // 같은 출발 건물의 다른 줄이 이 줄의 첫 칸을 이미 지나가면 뺀다(건물 옆을 따라 깐 줄이 여러 번 세지지 않게). 고리면 하나는 남는다.
        bool[] dropped = new bool[candidates.Count];
        List<BeltLine> lines = new();
        for (int i = 0; i < candidates.Count; i++)
        {
            BeltLine line = candidates[i];
            for (int j = 0; j < candidates.Count && !dropped[i]; j++)
            {
                if (j == i || dropped[j] || candidates[j].sourceId != line.sourceId) continue;
                if (candidates[j].tileIds.IndexOf(line.tileIds[0]) > 0) dropped[i] = true;
            }

            if (!dropped[i]) lines.Add(line);
        }

        return lines;
    }

    /// <summary>방향 <paramref name="dir"/>인 칸이 받는 변 — 0 = 등 뒤, 1 = 왼쪽, 2 = 오른쪽.</summary>
    public static int InputSide(int dir, int index) => index switch
    {
        0 => (dir + 2) & 3,
        1 => (dir + 3) & 3,
        _ => (dir + 1) & 3,
    };

    /// <summary>방향 <paramref name="dir"/>인 칸이 <paramref name="fromDir"/> 쪽 변에서 들어오는 것을 받나(앞만 안 받는다).</summary>
    public static bool Accepts(int dir, int fromDir) => ((fromDir - dir) & 3) != 0;

    private static BeltLine Follow(BuildingRecord start, int sourceId, Func<Vector2Int, BuildingRecord> at, Func<BuildingRecord, BeltNodeKind> kindOf, HashSet<int> visited)
    {
        BeltLine line = new() { sourceId = sourceId };
        visited.Clear();

        BuildingRecord current = start;
        while (current != null && visited.Add(current.id))
        {
            line.tileIds.Add(current.id);

            BuildingRecord next = at(current.cell + BuildingRecord.DirStep(current.dir));
            if (next == null) break;

            if (IsBelt(next, kindOf))
            {
                // 다음 칸의 앞으로 들어가면(마주 봄) 막힘.
                if (!Accepts(next.dir, (current.dir + 2) & 3)) break;
                current = next;
                continue;
            }

            if (kindOf(next) == BeltNodeKind.Sink) line.sinkId = next.id;
            break;
        }

        return line; // 센터타워에 닿지 않아도 줄 — 끝에 쌓인다
    }

    private static bool IsBelt(BuildingRecord record, Func<BuildingRecord, BeltNodeKind> kindOf) =>
        record != null && record.IsBuilt && kindOf(record) == BeltNodeKind.Belt;
}
