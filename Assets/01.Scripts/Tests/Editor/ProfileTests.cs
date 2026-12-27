using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

/// <summary>
/// 개인 프로필 나누기·합치기(<see cref="BaseSnapshot.TakeProfile"/>·<see cref="BaseSnapshot.PutProfile"/>)와 전송 조각(<see cref="ProfileWire"/>).
/// 스냅샷만 — 레지스트리·싱글턴은 안 건드린다.
/// </summary>
public class ProfileTests
{
    private static SlotSnapshot Slot(int index, uint itemId, uint instanceId = 0) =>
        new() { index = index, stack = new ItemStack(itemId, 1, instanceId) };

    private static InstanceSnapshot Inst(uint id, uint itemId) => new() { id = id, itemId = itemId };

    /// <summary>기지 창고 = 개체 1, 개인 창고 = 개체 2, 격납고 기체 = 개체 3.</summary>
    private static BaseSnapshot Sample()
    {
        BaseSnapshot s = new();
        s.storage.Add(Slot(0, 100, 1));
        s.personal.Add(Slot(0, 200, 2));
        MechaSnapshot m = new();
        m.equipped.Add(new ItemStack(300, 1, 3));
        s.hangar.Add(m);
        s.supportPicks.Add(1);
        s.instances.Add(Inst(1, 100));
        s.instances.Add(Inst(2, 200));
        s.instances.Add(Inst(3, 300));
        return s;
    }

    [Test]
    public void TakeProfile_OnlyPersonalInstances_DeepCopy()
    {
        BaseSnapshot s = Sample();
        ProfileSnapshot p = s.TakeProfile();

        CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, p.instances.Select(i => i.id).ToArray());
        Assert.AreEqual(1, p.personal.Count);
        Assert.AreEqual(1, p.hangar.Count);

        p.personal.Clear();
        p.instances.Clear();
        Assert.AreEqual(1, s.personal.Count, "떼어 낸 것을 고쳐도 원본은 그대로");
        Assert.AreEqual(3, s.instances.Count);
    }

    [Test]
    public void PutProfile_ReplacesPersonal_KeepsBase()
    {
        BaseSnapshot s = Sample();
        ProfileSnapshot p = new();
        p.personal.Add(Slot(4, 201, 7));
        p.supportPicks.Add(2);
        p.instances.Add(Inst(7, 201));

        s.PutProfile(p);

        Assert.AreEqual(1, s.storage.Count);
        Assert.AreEqual(1u, s.storage[0].stack.instanceId, "기지 칸 번호는 그대로");
        Assert.AreEqual(201u, s.personal[0].stack.itemId);
        Assert.AreEqual(7u, s.personal[0].stack.instanceId);
        Assert.AreEqual(0, s.hangar.Count);
        CollectionAssert.AreEqual(new[] { 2 }, s.supportPicks);
        CollectionAssert.AreEquivalent(new uint[] { 1, 7 }, s.instances.Select(i => i.id).ToArray(), "옛 개인 개체(2·3)는 지운다");
    }

    [Test]
    public void PutProfile_CollidingIds_Remapped()
    {
        BaseSnapshot s = Sample();
        ProfileSnapshot p = new();
        p.personal.Add(Slot(0, 201, 1)); // 기지 개체 1과 겹침
        p.personal.Add(Slot(1, 202, 5));
        p.instances.Add(Inst(1, 201));
        p.instances.Add(Inst(5, 202));

        s.PutProfile(p);

        uint moved = s.personal[0].stack.instanceId;
        Assert.AreNotEqual(1u, moved);
        Assert.AreNotEqual(5u, moved, "옮긴 번호가 새 프로필의 다른 번호와도 안 겹친다");
        Assert.AreEqual(5u, s.personal[1].stack.instanceId);

        InstanceSnapshot baseInst = s.instances.Single(i => i.id == 1);
        Assert.AreEqual(100u, baseInst.itemId, "기지 개체는 그대로");
        Assert.AreEqual(201u, s.instances.Single(i => i.id == moved).itemId);
        Assert.AreEqual(s.instances.Count, s.instances.Select(i => i.id).Distinct().Count(), "번호가 겹치지 않는다");
        Assert.AreEqual(1u, p.personal[0].stack.instanceId, "넘긴 프로필은 안 바뀐다");
    }

    [Test]
    public void TakePut_RoundTrip_SameJson()
    {
        BaseSnapshot s = Sample();
        string before = UnityEngine.JsonUtility.ToJson(s);
        s.PutProfile(s.TakeProfile());

        ProfileSnapshot a = Sample().TakeProfile();
        ProfileSnapshot b = s.TakeProfile();
        Assert.AreEqual(UnityEngine.JsonUtility.ToJson(a), UnityEngine.JsonUtility.ToJson(b));
        Assert.AreEqual(UnityEngine.JsonUtility.FromJson<BaseSnapshot>(before).storage[0].stack.instanceId, s.storage[0].stack.instanceId);
        Assert.AreEqual(3, s.instances.Count);
    }

    [Test]
    public void PutProfile_RepairMecha_StaysHome()
    {
        BaseSnapshot s = Sample();
        s.repairs.Add(new RepairJob { buildingId = 1, ownerId = 1, coreInstanceId = 3, instanceIds = new List<uint> { 3 } });

        ProfileSnapshot p = new();
        MechaSnapshot dup = new(); // 호스트가 돌려준 프로필에 같은 기체가 또 있어도
        dup.equipped.Add(new ItemStack(300, 1, 3));
        MechaSnapshot other = new();
        other.equipped.Add(new ItemStack(301, 1, 8));
        p.hangar.Add(dup);
        p.hangar.Add(other);
        p.instances.Add(Inst(3, 300));
        p.instances.Add(Inst(8, 301));

        s.PutProfile(p);

        Assert.AreEqual(2, s.hangar.Count, "수리 중 기체 하나 + 새 기체 하나");
        Assert.AreEqual(1, s.hangar.Count(m => m.equipped.Any(e => e.instanceId == 3)), "수리 기체는 하나만, 번호 그대로");
        Assert.AreEqual(300u, s.instances.Single(i => i.id == 3).itemId);
        Assert.AreEqual(8u, s.hangar.Single(m => m.equipped[0].itemId == 301).equipped[0].instanceId);
        Assert.AreEqual(s.instances.Count, s.instances.Select(i => i.id).Distinct().Count());
    }

    [Test]
    public void PutProfile_BaseIdWithoutInstance_CountsAsTaken()
    {
        BaseSnapshot s = Sample();
        s.storage.Add(Slot(1, 101, 9)); // 개체 기록 없이 번호만 쓰는 기지 칸

        ProfileSnapshot p = new();
        p.personal.Add(Slot(0, 201, 9));
        p.instances.Add(Inst(9, 201));

        s.PutProfile(p);

        Assert.AreNotEqual(9u, s.personal[0].stack.instanceId, "기지가 쓰는 번호는 피한다");
        Assert.AreEqual(9u, s.storage[1].stack.instanceId);
    }

    [Test]
    public void MapOrZero_Unmapped_IsZero()
    {
        Dictionary<uint, uint> map = new() { { 5, 50 } };
        Assert.AreEqual(50u, ProfileSnapshot.MapOrZero(new ItemStack(1, 1, 5), map).instanceId);
        Assert.AreEqual(0u, ProfileSnapshot.MapOrZero(new ItemStack(1, 1, 6), map).instanceId, "못 옮긴 번호를 그대로 두지 않는다");
        Assert.AreEqual(0u, ProfileSnapshot.MapOrZero(new ItemStack(1, 1, 0), map).instanceId);
    }

    [Test]
    public void RemoveMechasHolding_PrunesInstances()
    {
        ProfileSnapshot p = Sample().TakeProfile(); // 개인 2, 기체 3
        p.RemoveMechasHolding(new HashSet<uint> { 3 });

        Assert.AreEqual(0, p.hangar.Count);
        CollectionAssert.AreEquivalent(new uint[] { 2 }, p.instances.Select(i => i.id).ToArray());
    }

    [Test]
    public void Wire_SplitAssemble_RoundTrip()
    {
        foreach (int length in new[] { 0, 10, ProfileWire.ChunkBytes, ProfileWire.ChunkBytes * 3 + 17 })
        {
            StringBuilder sb = new();
            for (int i = 0; i < length; i++) sb.Append((char)('a' + i % 26));
            if (length > 0) sb.Append("한글"); // 여러 바이트 글자
            string json = sb.ToString();

            List<byte[]> chunks = ProfileWire.Split(json);
            Assert.GreaterOrEqual(chunks.Count, 1);
            Assert.IsTrue(chunks.All(c => c.Length <= ProfileWire.ChunkBytes));

            ProfileWire.Assembler asm = new();
            string got = null;
            for (int i = 0; i < chunks.Count; i++)
            {
                bool done = asm.Add(i, chunks.Count, chunks[i], out got);
                Assert.AreEqual(i == chunks.Count - 1, done);
            }
            Assert.AreEqual(json, got);
        }
    }

    [Test]
    public void Wire_OutOfOrderOrTooMany_Rejected()
    {
        string json = new string('x', ProfileWire.ChunkBytes * 2 + 1);
        List<byte[]> chunks = ProfileWire.Split(json);
        Assert.AreEqual(3, chunks.Count);

        ProfileWire.Assembler asm = new();
        Assert.IsFalse(asm.Add(0, 3, chunks[0], out _));
        Assert.IsFalse(asm.Add(2, 3, chunks[2], out _), "건너뛴 조각");
        Assert.IsFalse(asm.Add(1, 3, chunks[1], out _), "끊긴 뒤 이어 받지 않는다");

        // 0번부터 다시 오면 처음부터
        Assert.IsFalse(asm.Add(0, 3, chunks[0], out _));
        Assert.IsFalse(asm.Add(1, 3, chunks[1], out _));
        Assert.IsTrue(asm.Add(2, 3, chunks[2], out string got));
        Assert.AreEqual(json, got);

        Assert.IsFalse(new ProfileWire.Assembler().Add(0, ProfileWire.MaxChunks + 1, chunks[0], out _), "너무 많은 조각");
    }

    private static ProfileSnapshot Profile(uint a, uint b, float x)
    {
        ProfileSnapshot p = new();
        p.personal.Add(Slot(0, 200, a));
        MechaSnapshot m = new() { position = new UnityEngine.Vector2(x, 1f) };
        m.equipped.Add(new ItemStack(300, 1, b));
        p.hangar.Add(m);
        p.supportPicks.Add(1);
        p.instances.Add(Inst(b, 300));
        p.instances.Add(Inst(a, 200));
        return p;
    }

    [Test]
    public void Canonical_IgnoresInstanceIdsAndPositions()
    {
        // 호스트·게스트 사본은 개체 번호와 격납고 위치가 달라도 같은 판으로 본다
        Assert.AreEqual(Profile(5, 9, 0f).ToCanonicalJson(), Profile(40, 12, 3f).ToCanonicalJson());
    }

    [Test]
    public void Canonical_SeesContentChange()
    {
        ProfileSnapshot changed = Profile(5, 9, 0f);
        changed.personal[0].stack = new ItemStack(201, 1, 5);
        Assert.AreNotEqual(Profile(5, 9, 0f).ToCanonicalJson(), changed.ToCanonicalJson());

        ProfileSnapshot picks = Profile(5, 9, 0f);
        picks.supportPicks.Add(2);
        Assert.AreNotEqual(Profile(5, 9, 0f).ToCanonicalJson(), picks.ToCanonicalJson());
    }

    [Test]
    public void Canonical_DoesNotTouchSource()
    {
        ProfileSnapshot p = Profile(5, 9, 3f);
        p.ToCanonicalJson();
        Assert.AreEqual(5u, p.personal[0].stack.instanceId);
        Assert.AreEqual(3f, p.hangar[0].position.x);
    }

    // 호스트 명령이 게스트 사본을 바꾼 뒤(아직 안 보냄) 옛 판의 고침이 오면 버린다 — 받으면 넣은 물건이 사라진다.
    [Test]
    public void AcceptEdit_RejectsWhenHostCopyChangedSinceSent()
    {
        Assert.IsTrue(ProfileService.CanAcceptEdit(3, 3, "{\"a\":1}", "{\"a\":1}"));
        Assert.IsFalse(ProfileService.CanAcceptEdit(3, 3, "{\"a\":1}", "{\"a\":2}"), "사본이 바뀌었다");
        Assert.IsFalse(ProfileService.CanAcceptEdit(4, 3, "{\"a\":1}", "{\"a\":1}"), "판 번호가 지났다");
        Assert.IsFalse(ProfileService.CanAcceptEdit(3, 3, null, "{\"a\":1}"), "보낸 적 없다");
    }
}
