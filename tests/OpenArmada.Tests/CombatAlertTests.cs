using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// Alert stances and target selection without orders, over units built in code.
[TestClass]
public class CombatAlertTests
{
    sealed record Spec
    {
        public required PlacedObject Object { get; init; }
        public required CombatProfile Profile { get; init; }
        public bool Mobile { get; init; } = true;
    }

    static Spec Ship(string label, int team, float x, float range = 100, bool green = false, bool canAttack = true) =>
        new()
        {
            Object = Placed(label, team, x),
            Profile = Profile(new[] { Weapon(range: range) }, defaultGreen: green, canAttack: canAttack),
        };

    static Spec Target(string label, int team, float x) =>
        new() { Object = Placed(label, team, x), Profile = Profile() };

    static CombatWorld World(params Spec[] specs) => WorldWithPoses(specs).World;

    static (CombatWorld World, UnitPoses Poses) WorldWithPoses(params Spec[] specs)
    {
        var poses = new UnitPoses(specs.Select(s => s.Object));
        var world = new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = s.Mobile,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );

        return (world, poses);
    }

    // Moves the unit to (x, 0) from outside, so the world sees it there.
    static void Place(UnitPoses poses, PlacedObject unit, float x, float? y = null) =>
        poses.Record(unit, FlightFixtures.Cruiser(new Vector3(x, y ?? unit.Position.Y, 0)));

    // An immobile unit that fires one beam at its pick, which lands after the beam's life of one second.
    static Spec OneShotShooter(string label, int team, float x) =>
        new()
        {
            Object = Placed(label, team, x),
            Profile = Profile(new[] { Weapon(range: 1000, delay: 1000) }),
            Mobile = false,
        };

    // Steps the world one tick at a time until a shot lands on the unit.
    static void StepUntilHit(CombatWorld world, PlacedObject unit)
    {
        for (var i = 0; i < 200; i++)
        {
            if (world.Step(CombatWorld.Tick).OfType<ShotLanded>().Any(e => e.Shot.Target.Unit == unit))
                return;
        }

        Assert.Fail("no shot landed");
    }

    static string[] Targets(IEnumerable<CombatEvent> events, string shooter) =>
        events
            .OfType<ShotFired>()
            .Where(e => e.Shot.Shooter.Unit.Label == shooter)
            .Select(e => e.Shot.Target.Unit.Label)
            .Distinct()
            .ToArray();

    static int Fired(IEnumerable<CombatEvent> events, string shooter) =>
        events.OfType<ShotFired>().Count(e => e.Shot.Shooter.Unit.Label == shooter);

    static string? Aimed(IEnumerable<CombatEvent> events, string shooter) =>
        events.OfType<ShotFired>().FirstOrDefault(e => e.Shot.Shooter.Unit.Label == shooter)?.Shot.Target.Unit.Label;

    [TestMethod]
    public void AUnitStartsAtRedUnlessItsDefinitionSetsDefaultGreenAlert()
    {
        var red = Ship("r", 1, 0);
        var green = Ship("g", 1, 10, green: true);
        var world = World(red, green);
        world.State(red.Object)!.Alert.Should().Be(AlertStance.Red);
        world.State(green.Object)!.Alert.Should().Be(AlertStance.Green);
    }

    [TestMethod]
    public void UnitsOfDifferentTeamsInRangeFireOnTheirOwn()
    {
        var world = World(Ship("a", 1, 0), Ship("b", 2, 50));
        var events = world.Step(0.02);
        Fired(events, "a").Should().Be(1);
        Fired(events, "b").Should().Be(1);
    }

    [TestMethod]
    public void UnitsOfOneTeamAndTeamZeroObjectsNeverDrawFire()
    {
        var world = World(Ship("a", 1, 0), Target("friend", 1, 10), Target("rock", 0, 20));
        Fired(world.Step(2), "a").Should().Be(0);
    }

    [TestMethod]
    public void ATargetBeyondTheLongestRangeLessTwentyFiveIsNotPicked()
    {
        var world = World(Ship("a", 1, 0), Target("t", 2, 90));
        Fired(world.Step(0.02), "a").Should().Be(0);
    }

    [TestMethod]
    public void ARedUnitPicksTheNearestHostileUnitInRange()
    {
        var world = World(Ship("a", 1, 0), Target("far", 2, 70), Target("near", 3, 30));
        Aimed(world.Step(0.02), "a").Should().Be("near");
    }

    [TestMethod]
    public void ARedUnitClosesOnItsPickWithoutTakingAnOrder()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 70);
        var world = World(a, t);
        world.Step(0.02);
        world.State(a.Object)!.Order.Should().BeNull();
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight, // an idle ship fights the dogfight at its pick (0x42a170 into 0x42c400)
                    X = 70,
                    Y = 0,
                    Z = 0,
                }
            );
    }

    [TestMethod]
    public void AnIdleRedShipBeyondItsTetherReturnsToItAndKeepsFiringAtItsPick()
    {
        var a = Ship("a", 1, 0, range: 1000);
        var t = Target("t", 2, 900);
        var (world, poses) = WorldWithPoses(a, t);
        Place(poses, a.Object, 400); // 400 units from its placed position, the pick in range
        var events = world.Step(0.02);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.MoveTo,
                    X = 0,
                    Z = 0,
                }
            );
        world.State(a.Object)!.Target!.Unit.Label.Should().Be("t");
        Fired(events, "a").Should().Be(1);
    }

    [TestMethod]
    public void AnIdleRedShipExactlyAtItsTetherDistanceStillHoldsOnItsPickAndOneUnitBeyondReturns()
    {
        var a = Ship("a", 1, 0, range: 1000);
        var t = Target("t", 2, 900);
        var (world, poses) = WorldWithPoses(a, t);
        Place(poses, a.Object, 300);
        world.Step(0.02);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight,
                    X = 900,
                    Y = 0,
                    Z = 0,
                }
            );
        Place(poses, a.Object, 301);
        world.Step(0.02);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.MoveTo,
                    X = 0,
                    Z = 0,
                }
            );
    }

    [TestMethod]
    public void AnIdleRedShipClosingOnItsPickSwitchesEveryTimeItCrossesTheTetherEdge()
    {
        var a = Ship("a", 1, 0); // range 100: the pick within 75
        var t = Target("t", 2, 360);
        var (world, poses) = WorldWithPoses(a, t);
        var pick = new MoveIntent
        {
            Kind = MoveKind.Dogfight,
            X = 360,
            Y = 0,
            Z = 0,
        };
        var tether = new MoveIntent
        {
            Kind = MoveKind.MoveTo,
            X = 0,
            Z = 0,
        };
        // the edge has no margin: one unit either side decides the move
        foreach (var (x, expected) in new[] { (299f, pick), (301f, tether), (299f, pick) })
        {
            Place(poses, a.Object, x);
            world.Step(CombatWorld.Tick);
            world.State(a.Object)!.Intent.Should().Be(expected, $"{x}");
        }
    }

    [TestMethod]
    public void TheSameHitAndReturnRunsTheSameTwice()
    {
        static (MoveIntent, System.Numerics.Vector3, string?, long?, double) Run()
        {
            var a = Ship("a", 1, 0, range: 1000);
            var (world, poses) = WorldWithPoses(a, OneShotShooter("s", 2, 900));
            Place(poses, a.Object, 400);
            world.Step(CombatWorld.Tick); // beyond its tether: going back
            StepUntilHit(world, a.Object); // the hit moves the tether point to 400
            world.Step(1.0);
            Place(poses, a.Object, 800); // beyond 300 units of the new tether point: going back to it
            world.Step(CombatWorld.Tick);
            var state = world.State(a.Object)!;

            return (state.Intent, state.Tether, state.Target?.Unit.Label, state.LastHit, state.Shields);
        }

        Run().Should().Be(Run());
    }

    [TestMethod]
    public void AnIdleRedShipWithNoPickReturnsToItsTetherAndStopsThere()
    {
        var a = Ship("a", 1, 0);
        var (world, poses) = WorldWithPoses(a);
        Place(poses, a.Object, 50);
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.MoveTo);
        Place(poses, a.Object, 0);
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.Stop);
        world.State(a.Object)!.Intent = default;
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None); // no move issued once it is there
    }

    [TestMethod]
    public void AMoveOrderSetsTheTetherToItsDestinationSoTheShipStaysThereAfterArrival()
    {
        var a = Ship("a", 1, 0);
        var (world, poses) = WorldWithPoses(a);
        world.Move(a.Object, 500, 0);
        Place(poses, a.Object, 500, world.Band.Middle); // the goal's height, the middle of the band
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None);
    }

    [TestMethod]
    public void AnAttackOrderReplacedByAMoveTakesTheMovesDestinationAsTheTether()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 900);
        var (world, poses) = WorldWithPoses(a, t);
        world.Attack(a.Object, t.Object);
        world.Move(a.Object, 600, 0);
        Place(poses, a.Object, 600, world.Band.Middle);
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None);
    }

    [TestMethod]
    public void AStopOrderSetsTheTetherToWhereTheShipStands()
    {
        var a = Ship("a", 1, 0);
        var (world, poses) = WorldWithPoses(a);
        Place(poses, a.Object, 500);
        world.Step(0.02); // the world sees the ship at 500
        world.ClearOrder(a.Object);
        world.State(a.Object)!.Intent = default;
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None);
    }

    [TestMethod]
    public void AnAttackOrderThatEndsWithTheTargetDestroyedSetsTheTetherToWhereTheShipStands()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 900);
        var (world, poses) = WorldWithPoses(a, t);
        world.Attack(a.Object, t.Object);
        Place(poses, a.Object, 500);
        world.State(t.Object)!.Destroyed = true;
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.Stop);
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.Stop); // it stays, no return to its placed position
    }

    [TestMethod]
    public void EveryIdleMobileShipWithThrustReturnsToItsTetherAtEveryStance()
    {
        foreach (
            var (name, spec, set, returns) in new (string, Spec, Action<UnitCombatState>, bool)[]
            {
                ("red", Ship("a", 1, 0), _ => { }, true),
                ("yellow", Ship("a", 1, 0), u => u.Alert = AlertStance.Yellow, true),
                ("green", Ship("a", 1, 0), u => u.Alert = AlertStance.Green, true),
                ("cannot attack", Ship("a", 1, 0, canAttack: false), _ => { }, true),
                ("derelict", Ship("a", 1, 0), u => u.Derelict = true, false),
                ("station", Ship("a", 1, 0) with { Mobile = false }, _ => { }, false),
            }
        )
        {
            var (world, poses) = WorldWithPoses(spec);
            set(world.State(spec.Object)!);
            Place(poses, spec.Object, 400);
            world.Step(0.02);
            (world.State(spec.Object)!.Intent.Kind == MoveKind.MoveTo).Should().Be(returns, name);
        }
    }

    [TestMethod]
    public void AShipWithDestroyedEnginesDoesNotReturnToItsTetherUntilTheyAreRepaired()
    {
        var a = new Spec
        {
            Object = Placed("a", 1, 0),
            Profile = Profile(new[] { Weapon(range: 100) }, systems: new[] { Sys("Engines") }),
        };
        var (world, poses) = WorldWithPoses(a);
        var state = world.State(a.Object)!;
        Place(poses, a.Object, 400);
        state.DestroySystem("Engines");
        world.Step(0.02);
        state.Coasting.Should().BeTrue();
        state.Intent.Kind.Should().Be(MoveKind.Stop);
        state.Systems["Engines"].HitPoints = state.Systems["Engines"].Max;
        state.RestoreSystem("Engines");
        world.Step(0.02);
        state.Intent.Kind.Should().Be(MoveKind.MoveTo);
    }

    [TestMethod]
    public void AnIdleRedShipBeyondItsTetherThatWasJustHitKeepsHoldingOnItsPick()
    {
        var a = Ship("a", 1, 0, range: 1000);
        var (world, poses) = WorldWithPoses(a, OneShotShooter("s", 2, 900));
        Place(poses, a.Object, 400);
        world.Step(CombatWorld.Tick);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.MoveTo); // beyond its tether: going back
        StepUntilHit(world, a.Object);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight,
                    X = 900,
                    Y = 0,
                    Z = 0,
                }
            ); // the hit moved its tether point to where it stands
    }

    [TestMethod]
    public void AHitCountsForLessThanOneSecond()
    {
        foreach (var (wait, holds) in new[] { (0.98, true), (1.0, false) })
        {
            var a = Ship("a", 1, 0, range: 1000);
            var (world, poses) = WorldWithPoses(a, OneShotShooter("s", 2, 900));
            Place(poses, a.Object, 400);
            StepUntilHit(world, a.Object);
            world.Step(wait - CombatWorld.Tick); // in one step, as a long frame would
            Place(poses, a.Object, 800); // beyond 300 units of the tether point the hit set
            world.Step(CombatWorld.Tick); // the tick `wait` seconds after the hit
            world.State(a.Object)!.Intent.Kind.Should().Be(holds ? MoveKind.Dogfight : MoveKind.MoveTo, $"{wait}");
            if (!holds)
            {
                world.State(a.Object)!.Intent.X.Should().BeApproximately(400f, 0.01f, $"{wait}");
            }
        }
    }

    [TestMethod]
    public void AHitOnATeammateWithin400UnitsOnXAndZMovesTheTetherPoint()
    {
        foreach (
            var (team, x, z, moves) in new[]
            {
                (1, 800f, 0f, true),
                (1, 800f, 400f, true),
                (1, 801f, 0f, false),
                (1, 800f, 401f, false),
                (3, 800f, 0f, false),
            }
        )
        {
            var a = Ship("a", 1, 0, range: 1000);
            var other = new Spec { Object = Placed("o", team, x, z), Profile = Profile() };
            var (world, poses) = WorldWithPoses(a, other, OneShotShooter("s", 2, 1300));
            Place(poses, a.Object, 400); // the shooter picks the other unit, the nearer one
            StepUntilHit(world, other.Object);
            world
                .State(a.Object)!
                .Intent.Kind.Should()
                .Be(moves ? MoveKind.Dogfight : MoveKind.MoveTo, $"{team} {x} {z}");
        }
    }

    [TestMethod]
    public void AHitThatDoomsATeammateNearbyMovesTheTetherPointWhileItIsDying()
    {
        var a = Ship("a", 1, 0, range: 1000);
        // no shields and no hull percent: the shot's roll of 0 lands a critical hit
        var other = new Spec { Object = Placed("o", 1, 800), Profile = Profile(maxHealth: 0, hull: 0) };
        var (world, poses) = WorldWithPoses(a, other, OneShotShooter("s", 2, 1300));
        Place(poses, a.Object, 400); // the shooter picks the other unit, the nearer one
        StepUntilHit(world, other.Object);
        world.Step(CombatWorld.Tick);
        world.State(other.Object)!.Dying.Should().BeTrue(); // doomed by the hit, still in the world
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight,
                    X = 1300,
                    Y = 0,
                    Z = 0,
                }
            ); // the hit on the dying teammate moved the tether point to where a stands, so a holds on the shooter
    }

    [TestMethod]
    public void AYellowShipThatWasHitKeepsItsTetherPoint()
    {
        var a = Ship("a", 1, 0, range: 1000);
        var (world, poses) = WorldWithPoses(a, OneShotShooter("s", 2, 900));
        world.State(a.Object)!.Alert = AlertStance.Yellow;
        Place(poses, a.Object, 400);
        StepUntilHit(world, a.Object);
        world.Step(1.0);
        world.State(a.Object)!.Alert = AlertStance.Red;
        world.Step(CombatWorld.Tick);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.MoveTo,
                    X = 0,
                    Z = 0,
                }
            );
    }

    [TestMethod]
    public void ARedUnitThatCannotAttackFiresButGetsNoOrderAndNeverMoves()
    {
        var a = Ship("a", 1, 0, canAttack: false);
        var world = World(a, Target("t", 2, 50));
        Fired(world.Step(0.02), "a").Should().Be(1);
        world.State(a.Object)!.Order.Should().BeNull();
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None);
    }

    [TestMethod]
    public void ARedUnitHitFromBeyondItsRadiusDoesNotMoveTowardTheAttacker()
    {
        var a = Ship("a", 1, 0, range: 100);
        var shooter = new Spec
        {
            Object = Placed("s", 2, 150),
            Profile = Profile(new[] { Weapon(range: 200) }),
            Mobile = false,
        };
        var world = World(a, shooter);
        var events = world.Step(1.2); // the beam lands after its life of one second
        events.OfType<ShotLanded>().Count(e => e.Shot.Target.Unit == a.Object).Should().Be(1);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None); // no team of the sandbox is an AI team
    }

    [TestMethod]
    public void AYellowUnitFiresAtTheNearestHostileUnitInRangeAndNeverMoves()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("far", 2, 70), Target("near", 3, 30));
        world.State(a.Object)!.Alert = AlertStance.Yellow;
        Aimed(world.Step(0.02), "a").Should().Be("near");
        world.State(a.Object)!.Order.Should().BeNull();
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None);
    }

    [TestMethod]
    public void AGreenUnitFiresAtNothingUntilItIsOrderedToAttack()
    {
        var a = Ship("a", 1, 0, green: true);
        var t = Target("t", 2, 50);
        var world = World(a, t);
        Fired(world.Step(2), "a").Should().Be(0);
        world.Attack(a.Object, t.Object);
        Aimed(world.Step(0.02), "a").Should().Be("t");
    }

    [TestMethod]
    public void AGreenUnitOrderedToAttackAFarTargetFiresAtNothingElse()
    {
        var a = Ship("a", 1, 0, green: true);
        var far = Target("far", 2, 1000);
        var world = World(a, far, Target("near", 3, 30));
        world.Attack(a.Object, far.Object);
        Fired(world.Step(2), "a").Should().Be(0);
    }

    [TestMethod]
    public void ARedUnitWithAMoveOrderKeepsItEvenWhenItsFirstStepTurnsInPlace()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("t", 2, 70));
        world.Move(a.Object, -500, 0); // the position stays while the ship turns, so the unit looks stopped
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.None); // no closing on the hostile; the player's move is the sandbox's
        world.State(a.Object)!.AutoMove.Should().BeFalse();
    }

    [TestMethod]
    public void AMoveOrderReplacedByAnAttackOrderLeavesTheUnitIdleOnceTheTargetIsDestroyed()
    {
        var a = Ship("a", 1, 0);
        var far = Target("far", 2, 1000);
        var near = Target("near", 3, 70);
        var world = World(a, far, near);
        world.Move(a.Object, -500, 0);
        world.Attack(a.Object, far.Object);
        world.State(far.Object)!.Destroyed = true;
        world.Step(0.02);
        world.State(a.Object)!.Target!.Unit.Label.Should().Be("near");
    }

    [TestMethod]
    public void AMoveOrderLostToDestroyedEnginesDoesNotKeepTheRepairedUnitBusy()
    {
        var a = new Spec
        {
            Object = Placed("a", 1, 0),
            Profile = Profile(new[] { Weapon(range: 100) }, systems: new[] { Sys("Engines") }),
        };
        var t = Target("t", 2, 70);
        var world = World(a, t);
        var engines = world.State(a.Object)!.Systems["Engines"];
        world.Move(a.Object, -500, 0);
        world.State(a.Object)!.DestroySystem("Engines");
        world.Step(0.02);
        engines.HitPoints = engines.Max;
        world.State(a.Object)!.RestoreSystem("Engines");
        world.Step(0.02);
        world.State(a.Object)!.PlayerMove.Should().BeNull();
        // idle again, it returns to its tether point, the lost move's destination, beyond 300 units of it
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.MoveTo,
                    X = -500,
                    Y = world.Band.Middle,
                    Z = 0,
                }
            );
    }

    [TestMethod]
    public void AMoveOrderEndsOnArrivalAndTheUnitIsIdleAgain()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 70);
        var (world, poses) = WorldWithPoses(a, t);
        world.Move(a.Object, 10, 0);
        Place(poses, a.Object, 10);
        world.Step(0.02);
        world
            .State(a.Object)!
            .Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight,
                    X = 70,
                    Y = 0,
                    Z = 0,
                }
            );
    }

    [TestMethod]
    public void ARedUnitSwitchedToYellowKeepsItsReturnToTheTetherAndFiresOnlyWithinTheRadius()
    {
        var a = Ship("a", 1, 0, range: 100);
        var hostile = Target("s", 2, 550);
        var (world, poses) = WorldWithPoses(a, hostile);
        Place(poses, a.Object, 400); // beyond its tether, the hostile beyond its radius
        world.Step(1.2);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.MoveTo);
        world.State(a.Object)!.Alert = AlertStance.Yellow;
        var events = world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.MoveTo);
        Fired(events, "a").Should().Be(0);
    }

    [TestMethod]
    public void ARedUnitSwitchedToYellowStopsClosingOnItsPick()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("t", 2, 70));
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().Be(MoveKind.Dogfight);
        world.State(a.Object)!.Alert = AlertStance.Yellow;
        world.Step(0.02);
        world.State(a.Object)!.Intent.Kind.Should().NotBe(MoveKind.Dogfight);
    }

    [TestMethod]
    public void ARedUnitSwitchedToGreenFiresAtNothingItWasNotOrderedToAttack()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("t", 2, 70));
        world.Step(0.02);
        world.State(a.Object)!.Alert = AlertStance.Green;
        Fired(world.Step(2), "a").Should().Be(0);
    }

    [TestMethod]
    public void APlayersAttackOrderStaysWhenTheAlertChanges()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 70);
        var world = World(a, t);
        world.Attack(a.Object, t.Object);
        world.State(a.Object)!.Alert = AlertStance.Green;
        Aimed(world.Step(0.02), "a").Should().Be("t");
    }

    [TestMethod]
    public void AYellowUnitKeepsItsHeldTargetWhileANearerOneEntersTheRadius()
    {
        var a = Ship("a", 1, 0);
        var incomer = Target("near", 3, 300);
        var (world, poses) = WorldWithPoses(a, Target("held", 2, 60), incomer);
        world.State(a.Object)!.Alert = AlertStance.Yellow;
        world.Step(0.02);
        Place(poses, incomer.Object, 10);
        Targets(world.Step(2), "a").Should().Equal(new[] { "held" });
    }

    [TestMethod]
    public void AnOrderedUnitKeepsItsHeldFallbackWhileANearerOneEntersTheRadius()
    {
        var a = Ship("a", 1, 0);
        var far = Target("far", 4, 1000);
        var incomer = Target("near", 3, 300);
        var (world, poses) = WorldWithPoses(a, far, Target("held", 2, 60), incomer);
        world.Attack(a.Object, far.Object);
        world.Step(0.02);
        Place(poses, incomer.Object, 10);
        Targets(world.Step(2), "a").Should().Equal(new[] { "held" });
    }

    [TestMethod]
    public void ARedUnitWhosePickTurnsDerelictFiresAtAndClosesOnAnotherHostileNextTick()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("first", 2, 20), Target("second", 3, 60));
        Aimed(world.Step(0.02), "a").Should().Be("first");
        world.Units.First(u => u.Unit.Label == "first").Derelict = true;
        world.Step(0.02);
        world.State(a.Object)!.Target!.Unit.Label.Should().Be("second");
        world.State(a.Object)!.Intent.X.Should().Be(60);
        Aimed(world.Step(2), "a").Should().Be("second");
    }

    [TestMethod]
    public void ARedUnitKeepsAPickThatStaysValidAndDropsOneThatLeavesTheRadius()
    {
        var a = Ship("a", 1, 0);
        var incomer = Target("near", 3, 300);
        var (world, poses) = WorldWithPoses(a, Target("held", 2, 60), incomer);
        world.Step(0.02);
        Place(poses, incomer.Object, 10);
        Targets(world.Step(2), "a").Should().Equal(new[] { "held" });
        Place(poses, incomer.Object, 70);
        var held = world.Units.First(u => u.Unit.Label == "held");
        Place(poses, held.Unit, 500);
        Targets(world.Step(2), "a").Should().Equal(new[] { "near" });
        world.State(a.Object)!.Intent.X.Should().Be(70);
    }

    [TestMethod]
    public void APlayersAttackOrderGivenOnADerelictKeepsItAndTheUnitKeepsFiring()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 20);
        var world = World(a, t, Target("other", 3, 40));
        world.State(t.Object)!.Derelict = true;
        world.Attack(a.Object, t.Object);
        Aimed(world.Step(0.02), "a").Should().Be("t");
        world.State(a.Object)!.Order.Should().BeSameAs(world.State(t.Object));
    }

    [TestMethod]
    public void APlayersAttackOrderOnALiveUnitDropsItWhenItTurnsDerelictAndTheUnitFiresAtItsOwnPick()
    {
        var a = Ship("a", 1, 0);
        var t = Target("t", 2, 20);
        var world = World(a, t, Target("other", 3, 40));
        world.Attack(a.Object, t.Object);
        world.State(t.Object)!.Derelict = true;
        Aimed(world.Step(0.02), "a").Should().Be("other");
        world.State(a.Object)!.Order.Should().BeNull();
    }

    [TestMethod]
    public void ADerelictUnitIsNeverPicked()
    {
        var a = Ship("a", 1, 0);
        var world = World(a, Target("derelict", 2, 20), Target("live", 3, 60));
        world.Units.First(u => u.Unit.Label == "derelict").Derelict = true;
        Aimed(world.Step(0.02), "a").Should().Be("live");
    }

    [TestMethod]
    public void AUnitWithOnlyADerelictInRangeFiresAtNothing()
    {
        var world = World(Ship("a", 1, 0), Target("derelict", 2, 20));
        world.Units.First(u => u.Unit.Label == "derelict").Derelict = true;
        Fired(world.Step(2), "a").Should().Be(0);
    }
}
