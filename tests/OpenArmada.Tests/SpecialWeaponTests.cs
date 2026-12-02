using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The special-weapon order over a combat world built in code: the Borg cube's Holding Beam (key slot 4, energy cost 50,
// range 300) held on a target.
[TestClass]
public class SpecialWeaponTests
{
    static SpecialWeaponProfile Hold(float range = 300, float cost = 50) =>
        new()
        {
            Slot = 4,
            Range = range,
            EnergyCost = cost,
            TargetRange = range,
            LifeSpan = 30,
            BoardingSize = 20,
            BoardingInterval = 1,
            BoardingDelay = 1,
        };

    sealed record Spec(PlacedObject Object, CombatProfile Profile, bool Starbase = false, FlightModel? Motion = null);

    static Spec Cube(string label, int team, float x, float energy = 1000, float rate = 0, float crew = 100) =>
        new(
            Placed(label, team, x),
            Profile(
                maxSpecialEnergy: energy,
                specialEnergyRate: rate,
                crew: crew,
                maximumCrew: Math.Max(100, crew)
            ) with
            {
                SpecialWeapons = [Hold()],
            }
        );

    static Spec Ship(string label, int team, float x, bool moving = false, float crew = 100, float maxCrew = 100)
    {
        var placed = Placed(label, team, x);

        return new Spec(
            placed,
            Profile(crew: crew, maximumCrew: maxCrew, maxHealth: 100),
            Motion: moving ? FlightFixtures.Cruiser(placed.Position) : null
        );
    }

    static CombatWorld World(out UnitPoses poses, params Spec[] specs)
    {
        poses = new UnitPoses(specs.Select(s => s.Object));

        return new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = s.Motion != null,
                Motion = s.Motion,
                Starbase = s.Starbase,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
    }

    static CombatWorld World(params Spec[] specs) => World(out _, specs);

    static double Energy(CombatWorld world, Spec unit) => world.State(unit.Object)!.SpecialEnergy;

    [TestMethod]
    public void AnOrderOnAnEnemyShipInRangeSpendsTheCostOnceThenDrainsTheCostEachSecond()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeTrue();
        Energy(world, cube).Should().BeApproximately(950, 1e-9);
        world.Step(1);
        Energy(world, cube).Should().BeApproximately(900, 1e-6);
    }

    [TestMethod]
    public void ARunningWeaponAnnouncesItsStartOnceOnTheFirstTickItRuns()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        var first = world.Step(1).OfType<SpecialWeaponStarted>().Single();
        first.Unit.Should().BeSameAs(cube.Object);
        first.Weapon.Should().BeSameAs(world.State(cube.Object)!.SpecialOrder!.Weapon);
        world.Step(1).OfType<SpecialWeaponStarted>().Count().Should().Be(0);
    }

    [TestMethod]
    public void AWeaponOrderedOffAndOnAnnouncesItsStartAgain()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1);
        world.SpecialWeapon(cube.Object, 4, null);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1).OfType<SpecialWeaponStarted>().Count().Should().Be(1);
    }

    [TestMethod]
    public void AWeaponThatEndsBeforeItsFirstTickAnnouncesNoStart()
    {
        var cube = Cube("cube", 1, 0, energy: 50);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1).OfType<SpecialWeaponStarted>().Count().Should().Be(0);
    }

    [TestMethod]
    public void AnOrderWithLessEnergyThanTheCostStartsNothing()
    {
        var cube = Cube("cube", 1, 0, energy: 49.9f);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeFalse();
        Energy(world, cube).Should().BeApproximately(49.9, 1e-5);
        world.Step(1);
        Energy(world, cube).Should().BeApproximately(49.9, 1e-5);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheBeamEndsWhenTheEnergyCannotCoverATickAndTheEnergyNeverGoesBelowZero()
    {
        // 75.5 less the cost leaves 25.5: 25 ticks of 1.0 each, then 0.5 cannot cover a tick
        var cube = Cube("cube", 1, 0, energy: 75.5f);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(0.5);
        world.State(cube.Object)!.SpecialOrder.Should().NotBeNull();
        world.Step(CombatWorld.Tick);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
        Energy(world, cube).Should().BeApproximately(0.5, 1e-6);
    }

    [TestMethod]
    public void TheDrainEndsOnTheSameTickWhateverTheLengthOfAStep()
    {
        var ends = new List<double>();
        foreach (var step in new[] { 0.02, 0.1, 0.33, 1.0 })
        {
            var cube = Cube("cube", 1, 0, energy: 53);
            var ship = Ship("ship", 2, 100);
            var world = World(cube, ship);
            world.SpecialWeapon(cube.Object, 4, ship.Object);
            while (world.State(cube.Object)!.SpecialOrder != null && world.Time < 10)
            {
                world.Step(step);
            }

            // a long step runs its whole ticks, so compare the energy left, which is the whole drain's sum
            ends.Add(Math.Round(Energy(world, cube), 6));
        }

        ends.Distinct().Count().Should().Be(1, string.Join(", ", ends));
    }

    [TestMethod]
    public void OrderingTheSlotAgainEndsTheBeamWithNoRefund()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1);
        world.SpecialWeapon(cube.Object, 4, null).Should().BeTrue();
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
        Energy(world, cube).Should().BeApproximately(900, 1e-6);
        world.Step(1);
        Energy(world, cube).Should().BeApproximately(900, 1e-6);
    }

    [TestMethod]
    public void AnOrderOnAFriendlyANeutralTheCubeItselfAStationOrAFarShipStartsNothing()
    {
        var cube = Cube("cube", 1, 0);
        var friend = Ship("friend", 1, 50);
        var neutral = Ship("neutral", 0, 60);
        var station = Ship("station", 2, 70) with { Starbase = true };
        var far = Ship("far", 2, 301);
        var world = World(cube, friend, neutral, station, far);
        foreach (var target in new[] { friend, neutral, station, far, cube })
        {
            world.SpecialWeapon(cube.Object, 4, target.Object).Should().BeFalse(target.Object.Label);
        }

        world.SpecialWeapon(cube.Object, 4, null).Should().BeFalse();
        Energy(world, cube).Should().Be(1000);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
    }

    // A ship ordered to move 1000 units along +X at the start of the beam: it drives away unless the beam holds it.
    static (CombatWorld World, UnitPoses Poses, Spec Cube, Spec Ship) HeldShip(float cubeEnergy = 1000)
    {
        var cube = Cube("cube", 1, 0, energy: cubeEnergy);
        var ship = Ship("ship", 2, 100, moving: true);
        var world = World(out var poses, cube, ship);
        world.Move(ship.Object, 1000, 0);
        world.SpecialWeapon(cube.Object, 4, ship.Object).Should().BeTrue();

        return (world, poses, cube, ship);
    }

    [TestMethod]
    public void TheHoldingBeamKeepsTheTargetsPositionAndHeadingWhileItRuns()
    {
        var (world, poses, _, ship) = HeldShip();
        world.Step(0.02);
        var held = poses.Pose(ship.Object);
        world.Step(3);
        var now = poses.Pose(ship.Object);
        Vector3.Distance(held.Position, now.Position).Should().BeApproximately(0f, 1e-3f);
        ((now.Pitch, now.Yaw, now.Roll)).Should().Be((held.Pitch, held.Yaw, held.Roll));
        Vector3.Distance(now.Position, world.State(ship.Object)!.Position!.Value).Should().BeApproximately(0f, 1e-6f);
    }

    [TestMethod]
    public void TheTargetMovesOnFromWhereItWasHeldWhenTheBeamIsTurnedOff()
    {
        var (world, poses, cube, ship) = HeldShip();
        world.Step(1);
        var held = poses.Pose(ship.Object).Position;
        world.SpecialWeapon(cube.Object, 4, null);
        world.Step(3);
        (poses.Pose(ship.Object).Position.X > held.X + 1).Should().BeTrue();
    }

    [TestMethod]
    public void TheBeamEndsWhenItsTargetIsOutOfRangeTimesOnePointThreeThree()
    {
        var cube = Cube("cube", 1, 0) with { Motion = FlightFixtures.Cruiser(Placed("cube", 1, 0).Position) };
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().NotBeNull();
        // the 300 range reaches 399 before the beam ends: the cube pushed to a gap of 398 keeps it, one of 400 ends it
        cube.Motion!.Push(new Vector3(-298, 0, 0));
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().NotBeNull();
        cube.Motion.Push(new Vector3(-2, 0, 0));
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheBeamEndsWhenItsTargetJoinsTheCubesTeamOrIsDestroyed()
    {
        var cube = Cube("cube", 1, 0);
        var joined = Ship("joined", 2, 100);
        var doomed = Ship("doomed", 2, 120) with { Profile = Profile(maxHealth: 0, crew: 100) };
        var world = World(cube, joined, doomed);
        world.SpecialWeapon(cube.Object, 4, joined.Object);
        world.ChangeTeam(joined.Object, 1, "borg", Race);
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
        world.SpecialWeapon(cube.Object, 4, doomed.Object);
        world.State(doomed.Object)!.Destroyed = true;
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheBeamEndsWhenTheCubeIsCapturedOrDestroyed()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.ChangeTeam(cube.Object, 2, "federation", Race);
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
    }

    [TestMethod]
    public void TheTargetMovesOnWhenTheCubeIsDestroyed()
    {
        var (world, poses, cube, ship) = HeldShip();
        world.Step(0.5);
        var held = poses.Pose(ship.Object).Position;
        world.State(cube.Object)!.Dying = true;
        world.Step(3);
        (poses.Pose(ship.Object).Position.X > held.X + 1).Should().BeTrue();
    }

    [TestMethod]
    public void AMoveAttackOrStopOrderLeavesTheBeamOn()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Move(cube.Object, 10, 10);
        world.ClearOrder(cube.Object);
        world.Step(0.02);
        world.State(cube.Object)!.SpecialOrder.Should().NotBeNull();
    }

    [TestMethod]
    public void AnOrderForASlotTheUnitHasNoWeaponForStartsNothing()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 3, ship.Object).Should().BeFalse();
        world.SpecialWeapon(ship.Object, 4, cube.Object).Should().BeFalse();
        Energy(world, cube).Should().Be(1000);
    }

    // --- the drone boarding ---

    static double Crew(CombatWorld world, Spec unit) => world.State(unit.Object)!.Crew;

    [TestMethod]
    public void ABeamOnAShieldedShipSendsATwentyCrewPartyAfterOneSecondAndOneEachSecondAfterThroughTheShields()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1.0);
        Crew(world, cube).Should().Be(100, "the timer reaching zero sends nothing: the party needs it below zero");
        world.Step(0.02);
        Crew(world, cube).Should().BeApproximately(80, 1e-9);
        Crew(world, ship).Should().BeApproximately(80, 1e-9);
        world.Step(1.0);
        Crew(world, cube).Should().BeApproximately(80, 1e-9);
        world.Step(0.04);
        Crew(world, cube).Should().BeApproximately(60, 1e-9);
        Crew(world, ship).Should().BeApproximately(60, 1e-9);
        world.State(ship.Object)!.Shields.Should().Be(100, "the party leaves the shields as they were");
    }

    [TestMethod]
    public void ACubeWithFewerThanTwentyFiveCrewSendsNoPartyAndOneWithTwentyFiveSendsOne()
    {
        var few = Cube("few", 1, 0, crew: 24);
        var enough = Cube("enough", 1, 0, crew: 25);
        var ship = Ship("ship", 2, 100);
        var world = World(few, enough, ship);
        world.SpecialWeapon(few.Object, 4, ship.Object);
        world.SpecialWeapon(enough.Object, 4, ship.Object);
        world.Step(2.5);
        Crew(world, few).Should().Be(24);
        Crew(world, enough).Should().BeApproximately(5, 1e-9);
    }

    [TestMethod]
    public void ATargetWithMaximumCrewZeroReceivesNoParty()
    {
        var cube = Cube("cube", 1, 0);
        var ship = Ship("ship", 2, 100, crew: 0, maxCrew: 0);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(3);
        Crew(world, cube).Should().Be(100);
    }

    [TestMethod]
    public void PartiesThatOutnumberTheCrewCaptureTheShipForTheCubesTeamAndRaceAndEndTheBeam()
    {
        var cube = Cube("cube", 1, 0) with { Profile = Cube("cube", 1, 0).Profile with { RaceName = "borg" } };
        var ship = Ship("ship", 2, 100, crew: 30);
        var world = World(cube, ship);
        world.SpecialWeapon(cube.Object, 4, ship.Object);
        world.Step(1.1);
        world.State(ship.Object)!.Team.Should().Be(2);
        world.Step(1);
        var state = world.State(ship.Object)!;
        state.Team.Should().Be(1);
        state.RaceName.Should().Be("borg");
        world.State(cube.Object)!.SpecialOrder.Should().BeNull();
        var model = new Formats.Sod
        {
            Version = 1.8f,
            Nodes =
            [
                new Formats.Sod.Node { Name = "root", Parent = "" },
                new Formats.Sod.Node { Name = "damage", Parent = "root" },
                new Formats.Sod.Node { Name = "borg", Parent = "damage" },
            ],
        };
        DamageNodes
            .ShowingNodes(model, state)
            .Select(n => n.Name)
            .ToArray()
            .Should()
            .Equal(new[] { "borg" }, "the captured ship shows the borg overlay");
    }

    [TestMethod]
    public void TheNumberOfPartiesOverFiveSecondsIsTheSameAtEveryStepLength()
    {
        var left = new List<double>();
        foreach (var step in new[] { 1.0 / 60, 1.0 / 30, 0.5, 5.0 })
        {
            var cube = Cube("cube", 1, 0, energy: 5000, crew: 1000);
            var ship = Ship("ship", 2, 100, crew: 1000, maxCrew: 1000);
            var world = World(cube, ship);
            world.SpecialWeapon(cube.Object, 4, ship.Object);
            for (var t = 0.0; t < 5 - 1e-9; t += step)
            {
                world.Step(step);
            }

            left.Add(Math.Round(Crew(world, cube), 6));
        }

        left.Distinct().Count().Should().Be(1, string.Join(", ", left));
        left[0]
            .Should()
            .BeApproximately(920, 1e-9, "four parties of twenty from a thousand: ticks 51, 102, 153, 204 of 250");
    }
}
