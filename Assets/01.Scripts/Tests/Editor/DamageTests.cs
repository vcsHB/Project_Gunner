using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>피해 계산 회귀 — <see cref="Health.ApplyDamage"/>의 관통률·도탄·장갑 배수·반사. Agent 없는 단독 대상(스탯 없음, HP 100).</summary>
public class DamageTests
{
    private GameObject _go;
    private Health _health;

    [SetUp]
    public void SetUp()
    {
        _go = new GameObject("DamageTestTarget");
        _health = _go.AddComponent<Health>();
        // 에디트 모드에서는 Awake가 돌지 않는다.
        typeof(Health).GetMethod("EnsureInitialized", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_health, null);
        GameRandom.Reseed(1234);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_go);

    private static DamageData Hit(float damage, DamageProfile profile, float incidence = 0f, PartShield shield = null)
        => new() { damage = damage, profile = profile, incidence = incidence, partShield = shield };

    private PartShield Shield(float max, ShieldTraits traits = default)
    {
        var s = new GameObject("Shield").AddComponent<PartShield>();
        s.transform.SetParent(_go.transform);
        s.Configure(new PartShield.Spec { slot = EquipSlotType.Core, max = max, traits = traits });
        return s;
    }

    [Test]
    public void NoShield_ArmorTakesAll()
    {
        _health.ApplyDamage(Hit(30f, DamageProfile.Create(DamageElement.Kinetic, 0.1f, 0f, 1f, 1f)));
        Assert.AreEqual(70f, _health.CurrentHealth, 0.001f);
    }

    [Test]
    public void Shield_PenetrationGoesToArmor()
    {
        PartShield shield = Shield(100f);
        _health.ApplyDamage(Hit(40f, DamageProfile.Create(DamageElement.Kinetic, 0.25f, 0f, 1f, 1f), 0f, shield));
        Assert.AreEqual(70f, shield.Current, 0.001f, "실드 몫 = 40 × 0.75");
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f, "장갑 몫 = 40 × 0.25");
    }

    [Test]
    public void Legacy_ShieldBlocksAll()
    {
        PartShield shield = Shield(100f);
        _health.ApplyDamage(Hit(40f, DamageProfile.Legacy, 0f, shield));
        Assert.AreEqual(60f, shield.Current, 0.001f);
        Assert.AreEqual(100f, _health.CurrentHealth, 0.001f);
    }

    [Test]
    public void Reflective_EnergyHalfAndNoPenetration()
    {
        PartShield shield = Shield(100f, new ShieldTraits { reflective = true });
        DamageData data = Hit(40f, DamageProfile.Create(DamageElement.Energy, 0.9f, 0f, 1f, 1f), 0f, shield);
        _health.ApplyDamage(data);
        Assert.AreEqual(100f - 40f * DamageRules.ReflectiveShieldMultiplier, shield.Current, 0.001f);
        Assert.AreEqual(100f, _health.CurrentHealth, 0.001f);
    }

    [Test]
    public void HeavyArmorMultiplier_Applies()
    {
        _health.SetDefense(new ArmorTraits { armorClass = ArmorClass.Heavy }, default);
        _health.ApplyDamage(Hit(20f, DamageProfile.Create(DamageElement.Kinetic, 0f, 0f, 1f, 0.5f)));
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f);
    }

    [Test]
    public void Ricochet_OnlyAtSteepAngle_AndSeeded()
    {
        DamageProfile always = DamageProfile.Create(DamageElement.Kinetic, 0f, 1f, 1f, 1f);
        _health.SetDefense(new ArmorTraits { armorClass = ArmorClass.Heavy }, default); // 확률 × 1.5 → 늘 튕김

        _health.ApplyDamage(Hit(10f, always, DamageRules.RicochetAngle - 1f));
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f, "기준 각도 아래는 굴리지 않는다");

        _health.ApplyDamage(Hit(10f, always, DamageRules.RicochetAngle + 1f));
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f, "튕겼으면 장갑 몫 0");
    }

    [Test]
    public void Deflective_RollsAtAnyAngle_ButNotForBlasts()
    {
        DamageProfile always = DamageProfile.Create(DamageElement.Kinetic, 0f, 1f, 1f, 1f);
        _health.SetDefense(new ArmorTraits { armorClass = ArmorClass.Heavy, deflective = true }, default);

        _health.ApplyDamage(Hit(10f, always, 0f));
        Assert.AreEqual(100f, _health.CurrentHealth, 0.001f, "정면 직격도 튕긴다");

        _health.ApplyDamage(Hit(10f, always, -1f));
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f, "입사각 없는 피해(폭발·근접)는 굴리지 않는다");

        _health.ApplyDamage(Hit(10f, DamageProfile.Create(DamageElement.Fire, 0f, 0f, 1f, 1f), 0f));
        Assert.AreEqual(80f, _health.CurrentHealth, 0.001f, "도탄 0인 탄은 그대로");
    }

    [Test]
    public void Ricochet_SameSeedSameResult()
    {
        DamageProfile half = DamageProfile.Create(DamageElement.Kinetic, 0f, 1f, 1f, 1f); // 경장갑 × 0.5
        float Run()
        {
            _health.ResetHealth();
            GameRandom.Reseed(77);
            for (int i = 0; i < 8; i++) _health.ApplyDamage(Hit(5f, half, 80f));
            return _health.CurrentHealth;
        }
        float a = Run();
        Assert.AreEqual(a, Run(), 0.001f);
        Assert.Greater(a, 60f);
        Assert.Less(a, 100f);
    }

    [Test]
    public void FrontGuard_BlocksFrontShotOnly()
    {
        // 위(+Y)를 본다. 탄 방향은 공격자 → 대상.
        _health.GuardFacing = () => Vector2.up;
        _health.GuardHalfAngle = 60f;
        DamageProfile kinetic = DamageProfile.Create(DamageElement.Kinetic, 0f, 0f, 1f, 1f);
        bool guarded = false;
        _health.OnDamagedEvent += d => guarded = d.guarded;

        DamageData front = Hit(10f, kinetic, 0f);
        front.direction = Vector2.down;
        _health.ApplyDamage(front);
        Assert.AreEqual(100f, _health.CurrentHealth, 0.001f, "정면 탄은 막는다");
        Assert.IsTrue(guarded, "연출이 막힘을 안다");

        DamageData side = Hit(10f, kinetic, 0f);
        side.direction = Vector2.left;
        _health.ApplyDamage(side);
        Assert.AreEqual(90f, _health.CurrentHealth, 0.001f, "옆(90°)은 반각 60° 밖");

        DamageData back = Hit(10f, kinetic, 0f);
        back.direction = Vector2.up;
        _health.ApplyDamage(back);
        Assert.AreEqual(80f, _health.CurrentHealth, 0.001f, "뒤는 맞는다");

        DamageData blast = Hit(10f, kinetic, -1f);
        blast.direction = Vector2.down;
        _health.ApplyDamage(blast);
        Assert.AreEqual(70f, _health.CurrentHealth, 0.001f, "폭발(입사각 없음)은 정면이어도 맞는다");
    }

    [Test]
    public void FinalDamage_DefenseFloorAndResistance()
    {
        Assert.AreEqual(DamageHandler.MinDamage, DamageHandler.CalculateFinalDamage(5f, 100f, 0f), 0.001f);
        Assert.AreEqual(5f, DamageHandler.CalculateFinalDamage(20f, 10f, 0.5f), 0.001f);
        Assert.AreEqual(0f, DamageHandler.CalculateFinalDamage(0f, 0f, 0f), 0.001f);
    }
}
