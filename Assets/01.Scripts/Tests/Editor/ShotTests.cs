using System.Collections.Generic;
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

    [Test]
    public void Sanitize_CapsUpperBounds_AndProfile()
    {
        ShotWire w = Valid();
        w.v = 1e9f; w.rg = 1e9f; w.ex = 1e9f; w.pen = int.MaxValue; w.kb = 1e9f; w.dmg = 1e9f;
        w.pf = new DamageProfile { shieldPenetration = 5f, ricochetChance = -1f, lightArmorMultiplier = 1e6f, heavyArmorMultiplier = -2f, shieldMultiplier = 1e6f, valid = true };
        Assert.IsTrue(w.Sanitize());
        Assert.AreEqual(ShotWire.MaxSpeed, w.v);
        Assert.AreEqual(ShotWire.MaxRange, w.rg);
        Assert.AreEqual(ShotWire.MaxExplosion, w.ex);
        Assert.AreEqual(ShotWire.MaxPenetration, w.pen);
        Assert.AreEqual(ShotWire.MaxKnockback, w.kb);
        Assert.AreEqual(ShotWire.MaxDamage, w.dmg);
        Assert.AreEqual(1f, w.pf.shieldPenetration);
        Assert.AreEqual(0f, w.pf.ricochetChance);
        Assert.AreEqual(ShotWire.MaxArmorMultiplier, w.pf.lightArmorMultiplier);
        Assert.AreEqual(0f, w.pf.heavyArmorMultiplier);

        ShotWire nanPf = Valid();
        nanPf.pf = new DamageProfile { shieldMultiplier = float.NaN };
        Assert.IsFalse(nanPf.Sanitize());
    }

    // 보이기만 폭발은 설치 블록을 깎지 않는다(CircleCaster.ApplyWorld), 진짜 폭발은 깎는다. MapBlocks.Current는 돌려놓는다.
    [Test]
    public void CircleCast_VisualOnly_DoesNotDamageBlocks()
    {
        var map = ScriptableObject.CreateInstance<MapDataSO>();
        var terrain = new byte[10 * 10];
        for (int y = 0; y < 10; y++)
        for (int x = 0; x < 10; x++)
            terrain[y * 10 + x] = (byte)(x == 0 || y == 0 || x == 9 || y == 9 ? TerrainType.OuterWall : TerrainType.Floor);
        map.Write("test", 10, 10, Vector2Int.zero, terrain, new List<Vector2Int> { new(2, 2) }, new List<Vector2Int> { new(7, 7) },
            new List<MapDataSO.EnemySpot>(), new List<MapDataSO.OreSpot>());

        var blocks = new MapBlocks(new MapGrid(map), 100);
        var cell = new Vector2Int(5, 5);
        Assert.IsTrue(blocks.Place(cell, ItemStack.Empty));

        MapBlocks previous = MapBlocks.Current;
        var go = new GameObject("CircleCasterTest");
        try
        {
            MapBlocks.SetCurrent(blocks);
            go.transform.position = blocks.Grid.CellCenter(cell);
            CircleCaster caster = go.AddComponent<CircleCaster>();
            caster.Radius = 2f;
            caster.Power = new CastPower(30f, 0f, DamageProfile.Explosive);

            caster.VisualOnly = true;
            caster.ForceCast(new Collider2D[0], 0);
            Assert.AreEqual(100, blocks.HealthOf(cell));

            caster.VisualOnly = false;
            caster.ForceCast(new Collider2D[0], 0);
            Assert.Less(blocks.HealthOf(cell), 100);
        }
        finally
        {
            MapBlocks.SetCurrent(previous);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(map);
        }
    }
}
