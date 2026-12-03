using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The push-out of the world's post-simulate pass (0x4644b0): a ship that is not derelict and not dying (a coasting
// ship included) that overlaps an asteroid field or a planet is moved straight out in the plane. Ships have a model radius of 10, drive at 10 units/s facing +Z, and
// start at the origin; an obstacle of radius 100 at (0, 0, 200) has its edge at z = 90 for them (100 + 10 less 200).
[TestClass]
public class PushOutTests
{
    static readonly Obstacle Field = new(new Vector3(0, 0, 200), 100);

    sealed class Rig
    {
        public required CombatWorld World { get; init; }
        public required UnitPoses Poses { get; init; }
        public required PlacedObject Unit { get; init; }

        public Vector3 At => Poses.Pose(Unit).Position;

        public UnitCombatState State => World.State(Unit)!;

        public void Tick(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                World.Step(CombatWorld.Tick);
            }
        }
    }

    // One ship at `at`, with the given obstacles; `start` makes it coast (engines destroyed) or a derelict.
    static Rig Build(Vector3 at, StartingState? start = null, double tooClose = 25, params Obstacle[] obstacles)
    {
        var unit = Placed("s", 1, at.X, at.Z) with { Position = at, Start = start };
        var poses = new UnitPoses(new[] { unit });
        var motion = FlightFixtures.Cruiser(at, 0, impulse: 20, tooClose: tooClose);
        var combat = new CombatUnit
        {
            Unit = unit,
            Profile = Profile(systems: [Sys("Engines")]),
            DefinitionName = "s.odf",
            Radius = 0,
            ModelRadius = 10,
            Mobile = true,
            Motion = motion,
        };
        var world = new CombatWorld(poses, [combat], 1, () => 0, (_, _, pose) => pose.Position, recordHistory: true)
        {
            Obstacles = obstacles,
        };

        return new Rig
        {
            World = world,
            Poses = poses,
            Unit = unit,
        };
    }

    static Rig Build(params Obstacle[] obstacles) => Build(Vector3.Zero, null, 25, obstacles);

    [TestMethod]
    public void AShipOrderedToAPointInsideAFieldWithinTooCloseToTurnOfTheEdgeEndsAtTheEdgeWithItsOrderEnded()
    {
        var rig = Build(Vector3.Zero, null, 25, Field);
        rig.World.Move(rig.Unit, 0, 100); // 10 inside the edge at z = 90
        rig.Tick(600);
        rig.State.PlayerMove.Should().BeNull();
        rig.At.Z.Should().BeApproximately(90f, 1e-3f);
        rig.At.X.Should().BeApproximately(0f, 1e-3f);
        (rig.State.Speed < 10).Should().BeTrue("slower than half the impulse speed, as the arrival test asks");
    }

    [TestMethod]
    public void AShipOrderedDeeperInsideAFieldRestsAtTheEdgeWithItsOrderOpenAndDoesNotMoveBackAndForth()
    {
        var rig = Build(Field);
        rig.World.Move(rig.Unit, 0, 150); // 60 inside the edge, farther than tooCloseToTurn
        rig.Tick(500); // 10 s: it has reached the edge
        var rests = new List<float>();
        for (var i = 0; i < 200; i++)
        {
            rig.Tick();
            rests.Add(rig.At.Z);
        }

        rig.State.PlayerMove.Should().NotBeNull();
        rests.All(z => System.Math.Abs(z - 90) < 1e-3).Should().BeTrue($"z ranged {rests.Min()}..{rests.Max()}");
    }

    [TestMethod]
    public void AShipOrderedToAPointInsideAPlanetEndsAtItsEdgeTheSameWay()
    {
        var planet = new Obstacle(new Vector3(0, 0, 150), 40); // edge at 150 - 50 = 100
        var near = Build(planet);
        near.World.Move(near.Unit, 0, 110); // 10 inside
        near.Tick(700);
        near.State.PlayerMove.Should().BeNull();
        near.At.Z.Should().BeApproximately(100f, 1e-3f);

        var deep = Build(planet);
        deep.World.Move(deep.Unit, 0, 150); // at the center, 50 inside
        deep.Tick(700);
        deep.State.PlayerMove.Should().NotBeNull();
        deep.At.Z.Should().BeApproximately(100f, 1e-3f);
    }

    [TestMethod]
    public void ThePushIsStraightOutInThePlaneAndTheShipKeepsItsHeight()
    {
        var rig = Build(new Vector3(60, 7, 0), null, 25, new Obstacle(new Vector3(0, 0, 0), 100)); // 60 from the center, ring 110
        rig.Tick();
        rig.At.Y.Should().BeApproximately(7f, 1e-4f);
        System.MathF.Sqrt(rig.At.X * rig.At.X + rig.At.Z * rig.At.Z).Should().BeApproximately(110f, 0.01f); // on the ring...
        rig.At.Z.Should().BeApproximately(0f, 0.01f); // ...straight out along +X from the center
    }

    [TestMethod]
    public void TheObstacleRadiusIsTheInputThatSetsWhereTheShipRests()
    {
        foreach (var radius in new[] { 50f, 100f, 300f })
        {
            var rig = Build(Vector3.Zero, null, 25, new Obstacle(new Vector3(0, 0, 400), radius));
            rig.World.Move(rig.Unit, 0, 400);
            // long enough to reach the ring and settle there (travel at the speed of 20 with a margin, and 8 s more), and
            // short of 12 s without progress at the ring, which would plan the ship's path again
            rig.Tick((int)(50 * ((400 - radius - 10) / 20 * 1.3 + 8)));
            rig.At.Z.Should().BeApproximately(400 - radius - 10, 1e-3f, $"radius {radius}");
        }
    }

    [TestMethod]
    public void ACoastingShipWithDestroyedEnginesIsPushedOutOfAFieldLikeAnyOther()
    {
        var coasting = Build(
            Vector3.Zero,
            new StartingState { DestroyedSystems = ["Engines"], Velocity = new Vector3(0, 0, 10) },
            25,
            new Obstacle(new Vector3(0, 0, 30), 10) // edge at z = 10; the coast would reach 25
        );
        coasting.Tick(500);
        (coasting.At.Z <= 10 + 1e-3).Should().BeTrue($"coasting ship rests at {coasting.At.Z}");
        (coasting.At.Z > 5).Should().BeTrue($"coasting ship rests at {coasting.At.Z}");
    }

    [TestMethod]
    public void ADyingShipEntersAFieldUnhindered()
    {
        var dying = Build(new Vector3(0, 0, 25), null, 25, new Obstacle(new Vector3(0, 0, 30), 10));
        dying.State.Dying = true;
        dying.State.DyingRemaining = 1000;
        dying.Tick(3);
        dying.At.Z.Should().BeApproximately(25f, 1e-4f);
    }

    [TestMethod]
    public void ADerelictShipEntersAFieldUnhindered()
    {
        var derelict = Build(
            Vector3.Zero,
            new StartingState { Crew = 0, Velocity = new Vector3(0, 0, 10) },
            25,
            new Obstacle(new Vector3(0, 0, 30), 10)
        );
        derelict.Tick(500);
        (derelict.At.Z > 20).Should().BeTrue($"derelict ship rests at {derelict.At.Z}");
    }

    [TestMethod]
    public void APushOutLeavesTheVelocityAsItWas()
    {
        // two ships fly the same order, one into a field: they stay together until the field's edge pushes one back, and in
        // that tick the physics step has run before the push, so the push leaves the velocity the free ship has
        var free = Build();
        var pushed = Build(Field);
        foreach (var rig in new[] { free, pushed })
        {
            rig.World.Move(rig.Unit, 0, 150);
        }

        var tick = 0;
        while (pushed.At.Z >= free.At.Z && tick++ < 2000)
        {
            free.Tick();
            pushed.Tick();
        }

        (tick < 2000).Should().BeTrue("the field's edge pushed the ship");
        pushed.At.Z.Should().BeApproximately(90f, 1e-3f);
        pushed.State.Velocity.Should().Be(free.State.Velocity);
        pushed.State.Speed.Should().Be(free.State.Speed);
        (pushed.State.Speed > 9).Should().BeTrue();
    }

    [TestMethod]
    public void AShipWhoseCenterIsTheObstacleCenterInThePlaneIsNotMovedAndNothingIsReported()
    {
        var rig = Build(new Vector3(0, 5, 200), null, 25, Field);
        using var log = new CapturedLog();
        rig.Tick(3);
        rig.At.Should().Be(new Vector3(0, 5, 200));
        log.Lines.Count.Should().Be(0, log.Text);
    }

    [TestMethod]
    public void AShipFarFromEveryObstacleDrivesOnUntouched()
    {
        var rig = Build(new Obstacle(new Vector3(500, 0, 500), 30));
        rig.World.Move(rig.Unit, 0, 100);
        rig.Tick(100);
        (rig.At.Z > 5 && rig.At.Z < 50).Should().BeTrue($"z {rig.At.Z}");
        rig.State.PlayerMove.Should().NotBeNull();
    }

    // Two fields of radius 100 that overlap: their centers 100 apart on X, so each one's edge for a ship of radius 10
    // passes the other's center.
    static readonly Obstacle[] Overlapping = [new(new Vector3(-50, 0, 200), 100), new(new Vector3(50, 0, 200), 100)];

    // The positions of the ship over `count` ticks.
    static List<Vector3> Track(Rig rig, int count)
    {
        var at = new List<Vector3>();
        for (var i = 0; i < count; i++)
        {
            rig.Tick();
            at.Add(rig.At);
        }

        return at;
    }

    static bool Outside(Vector3 at, Obstacle o) =>
        Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(o.Center.X, o.Center.Z)) >= o.Radius + 10 - 1e-3f;

    // Every position of the track within 1e-3 of the first in the plane (float rounding of the two pushes, as for one field);
    // the height may still creep as the ship climbs toward its goal.
    static bool Rests(List<Vector3> at) =>
        at.All(p => Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(at[0].X, at[0].Z)) < 1e-3);

    [TestMethod]
    public void AShipHoldingInsideTwoOverlappingFieldsIsMovedOutOfBothAndComesToRest()
    {
        // pushed out at once, farther than tooCloseToTurn from its spot, it drives back toward the spot along the fields'
        // edges to the point where they meet (0, 101.98) and stays there
        var rig = Build(new Vector3(5, 0, 190), null, 25, Overlapping);
        rig.Tick();
        Overlapping.All(o => Outside(rig.At, o)).Should().BeTrue($"the ship is at {rig.At}");
        rig.Tick(1500);
        var at = Track(rig, 250);
        Overlapping.All(o => Outside(at[0], o)).Should().BeTrue($"the ship rests at {at[0]}");
        Rests(at).Should().BeTrue($"the ship moved: {string.Join(" ", at.Distinct().Take(4))}");
    }

    [TestMethod]
    public void AShipOrderedIntoTheOverlapOfTwoFieldsRestsOutsideBothAndDoesNotMoveBackAndForth()
    {
        var rig = Build(new Vector3(0, 0, 0), null, 25, Overlapping);
        rig.World.Move(rig.Unit, 0, 200); // the middle of the overlap
        rig.Tick(1000); // 20 s: it has reached the fields
        var at = Track(rig, 250);
        rig.State.PlayerMove.Should().NotBeNull();
        Overlapping.All(o => Outside(at[0], o)).Should().BeTrue($"the ship rests at {at[0]}");
        Rests(at).Should().BeTrue($"the ship moved: {string.Join(" ", at.Distinct().Take(4))}");
    }

    [TestMethod]
    public void AShipInsideAFieldRecordsPushOutWithItsPositionAndAShipFlyingFreelyRecordsNoChangeForItsMotion()
    {
        var free = Build(Vector3.Zero, null, 25);
        free.World.Move(free.Unit, 0, 50);
        free.Tick(10);
        string[] motion = ["pos", "vel", "pitch", "yaw", "roll"];
        free.World.History!.ChangesOf("s-1")
            .Where(c =>
                c.Kind is ChangeKind.Pull or ChangeKind.PushOut or ChangeKind.Separation
                || (c.Kind != ChangeKind.Enter && c.Fields.Any(f => motion.Contains(f.Field)))
            )
            .Should()
            .BeEmpty();

        var inside = Build(new Vector3(0, 0, 100), null, 25, Field);
        inside.Tick();
        var change = inside.World.History!.ChangesOf("s-1").Single(c => c.Kind == ChangeKind.PushOut);

        change.Cause.Should().Be(new Cause(CauseRoot.PushOut));
        change.Fields.Select(f => f.Field).Should().Contain("pos");
        change.Fields.Single(f => f.Field == "pos").Old.Should().NotBe(change.Fields.Single(f => f.Field == "pos").New);
    }

    [TestMethod]
    public void APushOutThatLandsAShipOnItsMoveGoalRecordsTheMoveClearedInTheSameChange()
    {
        var rig = Build(Vector3.Zero, null, 25, Field);
        rig.World.Move(rig.Unit, 0, 100);
        rig.Tick(600);

        var ended = rig
            .World.History!.ChangesOf("s-1")
            .Where(c => c.Kind == ChangeKind.PushOut)
            .Single(c => c.Fields.Any(f => f.Field == "move"));

        ended.Fields.Single(f => f.Field == "move").Should().Be(new FieldChange("move", "0,100", "none"));
        ended.Fields.Select(f => f.Field).Should().Contain("pos");
    }

    [TestMethod]
    public void APushOutThatEndsAMoveRecordsTheSameHistoryNarrowedAsWithEveryFieldCompared()
    {
        UnitHistoryRuleTests.SameBothWays(
            () =>
            {
                var rig = Build(Vector3.Zero, null, 25, Field);
                rig.World.Move(rig.Unit, 0, 100);
                return rig.World;
            },
            world =>
            {
                for (var i = 0; i < 600; i++)
                {
                    world.Step(CombatWorld.Tick);
                }
            },
            ChangeKind.PushOut
        );
    }
}
