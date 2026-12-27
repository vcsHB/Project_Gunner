using NUnit.Framework;
using UnityEngine;

/// <summary>협동 사격(D-5) — 발 난수가 시드만으로 정해지나, 퍼짐 범위, <see cref="ShotWire"/>·<see cref="NetMechaTransport.FireWire"/> JSON 왕복, 깨진 값 거르기.</summary>
public class ShotTests
{
    [Test]
    public void ShotRandom_SameSeed_SameValues()
    {
        int seed = ShotRandom.SeedOf(3, 12345, 2, 77);
        Assert.AreEqual(seed, ShotRandom.SeedOf(3, 12345, 2, 77));

        for (int i = 0; i < 16; i++)
        {
            float a = ShotRandom.Value(seed, i);
            Assert.AreEqual(a, ShotRandom.Value(seed, i));
            Assert.GreaterOrEqual(a, 0f);
            Assert.Less(a, 1f);
        }
    }

    [Test]
    public void ShotRandom_KnownValues_DoNotDrift()
    {
        // 해시가 바뀌면 다른 버전끼리 산탄이 갈라진다 — 고정 값으로 묶는다.
        Assert.AreEqual(0u, ShotRandom.Hash(0u));
        Assert.AreEqual(ShotRandom.Hash(1u), ShotRandom.Hash(1u));
        Assert.AreNotEqual(ShotRandom.Hash(1u), ShotRandom.Hash(2u));
        Assert.AreEqual(KnownHash1, ShotRandom.Hash(1u));
    }

    // lowbias32(1)
    private const uint KnownHash1 = 0x688990c0U;

    [Test]
    public void ShotRandom_SeedOf_DiffersByEveryPart()
    {
        int baseSeed = ShotRandom.SeedOf(1, 100, 1, 5);
        Assert.AreNotEqual(baseSeed, ShotRandom.SeedOf(2, 100, 1, 5));
        Assert.AreNotEqual(baseSeed, ShotRandom.SeedOf(1, 101, 1, 5));
        Assert.AreNotEqual(baseSeed, ShotRandom.SeedOf(1, 100, 2, 5));
        Assert.AreNotEqual(baseSeed, ShotRandom.SeedOf(1, 100, 1, 6));
    }

    [Test]
    public void Direction_Deterministic_AndInsideSpread()
    {
        Vector2 aim = Vector2.right;
        const float spread = 20f;
        int seed = ShotRandom.SeedOf(1, 7, 1, 0);

        for (int i = 0; i < ShotWire.MaxPellets; i++)
        {
            Vector2 d = ShotWire.Direction(aim, spread, seed, i);
            Assert.AreEqual(d, ShotWire.Direction(aim, spread, seed, i));
            Assert.LessOrEqual(Vector2.Angle(aim, d), spread * 0.5f + 0.01f);
            Assert.AreEqual(1f, d.magnitude, 1e-4f);
        }

        Assert.AreEqual(aim, ShotWire.Direction(aim, 0f, seed, 3));
    }

    [Test]
    public void FireWire_RoundTrip_KeepsShot()
    {
        NetMechaTransport.FireWire wire = new()
        {
            o = 4, k = -9876, s = (int)EquipSlotType.ArmRight,
            shot = new ShotWire
            {
                i = 31, t = 123456789012L, pool = (int)PoolType.Bullet_0,
                ox = 1.5f, oy = -2.25f, dx = 0.6f, dy = 0.8f, px = 10f, py = 12f, hp = true,
                n = 6, sp = 18f, sd = -123456, v = 30f, rg = 14f, dmg = 9.5f, cr = 1.25f, kb = 2f, pen = 1, ex = 0.75f, rc = 0.4f,
                pf = new DamageProfile { shieldPenetration = 0.3f, valid = true },
            },
        };

        NetMechaTransport.FireWire back = JsonUtility.FromJson<NetMechaTransport.FireWire>(JsonUtility.ToJson(wire));
        ShotWire a = wire.shot, b = back.shot;

        Assert.AreEqual(wire.o, back.o);
        Assert.AreEqual(wire.k, back.k);
        Assert.AreEqual(wire.s, back.s);
        Assert.AreEqual(a.i, b.i);
        Assert.AreEqual(a.t, b.t);
        Assert.AreEqual(a.pool, b.pool);
        Assert.AreEqual(a.Origin, b.Origin);
        Assert.AreEqual(a.Aim, b.Aim);
        Assert.AreEqual(a.AimPoint, b.AimPoint);
        Assert.AreEqual(a.hp, b.hp);
        Assert.AreEqual(a.n, b.n);
        Assert.AreEqual(a.sp, b.sp);
        Assert.AreEqual(a.sd, b.sd);
        Assert.AreEqual(a.v, b.v);
        Assert.AreEqual(a.rg, b.rg);
        Assert.AreEqual(a.dmg, b.dmg);
        Assert.AreEqual(a.cr, b.cr);
        Assert.AreEqual(a.kb, b.kb);
        Assert.AreEqual(a.pen, b.pen);
        Assert.AreEqual(a.ex, b.ex);
        Assert.AreEqual(a.rc, b.rc);
        Assert.AreEqual(a.pf.shieldPenetration, b.pf.shieldPenetration);
        Assert.AreEqual(a.pf.valid, b.pf.valid);

        // 받은 쪽 알갱이 방향이 보낸 쪽과 같다.
        for (int i = 0; i < a.n; i++) Assert.AreEqual(a.DirectionAt(i), b.DirectionAt(i));
    }

    [Test]
    public void Sanitize_RejectsBroken_ClampsRanges()
    {
        ShotWire ok = Valid();
        ok.n = 999;
        ok.cr = 5f;
        ok.dmg = -3f;
        ok.dx = 3f; ok.dy = 4f;
        Assert.IsTrue(ok.Sanitize());
        Assert.AreEqual(ShotWire.MaxPellets, ok.n);
        Assert.AreEqual(2f, ok.cr);
        Assert.AreEqual(0f, ok.dmg);
        Assert.AreEqual(1f, ok.Aim.magnitude, 1e-5f);

        ShotWire nan = Valid();
        nan.ox = float.NaN;
        Assert.IsFalse(nan.Sanitize());

        ShotWire noPool = Valid();
        noPool.pool = (int)PoolType.None;
        Assert.IsFalse(noPool.Sanitize());

        ShotWire badPool = Valid();
        badPool.pool = -12345;
        Assert.IsFalse(badPool.Sanitize());

        ShotWire noAim = Valid();
        noAim.dx = 0f; noAim.dy = 0f;
        Assert.IsFalse(noAim.Sanitize());
    }

    private static ShotWire Valid() => new() { pool = (int)PoolType.Bullet_0, dx = 1f, v = 20f, rg = 10f, dmg = 5f };
}
