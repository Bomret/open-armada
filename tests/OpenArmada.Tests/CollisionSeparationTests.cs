using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The collision separation of the world's post-simulate pass (0x464910). Ships are spheres of their model radius
// (10 unless a test says otherwise), with a motion that drives at 10 units/s and faces +Z. A coasting ship has its
// engines destroyed and a starting velocity, so it keeps that speed (it slows by 2.0 per second per second) while
// the thrust ships of a test stay still.
[TestClass]
public class CollisionSeparationTests
{
    sealed record Ship(
        string Label,
        Vector3 Position,
        float Radius = 10,
        Vector3? Coasting = null,
        bool Station = false,
        bool Borg = false,
        float Heading = 0,
        ShieldEllipsoid? Shield = null,
        bool Derelict = false,
        double TooClose = 25
    );

    sealed class Rig
    {
        public required CombatWorld World { get; init; }
        public required UnitPoses Poses { get; init; }
        public required Dictionary<string, PlacedObject> Objects { get; init; }

        public Vector3 At(string label) => Poses.Pose(Objects[label]).Position;

        public float Heading(string label) => Poses.Pose(Objects[label]).Heading;

        public UnitCombatState State(string label) => World.State(Objects[label])!;

        public void Tick(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                World.Step(CombatWorld.Tick);
            }
        }
    }

    static Rig Build(float maxPrevention = 0.4f, params Ship[] ships)
    {
        var objects = ships.ToDictionary(
            s => s.Label,
            s =>
                Placed(s.Label, 1, s.Position.X, s.Position.Z) with
                {
                    Position = s.Position,
                    Start =
                        s.Coasting is { } v ? new StartingState { DestroyedSystems = ["Engines"], Velocity = v }
                        : s.Derelict ? new StartingState { Crew = 0 }
                        : null,
                }
        );
        var poses = new UnitPoses(objects.Values);
        var units = ships.Select(s =>
        {
            var o = objects[s.Label];

            return new CombatUnit
            {
                Unit = o,
                Profile = Profile(systems: [Sys("Engines")]),
                DefinitionName = "s.odf",
                Radius = 0,
                ModelRadius = s.Radius,
                Shield = s.Shield,
                Mobile = !s.Station,
                Motion = s.Station
                    ? null
                    : FlightFixtures.Ship(
                        o.Position,
                        s.Heading,
                        FlightFixtures.Values(
                            FlightFixtures.Fast.With(("impulseSpeed", 10)),
                            FlightFixtures.Fast.With(("impulseSpeed", 10)),
                            s.TooClose
                        ) with
                        {
                            BorgPhysics = s.Borg,
                        }
                    ),
            };
        });
        var world = new CombatWorld(poses, units, 1, () => 0, (_, _, pose) => pose.Position, recordHistory: true)
        {
            MaxPreventionRotation = maxPrevention,
        };

        return new Rig
        {
            World = world,
            Poses = poses,
            Objects = objects,
        };
    }

    static Rig Build(params Ship[] ships) => Build(0.4f, ships);

    // A at the origin, B 12 units ahead on +Z: the spheres of radius 10 overlap by 8 (the 8.2 below is after A's own tick).

    [TestMethod]
    public void AMovingShipThatRunsIntoAStillOneTakesTheWholeSeparationItself()
    {
        var rig = Build(
            new Ship("a", Vector3.Zero, Coasting: new Vector3(0, 0, 10)),
            new Ship("b", new Vector3(0, 0, 12))
        );
        rig.Tick();
        rig.At("b").Z.Should().BeApproximately(12f, 1e-4f); // the still ship's share is 0
        rig.At("a").Z.Should().BeApproximately(-8f, 0.05f); // 0.2 of its own flight, then back out of the 8.2 overlap
    }

    [TestMethod]
    public void TheStillShipMovesOnlySlightlyAndTheMovingShipTakesMostByTheirShareOfTheCombinedSpeed()
    {
        var rig = Build(
            new Ship("a", Vector3.Zero, Coasting: new Vector3(0, 0, 10)),
            new Ship("b", new Vector3(0, 0, 12), Coasting: new Vector3(0, 0, 0.5f))
        );
        rig.Tick();
        var bMoved = rig.At("b").Z - 12 - 0.01f; // minus its own flight of 0.5 * 0.02
        var aMoved = 0.2f - rig.At("a").Z;
        (bMoved > 0 && bMoved < 0.5).Should().BeTrue($"b moved {bMoved}");
        aMoved.Should().BeApproximately(8.2f * 10f / 10.5f, 0.1f);
    }

    [TestMethod]
    public void TwoStillShipsMoveHalfEach()
    {
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("b", new Vector3(0, 0, 12)));
        rig.Tick();
        rig.At("a").Z.Should().BeApproximately(-4f, 1e-3f);
        rig.At("b").Z.Should().BeApproximately(16f, 1e-3f);
    }

    [TestMethod]
    public void AShipOverlappingAStationMovesByItsOwnShareOnlyAndTheStationNeverMoves()
    {
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("station", new Vector3(0, 0, 12), Station: true));
        rig.Tick();
        rig.At("a").Z.Should().BeApproximately(-4f, 1e-3f); // half of the 8; the station's half is lost
        rig.Tick(40);
        rig.At("station").Should().Be(new Vector3(0, 0, 12));
        rig.At("a").Z.Should().BeApproximately(-8f, 0.1f); // the remainder halves each tick until the surfaces just meet
    }

    [TestMethod]
    public void OverlappingShipsAtEqualHeightsEndAtDifferentHeightsTheRunningShipUpAndKeepThemAndTheirVelocity()
    {
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("b", new Vector3(0, 0, 12)));
        rig.Tick();
        rig.At("a").Y.Should().BeApproximately(0.21f, 1e-4f); // 0.42 at half the share
        rig.At("b").Y.Should().BeApproximately(-0.21f, 1e-4f);
        rig.Tick(10);
        rig.At("a").Y.Should().BeApproximately(0.21f, 1e-4f);
        rig.State("a").Velocity.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    public void TheVerticalPushGoesTowardTheLowerShip()
    {
        var rig = Build(new Ship("a", new Vector3(0, 1, 0)), new Ship("b", new Vector3(0, 3, 12)));
        rig.Tick();
        (rig.At("a").Y < 1).Should().BeTrue("a, the lower ship, goes down");
        (rig.At("b").Y > 3).Should().BeTrue("b, the higher ship, goes up");
    }

    [TestMethod]
    public void ACollisionSeparationLeavesEveryShipsSpeedAsItWas()
    {
        var rig = Build(
            new Ship("a", Vector3.Zero, Coasting: new Vector3(0, 0, 10)),
            new Ship("b", new Vector3(0, 0, 12), Coasting: new Vector3(0, 0, 0.5f))
        );
        rig.Tick();
        rig.State("a").Speed.Should().BeApproximately(10f - 2 * CombatWorld.Tick, 1e-3);
        rig.State("b").Speed.Should().BeApproximately(0.5f - 2 * CombatWorld.Tick, 1e-3);
    }

    // B sits to the side of A's nose, so the push turns A's nose away from it: toward -X.
    static Ship[] SideBySide(bool borg, float aSpeed = 0, float bSpeed = 0, float bHeading = 0) =>
        [
            new Ship("a", Vector3.Zero, Borg: borg, Coasting: aSpeed > 0 ? new Vector3(0, 0, aSpeed) : null),
            new Ship(
                "b",
                new Vector3(6, 0, 10),
                Heading: bHeading,
                Coasting: bSpeed > 0 ? new Vector3(0, 0, bSpeed) : null
            ),
        ];

    // The collision turn's result by the game's rule, in double precision and in the game's frame (Z mirrored): the
    // nose f turns about normalize(f x V) by pen / |e| * maxPrevention / alpha, the same turn takes the side and up
    // axes, and the decomposition 0x458ea0 reads the angles.
    static (double Pitch, double Yaw, double Roll) ReferenceTurn(
        ShipPose pose,
        Vector3 positionS,
        Vector3 positionO,
        Vector3 v,
        float penetration,
        double maxPrevention
    )
    {
        static double[] Game(Vector3 p) => [p.X, p.Y, -p.Z];
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Cross(double[] a, double[] b) =>
            [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        static double[] Scale(double[] a, double s) => [a[0] * s, a[1] * s, a[2] * s];
        static double[] Add(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];

        double p = pose.Pitch,
            y = pose.Yaw,
            r = pose.Roll;
        double[] side =
        [
            Math.Cos(r) * Math.Cos(y) + Math.Sin(r) * Math.Sin(p) * Math.Sin(y),
            Math.Sin(r) * Math.Cos(p),
            -Math.Cos(r) * Math.Sin(y) + Math.Sin(r) * Math.Sin(p) * Math.Cos(y),
        ];
        double[] up =
        [
            -Math.Sin(r) * Math.Cos(y) + Math.Cos(r) * Math.Sin(p) * Math.Sin(y),
            Math.Cos(r) * Math.Cos(p),
            Math.Sin(r) * Math.Sin(y) + Math.Cos(r) * Math.Sin(p) * Math.Cos(y),
        ];
        double[] front = [Math.Sin(y) * Math.Cos(p), -Math.Sin(p), Math.Cos(y) * Math.Cos(p)];
        var e = Game(positionS - positionO);
        var length = Math.Sqrt(Dot(e, e));
        var alpha = Math.Acos(Dot(front, Scale(e, -1)) / length);
        var cross = Cross(front, Game(v));
        var axis = Scale(cross, 1 / Math.Sqrt(Dot(cross, cross)));
        var phi = penetration / length * maxPrevention / alpha;
        double[] Rotate(double[] a) =>
            Add(
                Add(Scale(a, Math.Cos(phi)), Scale(Cross(axis, a), Math.Sin(phi))),
                Scale(axis, Dot(axis, a) * (1 - Math.Cos(phi)))
            );
        var (rs, ru, rf) = (Rotate(side), Rotate(up), Rotate(front));

        return (-Math.Asin(rf[1]), Math.Atan2(rf[0], rf[2]), Math.Atan2(rs[1], ru[1]));
    }

    [TestMethod]
    public void TheCollisionTurnRotatesTheShipInThreeDimensionsByTheGamesAngle()
    {
        // heading 0.3, pitched down 0.2 and rolled 0.4; B off the nose to the side and below, the push with a vertical part
        var pose = new ShipPose
        {
            Position = Vector3.Zero,
            Pitch = 0.2f,
            Yaw = MoveGeometry.YawOfHeading(0.3f),
            Roll = 0.4f,
        };
        var positionO = new Vector3(6, -2, 10);
        var v = new Vector3(-3, 0.42f, -5);
        var turn = CollisionSeparation.Turn(pose, pose.Position, positionO, 0.5f, false, v, 8.34f, 0.4f);
        var expected = ReferenceTurn(pose, pose.Position, positionO, v, 8.34f, 0.4);
        turn.Should().NotBeNull();
        turn.Value.Pitch.Should().BeApproximately((float)expected.Pitch, 1e-4f);
        turn.Value.Yaw.Should().BeApproximately((float)expected.Yaw, 1e-4f);
        turn.Value.Roll.Should().BeApproximately((float)expected.Roll, 1e-4f);
        turn.Value.Pitch.Should().NotBeApproximately(pose.Pitch, 1e-3f, "the nose pitches as well as yaws");
    }

    [TestMethod]
    public void ANoseParallelToThePushGivesNoTurn()
    {
        var pose = new ShipPose
        {
            Position = Vector3.Zero,
            Pitch = 0,
            Yaw = MoveGeometry.YawOfHeading(0),
            Roll = 0,
        };
        // the nose faces +Z, and V along it has no axis (the game divides by its zero length)
        var v = new Vector3(0, 0, 2);
        var turn = CollisionSeparation.Turn(pose, pose.Position, new Vector3(6, 0, 10), 0.5f, false, v, 8, 0.4f);
        turn.Should().BeNull();
    }

    // A ship at the origin with its nose at `pitch` (negative raises it) and heading 0.
    static ShipPose Pitched(float pitch) =>
        new()
        {
            Position = Vector3.Zero,
            Pitch = pitch,
            Yaw = MoveGeometry.YawOfHeading(0),
            Roll = 0,
        };

    [TestMethod]
    public void TheNoseGateIsTheThreeDimensionalAngleToTheOtherShip()
    {
        // the nose points up at 80 degrees. O lies below and ahead: its bearing is straight along the nose's horizontal
        // part, yet the angle in 3D is beyond 1.57, so there is no turn; O above and ahead is within it
        var pose = Pitched(-1.4f);
        (Vector3.Transform(-Vector3.UnitZ, pose.Orientation).Y > 0.9f).Should().BeTrue("the nose points up");
        var v = new Vector3(1, 0, 0);
        CollisionSeparation.Turn(pose, pose.Position, new Vector3(0, -5, 5), 0.5f, false, v, 8, 0.4f).Should().BeNull();
        CollisionSeparation
            .Turn(pose, pose.Position, new Vector3(0, 5, 5), 0.5f, false, v, 8, 0.4f)
            .Should()
            .NotBeNull();
    }

    [TestMethod]
    public void ATurnThatEndsNearVerticalTakesThePoleBranchOfTheDecomposition()
    {
        // the nose is 1.5 up (front.y 0.9975) and the push turns it by about 0.05 toward straight up (angle 0.8 to O,
        // distance 78): the result is past the 0.999 threshold and short of vertical, so the pitch is -pi/2 and the
        // roll 0
        var pose = Pitched(-1.5f);
        var turn = CollisionSeparation.Turn(
            pose,
            pose.Position,
            new Vector3(0, 50, 60),
            0.5f,
            false,
            Vector3.UnitY,
            8,
            0.4f
        );
        turn.Should().NotBeNull();
        turn.Value.Pitch.Should().BeApproximately(-MathF.PI / 2, 1e-6f);
        turn.Value.Roll.Should().BeApproximately(0f, 1e-6f);
    }

    [TestMethod]
    public void AShipWhoseNosePointsTowardTheOtherTurnsAwayByTheGamesAngleWhenItIsTheSecondOfThePair()
    {
        // b faces -Z toward a, so b takes the push -V of the pair. Both have moved half the push when b's turn runs:
        // |e| = 11.66 + 8.34 = 20, alpha = 0.540, so the angle is 8.34 / 20 * 0.4 / 0.540 = 0.309 about the axis of the
        // nose and -V, nearly horizontal: b's heading moves from pi toward +X by about that
        var rig = Build(SideBySide(false, bHeading: MathF.PI));
        rig.Tick();
        rig.Heading("b").Should().BeApproximately(MathF.PI - 0.309f, 0.03f);
    }

    [TestMethod]
    public void AShipPushedWithAVerticalPartPitchesAsWellAsYawsAwayInTheWorld()
    {
        var rig = Build(SideBySide(false));
        rig.Tick();
        var pose = rig.Poses.Pose(rig.Objects["a"]);
        (Math.Abs(pose.Pitch) > 1e-3f).Should().BeTrue($"pitch {pose.Pitch}");
        (pose.Pitch < 0).Should().BeTrue($"a is pushed up and its nose follows: pitch {pose.Pitch}");
        (pose.Heading < -0.1f).Should().BeTrue($"yaw away from b: heading {pose.Heading}");
    }

    [TestMethod]
    public void AShipWhoseNosePointsTowardTheOtherTurnsItsHeadingAwayByTheGamesAngle()
    {
        var rig = Build(SideBySide(false));
        rig.Tick();
        // d = (-6, 0, -10), |d| = 11.66, penetration 8.34. The turn runs after the move: a has gone half the push
        // away, so |e| = 11.66 + 4.17 = 15.83 on the same line, and alpha = acos(10 / 11.66) = 0.540. The angle is
        // 8.34 / 15.83 * 0.4 / 0.540 = 0.390 rad about the axis of the nose and the push, which is nearly
        // horizontal, so nearly all of it is heading
        rig.Heading("a").Should().BeApproximately(-0.388f, 0.01f);
    }

    [TestMethod]
    public void TheCollisionTurnUsesTheMaxPreventionRotationItIsGiven()
    {
        var half = Build(0.2f, SideBySide(false));
        half.Tick();
        half.Heading("a").Should().BeApproximately(-0.194f, 0.01f); // half the angle of the test above
    }

    [TestMethod]
    public void ABorgPhysicsShipAddsToTheVerticalPushAndNeverTurns()
    {
        var rig = Build(SideBySide(true));
        rig.Tick();
        rig.Heading("a").Should().Be(0f);
        rig.At("a").Y.Should().BeApproximately(0.42f, 1e-4f); // 0.42 + 0.42 at half the share
    }

    [TestMethod]
    public void AShipWithAShareOfOneTenthOrLessAndAShipWhoseNosePointsAwayDoNotTurn()
    {
        // a flies at 0.5 beside b at 10: a's share is below a tenth; b's nose points away from a
        var rig = Build(SideBySide(false, aSpeed: 0.5f, bSpeed: 10));
        rig.Tick();
        rig.Heading("a").Should().Be(0f);
        rig.Heading("b").Should().Be(0f);
    }

    [TestMethod]
    public void ADyingShipNeitherMovesNorMovesAnotherShip()
    {
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("b", new Vector3(0, 0, 12)));
        rig.State("a").Dying = true;
        rig.Tick(3);
        rig.At("a").Should().Be(Vector3.Zero);
        rig.At("b").Should().Be(new Vector3(0, 0, 12));
    }

    [TestMethod]
    public void ADerelictShipRunsNoPassButIsMovedAsANeighbour()
    {
        var beside = Build(
            new Ship("derelict", Vector3.Zero, Derelict: true),
            new Ship("station", new Vector3(0, 0, 12), Station: true)
        );
        beside.Tick();
        beside.At("derelict").Should().Be(Vector3.Zero); // no pass of its own, and a station runs none

        var rig = Build(new Ship("derelict", Vector3.Zero, Derelict: true), new Ship("b", new Vector3(0, 0, 12)));
        rig.Tick();
        rig.At("derelict").Z.Should().BeApproximately(-4f, 1e-3f); // b's pass moves it by half
    }

    [TestMethod]
    public void AShipOrderedOntoTheSpotWhereAnotherHoldsIsSeparatedEndsItsOrderAndBothRestApart()
    {
        // radii of 10: the surfaces meet 20 from the holder, 25 or less from the point under tooCloseToTurn
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("b", new Vector3(0, 0, 100)));
        rig.World.Move(rig.Objects["a"], 0, 100);
        rig.Tick(750); // 15 s
        rig.State("a").PlayerMove.Should().BeNull();
        (Vector3.Distance(rig.At("a"), rig.At("b")) >= 19.9f).Should().BeTrue("apart");
        rig.At("b").Y.Should().NotBe(rig.At("a").Y);
        var (a, b) = (rig.At("a"), rig.At("b"));
        rig.Tick(250);
        (Vector3.Distance(a, rig.At("a")) < 0.05f)
            .Should()
            .BeTrue("a rests (the brake's last creep is below a twentieth)");
        rig.At("b").Should().Be(b);
    }

    [TestMethod]
    public void AShipHeldOffFartherThanTooCloseToTurnFromItsPointKeepsItsOrderOpenAtTheContact()
    {
        // radii of 30: the surfaces meet 60 from the holder, beyond the 25 of tooCloseToTurn from the point; both ships
        // fly at the middle of the band, where the order's goal is, so the contact is in the plane
        var rig = Build(
            new Ship("a", new Vector3(0, 38.5f, 0), Radius: 30),
            new Ship("b", new Vector3(0, 38.5f, 100), Radius: 30)
        );
        rig.World.Move(rig.Objects["a"], 0, 100);
        for (var i = 0; i < 1000 && rig.At("a").Z < 39.9f; i++)
        {
            rig.Tick(); // until the surfaces meet
        }

        rig.Tick(5);
        rig.At("a").Z.Should().BeApproximately(40f, 0.3f);
        rig.State("a").PlayerMove.Should().NotBeNull();
    }

    [TestMethod]
    public void AShipHeldOffFartherThanTooCloseToTurnClimbsOverTheHolderEndsItsOrderAboveItAndNeitherMovesAfterwards()
    {
        var rig = Build(new Ship("a", Vector3.Zero, Radius: 30), new Ship("b", new Vector3(0, 0, 100), Radius: 30));
        rig.World.Move(rig.Objects["a"], 0, 100);
        rig.Tick(800); // 16 s: the contact at 4 s, the lift, and the arrival above the holder
        rig.State("a").PlayerMove.Should().BeNull();
        (rig.At("a").Y > rig.At("b").Y).Should().BeTrue($"a at {rig.At("a").Y}, b at {rig.At("b").Y}");
        (Vector2.Distance(new Vector2(rig.At("a").X, rig.At("a").Z), new Vector2(0, 100)) <= 25)
            .Should()
            .BeTrue($"a at {rig.At("a")}");
        var (a, b) = (rig.At("a"), rig.At("b"));
        rig.Tick(250);
        rig.At("a").Should().Be(a);
        rig.At("b").Should().Be(b);
    }

    [TestMethod]
    public void AHullSurfacePointWhoseProbeIsAtTheMapOriginHasExtentZero()
    {
        // b's probe point, 4 model radii from its center toward a, is the map origin: no direction to sample the
        // ellipsoid along, so b's extent is 0 and a's sphere of 8 alone reaches over the 5 between the centers
        var a = new CollisionSeparation.Body(new Vector3(0, 0, -35), 8, null);
        var b = new CollisionSeparation.Body(
            new Vector3(0, 0, -40),
            10,
            new ShieldEllipsoid(Vector3.Zero, new Vector3(30, 5, 5), Vector3.Zero)
        );
        var contact = CollisionSeparation.Between(a, b);
        contact.Should().NotBeNull();
        contact.Value.Penetration.Should().BeApproximately(3f, 1e-4f);
    }

    [TestMethod]
    public void TwoBorgPhysicsShipsAddTheirVerticalPushesAtTheShare()
    {
        var rig = Build(new Ship("a", Vector3.Zero, Borg: true), new Ship("b", new Vector3(0, 0, 12), Borg: true));
        rig.Tick();
        rig.At("a").Y.Should().BeApproximately(0.63f, 1e-4f); // 0.42 * 3 at half the share
        rig.At("b").Y.Should().BeApproximately(-0.63f, 1e-4f);
    }

    [TestMethod]
    public void TheCollisionTurnOfAShipWithThrustLeavesItsVelocityAndRatesAsTheyWere()
    {
        // a flies +Z beside b, which is off its nose to the side: the turn rewrites the orientation only (0x464620 never
        // writes the velocity or the rates); the physics step turns the velocity later, through drag and thrust
        var rig = Build(SideBySide(false));
        rig.World.Move(rig.Objects["a"], 0, 1000);
        rig.Tick();
        var heading = rig.Heading("a");
        var velocity = rig.State("a").Velocity;
        (heading < -0.1f).Should().BeTrue($"turned away from b: {heading}");
        (velocity.Length() > 0.01f).Should().BeTrue($"a flies: {velocity}");
        (velocity.Z > 0 && Math.Abs(velocity.X) < 1e-4f)
            .Should()
            .BeTrue($"its velocity keeps the direction it had: {velocity}");
    }

    [TestMethod]
    public void ShipsWithAShieldEllipsoidGiveFinitePositionsAtCoincidingCentersAndNearTheMapOrigin()
    {
        using var log = new CapturedLog();
        var ellipsoid = new ShieldEllipsoid(Vector3.Zero, new Vector3(30, 5, 5), Vector3.Zero);
        var rig = Build(
            new Ship("a", new Vector3(100, 0, 0), Shield: ellipsoid),
            new Ship("b", new Vector3(100, 0, 0), Shield: ellipsoid),
            new Ship("c", new Vector3(0, 0, 0), Shield: ellipsoid),
            new Ship("d", new Vector3(0.5f, 0, 0.5f), Shield: ellipsoid),
            new Ship("e", new Vector3(3, 0, 1), Shield: ellipsoid)
        );
        rig.Tick(20);
        foreach (var label in new[] { "a", "b", "c", "d", "e" })
        {
            var p = rig.At(label);
            (float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)).Should().BeTrue(label);
            float.IsFinite(rig.Heading(label)).Should().BeTrue(label);
        }

        log.Lines.Count(l => l.Contains("ERROR")).Should().Be(0, log.Text);
    }

    [TestMethod]
    public void TwoShipsAtOnePointAShipWithoutMeshesAndAShipWithoutAShieldEllipsoidGiveFinitePositionsAndNoFault()
    {
        using var log = new CapturedLog();
        var rig = Build(
            new Ship("a", Vector3.Zero),
            new Ship("b", Vector3.Zero),
            new Ship("bare", new Vector3(5, 0, 5), Radius: 0),
            new Ship("sphere", new Vector3(8, 0, 8), Shield: null)
        );
        rig.Tick(20);
        foreach (var label in new[] { "a", "b", "bare", "sphere" })
        {
            var p = rig.At(label);
            (float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)).Should().BeTrue(label);
            float.IsFinite(rig.Heading(label)).Should().BeTrue(label);
        }

        log.Lines.Count(l => l.Contains("ERROR")).Should().Be(0, log.Text);
    }

    [TestMethod]
    public void TheHullSurfacePointSamplesTheEllipsoidAlongTheDirectionOfTheProbeFromTheMapOrigin()
    {
        // an ellipsoid of radii (30, 5, 5) around a ship at (100, 0, 0), probed toward a ship on the same row: the
        // game's probe point (100 - 4 * 10 * u) lies along +X from the map origin, so the radius sampled is 30
        // and the overlap the surfaces make is 30 + 10 - 20, where a sphere of 10 would make none
        var rig = Build(
            new Ship(
                "a",
                new Vector3(100, 0, 0),
                Shield: new ShieldEllipsoid(Vector3.Zero, new Vector3(30, 5, 5), Vector3.Zero)
            ),
            new Ship("b", new Vector3(120, 0, 0))
        );
        rig.Tick();
        (rig.At("a").X < 100 && rig.At("b").X > 120).Should().BeTrue("pushed apart by the long ellipsoid axis");
    }

    [TestMethod]
    public void TwoOverlappingShipsRecordOneSeparationChangeEachInTheSameTickNamingTheOtherShip()
    {
        var rig = Build(new Ship("a", Vector3.Zero), new Ship("b", new Vector3(0, 0, 12)));
        var (beforeA, beforeB) = (rig.At("a"), rig.At("b"));
        rig.Tick();

        var a = rig.World.History!.ChangesOf("s-1").Single(c => c.Kind == ChangeKind.Separation);
        var b = rig.World.History!.ChangesOf("s-2").Single(c => c.Kind == ChangeKind.Separation);
        static Vector3 Parse(string s)
        {
            var n = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            return new Vector3(n[0], n[1], n[2]);
        }
        foreach (var (change, before, after) in new[] { (a, beforeA, rig.At("a")), (b, beforeB, rig.At("b")) })
        {
            var pos = change.Fields.Single(f => f.Field == "pos");
            Parse(pos.Old).Should().Be(before);
            Parse(pos.New).Should().Be(after);
            pos.Old.Should().NotBe(pos.New);
        }

        (a.Tick, b.Tick).Should().Be((1, 1));
        a.Cause.Should().Be(new Cause(CauseRoot.Separation, Actor: "s-2"));
        b.Cause.Should().Be(new Cause(CauseRoot.Separation, Actor: "s-1"));
        a.Fields.Select(f => f.Field).Should().Contain(["pos", "yaw"]);
    }

    [TestMethod]
    public void ASeparationWithACollisionTurnRecordsTheSameHistoryNarrowedAsWithEveryFieldCompared()
    {
        UnitHistoryRuleTests.SameBothWays(
            () => Build(SideBySide(false, aSpeed: 5, bSpeed: 5, bHeading: MathF.PI)).World,
            world =>
            {
                for (var i = 0; i < 10; i++)
                {
                    world.Step(CombatWorld.Tick);
                }
            },
            ChangeKind.Separation
        );
    }
}
