using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The unit history of the per-unit rules (ADR 0013): regain, repair, life-support loss, and the special weapons.
// Worlds are built in code (INV-0001).
[TestClass]
public class UnitHistoryRuleTests
{
    sealed record Spec(
        PlacedObject Object,
        CombatProfile Profile,
        bool Mobile = false,
        FlightModel? Motion = null,
        Sod? Model = null
    );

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
                Model = s.Model,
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

    // INV-0019: the history lines of the given rules in a scenario, recorded with each rule's narrowed comparison and
    // with every field compared; the two must be the same. Lines of other rules are left out: a rule that keeps a
    // narrowed comparison by design (the flight's controls) records more with every field compared.
    internal static void SameBothWays(Func<CombatWorld> build, Action<CombatWorld> run, params ChangeKind[] kinds)
    {
        var names = kinds.Select(k => $" {UnitHistory.Name(k)} cause=").ToList();
        string Lines(bool everyField)
        {
            var world = build();
            world.CompareEveryField = everyField;
            run(world);
            return string.Join(
                '\n',
                world.History!.Text().Split('\n').Where(line => names.Any(name => line.Contains(name)))
            );
        }

        var narrowed = Lines(false);

        narrowed.Should().Be(Lines(true));
        foreach (var name in names)
        {
            narrowed.Should().Contain(name, "the scenario reaches the rule");
        }
    }

    // A ship with destroyed life support and shield generator and a model whose crew nodes show by the crew left: its
    // crew runs out over the ticks and it turns derelict.
    static Spec Suffocating() =>
        new(
            Placed("a", 1, 0),
            Profile(
                crew: 40,
                maximumCrew: 100,
                systems:
                [
                    Sys("LifeSupport", hitPoints: 5, repairTime: 0),
                    Sys("ShieldGenerator", hitPoints: 5, repairTime: 0),
                ],
                lifeSupportLoss: 50
            ),
            Mobile: true,
            Model: UnitHistoryRebuildTests.DamageModel
        );

    static CombatWorld Destroyed(Spec unit, params string[] systems)
    {
        var world = WorldOf(unit);
        var state = world.State(unit.Object)!;
        foreach (var name in systems)
        {
            state.Systems[name].HitPoints = 0;
            state.DestroySystem(name);
        }

        return world;
    }

    // Engines and shield generator destroyed, both repaired back within the ticks, on a ship with a damage model.
    static Spec Repairing() =>
        new(
            Placed("a", 1, 0),
            Profile(
                systems:
                [
                    Sys("Engines", hitPoints: 5, repairTime: 0.04f),
                    Sys("ShieldGenerator", hitPoints: 5, repairTime: 0.06f),
                    Sys("Sensors", hitPoints: 5, repairTime: 1),
                ]
            ),
            Mobile: true,
            Model: UnitHistoryRebuildTests.DamageModel
        );

    [TestMethod]
    public void RegainSustainAndRepairRecordTheSameHistoryNarrowedAsWithEveryFieldCompared()
    {
        var regaining = new Spec(
            Placed("a", 1, 0),
            Profile(maxHealth: 100, shieldRate: 20, maxSpecialEnergy: 50, specialEnergyRate: 5)
        );
        SameBothWays(
            () =>
            {
                var world = WorldOf(regaining);
                world.State(regaining.Object)!.Shields = 50;
                return world;
            },
            world => Ticks(world, 10),
            ChangeKind.Regain
        );
        SameBothWays(
            () => Destroyed(Suffocating(), "LifeSupport", "ShieldGenerator"),
            world => Ticks(world, 300),
            ChangeKind.Sustain
        );
        SameBothWays(
            () => Destroyed(Repairing(), "Engines", "ShieldGenerator", "Sensors"),
            world => Ticks(world, 20),
            ChangeKind.Repair
        );
    }

    [TestMethod]
    public void ASustainThatMakesAUnitDerelictRecordsTheDerivedFlipsWithTheirValuesBeforeAndAfter()
    {
        var world = Destroyed(Suffocating(), "LifeSupport", "ShieldGenerator");
        Ticks(world, 300);

        var sustains = Of(world, "a-1", ChangeKind.Sustain);
        sustains
            .Single(c => c.Fields.Any(f => f.Field == "derelict"))
            .Fields.Should()
            .Contain([
                new FieldChange("derelict", "false", "true"),
                new FieldChange("immobile", "false", "true"),
                new FieldChange("coasting", "false", "true"),
                new FieldChange("shieldDown", "true", "false"),
            ]);
        var damage = sustains.SelectMany(c => c.Fields).Where(f => f.Field == "damage").ToList();
        damage.Should().NotBeEmpty("the crew nodes show as the crew runs out");
        damage
            .Zip(damage.Skip(1))
            .Should()
            .AllSatisfy(pair => pair.Second.Old.Should().Be(pair.First.New), "each flip starts where the last ended");
    }

    [TestMethod]
    public void ARepairThatRestoresEnginesAndTheShieldGeneratorRecordsTheDerivedFlipsWithTheirValuesBeforeAndAfter()
    {
        var world = Destroyed(Repairing(), "Engines", "ShieldGenerator", "Sensors");
        Ticks(world, 20);

        var fields = Of(world, "a-1", ChangeKind.Repair).SelectMany(c => c.Fields).ToList();

        fields
            .Should()
            .Contain([
                new FieldChange("immobile", "true", "false"),
                new FieldChange("coasting", "true", "false"),
                new FieldChange("shieldDown", "true", "false"),
            ]);
        var damage = fields.Where(f => f.Field == "damage").ToList();
        damage.Should().HaveCount(2, "the engines node goes, then the shields node");
        (damage[0].Old.Split(','), damage[1].New.Split(','))
            .Should()
            .Match<(string[] Before, string[] After)>(d =>
                d.Before.Contains("engines")
                && d.Before.Contains("shields")
                && !d.After.Contains("engines")
                && !d.After.Contains("shields")
                && d.After.Contains("sensors")
            );
    }

    [TestMethod]
    public void ThinkAndOrderEndRecordTheSameHistoryUnderTheirControlsAsWithEveryFieldCompared()
    {
        var shooter = new Spec(Placed("a", 1, 0), Profile([Weapon(range: 300)]));
        var target = new Spec(Placed("b", 2, 100), Profile());
        SameBothWays(() => WorldOf(shooter, target), world => Ticks(world, 10), ChangeKind.Think);

        // a mobile ship without engines and no flight of its own loses its move order
        var drifting = new Spec(Placed("s", 1, 0), Profile(systems: [Sys("Engines", repairTime: 0)]), Mobile: true);
        SameBothWays(
            () =>
            {
                var world = Destroyed(drifting, "Engines");
                world.Move(drifting.Object, 0, 500);
                return world;
            },
            world => Ticks(world, 3),
            ChangeKind.OrderEnd
        );
    }

    // The scopes the world's snapshot is asked for on one unit's ticks.
    static List<RecordScope> AskedOver(CombatWorld world, string tag, int ticks)
    {
        var asked = new List<RecordScope>();
        world.SnapshotAsked = (unit, scope) =>
        {
            if (unit.Tag == tag)
                asked.Add(scope);
        };
        Ticks(world, ticks);
        world.SnapshotAsked = null;

        return asked;
    }

    [TestMethod]
    public void TicksWhereRegainSustainAndRepairChangeNothingNeverAskForTheFullFieldsOrTheDerivedOnes()
    {
        var unit = new Spec(
            Placed("a", 1, 0),
            Profile(
                maxHealth: 100,
                shieldRate: 20,
                maxSpecialEnergy: 50,
                specialEnergyRate: 5,
                systems: [Sys("Engines", repairTime: 1), Sys("LifeSupport", repairTime: 1)]
            )
        );
        var world = WorldOf(unit);
        world.State(unit.Object)!.SpecialEnergy = 50;

        var asked = AskedOver(world, "a-1", 10);

        asked.Should().Contain([RecordScope.Regain, RecordScope.Sustain, RecordScope.Repair]);
        asked.Should().NotContain(RecordScope.All).And.NotContain(RecordScope.Derived);
        world.History!.Count("a-1").Should().Be(0);
    }

    [TestMethod]
    public void ARepairThatRestoresASystemAsksForTheDerivedFieldsAndNeverForTheFullOnes()
    {
        var unit = new Spec(Placed("a", 1, 0), Profile(systems: [Sys("Engines", hitPoints: 5, repairTime: 0.04f)]));
        var world = WorldOf(unit);
        var state = world.State(unit.Object)!;
        state.Systems["Engines"].HitPoints = 0;
        state.DestroySystem("Engines");

        var asked = AskedOver(world, "a-1", 10);

        asked.Should().Contain(RecordScope.Derived).And.NotContain(RecordScope.All);
        Of(world, "a-1", ChangeKind.Repair).Should().NotBeEmpty();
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
