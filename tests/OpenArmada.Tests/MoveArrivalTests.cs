using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// A move order's arrival and the hold of an idle ship, with ships pushed through the world's push route. The ship
// flies at an impulse speed of 10 and faces +Z, its tether point is where it starts (the origin). A move order's goal
// lies at the middle of the combat band, 38.5 above the ship.
[TestClass]
public class MoveArrivalTests
{
    sealed record Rig(CombatWorld World, UnitPoses Poses, PlacedObject Unit, UnitCombatState State)
    {
        public Vector3 Position => Poses.Pose(Unit).Position;
    }

    // A ship with a motion of the given tooCloseToTurn, an optional weapon (range 100), an engines system, and other
    // units of the world.
    static Rig Build(
        double tooClose = 25,
        bool weapon = false,
        bool engines = false,
        params (PlacedObject Unit, float Radius)[] others
    )
    {
        var unit = Placed("s", 1, 0);
        var motion = FlightFixtures.Cruiser(unit.Position, 0, tooClose: tooClose);
        var poses = new UnitPoses(new[] { unit }.Concat(others.Select(o => o.Unit)));
        var units = new[]
        {
            new CombatUnit
            {
                Unit = unit,
                Profile = Profile(
                    weapon ? new[] { Weapon(range: 100) } : null,
                    systems: engines ? new[] { Sys("Engines") } : null
                ),
                DefinitionName = "s.odf",
                Radius = 0,
                Mobile = true,
                Motion = motion,
            },
        }.Concat(
            others.Select(o => new CombatUnit
            {
                Unit = o.Unit,
                Profile = Profile(),
                DefinitionName = "o.odf",
                Radius = 0,
                Mobile = false,
            })
        );
        var world = new CombatWorld(poses, units, 1, () => 0, (_, _, pose) => pose.Position);

        return new Rig(world, poses, unit, world.State(unit)!);
    }

    static void Run(Rig rig, double seconds) => rig.World.Step(seconds);

    [TestMethod]
    public void AnUnpushedShipFliesToItsPointAndEndsTheOrderThereNearAndSlow()
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 100);
        Run(rig, 1);
        rig.State.PlayerMove.Should().Be((0f, 100f));
        Run(rig, 59);
        rig.State.PlayerMove.Should().BeNull();
        (Vector3.Distance(rig.Position, new Vector3(0, 38.5f, 100)) < 25).Should().BeTrue($"at {rig.Position}");
        (rig.State.Speed < 5).Should().BeTrue("slower than half the impulse speed");
    }

    [TestMethod]
    public void APushThatLeavesTheShipUnderTooCloseToTurnFromItsPointEndsTheOrderAndTheShipBrakesThere()
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 100);
        Run(rig, 0.02);
        rig.World.Push(rig.Unit, new Vector3(0, 38.5f, 80)); // 20 from the point, 3D
        var stoppedAt = rig.Position;
        rig.State.PlayerMove.Should().BeNull();
        rig.State.Tether.Should().Be(stoppedAt); // its height included
        rig.State.Tether.Y.Should().BeApproximately(38.5f, 0.1f);
        Run(rig, 10);
        (rig.State.Speed < 0.1).Should().BeTrue("it brakes to rest");
        (Vector3.Distance(stoppedAt, rig.Position) < 3).Should().BeTrue("within a few units of where it was pushed");
        rig.State.PlayerMove.Should().BeNull();
    }

    [TestMethod]
    public void APushThatLeavesTheShipExactlyAtTooCloseToTurnOrBeyondLeavesTheOrderOpenAndTheShipFliesOn()
    {
        foreach (var z in new[] { 70f, 60f })
        {
            var rig = Build();
            rig.World.Move(rig.Unit, 0, 100);
            rig.World.Push(rig.Unit, new Vector3(0, 38.5f, z));
            rig.State.PlayerMove.Should().NotBeNull($"push to {z}");
            Run(rig, 1);
            (rig.Position.Z > z + 1).Should().BeTrue($"it flies on from {z}: {rig.Position.Z}");
            rig.State.PlayerMove.Should().NotBeNull();
        }
    }

    [TestMethod]
    public void EachShipsTooCloseToTurnDecidesWhetherAPushEndsItsOrder()
    {
        foreach (var (tooClose, ends) in new[] { (40.0, false), (50.0, true) })
        {
            var rig = Build(tooClose);
            rig.World.Move(rig.Unit, 0, 100);
            rig.World.Push(rig.Unit, new Vector3(0, 38.5f, 55)); // 45 from the point
            (rig.State.PlayerMove == null).Should().Be(ends, $"tooCloseToTurn {tooClose}");
        }
    }

    [TestMethod]
    public void AFastShipPushedNearItsPointKeepsItsOrderUntilItIsBelowHalfItsImpulseSpeed()
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 1000);
        Run(rig, 5);
        (rig.State.Speed > 5).Should().BeTrue("the ship flies faster than half its impulse speed");
        var goal = new Vector3(0, 38.5f, 1000);
        rig.World.Push(rig.Unit, goal - new Vector3(0, 0, 10) - rig.Position); // 10 from the point
        rig.State.PlayerMove.Should().NotBeNull("near but fast: the order stays open (0x428170)");
    }

    [TestMethod]
    public void APushRefreshesThePositionAndVelocityAtOnce()
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 1000);
        Run(rig, 1);
        rig.World.Push(rig.Unit, new Vector3(0, 0, 100));
        rig.State.Position.Should().Be(rig.Position);
        rig.State.Position!.Value.Z.Should().Be(rig.Position.Z);
        (rig.State.Velocity.Z > 5).Should().BeTrue();
    }

    [TestMethod]
    public void AnIdleShipPushedFartherThanTooCloseToTurnFromItsTetherDrivesBackAndEndsTheReturnThere()
    {
        foreach (
            var (name, weapon, alert) in new[]
            {
                ("weaponless", false, AlertStance.Red),
                ("red", true, AlertStance.Red),
                ("yellow", true, AlertStance.Yellow),
                ("green", true, AlertStance.Green),
            }
        )
        {
            var rig = Build(weapon: weapon);
            rig.State.Alert = alert;
            rig.World.Push(rig.Unit, new Vector3(0, 0, 60));
            Run(rig, 40);
            (Vector3.Distance(rig.Position, Vector3.Zero) < 25).Should().BeTrue($"{name}: at {rig.Position}");
            rig.State.Returning.Should().BeFalse(name);
            Run(rig, 20);
            (rig.State.Speed < 0.1).Should().BeTrue(name);
            (Vector3.Distance(rig.Position, Vector3.Zero) < 25).Should().BeTrue($"{name}: at {rig.Position}");
        }
    }

    [TestMethod]
    public void AnIdleShipPushedNearerThanTooCloseToTurnFromItsTetherStaysWhereItWasMoved()
    {
        foreach (
            var (name, weapon, alert) in new[]
            {
                ("weaponless", false, AlertStance.Red),
                ("red", true, AlertStance.Red),
                ("yellow", true, AlertStance.Yellow),
                ("green", true, AlertStance.Green),
            }
        )
        {
            var rig = Build(weapon: weapon);
            rig.State.Alert = alert;
            rig.World.Push(rig.Unit, new Vector3(0, 0, 20));
            Run(rig, 10);
            rig.Position.Z.Should().BeApproximately(20f, 1e-3f, name);
        }
    }

    [TestMethod]
    public void AReturnThatAPushInsideTheRadiusEndsLeavesTheShipThereAsItsNewTetherPoint()
    {
        var rig = Build();
        rig.World.Push(rig.Unit, new Vector3(0, 0, 60));
        Run(rig, 0.5); // starts to turn around
        rig.State.Returning.Should().BeTrue();
        (rig.State.Speed < 5).Should().BeTrue();
        var z = rig.Position.Z;
        rig.World.Push(rig.Unit, new Vector3(0, 3, 12 - z)); // 12 from the tether point, 3 above it
        rig.State.Returning.Should().BeFalse();
        rig.State.Tether.Should().Be(rig.Position);
        var tether = rig.State.Tether;
        Run(rig, 20);
        (rig.State.Speed < 0.1).Should().BeTrue();
        (Vector3.Distance(rig.Position, tether) < 5).Should().BeTrue($"at {rig.Position}, tether {tether}");
    }

    [TestMethod]
    public void AChangeOfStanceDoesNotCancelTheReturn()
    {
        var rig = Build(weapon: true);
        rig.World.Push(rig.Unit, new Vector3(0, 0, 60));
        Run(rig, 1);
        rig.State.Alert = AlertStance.Yellow;
        Run(rig, 1);
        rig.State.Alert = AlertStance.Green;
        Run(rig, 40);
        (Vector3.Distance(rig.Position, Vector3.Zero) < 25).Should().BeTrue($"at {rig.Position}");
        rig.State.Returning.Should().BeFalse();
    }

    [TestMethod]
    public void AnIdleRedShipWithAPickWithin300UnitsOfItsTetherStillClosesOnIt()
    {
        var hostile = Placed("h", 2, 100);
        var rig = Build(weapon: true, others: (hostile, 0f));
        rig.World.Push(rig.Unit, new Vector3(30, 0, 0)); // beyond tooCloseToTurn from the tether point
        Run(rig, 0.02);
        rig.State.Intent.Should()
            .Be(
                new MoveIntent
                {
                    Kind = MoveKind.Dogfight,
                    X = 100,
                    Y = 0,
                    Z = 0,
                }
            );
        rig.State.Returning.Should().BeFalse();
    }

    [TestMethod]
    public void APushOnACoastingShipAndOnAShipWithAnAttackOrderChangesNoOrder()
    {
        var hostile = Placed("h", 2, 500);
        var attacker = Build(weapon: true, others: (hostile, 0f));
        attacker.World.Attack(attacker.Unit, hostile);
        attacker.World.Push(attacker.Unit, new Vector3(0, 0, 5));
        attacker.State.Order!.Unit.Label.Should().Be("h");
        attacker.State.Returning.Should().BeFalse();

        var coaster = Build(engines: true);
        coaster.State.DestroySystem("Engines");
        Run(coaster, 0.02);
        coaster.World.Push(coaster.Unit, new Vector3(0, 0, 5));
        coaster.State.PlayerMove.Should().BeNull();
        coaster.State.Returning.Should().BeFalse();
        coaster.State.Tether.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    public void APushOnADerelictShipChangesNoOrder()
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 100);
        rig.State.Derelict = true;
        rig.World.Push(rig.Unit, new Vector3(0, 0, 80));
        rig.State.PlayerMove.Should().Be((0f, 100f));
        rig.State.Returning.Should().BeFalse();
        rig.State.Tether.Should().Be(new Vector3(0, rig.World.Band.Middle, 100)); // the move order's goal, as the order set it
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void APushWithANonFiniteDisplacementIsReportedAndLeavesTheShipWhereItStands(float bad)
    {
        var rig = Build();
        rig.World.Move(rig.Unit, 0, 100);
        var lines = new System.Collections.Generic.List<string>();
        using (OpenArmada.Diagnostics.Log.Redirect(lines.Add))
        {
            rig.World.Push(rig.Unit, new Vector3(0, 0, bad));
        }

        rig.Position.Should().Be(Vector3.Zero);
        rig.State.PlayerMove.Should().Be((0f, 100f));
        lines.Count.Should().Be(1);
        lines[0].Should().Contain("ERROR");
    }

    [TestMethod]
    public void APushWithTheSameNonFiniteDisplacementAgainIsReportedOnce()
    {
        var rig = Build();
        var lines = new System.Collections.Generic.List<string>();
        using (OpenArmada.Diagnostics.Log.Redirect(lines.Add))
        {
            for (var i = 0; i < 3; i++)
            {
                rig.World.Push(rig.Unit, new Vector3(0, 0, float.NaN));
            }
        }

        lines.Count.Should().Be(1);
    }

    [TestMethod]
    public void TheNonFinitePushesOfTwoUnitsThatShareALabelAreReportedOnceEach()
    {
        // an unlabeled layout object takes its class name as its label, so two units can share one
        var (first, second) = (Placed("fdestroy", 1, 0), Placed("fdestroy", 1, 100));
        CombatUnit Ship(PlacedObject unit) =>
            new()
            {
                Unit = unit,
                Profile = Profile(),
                DefinitionName = "s.odf",
                Radius = 0,
                Mobile = true,
                Motion = FlightFixtures.Cruiser(unit.Position),
            };
        var world = new CombatWorld(
            new UnitPoses(new[] { first, second }),
            new[] { Ship(first), Ship(second) },
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        var lines = new System.Collections.Generic.List<string>();
        using (OpenArmada.Diagnostics.Log.Redirect(lines.Add))
        {
            world.Push(first, new Vector3(0, 0, float.NaN));
            world.Push(second, new Vector3(0, 0, float.NaN));
        }

        lines.Count.Should().Be(2);
    }

    [TestMethod]
    public void AShipThatCoastedAwayFromItsTetherPointDrivesBackOnceItsEnginesAreRepaired()
    {
        var rig = Build(engines: true);
        rig.World.Push(rig.Unit, new Vector3(0, 0, 10));
        rig.State.DestroySystem("Engines");
        Run(rig, 0.02);
        rig.World.Push(rig.Unit, new Vector3(0, 0, 50));
        Run(rig, 2);
        (rig.Position.Z > 50).Should().BeTrue();
        rig.State.Systems["Engines"].HitPoints = rig.State.Systems["Engines"].Max;
        rig.State.RestoreSystem("Engines");
        Run(rig, 40);
        (Vector3.Distance(rig.Position, Vector3.Zero) < 25).Should().BeTrue($"at {rig.Position}");
    }

    [TestMethod]
    public void APushOnAUnitWithoutMotionMovesNothing()
    {
        var unit = Placed("r", 1, 0);
        var poses = new UnitPoses([unit]);
        var world = new CombatWorld(
            poses,
            [
                new CombatUnit
                {
                    Unit = unit,
                    Profile = Profile(),
                    DefinitionName = "r.odf",
                    Radius = 0,
                    Mobile = false,
                },
            ],
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        world.Push(unit, new Vector3(5, 0, 5));
        poses.Pose(unit).Position.Should().Be(Vector3.Zero);
    }
}
