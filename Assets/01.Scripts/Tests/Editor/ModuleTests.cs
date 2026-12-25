using NUnit.Framework;
using UnityEditor;

/// <summary>모듈 회귀 — 처치 배기 계산(<see cref="WeaponHeatController.VentedHeat"/>)과 칸 호환(무기·코어·추진체). 실제 에셋을 읽기만 한다.</summary>
public class ModuleTests
{
    private const string ModuleDir = "Assets/08.SO/Items/Module/";

    private static ModuleDataSO Module(string name) => AssetDatabase.LoadAssetAtPath<ModuleDataSO>(ModuleDir + "Item_Module_" + name + ".asset");
    private static ItemDataSO Item(uint id) => AssetDatabase.LoadAssetAtPath<ItemDatabaseSO>("Assets/Resources/Items/ItemDatabase.asset").Get(id);

    [Test]
    public void VentedHeat_SubtractsRatioOfCapacity()
    {
        Assert.AreEqual(30f, WeaponHeatController.VentedHeat(100f, 200f, 0.35f), 0.001f);
    }

    [Test]
    public void VentedHeat_ClampsAtZero()
    {
        Assert.AreEqual(0f, WeaponHeatController.VentedHeat(50f, 200f, 0.35f), 0.001f);
    }

    [Test]
    public void VentedHeat_RatioClampedToOne()
    {
        Assert.AreEqual(0f, WeaponHeatController.VentedHeat(90f, 100f, 3f), 0.001f);
        Assert.AreEqual(80f, WeaponHeatController.VentedHeat(80f, 100f, -1f), 0.001f);
    }

    [Test]
    public void VentedHeat_ZeroCapacityIsZero()
    {
        Assert.AreEqual(0f, WeaponHeatController.VentedHeat(10f, 0f, 0.35f), 0.001f);
    }

    [Test]
    public void CoreModule_OnlyFitsCores()
    {
        ModuleDataSO bulwark = Module("BulwarkPlating");
        Assert.IsTrue(bulwark.IsCompatible(FindCore()), "TestCore");
        Assert.IsFalse(bulwark.IsCompatible(Item(6001)), "추진체(Booster1)에 코어 모듈");
        Assert.IsFalse(bulwark.IsCompatible(Item(1000)), "무기에 코어 모듈");
    }

    [Test]
    public void BoosterModule_FitsBoostersNotSupply()
    {
        ModuleDataSO tank = Module("ReserveTank");
        Assert.IsTrue(tank.IsCompatible(Item(6001)), "Booster1");
        Assert.IsTrue(tank.IsCompatible(Item(6010)), "Beetle");
        Assert.IsTrue(tank.IsCompatible(Item(6011)), "Swift");
        Assert.IsFalse(tank.IsCompatible(Item(6008)), "보급형 추진체엔 칸이 없다");
    }

    [Test]
    public void WeaponModule_NotOnParts()
    {
        Assert.IsFalse(Module("KillVent").IsCompatible(Item(6001)));
        Assert.IsFalse(Module("NeedleChoke").IsCompatible(FindCore()));
    }

    [Test]
    public void BehaviourModules_HavePrefabs()
    {
        Assert.IsNotNull(Module("KillVent").BehaviourPrefab);
        Assert.IsNotNull(Module("DashCharge").MechaBehaviourPrefab);
    }

    private static ItemDataSO FindCore() => AssetDatabase.LoadAssetAtPath<ItemDataSO>("Assets/08.SO/Items/Core/Item_Core_TestCore.asset");
}
