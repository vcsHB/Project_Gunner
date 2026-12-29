using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 옛 버전 저장 치우기(<see cref="SaveSystem.BackupOldVersion"/>) — 실제 저장 폴더가 아니라 임시 폴더에서.
/// 읽은 파일을 백업하고, 백업이 실패하면 아무것도 지우지 않는다.
/// </summary>
public class SaveVersionBackupTests
{
    private string _dir, _main, _prev, _bak;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "GunnerSaveTest_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _main = Path.Combine(_dir, "save.json");
        _prev = Path.Combine(_dir, "save.prev.json");
        _bak = Path.Combine(_dir, "save.v1.bak.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Test]
    public void MainRead_BacksUpMain_DeletesBoth()
    {
        File.WriteAllText(_main, "main");
        File.WriteAllText(_prev, "prev");

        Assert.IsTrue(SaveSystem.BackupOldVersion(_main, _bak, _main, _prev));
        Assert.AreEqual("main", File.ReadAllText(_bak));
        Assert.IsFalse(File.Exists(_main));
        Assert.IsFalse(File.Exists(_prev));
    }

    [Test]
    public void PrevOnly_BacksUpPrev()
    {
        File.WriteAllText(_prev, "prev");

        Assert.IsTrue(SaveSystem.BackupOldVersion(_prev, _bak, _main, _prev));
        Assert.AreEqual("prev", File.ReadAllText(_bak));
        Assert.IsFalse(File.Exists(_prev));
    }

    [Test]
    public void CorruptMain_BacksUpPrevThatWasRead()
    {
        File.WriteAllText(_main, "{broken");
        File.WriteAllText(_prev, "prev");

        Assert.IsTrue(SaveSystem.BackupOldVersion(_prev, _bak, _main, _prev));
        Assert.AreEqual("prev", File.ReadAllText(_bak));
        Assert.IsFalse(File.Exists(_main));
        Assert.IsFalse(File.Exists(_prev));
    }

    [Test]
    public void CopyFails_DeletesNothing()
    {
        File.WriteAllText(_main, "main");
        File.WriteAllText(_prev, "prev");
        Directory.CreateDirectory(_bak); // 백업 자리에 폴더 — 복사 실패

        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("옛 저장 백업 실패"));
        Assert.IsFalse(SaveSystem.BackupOldVersion(_main, _bak, _main, _prev));
        Assert.AreEqual("main", File.ReadAllText(_main));
        Assert.AreEqual("prev", File.ReadAllText(_prev));
    }
}
