using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>협동 적·전리품 전송 — 자세 정수 묶음 왕복, 맞은 연출·전리품 JSON 왕복(<see cref="NetWorldTransport"/>).</summary>
public class NetWorldWireTests
{
    private static T RoundTrip<T>(T wire) => JsonUtility.FromJson<T>(JsonUtility.ToJson(wire));

    [Test]
    public void BossAndProgress_RoundTrip()
    {
        var boss = RoundTrip(new NetWorldTransport.BossWire { i = 9, ph = 2, b = 5, c = true, q = true, f = 37 });
        Assert.AreEqual(2, boss.ph);
        Assert.AreEqual(5, boss.b);
        Assert.IsTrue(boss.c && boss.q);
        Assert.AreEqual(37, boss.f);
        Assert.AreEqual(0, JsonUtility.FromJson<NetWorldTransport.BossWire>("{\"i\":1}").f); // 옛 신호

        var progress = new NetWorldTransport.ProgressWire { k = 420 };
        progress.s.Add(3);
        var back = RoundTrip(progress);
        Assert.IsTrue(progress.Equal(back));
        Assert.IsFalse(new NetWorldTransport.ProgressWire().Equal(back));
    }

    [Test]
    public void Pose_RoundTrip_KeepsValues()
    {
        NetWorldTransport.EnemyPose pose = new()
        {
            position = new Vector2(12.34f, -5.67f), velocity = new Vector2(1.5f, -0.25f),
            facing = 405f, hasAim = true, aim = new Vector2(0f, 1f),
            health = 17, maxHealth = 40, hover = 0.42f, burrowed = true,
        };
        NetWorldTransport.EnemyPose second = new() { position = new Vector2(-1f, 2f), health = 3, maxHealth = 3 };

        List<int> packed = new();
        NetWorldTransport.PackPose(packed, 7, pose);
        NetWorldTransport.PackPose(packed, 8, second);
        Assert.AreEqual(NetWorldTransport.PoseStride * 2, packed.Count);

        Assert.IsTrue(NetWorldTransport.UnpackPose(packed, 0, out int id, out NetWorldTransport.EnemyPose back));
        Assert.AreEqual(7, id);
        Assert.AreEqual(pose.position.x, back.position.x, 0.005f);
        Assert.AreEqual(pose.position.y, back.position.y, 0.005f);
        Assert.AreEqual(pose.velocity.x, back.velocity.x, 0.005f);
        Assert.AreEqual(pose.velocity.y, back.velocity.y, 0.005f);
        Assert.AreEqual(45f, back.facing, 0.05f);
        Assert.IsTrue(back.hasAim);
        Assert.AreEqual(0f, back.aim.x, 0.001f);
        Assert.AreEqual(1f, back.aim.y, 0.001f);
        Assert.AreEqual(17, back.health);
        Assert.AreEqual(40, back.maxHealth);
        Assert.AreEqual(0.42f, back.hover, 0.005f);
        Assert.IsTrue(back.burrowed);

        Assert.IsTrue(NetWorldTransport.UnpackPose(packed, NetWorldTransport.PoseStride, out id, out back));
        Assert.AreEqual(8, id);
        Assert.IsFalse(back.hasAim);
        Assert.IsFalse(back.burrowed);
        Assert.AreEqual(3, back.health);

        Assert.IsFalse(NetWorldTransport.UnpackPose(packed, NetWorldTransport.PoseStride * 2, out _, out _));
        Assert.IsFalse(NetWorldTransport.UnpackPose(packed, NetWorldTransport.PoseStride + 1, out _, out _)); // 모자란 꼬리
    }

    [Test]
    public void HitFx_RoundTrip_KeepsOutcome()
    {
        DamageData data = new()
        {
            damage = 12f, isCritical = true, direction = new Vector2(1f, 0f),
            hasHitPoint = true, hitPoint = new Vector2(5f, 5f),
            shieldDamage = 4f, armorDamage = 8f, blockedByShield = true, ricocheted = true, guarded = false, reflected = true,
        };

        DamageData back = RoundTrip(NetWorldTransport.HitFxWire.From(3, data, new Vector2(4f, 4f))).ToData(new Vector2(10f, 0f), null);

        Assert.AreEqual(12f, back.damage);
        Assert.IsTrue(back.isCritical);
        Assert.AreEqual(new Vector2(11f, 1f), back.hitPoint);
        Assert.AreEqual(4f, back.shieldDamage);
        Assert.AreEqual(8f, back.armorDamage);
        Assert.IsTrue(back.blockedByShield);
        Assert.IsTrue(back.ricocheted);
        Assert.IsFalse(back.guarded);
        Assert.IsTrue(back.reflected);

        NetWorldTransport.HitFxWire wire = RoundTrip(NetWorldTransport.HitFxWire.From(3, data, Vector2.zero, 4));
        Assert.AreEqual(4, wire.bp);
        Assert.AreEqual(-1, RoundTrip(NetWorldTransport.HitFxWire.From(3, data, Vector2.zero)).bp);
    }

    [Test]
    public void Loot_RoundTrip_KeepsCratesItemsAndTags()
    {
        NetWorldTransport.LootWire wire = new();
        NetWorldTransport.CrateWire crate = new() { i = -55, x = 1.5f, y = 2.5f, cap = 3, lk = 1234567890123L, e = 9, s = 2, w = 4, q = 6 };
        crate.items.Add(new ItemStack(7003, 3));
        crate.items.Add(ItemStack.Empty);
        crate.items.Add(new ItemStack(1001, 1, 77));
        wire.c.Add(crate);
        wire.w.Add(new NetWorldTransport.ItemWire { i = 1, d = 7003, c = 2, h = 0, x = 3f, y = 4f, o = 5, g = 11 });
        wire.w.Add(new NetWorldTransport.ItemWire { i = 2, d = 7003, c = 1 });

        NetWorldTransport.LootWire back = RoundTrip(wire);

        Assert.AreEqual(1, back.c.Count);
        NetWorldTransport.CrateWire c = back.c[0];
        Assert.AreEqual(-55, c.i);
        Assert.AreEqual(3, c.cap);
        Assert.AreEqual(1234567890123L, c.lk);
        Assert.AreEqual(9, c.e);
        Assert.AreEqual(2, c.s);
        Assert.AreEqual(4, c.w);
        Assert.AreEqual(6, c.q);
        Assert.AreEqual(3, c.items.Count);
        Assert.AreEqual(7003u, c.items[0].itemId);
        Assert.AreEqual(3, c.items[0].count);
        Assert.IsTrue(c.items[1].IsEmpty);
        Assert.AreEqual(77u, c.items[2].instanceId);

        Assert.AreEqual(2, back.w.Count);
        Assert.AreEqual(5, back.w[0].o);
        Assert.AreEqual(11, back.w[0].g);
        Assert.AreEqual(-1, back.w[1].o); // 꼬리표 없음 기본값
        Assert.AreEqual(-1, new NetWorldTransport.CrateWire().s);
        Assert.AreEqual(-1, new NetWorldTransport.CrateWire().w);
    }

    [Test]
    public void DropAndEdit_RoundTrip()
    {
        NetWorldTransport.DropWire drop = RoundTrip(new NetWorldTransport.DropWire { t = 4, st = new ItemStack(7003, 5), x = -2f, y = 8f });
        Assert.AreEqual(4, drop.t);
        Assert.AreEqual(5, drop.st.count);
        Assert.AreEqual(-2f, drop.x);

        NetWorldTransport.EditWire edit = RoundTrip(new NetWorldTransport.EditWire { i = 10, q = 3, s = 2, st = new ItemStack(7003, 1) });
        Assert.AreEqual(10, edit.i);
        Assert.AreEqual(3, edit.q);
        Assert.AreEqual(2, edit.s);
        Assert.AreEqual(7003u, edit.st.itemId);
    }

    [Test]
    public void ViewReplyAndGranted_RoundTrip()
    {
        NetWorldTransport.CrateStateWire state = new() { i = -7, v = true };
        state.items.Add(new ItemStack(7003, 3));
        state.items.Add(ItemStack.Empty);
        NetWorldTransport.CrateStateWire s = RoundTrip(state);
        Assert.AreEqual(-7, s.i);
        Assert.IsTrue(s.v);
        Assert.AreEqual(2, s.items.Count);
        Assert.AreEqual(3, s.items[0].count);
        Assert.IsTrue(s.items[1].IsEmpty);

        NetWorldTransport.ViewWire beat = RoundTrip(new NetWorldTransport.ViewWire { i = 5, v = true, b = true });
        Assert.IsTrue(beat.b);

        NetWorldTransport.PickWire granted = RoundTrip(new NetWorldTransport.PickWire { i = 2, c = 4, d = 7003, h = 12 });
        Assert.AreEqual(4, granted.c);
        Assert.AreEqual(7003u, granted.d);
        Assert.AreEqual(12u, granted.h);
    }

    [Test]
    public void Spawn_DeadFlag_RoundTrip()
    {
        NetWorldTransport.SpawnWire back = RoundTrip(new NetWorldTransport.SpawnWire { d = true });
        Assert.IsTrue(back.d);
        Assert.IsFalse(RoundTrip(new NetWorldTransport.SpawnWire()).d);
    }
}
