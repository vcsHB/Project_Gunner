using NUnit.Framework;
using UnityEngine;

/// <summary>협동 기체 피해 넘기기 — <see cref="NetMechaTransport.HitWire"/> JSON 왕복이 판정 맥락을 다 남기나(입사각 -1/0 구별, 실드, 자리 기준 옮김).</summary>
public class NetMechaWireTests
{
    private static NetMechaTransport.HitWire RoundTrip(NetMechaTransport.HitWire wire)
        => JsonUtility.FromJson<NetMechaTransport.HitWire>(JsonUtility.ToJson(wire));

    [Test]
    public void Hit_RoundTrip_KeepsContext()
    {
        DamageData data = new()
        {
            damage = 42.5f, isCritical = true, isSuperCritical = true,
            direction = new Vector2(0.6f, -0.8f),
            hasHitPoint = true, hitPoint = new Vector2(11f, 7f),
            hasArmorPoint = true, armorPoint = new Vector2(10.5f, 6.5f),
            hitPart = EquipSlotType.ArmRight, hitShield = true,
            incidence = 37f, surfaceNormal = new Vector2(-1f, 0f),
            profile = new DamageProfile { shieldPenetration = 0.25f, ricochetChance = 0.5f, lightArmorMultiplier = 1.5f, valid = true },
        };

        // 보낸 쪽 기체 (10, 5) → 받은 쪽 기체 (20, -3): 자리는 기체 기준으로 옮겨진다.
        DamageData back = RoundTrip(NetMechaTransport.HitWire.From(9, data, new Vector2(10f, 5f))).ToData(new Vector2(20f, -3f), null);

        Assert.AreEqual(data.damage, back.damage);
        Assert.IsTrue(back.isCritical);
        Assert.IsTrue(back.isSuperCritical);
        Assert.AreEqual(data.direction, back.direction);
        Assert.IsTrue(back.hasHitPoint);
        Assert.AreEqual(new Vector2(21f, -1f), back.hitPoint);
        Assert.IsTrue(back.hasArmorPoint);
        Assert.AreEqual(new Vector2(20.5f, -1.5f), back.armorPoint);
        Assert.AreEqual(EquipSlotType.ArmRight, back.hitPart);
        Assert.IsTrue(back.hitShield);
        Assert.AreEqual(37f, back.incidence);
        Assert.AreEqual(data.surfaceNormal, back.surfaceNormal);
        Assert.AreEqual(data.profile.shieldPenetration, back.profile.shieldPenetration);
        Assert.AreEqual(data.profile.ricochetChance, back.profile.ricochetChance);
        Assert.AreEqual(data.profile.lightArmorMultiplier, back.profile.lightArmorMultiplier);
        Assert.IsTrue(back.profile.valid);
        Assert.IsNull(back.partShield);
    }

    [Test]
    public void Hit_Incidence_UnknownAndHeadOnStayApart()
    {
        DamageData unknown = new() { damage = 1f, incidence = -1f };
        DamageData headOn = new() { damage = 1f, incidence = 0f };

        Assert.AreEqual(-1f, RoundTrip(NetMechaTransport.HitWire.From(1, unknown, Vector2.zero)).ToData(Vector2.zero, null).incidence);
        Assert.AreEqual(0f, RoundTrip(NetMechaTransport.HitWire.From(1, headOn, Vector2.zero)).ToData(Vector2.zero, null).incidence);
    }

    [Test]
    public void Hit_PartShield_ResolvedBySlotOnOwner()
    {
        GameObject go = new("NetHitShield");
        try
        {
            PartShield shield = go.AddComponent<PartShield>();
            shield.Configure(new PartShield.Spec { slot = EquipSlotType.ArmLeft, max = 10f });

            DamageData data = new() { damage = 5f, partShield = shield, incidence = -1f };
            NetMechaTransport.HitWire wire = RoundTrip(NetMechaTransport.HitWire.From(3, data, Vector2.zero));
            Assert.AreEqual((int)EquipSlotType.ArmLeft, wire.ps);

            EquipSlotType asked = EquipSlotType.None;
            DamageData back = wire.ToData(Vector2.zero, slot => { asked = slot; return shield; });
            Assert.AreEqual(EquipSlotType.ArmLeft, asked);
            Assert.AreSame(shield, back.partShield);

            DamageData none = RoundTrip(NetMechaTransport.HitWire.From(3, new DamageData { damage = 5f }, Vector2.zero)).ToData(Vector2.zero, _ => shield);
            Assert.IsNull(none.partShield);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
