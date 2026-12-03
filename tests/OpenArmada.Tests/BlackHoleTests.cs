using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The black hole of the combat world: its pull on ships without thrust (0x450a80), the push-out of ships with thrust
// from its ring (0x4644b0), and its event horizon (0x44da40, 0x450a40). Ships have a model radius of 10 and an
// impulse speed of 10; the world ticks of 0.02 s.
[TestClass]
public class BlackHoleTests
{
    static readonly StartingState NoEngines = new() { DestroyedSystems = ["Engines"] };
    static readonly StartingState NoCrew = new() { Crew = 0 };

    sealed class Rig
    {
        public required CombatWorld World { get; init; }
        public required UnitPoses Poses { get; init; }
        public required IReadOnlyList<PlacedObject> Units { get; init; }

        public PlacedObject Unit => Units[0];

        public Vector3 At => Poses.Pose(Unit).Position;

        public UnitCombatState State => World.State(Unit)!;

        public List<CombatEvent> Events { get; } = [];

        public void Tick(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                Events.AddRange(World.Step(CombatWorld.Tick));
            }
        }
    }

    static BlackHole Hole(
        Vector3 center,
        float gravityRadius = 100,
        float eventRadius = 5,
        float force = 0.5f,
        float rotation = 0.02f
    ) =>
        new()
        {
            Object = Placed("hole", 0, center.X, center.Z),
            Center = center,
            GravityRadius = gravityRadius,
            EventRadius = eventRadius,
            GravityForce = force,
            Rotation = rotation,
        };

    static FlightModel Motion(Vector3 at) => FlightFixtures.Cruiser(at);

    // The first unit is a ship at `at` (starting as `start`); `others` are placed too: a station when its Mobile flag is
    // false. Units without a motion take their pose from the poses, so they stand where they are placed.
    static Rig Build(
        Vector3 at,
        StartingState? start,
        BlackHole[] holes,
        Sod? model = null,
        params (Vector3 At, bool Mobile)[] others
    )
    {
        var units = new List<PlacedObject>();
        var combat = new List<CombatUnit>();
        void Add(Vector3 position, bool mobile, StartingState? s, Sod? m)
        {
            var unit = Placed($"u{units.Count}", 1, position.X, position.Z) with { Position = position, Start = s };
            units.Add(unit);
            combat.Add(
                new CombatUnit
                {
                    Unit = unit,
                    Profile = Profile(systems: [Sys("Engines")]),
                    DefinitionName = "u.odf",
                    Radius = 0,
                    ModelRadius = 10,
                    Mobile = mobile,
                    Motion = mobile ? Motion(position) : null,
                    Model = m,
                }
            );
        }

        Add(at, true, start, model);
        foreach (var (position, mobile) in others)
        {
            Add(position, mobile, null, null);
        }

        var poses = new UnitPoses(units);
        var world = new CombatWorld(
            poses,
            combat,
            1,
            new Random(7).NextDouble,
            (_, _, pose) => pose.Position,
            recordHistory: true
        )
        {
            BlackHoles = holes,
        };

        return new Rig
        {
            World = world,
            Poses = poses,
            Units = units,
        };
    }

    static Rig Build(Vector3 at, StartingState? start, params BlackHole[] holes) => Build(at, start, holes, null);

    [TestMethod]
    public void AShipWithDestroyedEnginesInsideTheGravityRadiusIsPulledToTheCenterFromRest()
    {
        // F = 0.5 x 100^2 / 50^2 = 2; the change of one tick is 2 x 0.02 toward the center
        var rig = Build(new Vector3(0, 0, 50), NoEngines, Hole(Vector3.Zero));
        rig.Tick();
        rig.State.Velocity.X.Should().BeApproximately(0f, 1e-6f);
        rig.State.Velocity.Y.Should().BeApproximately(0f, 1e-6f);
        rig.State.Velocity.Z.Should().BeApproximately(-0.04f, 1e-6f);
    }

    [TestMethod]
    public void ThePullPointsAlongTheThreeDimensionalDirectionToTheCenter()
    {
        // the ship is 30 beside and 40 above the center: d = 50, F = 2, the direction (-0.6, -0.8, 0)
        var rig = Build(new Vector3(30, 40, 0), NoEngines, Hole(Vector3.Zero));
        rig.Tick();
        rig.State.Velocity.X.Should().BeApproximately(-0.024f, 1e-6f);
        rig.State.Velocity.Y.Should().BeApproximately(-0.032f, 1e-6f);
    }

    [TestMethod]
    public void AShipOutsideTheGravityRadiusIsNotPulled()
    {
        var rig = Build(new Vector3(0, 0, 100.5f), NoEngines, Hole(Vector3.Zero));
        rig.Tick(5);
        rig.State.Velocity.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    public void ADerelictShipIsPulledToo()
    {
        var rig = Build(new Vector3(0, 0, 50), NoCrew, Hole(Vector3.Zero));
        rig.Tick();
        rig.State.Velocity.Z.Should().BeApproximately(-0.04f, 1e-6f);
    }

    [TestMethod]
    public void AShipWithThrustIsNotPulled()
    {
        var rig = Build(new Vector3(0, 0, 50), null, Hole(Vector3.Zero));
        rig.Tick(50);
        rig.At.Should().Be(new Vector3(0, 0, 50));
        rig.State.Velocity.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    public void AShipFallsToTheCenterAndItsSpeedNeverExceedsTheImpulseSpeed()
    {
        // a strong hole: F = 450 at the edge of its 100 radius, so one tick adds far more than the cap
        var rig = Build(new Vector3(0, 0, 60), NoEngines, Hole(Vector3.Zero, force: 450, eventRadius: 0));
        var fastest = 0.0;
        for (var i = 0; i < 100; i++)
        {
            rig.Tick();
            fastest = Math.Max(fastest, rig.State.Speed);
        }

        fastest.Should().BeApproximately(10.0, 1e-4);
        (rig.At.Z < 60).Should().BeTrue($"the ship is at {rig.At.Z}");
    }

    [TestMethod]
    public void TheCurveOfAShipPassingTheHoleBendsTowardIt()
    {
        // coasts along +X at 5, 40 beside the hole's line: the pull gives it a velocity toward the hole (-Z)
        var rig = Build(
            new Vector3(-30, 0, 40),
            new StartingState { DestroyedSystems = ["Engines"], Velocity = new Vector3(5, 0, 0) },
            Hole(new Vector3(0, 0, 0), eventRadius: 0)
        );
        rig.Tick(25);
        (rig.State.Velocity.Z < 0).Should().BeTrue($"velocity {rig.State.Velocity}");
        (rig.At.Z < 40).Should().BeTrue($"at {rig.At}");
    }

    [TestMethod]
    public void TwoHolesPullsAdd()
    {
        // each pull is F = 2 at 50: one along +X from the origin, one along +Z
        var rig = Build(
            Vector3.Zero,
            NoEngines,
            Hole(new Vector3(50, 0, 0), eventRadius: 0),
            Hole(new Vector3(0, 0, 50), eventRadius: 0)
        );
        rig.Tick();
        rig.State.Velocity.X.Should().BeApproximately(0.04f, 1e-6f);
        rig.State.Velocity.Z.Should().BeApproximately(0.04f, 1e-6f);
    }

    [TestMethod]
    public void ADyingShipWithDestroyedEnginesIsPulledAndNotSwallowed()
    {
        var rig = Build(new Vector3(0, 0, 3), NoEngines, Hole(Vector3.Zero)); // inside the event radius of 5
        rig.State.Dying = true;
        rig.State.DyingRemaining = 1000;
        rig.Tick(3);
        (rig.State.Velocity.Z < 0).Should().BeTrue($"velocity {rig.State.Velocity}");
        rig.State.Dying.Should().BeTrue();
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(0);
    }

    [TestMethod]
    public void ADyingShipWithWorkingEnginesIsNotPulled()
    {
        // the game's gate (0x450bcc) is engines destroyed or derelict; dying is no part of it
        var rig = Build(new Vector3(0, 0, 50), null, Hole(Vector3.Zero));
        rig.State.Dying = true;
        rig.State.DyingRemaining = 1000;
        rig.Tick(5);
        rig.State.Velocity.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    public void ADyingDerelictShipIsPulled()
    {
        var rig = Build(new Vector3(0, 0, 50), NoCrew, Hole(Vector3.Zero));
        rig.State.Dying = true;
        rig.State.DyingRemaining = 1000;
        rig.Tick();
        rig.State.Velocity.Z.Should().BeApproximately(-0.04f, 1e-6f);
    }

    [TestMethod]
    public void AHoleWithAnEventRadiusOfZeroSwallowsNothingNotEvenAUnitAtItsCenter()
    {
        var rig = Build(Vector3.Zero, null, Hole(Vector3.Zero, eventRadius: 0, force: 0));
        rig.Tick(3);
        rig.State.Dying.Should().BeFalse();
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(0);
    }

    [TestMethod]
    public void AnExtremeGravityForceOrRadiusKeepsTheVelocityFinite()
    {
        foreach (var hole in new[] { Hole(Vector3.Zero, 1e5f, 0, 1e30f), Hole(Vector3.Zero, 1e30f, 0, 1e30f) })
        {
            var rig = Build(new Vector3(0, 0, 50), NoEngines, hole);
            rig.Tick(3);
            var v = rig.State.Velocity;
            (float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)).Should().BeTrue($"velocity {v}");
            rig.State.Speed.Should().BeApproximately(10f, 1e-3);
        }
    }

    [TestMethod]
    public void AShipAtTheExactCenterGetsAFiniteVelocity()
    {
        foreach (var at in new[] { Vector3.Zero, new Vector3(0, 0, 0.5f) })
        {
            // a dying ship is pulled but never swallowed, so it stays to be read even at the center of a hole whose horizon
            // is 0 wide
            var rig = Build(at, NoEngines, Hole(Vector3.Zero, eventRadius: 0));
            rig.State.Dying = true;
            rig.State.DyingRemaining = 1000;
            rig.Tick(3);
            var v = rig.State.Velocity;
            (float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)).Should().BeTrue($"velocity {v}");
            float.IsFinite(rig.At.X + rig.At.Y + rig.At.Z).Should().BeTrue($"at {rig.At}");
        }
    }

    // A hole 300 along +Z with an event radius of 20: its ring is 30, and a ship of model radius 10 rests 40 from the
    // center, at z = 260. No pull (a force of 0) so only the ring acts.
    static BlackHole Ring() => Hole(new Vector3(0, 0, 300), eventRadius: 20, force: 0);

    [TestMethod]
    public void AShipWithThrustOrderedThroughTheHoleEndsAtTheRingAndIsNeverSwallowed()
    {
        var rig = Build(Vector3.Zero, null, Ring());
        rig.World.Move(rig.Unit, 0, 300);
        for (var i = 0; i < 2000; i++)
        {
            rig.Tick();
            rig.World.State(rig.Unit).Should().NotBeNull($"swallowed at tick {i}");
            rig.State.Dying.Should().BeFalse();
        }

        rig.At.Z.Should().BeApproximately(260f, 1e-3f);
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(0);
    }

    [TestMethod]
    public void TheRingPushIsStraightOutInThePlaneAndKeepsTheHeight()
    {
        var rig = Build(new Vector3(35, 7, 300), null, Ring()); // 35 from the center, inside 40
        rig.Tick();
        rig.At.X.Should().BeApproximately(40f, 1e-3f);
        rig.At.Y.Should().BeApproximately(7f, 1e-4f);
        rig.At.Z.Should().BeApproximately(300f, 1e-3f);
    }

    [TestMethod]
    public void AShipWithDestroyedEnginesOrADerelictOneIsNotPushedOutOfTheRing()
    {
        foreach (var start in new[] { NoEngines, NoCrew })
        {
            var rig = Build(new Vector3(35, 0, 300), start, Ring()); // between the event radius 20 and the ring 40
            rig.Tick(5);
            rig.At.Should().Be(new Vector3(35, 0, 300));
        }
    }

    [TestMethod]
    public void AShipFarFromTheRingIsLeftAlone()
    {
        var rig = Build(new Vector3(60, 0, 300), null, Ring());
        rig.Tick(5);
        rig.At.Should().Be(new Vector3(60, 0, 300));
    }

    // A hole at the origin with an event radius of 20 and no pull.
    static BlackHole Horizon() => Hole(Vector3.Zero, eventRadius: 20, force: 0);

    [TestMethod]
    public void AUnitInsideTheEventRadiusIsSwallowedOnTheFirstTickAndLeavesOnTheNextReportedOnce()
    {
        // ship with thrust, ship without, and a station, all inside 20 in the plane
        var rig = Build(
            new Vector3(5, 0, 0),
            null,
            [Horizon()],
            null,
            (new Vector3(0, 0, 8), true),
            (new Vector3(-10, 0, 0), false)
        );
        rig.World.State(rig.Units[1])!.Begin(NoEngines);
        rig.Tick();
        rig.Units.All(u => rig.World.State(u)!.Dying).Should().BeTrue();
        rig.Units.All(u => rig.World.State(u)!.DyingRemaining <= 0).Should().BeTrue();
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(0);
        rig.Tick();
        rig.Units.All(u => rig.World.State(u) == null).Should().BeTrue();
        rig.Tick(50);
        var gone = rig.Events.OfType<UnitDestroyed>().ToList();
        gone.Count.Should().Be(3);
        gone.All(e => e.Cause == DestroyCause.BlackHole).Should().BeTrue();
        gone.Select(e => e.Unit).ToList().Should().BeEquivalentTo(rig.Units.ToList());
    }

    [TestMethod]
    public void ASwallowedUnitShowsNoSmallExplosionsAndAFireballKillShowsThem()
    {
        var rig = Build(new Vector3(5, 0, 0), null, Horizon());
        rig.Tick(3);
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(1); // it did leave
        rig.Events.OfType<SmallExplosion>().Count().Should().Be(0);

        // the same ship doomed by a hit instead, far from the hole, dies with small explosions and a fireball cause
        var doomed = Build(new Vector3(500, 0, 0), null, Horizon());
        doomed.State.Dying = true;
        doomed.State.DyingRemaining = 1;
        doomed.Tick(60);
        doomed.Events.OfType<SmallExplosion>().Any().Should().BeTrue();
        doomed.Events.OfType<UnitDestroyed>().Single().Cause.Should().Be(DestroyCause.Fireball);
    }

    [TestMethod]
    public void TheEventHorizonIsMeasuredInThePlaneFromTheCenterAndIncludesItsEdge()
    {
        // 1000 above the plane still counts; exactly 20 away counts; 20.5 away does not
        var rig = Build(new Vector3(0, 1000, 20), null, [Horizon()], null, (new Vector3(20.5f, 0, 0), true));
        rig.Tick();
        rig.World.State(rig.Units[0])!.Dying.Should().BeTrue();
        rig.World.State(rig.Units[1])!.Dying.Should().BeFalse();
    }

    [TestMethod]
    public void ADyingUnitIsNotSwallowedAndAHolelessWorldSwallowsNothing()
    {
        var rig = Build(new Vector3(5, 0, 0), null, Horizon());
        rig.State.Dying = true;
        rig.State.DyingRemaining = 1000;
        rig.Tick(5);
        rig.Events.OfType<UnitDestroyed>().Count().Should().Be(0);
        (rig.State.DyingRemaining > 900).Should().BeTrue();

        var free = Build(new Vector3(5, 0, 0), null);
        free.Tick(5);
        free.State.Dying.Should().BeFalse();
    }

    [TestMethod]
    public void ASwallowedUnitWithAModelShattersIntoDebrisWhenItLeaves()
    {
        var model = DebrisTests.Model(DebrisTests.MeshNode("hull", "", 4));
        var rig = Build(new Vector3(5, 0, 0), null, [Horizon()], model);
        rig.Tick();
        rig.World.Debris.Count.Should().Be(0);
        rig.Tick();
        (rig.World.Debris.Count > 0).Should().BeTrue();
    }

    [TestMethod]
    public void ADebrisPieceGetsNoPullFromABlackHole()
    {
        var model = DebrisTests.Model(DebrisTests.MeshNode("hull", "", 4));
        var pulling = Build(new Vector3(5, 0, 0), null, [Hole(Vector3.Zero, eventRadius: 20, force: 450)], model);
        var idle = Build(new Vector3(5, 0, 0), null, [Horizon()], model);
        foreach (var rig in new[] { pulling, idle })
        {
            rig.Tick(10);
        }

        pulling
            .World.Debris.Select(p => p.Position)
            .ToList()
            .Should()
            .Equal(idle.World.Debris.Select(p => p.Position).ToList());
    }

    [TestMethod]
    public void TheModelTurnsAboutTheVerticalAxisAtRotationRadiansPerSecondOfWorldTime()
    {
        var hole = Hole(Vector3.Zero, rotation: 0.5f);
        var turned = Vector3.Transform(Vector3.UnitX, hole.Turn(2)); // one radian
        turned.X.Should().BeApproximately(MathF.Cos(1), 1e-5f);
        turned.Z.Should().BeApproximately(-MathF.Sin(1), 1e-5f);
        turned.Y.Should().BeApproximately(0f, 1e-6f);
        hole.Turn(0).Should().Be(Quaternion.Identity);
        // the same time gives the same turn, however it was reached
        hole.Turn(3.7).Should().Be(hole.Turn(3.7));
        Vector3.Transform(Vector3.UnitY, hole.Turn(123.4)).Y.Should().BeApproximately(1f, 1e-5f);
    }

    [TestMethod]
    public void WithinOneUnitTheForceIsTheGravityForceTimesTheSquaredRadius()
    {
        // d = 0.5 < 1: F = 1e-5 x 100^2 = 0.1, so one tick changes the velocity by 0.002 (the formula with d^2 gives 0.008)
        var rig = Build(new Vector3(0, 0, 0.5f), NoEngines, Hole(Vector3.Zero, eventRadius: 0, force: 1e-5f));
        rig.Tick();
        rig.State.Velocity.Z.Should().BeApproximately(-0.002f, 1e-6f);
    }

    [TestMethod]
    public void ADerelictShipNearABlackHoleRecordsOnePullChangePerTickWithItsVelocityNamingTheHole()
    {
        var rig = Build(new Vector3(0, 0, 50), NoCrew, Hole(Vector3.Zero));
        rig.Tick(2);

        var pulls = rig.World.History!.ChangesOf("u-1").Where(c => c.Kind == ChangeKind.Pull).ToList();

        pulls.Select(c => c.Tick).Should().Equal(1, 2);
        pulls.Select(c => c.Cause).Distinct().Should().Equal(new Cause(CauseRoot.BlackHole, Actor: "black-hole:1"));
        pulls[0].Fields.Single(f => f.Field == "vel").Should().Be(new FieldChange("vel", "0,0,-0", "0,0,-0.04"));
    }

    [TestMethod]
    public void ThePullRecordsTheSameHistoryNarrowedAsWithEveryFieldCompared()
    {
        UnitHistoryRuleTests.SameBothWays(
            () => Build(new Vector3(30, 40, 0), NoCrew, Hole(Vector3.Zero)).World,
            world =>
            {
                for (var i = 0; i < 20; i++)
                {
                    world.Step(CombatWorld.Tick);
                }
            },
            ChangeKind.Pull
        );
    }
}
