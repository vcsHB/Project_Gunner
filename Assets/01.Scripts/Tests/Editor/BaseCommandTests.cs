using NUnit.Framework;
using UnityEngine;

/// <summary>기지 조작 글 — 선을 오가도 값이 그대로, 종류 값은 고정.</summary>
public class BaseCommandTests
{
    [Test]
    public void Command_RoundTrips()
    {
        BaseCommand cmd = new() { type = BaseCommandType.FabCancel, seq = 12, building = 34, data = 5, x = -3, y = 7, arg = 2, index = 1, job = 1234567890123L, quiet = true };
        BaseCommand back = JsonUtility.FromJson<BaseCommand>(JsonUtility.ToJson(cmd));

        Assert.AreEqual(cmd.type, back.type);
        Assert.AreEqual(cmd.seq, back.seq);
        Assert.AreEqual(cmd.building, back.building);
        Assert.AreEqual(cmd.data, back.data);
        Assert.AreEqual(new Vector2Int(-3, 7), back.Cell);
        Assert.AreEqual(cmd.arg, back.arg);
        Assert.AreEqual(cmd.index, back.index);
        Assert.AreEqual(cmd.job, back.job);
        Assert.IsTrue(back.quiet);
    }

    [Test]
    public void Reply_RoundTrips()
    {
        BaseCommandReply reply = new() { seq = 9, type = BaseCommandType.Build, ok = false, reason = "재료가 모자랍니다", quiet = false };
        BaseCommandReply back = JsonUtility.FromJson<BaseCommandReply>(JsonUtility.ToJson(reply));

        Assert.AreEqual(9, back.seq);
        Assert.AreEqual(BaseCommandType.Build, back.type);
        Assert.IsFalse(back.ok);
        Assert.AreEqual(reply.reason, back.reason);
    }

    // 선 위의 값 — 바꾸면 다른 판의 게스트와 어긋난다.
    [Test]
    public void TypeValues_AreFixed()
    {
        Assert.AreEqual(1, (int)BaseCommandType.Build);
        Assert.AreEqual(5, (int)BaseCommandType.Remove);
        Assert.AreEqual(6, (int)BaseCommandType.Rotate);
        Assert.AreEqual(14, (int)BaseCommandType.OutputTake);
        Assert.AreEqual(17, (int)BaseCommandType.ProjectBegin);
        Assert.AreEqual(18, (int)BaseCommandType.Deposit);
        Assert.AreEqual(19, (int)BaseCommandType.Pay);
        Assert.AreEqual(20, (int)BaseCommandType.ContractComplete);
        Assert.AreEqual(21, (int)BaseCommandType.WorkPause);
    }

    [Test]
    public void Builders_FillTarget()
    {
        BuildingRecord record = new() { id = 21, dir = 3 };
        BaseCommand rotate = BaseCommands.Rotate(record, record.dir + 1);
        Assert.AreEqual(21, rotate.building);
        Assert.AreEqual(0, rotate.arg); // 4 → 0

        BaseCommand at = BaseCommands.RotateAt(new Vector2Int(4, -2), 1);
        Assert.AreEqual(0, at.building);
        Assert.AreEqual(new Vector2Int(4, -2), at.Cell);
        Assert.IsTrue(at.quiet);

        BaseCommand take = BaseCommands.Take(8, 2);
        Assert.AreEqual(BaseCommandType.OutputTake, take.type);
        Assert.AreEqual(8, take.building);
        Assert.AreEqual(2, take.index);
    }
}
