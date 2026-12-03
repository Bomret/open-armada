using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The unit history of the per-unit rules (ADR 0013): regain, repair, life-support loss, and the special weapons.
// Worlds are built in code (INV-0001).
[TestClass]
public class UnitHistoryRuleTests
{
    sealed record Spec(PlacedObject Object, CombatProfile Profile, bool Mobile = false, FlightModel? Motion = null);

    static CombatWorld WorldOf(params Spec[] specs) =>
        new(
            new UnitPoses(specs.Select(s => s.Object)),
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = s.Mobile || s.Motion != null,
                Motion = s.Motion,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position,
            recordHistory: true
        );

    static void Ticks(CombatWorld world, int count)
    {
        for (var i = 0; i < count; i++)
        {
            world.Step(CombatWorld.Tick);
        }
    }

    static IReadOnlyList<Change> Of(CombatWorld world, string tag, ChangeKind kind) =>
        world.History!.ChangesOf(tag).Where(c => c.Kind == kind).ToList();

    static SpecialWeaponProfile Assimilator() =>
        new()
        {
            Kind = SpecialWeaponKind.AutoAssimilator,
            Slot = 3,
            Range = 400,
            EnergyCost = 10,
            CrewRate = 5,
            TargetRange = 0,
            LifeSpan = 0,
            BoardingSize = 0,
            BoardingInterval = 0,
            BoardingDelay = 0,
        };

    [TestMethod]
    public void ADamagedUnitRegainingShieldsOverTenTicksRecordsTenChainedRegainChanges()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(maxHealth: 100, shieldRate: 20, maxSpecialEnergy: 50, specialEnergyRate: 5)
        );
        var world = WorldOf(unit);
        world.State(unit.Object)!.Shields = 50;
        world.State(unit.Object)!.SpecialEnergy = 50;
        Ticks(world, 10);

        var changes = Of(world, "a-1", ChangeKind.Regain);

        changes.Should().HaveCount(10);
        changes
            .Select(c => c.Fields.Single(f => f.Field == "shields"))
            .Zip(changes.Select(c => c.Fields.Single(f => f.Field == "shields")).Skip(1))
            .Should()
            .AllSatisfy(pair => pair.First.New.Should().Be(pair.Second.Old));
        changes[0].Cause.Should().Be(new Cause(CauseRoot.Regain));
    }

    [TestMethod]
    public void AUnitRegainingShieldsAndSpecialEnergyRecordsOneRegainChangePerTickHoldingBoth()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(maxHealth: 100, shieldRate: 20, maxSpecialEnergy: 50, specialEnergyRate: 5)
        );
        var world = WorldOf(unit);
        world.State(unit.Object)!.Shields = 50;
        world.State(unit.Object)!.SpecialEnergy = 0;
        Ticks(world, 1);

        var changes = Of(world, "a-1", ChangeKind.Regain);

        changes.Should().ContainSingle().Which.Fields.Select(f => f.Field).Should().Equal("shields", "special");
    }

    [TestMethod]
    public void AUnitAtFullShieldsAndEnergyRecordsNoRegain()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(maxHealth: 100, shieldRate: 20, maxSpecialEnergy: 50, specialEnergyRate: 5)
        );
        var world = WorldOf(unit);
        world.State(unit.Object)!.Shields = 100;
        world.State(unit.Object)!.SpecialEnergy = 50;
        Ticks(world, 5);

        world.History!.Count("a-1", ChangeKind.Regain).Should().Be(0);
    }

    [TestMethod]
    public void ASystemRepairedBackFromDestroyedRecordsOneRepairChangeWithTheDerivedFieldsFlippingInIt()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(systems: [Sys("Engines", hitPoints: 5, repairTime: 0.04f)]),
            Mobile: true
        );
        var world = WorldOf(unit);
        var state = world.State(unit.Object)!;
        state.Systems["Engines"].HitPoints = 0;
        state.DestroySystem("Engines");
        Ticks(world, 10);

        var restored = Of(world, "a-1", ChangeKind.Repair).Last();

        restored.Cause.Should().Be(new Cause(CauseRoot.Repair));
        restored
            .Fields.Should()
            .Contain(new FieldChange("Engines.destroyed", "true", "false"))
            .And.Contain(new FieldChange("coasting", "true", "false"))
            .And.Contain(new FieldChange("immobile", "true", "false"));
    }

    [TestMethod]
    public void AShieldGeneratorRepairedBackFlipsShieldDownInTheRepairChange()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(systems: [Sys("ShieldGenerator", hitPoints: 5, repairTime: 0.04f)])
        );
        var world = WorldOf(unit);
        var state = world.State(unit.Object)!;
        state.Systems["ShieldGenerator"].HitPoints = 0;
        state.DestroySystem("ShieldGenerator");
        Ticks(world, 10);

        Of(world, "a-1", ChangeKind.Repair)
            .Last()
            .Fields.Should()
            .Contain(new FieldChange("ShieldGenerator.destroyed", "true", "false"))
            .And.Contain(new FieldChange("shieldDown", "true", "false"));
    }

    [TestMethod]
    public void ALifeSupportLossRecordsASustainChangeAndTheCrewThatMakesTheUnitDerelict()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(crew: 1.05f, systems: [Sys("LifeSupport", hitPoints: 5, repairTime: 0)], lifeSupportLoss: 0)
        );
        var world = WorldOf(unit);
        var state = world.State(unit.Object)!;
        state.Systems["LifeSupport"].HitPoints = 0;
        state.DestroySystem("LifeSupport");
        Ticks(world, 10);

        var last = Of(world, "a-1", ChangeKind.Sustain).Last();

        last.Cause.Should().Be(new Cause(CauseRoot.Sustain));
        last.Fields.Should().Contain(f => f.Field == "derelict" && f.New == "true");
    }

    static readonly Cause CubeOrder = new(CauseRoot.SpecialWeapon, "cube-1", "cube-1");

    static SpecialWeaponProfile HoldingBeam() =>
        new()
        {
            Slot = 4,
            Range = 300,
            EnergyCost = 50,
            TargetRange = 300,
            LifeSpan = 30,
            BoardingSize = 20,
            BoardingInterval = 1,
            BoardingDelay = 1,
        };

    static Spec Cube() =>
        new(
            Placed("cube", 1, 0),
            Profile(maxSpecialEnergy: 1000, crew: 100, maximumCrew: 100) with
            {
                SpecialWeapons = [HoldingBeam()],
            }
        );

    [TestMethod]
    public void AHoldingBeamTickRecordsOneSpecialChangeOnTheHeldTargetWithItsPositionAndAnglesNamingTheOrder()
    {
        var cube = Cube();
        var ship = new Spec(
            Placed("ship", 2, 100),
            Profile(maxHealth: 100),
            Motion: FlightFixtures.Cruiser(Placed("ship", 2, 100).Position)
        );
        var world = WorldOf(cube, ship);
        // the destination lies behind and beside the ship, so the drive turns it
        world.Move(ship.Object, -1000, 1000);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeTrue();
        // the beam holds the pose of its first tick; from the second tick the drive moves the ship and the hold puts it back
        Ticks(world, 3);

        var held = Of(world, "ship-1", ChangeKind.Special);

        held.Select(c => c.Tick).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        held.Should()
            .AllSatisfy(c =>
            {
                c.Cause.Should().Be(CubeOrder);
                c.Fields.Select(f => f.Field).Should().Contain("pos");
                c.Fields.Should().Contain(f => f.Field == "yaw" && f.Old != f.New);
            });
    }

    [TestMethod]
    public void AHoldingBeamPartyLandsUnderTheOrderAndTheShooterRecordsTheCrewItSent()
    {
        var cube = Cube();
        var ship = new Spec(Placed("ship", 2, 100), Profile(maxHealth: 100, crew: 50, maximumCrew: 100));
        var world = WorldOf(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeTrue();
        Ticks(world, 60);

        var landings = world
            .History!.ChangesOf("ship-1")
            .Where(c => c.Kind is ChangeKind.Boarding or ChangeKind.Capture)
            .ToList();

        landings.Should().NotBeEmpty().And.AllSatisfy(c => c.Cause.Should().Be(CubeOrder));
        Of(world, "cube-1", ChangeKind.Special)
            .Should()
            .Contain(c => c.Fields.Any(f => f.Field == "crew" && f.Old == "100" && f.New == "80"));
    }

    [TestMethod]
    public void ARunningSpecialWeaponWhoseEnergyRunsOutEndsInOneSpecialChangeOnTheShooterAlone()
    {
        var cube = Cube();
        var ship = new Spec(Placed("ship", 2, 100), Profile(maxHealth: 100, crew: 50, maximumCrew: 100));
        var world = WorldOf(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeTrue();
        world.State(cube.Object)!.SpecialEnergy = 0;
        Ticks(world, 1);

        var ended = Of(world, "cube-1", ChangeKind.Special).Should().ContainSingle().Subject;

        ended.Cause.Should().Be(CubeOrder);
        ended.Fields.Should().ContainSingle().Which.Field.Should().Be("specialWeapon");
        ended.Fields[0].Old.Should().EndWith("@ship-1");
        ended.Fields[0].New.Should().Be("none");
        Of(world, "ship-1", ChangeKind.Special).Should().BeEmpty();
    }

    [TestMethod]
    public void AnAssimilatorTickRecordsOneSpecialChangeOnTheTargetAndOneOnTheShooterNamingTheOrder()
    {
        var borg = new Spec(
            Placed("borg", 1, 0),
            Profile(crew: 50, maximumCrew: 100, maxSpecialEnergy: 1000, raceName: "borg") with
            {
                SpecialWeapons = [Assimilator()],
            }
        );
        var ship = new Spec(Placed("ship", 2, 100), Profile(crew: 12, maximumCrew: 100, raceName: "klingon"));
        var world = WorldOf(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object).Should().BeTrue();
        Ticks(world, 1);

        var cause = new Cause(CauseRoot.SpecialWeapon, "borg-1", "borg-1");
        var onTarget = Of(world, "ship-1", ChangeKind.Special).Should().ContainSingle().Subject;
        onTarget.Cause.Should().Be(cause);
        onTarget.Fields.Select(f => f.Field).Should().Equal("crew");
        var onShooter = Of(world, "borg-1", ChangeKind.Special).Should().ContainSingle().Subject;
        onShooter.Cause.Should().Be(cause);
        onShooter.Fields.Select(f => f.Field).Should().Equal("crew", "special");
    }
}
