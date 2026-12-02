using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The Auto-Assimilator (key slot 3, range 400, 5 crew per second) over a combat world built in code, and the crew pool its
// surplus goes to.
[TestClass]
public class AutoAssimilatorTests
{
    static SpecialWeaponProfile Assimilator(float range = 400, float cost = 10, float rate = 5) =>
        new()
        {
            Kind = SpecialWeaponKind.AutoAssimilator,
            Slot = 3,
            Range = range,
            EnergyCost = cost,
            CrewRate = rate,
            TargetRange = 0,
            LifeSpan = 0,
            BoardingSize = 0,
            BoardingInterval = 0,
            BoardingDelay = 0,
        };

    sealed record Spec(PlacedObject Object, CombatProfile Profile, FlightModel? Motion = null);

    static Spec Borg(string label, int team, float x, float crew = 50, float maxCrew = 100, float energy = 1000) =>
        new(
            Placed(label, team, x),
            Profile(crew: crew, maximumCrew: maxCrew, maxSpecialEnergy: energy, raceName: "borg") with
            {
                SpecialWeapons = [Assimilator()],
            }
        );

    static Spec Ship(string label, int team, float x, float crew = 12) =>
        new(Placed(label, team, x), Profile(crew: crew, maximumCrew: 100, raceName: "klingon"));

    static CombatWorld World(double poolCap, params Spec[] specs) =>
        new(
            new UnitPoses(specs.Select(s => s.Object)),
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = s.Motion != null,
                Motion = s.Motion,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        )
        {
            CrewPoolCap = poolCap,
        };

    static CombatWorld World(params Spec[] specs) => World(99999, specs);

    static double Crew(CombatWorld world, Spec unit) => world.State(unit.Object)!.Crew;

    [TestMethod]
    public void AnAssimilatorDrainsFiveCrewPerSecondIntoItselfAndLeavesTheShipItsTeamAndRace()
    {
        var borg = Borg("borg", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object).Should().BeTrue();
        world.Step(1);
        Crew(world, borg).Should().BeApproximately(55, 1e-6);
        Crew(world, ship).Should().BeApproximately(7, 1e-6);
        world.Step(5);
        var state = world.State(ship.Object)!;
        ((state.Crew, state.Derelict, state.Team, state.RaceName)).Should().Be((0.0, true, 2, "klingon"));
        // the last crew below one leaves with the derelict (CombatRules.CheckCrew): the total never grows
        (Crew(world, borg) is > 61 and <= 62)
            .Should()
            .BeTrue($"borg crew {Crew(world, borg)}");
    }

    [TestMethod]
    public void TheDrainEndsOnADerelictTarget()
    {
        var borg = Borg("borg", 1, 0);
        var ship = Ship("ship", 2, 100, crew: 3);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(2);
        world.State(ship.Object)!.Derelict.Should().BeTrue();
        world.State(borg.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheDrainEndsWhenTheShootersSpecialEnergyIsSpent()
    {
        // 20 energy: 10 for the start, 10 for one second of drain at cost 10 per second
        var borg = Borg("borg", 1, 0, energy: 20);
        var ship = Ship("ship", 2, 100);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(3);
        Crew(world, ship).Should().BeApproximately(7, 1e-6);
        world.State(borg.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheDrainEndsOnATargetWithNoDefinedMaximumCrewAndSpendsNoMoreEnergy()
    {
        var borg = Borg("borg", 1, 0);
        var ship = new Spec(Placed("ship", 2, 100), Profile(crew: 12, maximumCrew: 0, raceName: "klingon"));
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(1);
        world.State(borg.Object)!.SpecialOrder.Should().BeNull();
        world.State(borg.Object)!.SpecialEnergy.Should().BeApproximately(990, 1e-6);
    }

    [TestMethod]
    public void AFreeAssimilatorDrainsWithoutEnergy()
    {
        var borg = new Spec(
            Placed("borg", 1, 0),
            Profile(crew: 50, maximumCrew: 100, raceName: "borg") with
            {
                SpecialWeapons = [Assimilator(cost: 0)],
            }
        );
        var ship = Ship("ship", 2, 100);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object).Should().BeTrue();
        world.Step(1);
        Crew(world, ship).Should().BeApproximately(7, 1e-6);
    }

    [TestMethod]
    public void ReadingThePoolsChangesNothingAndStillListsEachTeam()
    {
        var world = World(Borg("borg", 1, 0), Ship("ship", 2, 100));
        world.CrewPools.Keys.ToArray().Should().Equal(new[] { 1, 2 });
        world.CrewPools[2].Cap.Should().Be(99999);
        world.Step(1);
        world.CrewPools[1].Crew.Should().Be(0);
    }

    [TestMethod]
    public void AFullAssimilatorSendsTheDrainedCrewToItsTeamsPoolAndNeverAboveTheCap()
    {
        var borg = Borg("borg", 1, 0, crew: 100);
        var ship = Ship("ship", 2, 100, crew: 40);
        var world = World(8, borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(4);
        Crew(world, borg).Should().BeApproximately(100, 1e-6);
        Crew(world, ship).Should().BeApproximately(20, 1e-6);
        world.CrewPools[1].Crew.Should().BeApproximately(8, 1e-6);
        world.CrewPools[2].Crew.Should().BeApproximately(0, 1e-6);
    }

    [TestMethod]
    public void TheShootersMaximumFillsBeforeThePool()
    {
        var borg = Borg("borg", 1, 0, crew: 98);
        var ship = Ship("ship", 2, 100, crew: 40);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(1);
        Crew(world, borg).Should().BeApproximately(100, 1e-6);
        world.CrewPools[1].Crew.Should().BeApproximately(3, 1e-6);
        (Crew(world, borg) + Crew(world, ship) + world.CrewPools.Values.Sum(p => p.Crew))
            .Should()
            .BeApproximately(138, 1e-6);
    }

    [TestMethod]
    public void AnOrderOnATargetBeyondTheAttackRangeStartsNothing()
    {
        var borg = Borg("borg", 1, 0);
        var near = Ship("near", 2, 400);
        var far = Ship("far", 2, 401);
        var world = World(borg, near, far);
        world.SpecialWeapon(borg.Object, 3, far.Object).Should().BeFalse();
        world.SpecialWeapon(borg.Object, 3, near.Object).Should().BeTrue();
    }

    [TestMethod]
    public void TheDrainEndsOnceTheTargetIsBeyondTheAttackRange()
    {
        var motion = FlightFixtures.Cruiser(Placed("ship", 2, 100).Position);
        var borg = Borg("borg", 1, 0);
        var ship = Ship("ship", 2, 100) with { Motion = motion };
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(0.02);
        motion.Push(new Vector3(300, 0, 0));
        world.Step(0.02);
        world.State(borg.Object)!.SpecialOrder.Should().NotBeNull("a gap of 400 is in range");
        motion.Push(new Vector3(1, 0, 0));
        world.Step(0.02);
        world.State(borg.Object)!.SpecialOrder.Should().BeNull();
        var drained = Crew(world, ship);
        world.Step(1);
        Crew(world, ship).Should().BeApproximately(drained, 1e-9);
    }

    [TestMethod]
    public void TheDrainEndsOnATargetCapturedToTheAssimilatorsTeam()
    {
        var borg = Borg("borg", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(1);
        world.ChangeTeam(ship.Object, 1, "borg", Race);
        world.Step(1);
        world.State(borg.Object)!.SpecialOrder.Should().BeNull();
        Crew(world, ship).Should().BeApproximately(7, 1e-6);
    }

    [TestMethod]
    public void TheDrainedTotalOverTenSecondsIsTheSameAtThirtyAndSixtyTicksPerSecond()
    {
        var totals = new List<(double, double, double)>();
        foreach (var step in new[] { 1.0 / 30, 1.0 / 60 })
        {
            var borg = Borg("borg", 1, 0, crew: 95);
            var ship = Ship("ship", 2, 100, crew: 200);
            var world = World(borg, ship);
            world.SpecialWeapon(borg.Object, 3, ship.Object);
            for (var t = 0.0; t < 10 - 1e-9; t += step)
            {
                world.Step(step);
            }

            totals.Add((Crew(world, borg), Crew(world, ship), world.CrewPools[1].Crew));
        }

        totals[1].Item1.Should().BeApproximately(totals[0].Item1, 1e-6);
        totals[1].Item2.Should().BeApproximately(totals[0].Item2, 1e-6);
        totals[1].Item3.Should().BeApproximately(totals[0].Item3, 1e-6);
        totals[0].Item2.Should().BeApproximately(150, 1e-6);
    }

    [TestMethod]
    public void AShooterThatIsAStarbaseStartsNothingAndSpendsNoEnergy()
    {
        var borg = Borg("borg", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = new CombatWorld(
            new UnitPoses([borg.Object, ship.Object]),
            new[] { borg, ship }.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = "x.odf",
                Radius = 0,
                Mobile = false,
                Starbase = s == borg,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        world.SpecialWeapon(borg.Object, 3, ship.Object).Should().BeFalse();
        world.State(borg.Object)!.SpecialEnergy.Should().BeApproximately(1000, 1e-6);
        world.Step(1);
        Crew(world, ship).Should().BeApproximately(12, 1e-6);
    }

    [TestMethod]
    public void TheDumpShowsEachTeamsPoolAndExpectReadsIt()
    {
        var borg = Borg("borg", 1, 0, crew: 100);
        var ship = Ship("ship", 2, 100);
        var world = World(30, borg, ship);
        world.SpecialWeapon(borg.Object, 3, ship.Object);
        world.Step(1);
        var play = new PlayState(
            new UnitNames([borg.Object, ship.Object]),
            new UnitPoses([borg.Object, ship.Object]).Pose,
            world.Units.ToList(),
            pools: () => world.CrewPools
        );
        var lines = play.Dump().Split('\n');
        lines
            .Skip(2)
            .Take(3)
            .ToArray()
            .Should()
            .Equal(new[] { "pool team=1 crew=5.00/30.00", "pool team=2 crew=0.00/30.00", "debris=0" });
        play.Expect(PlayScript.Parse("expect borg pool >= 4.9", "x.play").Steps.Cast<ExpectStep>().Single())
            .Should()
            .BeNull();
        play.Expect(PlayScript.Parse("expect borg pool > 5.1", "x.play").Steps.Cast<ExpectStep>().Single())
            .Should()
            .NotBeNull();
    }
}
