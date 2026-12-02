using System;
using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class PlayStateTests
{
    // Two ships that hold states (a hits b), and a rock that holds none.
    sealed class Scene
    {
        public readonly PlacedObject A = Placed("a", 1, 1.5f, 2);
        public readonly PlacedObject B = Placed("b", 2, 10);
        public readonly PlacedObject Rock = Placed("rock", 0, 50);
        public readonly UnitCombatState StateA;
        public readonly UnitCombatState StateB;
        public readonly PlayState Play;

        // Unit a's model has a damage group with a crew chain and an engines node; the other units have no model.
        static readonly Sod AModel = new()
        {
            Version = 1.8f,
            Nodes =
            [
                new Sod.Node { Name = "root" },
                new Sod.Node { Name = "damage", Parent = "root" },
                new Sod.Node { Name = "crew", Parent = "damage" },
                new Sod.Node { Name = "crew1", Parent = "crew" },
                new Sod.Node { Name = "engines", Parent = "damage" },
            ],
        };

        public Scene()
        {
            var systems = new[]
            {
                Sys(SystemNames.Sensors, 4),
                Sys(SystemNames.Engines, 6),
                Sys(SystemNames.Weapons, 5),
            };
            StateA = new UnitCombatState(A, Profile(systems: systems, crew: 40.5f), "a.odf", 0, true);
            StateB = new UnitCombatState(B, Profile(), "b.odf", 0, true);
            var names = new UnitNames([A, B, Rock]);
            var poses = new UnitPoses([A, B, Rock]);
            Play = new PlayState(names, poses.Pose, [StateA, StateB], o => o == A ? AModel : null);
        }

        public static ExpectStep Expect(string unit, string field, string op, string value) =>
            (ExpectStep)PlayScript.Parse($"expect {unit} {field} {op} {value}", "x.play").Steps.Single();
    }

    [TestMethod]
    public void TheDumpHasOneLineForEveryUnitWithFixedFieldsAndSystemOrder()
    {
        var scene = new Scene();
        scene.StateA.Order = scene.StateB;

        var lines = scene.Play.Dump().Split('\n');

        lines[0]
            .Should()
            .Be(
                "a team=1 pos=1.50,0.00,2.00 vel=0.00,0.00,0.00 pitch=0.00 yaw=0.00 roll=0.00 race=none shields=100.00 crew=40.50 special=0.00/0.00 Engines=6.00/6.00/intact "
                    + "Weapons=5.00/5.00/intact Sensors=4.00/4.00/intact "
                    + "derelict=false immobile=false coasting=false destroyed=false dying=false alert=Red order=b target=none move=none shieldDown=false damage=crew"
            );
        lines.Length.Should().Be(5); // three units, the debris line, and the empty rest after the last newline
        lines[4].Should().Be("");
    }

    [TestMethod]
    public void TheDumpShowsTheUnitsCurrentRaceNameBeforeItsShields()
    {
        var scene = new Scene();
        scene.Play.Dump().Split('\n')[0].Should().Contain(" roll=0.00 race=none shields=100.00 ");
        scene.StateA.RaceName = "borg";
        scene.Play.Dump().Split('\n')[0].Should().Contain(" roll=0.00 race=borg shields=100.00 ");
    }

    [TestMethod]
    public void TheDumpShowsEveryUnitsSpecialEnergyAsCurrentOverMaximum()
    {
        var scene = new Scene();
        var lines = scene.Play.Dump().Split('\n');
        lines[0].Should().Contain(" crew=40.50 special=0.00/0.00 ");
        lines[1].Should().Contain(" special=0.00/0.00 ");
        scene.StateA.SpecialEnergy = 12.5;
        scene.Play.Dump().Split('\n')[0].Should().Contain(" special=12.50/0.00 ");
    }

    [TestMethod]
    public void ASpecialExpectationReadsTheCurrentSpecialEnergy()
    {
        var scene = new Scene();
        scene.StateA.SpecialEnergy = 12.5;
        scene.Play.Expect(Scene.Expect("a", "special", "=", "12.5")).Should().BeNull();
        scene.Play.Expect(Scene.Expect("a", "special", ">=", "10")).Should().BeNull();
        scene
            .Play.Expect(Scene.Expect("a", "special", "=", "13"))
            .Should()
            .Be("expectation failed: a special: expected = 13, actual 12.50");
    }

    [TestMethod]
    public void ARaceExpectationReadsTheCurrentRaceName()
    {
        var scene = new Scene();
        scene.StateA.RaceName = "fed";
        scene.Play.Expect(Scene.Expect("a", "race", "=", "fed")).Should().BeNull();
        scene
            .Play.Expect(Scene.Expect("a", "race", "=", "borg"))
            .Should()
            .Be("expectation failed: a race: expected = borg, actual fed");
    }

    [TestMethod]
    public void ACapturedUnitsDumpExpectationAndOverlayAllShowTheCaptorsRace()
    {
        // INV-0014: a Klingon unit captured by a party of another race reads the captor's race in its race values, its
        // overlay, and the dump.
        var captorRace = Race with
        {
            CrewYellowStatus = 0.9f,
        };
        var captor = Placed("s", 1, 0);
        var target = Placed("t", 2, 100);
        var profiles = new[]
        {
            (captor, Profile(race: captorRace, raceName: "borg", crew: 100)),
            (target, Profile(crew: 0, raceName: "klingon")),
        };
        var poses = new UnitPoses([captor, target]);
        var model = new Sod
        {
            Version = 1.8f,
            Nodes =
            [
                new Sod.Node { Name = "root" },
                new Sod.Node { Name = "damage", Parent = "root" },
                new Sod.Node { Name = "borg", Parent = "damage" },
            ],
        };
        var world = new CombatWorld(
            poses,
            profiles.Select(p => new CombatUnit
            {
                Unit = p.Item1,
                Profile = p.Item2,
                DefinitionName = "x.odf",
                Radius = 0,
                Mobile = false,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        var play = new PlayState(
            new UnitNames([captor, target]),
            poses.Pose,
            [world.State(captor)!, world.State(target)!],
            _ => model
        );
        world.ChangeTeam(target, 1, "borg", captorRace);
        var line = play.Dump().Split('\n')[1];

        world.State(target)!.Race.Should().Be(captorRace);
        line.Should().Contain(" race=borg ");
        line.Should().Contain(" damage=borg");
        play.Expect(Scene.Expect("t", "race", "=", "borg")).Should().BeNull();
    }

    [TestMethod]
    public void TheDumpShowsAnOpenMoveOrderAsItsPointWithTwoDecimalsAfterTheTarget()
    {
        var scene = new Scene();
        scene.StateA.PlayerMove = (12.345f, -7);

        scene.Play.Dump().Split('\n')[0].Should().Contain(" target=none move=12.35,-7.00 shieldDown=");
    }

    [TestMethod]
    public void TheDumpEndsWithTheLiveDebrisPieceCountAfterTheUnitLines()
    {
        var count = 0;
        var a = Placed("a", 1, 1.5f, 2);
        var play = new PlayState(new UnitNames([a]), new UnitPoses([a]).Pose, [], debris: () => count);
        play.Dump().Should().EndWith("\ndebris=0\n");
        count = 7;
        play.Dump()
            .Should()
            .Be("a team=1 pos=1.50,0.00,2.00 vel=0.00,0.00,0.00 pitch=0.00 yaw=0.00 roll=0.00 state=none\ndebris=7\n");
    }

    [TestMethod]
    public void TheDumpShowsTheWorldVelocityOfAUnitWithTwoDecimalsAfterItsPosition()
    {
        var scene = new Scene();
        scene.StateA.Velocity = new System.Numerics.Vector3(1.234f, -0.006f, 20);

        scene.Play.Dump().Split('\n')[0].Should().Contain("pos=1.50,0.00,2.00 vel=1.23,-0.01,20.00 pitch=");
        scene.Play.Dump().Split('\n')[1].Should().Contain(" vel=0.00,0.00,0.00 pitch=");
    }

    [TestMethod]
    public void TheDumpListsAUnitWithoutCombatState() =>
        new Scene()
            .Play.Dump()
            .Split('\n')[2]
            .Should()
            .Be("rock team=0 pos=50.00,0.00,0.00 vel=0.00,0.00,0.00 pitch=0.00 yaw=0.00 roll=0.00 state=none");

    [TestMethod]
    public void TheDumpShowsEachUnitsPitchYawAndRollInRadiansWithTwoDecimals()
    {
        var a = Placed("a", 1, 1.5f, 2);
        var pose = new ShipPose
        {
            Position = a.Position,
            Pitch = -0.3f,
            Yaw = 2.468f,
            Roll = -0.004f, // rounds to zero from below and shows as 0.00
        };
        var play = new PlayState(new UnitNames([a]), _ => pose, []);

        play.Dump().Should().Contain(" vel=0.00,0.00,0.00 pitch=-0.30 yaw=2.47 roll=0.00 state=none");
    }

    [TestMethod]
    public void TheDumpShowsTheAnglesOfAPlacedUnitThatTheGameDecomposes()
    {
        var (s, c) = MathF.SinCos(0.3f);
        var a = Placed("a", 1, 1.5f, 2) with
        {
            AxisX = Vector3.UnitX,
            AxisY = new Vector3(0, c, -s), // the game's up (0, c, s) with Z mirrored
            AxisZ = new Vector3(0, s, c), // the game's front (0, -s, c), negated and Z mirrored
        };
        var play = new PlayState(new UnitNames([a]), new UnitPoses([a]).Pose, []);

        play.Dump().Should().Contain(" pitch=0.30 yaw=0.00 roll=0.00 state=none");
    }

    [TestMethod]
    public void TheDumpListsADestroyedUnitWithItsDestroyedFlagSet()
    {
        var scene = new Scene();
        scene.StateB.Destroyed = true;

        scene.Play.Dump().Split('\n')[1].Should().Contain("immobile=false coasting=false destroyed=true");
    }

    [TestMethod]
    public void TheDumpShowsADyingUnitAsDyingAndNotYetDestroyed()
    {
        var scene = new Scene();
        scene.StateB.Dying = true;

        scene.Play.Dump().Split('\n')[1].Should().Contain("immobile=true coasting=true destroyed=false dying=true");
    }

    [TestMethod]
    public void ADyingExpectationHoldsDuringThePhaseAndNotBefore()
    {
        var scene = new Scene();

        scene.Play.Expect(Scene.Expect("b", "dying", "=", "false")).Should().BeNull();
        scene.Play.Expect(Scene.Expect("b", "dying", "=", "true")).Should().NotBeNull();
        scene.StateB.Dying = true;
        scene.Play.Expect(Scene.Expect("b", "dying", "=", "true")).Should().BeNull();
    }

    [TestMethod]
    public void TheDumpShowsADestroyedSystemAndTheImmobilityItCauses()
    {
        var scene = new Scene();
        var engines = scene.StateA.Systems[SystemNames.Engines];
        engines.HitPoints = 0;
        engines.Destroyed = true;

        var line = scene.Play.Dump().Split('\n')[0];

        line.Should().Contain("Engines=0.00/6.00/destroyed");
        line.Should().Contain("immobile=true");
        line.Should().Contain("coasting=true");
    }

    [TestMethod]
    public void TheDumpListsTheShowingDamageNodesInModelOrder()
    {
        var scene = new Scene();
        scene.StateA.Crew = 10; // 10% over crewYellowStatus 0.5 is 0.2: the crew node and the next one show
        scene.StateA.Systems[SystemNames.Engines].Destroyed = true;

        var line = scene.Play.Dump().Split('\n')[0];

        line.EndsWith(" damage=crew,crew1,engines").Should().BeTrue(line);
        scene.Play.Dump().Split('\n')[0].Should().Be(line);
    }

    [TestMethod]
    public void TheDumpShowsNoDamageForAUnitWhoseModelIsUnknown() =>
        new Scene().Play.Dump().Split('\n')[1].EndsWith(" damage=none").Should().BeTrue();

    [TestMethod]
    public void TheDumpShowsTheShieldDownOverlayOfADestroyedShieldGenerator()
    {
        var generator = Sys(SystemNames.ShieldGenerator, 3);
        var unit = new UnitCombatState(Placed("c", 1, 0), Profile(systems: [generator]), "c.odf", 0, true);
        var play = new PlayState(new UnitNames([unit.Unit]), new UnitPoses([unit.Unit]).Pose, [unit]);
        unit.DestroySystem(SystemNames.ShieldGenerator);

        play.Dump().Should().Contain(" shieldDown=true damage=none\n");

        unit.Derelict = true;

        play.Dump().Should().Contain(" shieldDown=false damage=none\n");
    }

    [TestMethod]
    public void TheDumpIsFormattedTheSameUnderEveryCulture()
    {
        var scene = new Scene();
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            scene
                .Play.Dump()
                .Should()
                .Contain(
                    "pos=1.50,0.00,2.00 vel=0.00,0.00,0.00 pitch=0.00 yaw=0.00 roll=0.00 race=none shields=100.00"
                );
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    [DataRow("a", "shields", "=", "100")]
    [DataRow("a", "shields", ">=", "99.5")]
    [DataRow("a", "shields", "<", "101")]
    [DataRow("a", "crew", "=", "40.5")]
    [DataRow("a", "Engines", ">", "5")]
    [DataRow("a", "destroyed", "=", "false")]
    [DataRow("a", "target", "=", "none")]
    [DataRow("b", "destroyed", "=", "false")]
    public void AnExpectationThatHoldsGivesNoProblem(string unit, string field, string op, string value) =>
        new Scene().Play.Expect(Scene.Expect(unit, field, op, value)).Should().BeNull();

    [TestMethod]
    public void TheDumpPrintsAndTheTeamExpectationChecksTheCurrentTeam()
    {
        var scene = new Scene();
        scene.StateA.Team = 3;
        scene.Play.Dump().Should().Contain("a team=3 pos=");
        scene.Play.Expect(Scene.Expect("a", "team", "=", "3")).Should().BeNull();
        scene
            .Play.Expect(Scene.Expect("a", "team", "=", "1"))
            .Should()
            .Be("expectation failed: a team: expected = 1, actual 3");
    }

    [TestMethod]
    public void AMoveExpectationTellsAnOpenMoveOrderFromNone()
    {
        var scene = new Scene();
        scene.Play.Expect(Scene.Expect("a", "move", "=", "none")).Should().BeNull();

        scene.StateA.PlayerMove = (100, -200);

        scene.Play.Expect(Scene.Expect("a", "move", "=", "open")).Should().BeNull();
        scene
            .Play.Expect(Scene.Expect("a", "move", "=", "none"))
            .Should()
            .Be("expectation failed: a move: expected = none, actual open");
    }

    [TestMethod]
    public void ATargetExpectationComparesTheUnitsNotTheirNames()
    {
        var scene = new Scene();
        scene.StateA.Target = scene.StateB;

        scene.Play.Expect(Scene.Expect("a", "target", "=", "b")).Should().BeNull();
        scene.Play.Expect(Scene.Expect("a", "target", "=", "none")).Should().NotBeNull();
    }

    [TestMethod]
    public void AFailedExpectationNamesTheExpectedAndTheActualValue()
    {
        var scene = new Scene();
        scene.StateA.Shields = 40;

        scene
            .Play.Expect(Scene.Expect("a", "shields", ">=", "50"))
            .Should()
            .Be("expectation failed: a shields: expected >= 50, actual 40.00");
    }

    [TestMethod]
    public void AFailedTargetExpectationNamesBothUnits()
    {
        var scene = new Scene();
        scene.StateA.Target = scene.StateB;

        scene
            .Play.Expect(Scene.Expect("a", "target", "=", "none"))
            .Should()
            .Be("expectation failed: a target: expected = none, actual b");
    }

    [TestMethod]
    public void ADestroyedExpectationHoldsForADestroyedAndRemovedUnit()
    {
        var scene = new Scene();
        scene.StateB.Destroyed = true;

        scene.Play.Expect(Scene.Expect("b", "destroyed", "=", "true")).Should().BeNull();
    }

    [TestMethod]
    public void ADyingExpectationHoldsAsFalseForADestroyedAndRemovedUnit()
    {
        var scene = new Scene();
        scene.StateB.Destroyed = true;

        scene.Play.Expect(Scene.Expect("b", "dying", "=", "false")).Should().BeNull();
    }

    [TestMethod]
    public void AnyOtherExpectationOnADestroyedAndRemovedUnitIsAProblem()
    {
        var scene = new Scene();
        scene.StateB.Destroyed = true;

        scene.Play.Expect(Scene.Expect("b", "shields", ">", "0")).Should().Be("unit 'b' was destroyed and removed");
    }

    [TestMethod]
    [DataRow("nobody", "shields", "unknown unit 'nobody'")]
    [DataRow("rock", "shields", "unit 'rock' has no combat state")]
    [DataRow("b", "Engines", "unit 'b' has no system 'Engines'")]
    public void AnExpectationThatCannotBeAskedIsAProblem(string unit, string field, string problem) =>
        new Scene().Play.Expect(Scene.Expect(unit, field, "=", "1")).Should().Be(problem);

    [TestMethod]
    public void AnUnknownTargetNameIsAProblem() =>
        new Scene().Play.Expect(Scene.Expect("a", "target", "=", "zed")).Should().Be("unknown unit 'zed'");

    [TestMethod]
    public void WritingCreatesTheFolderAndKeepsOtherFiles()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "out");
        try
        {
            PlayState.Write(folder, "one", "1\n").Should().BeNull();
            PlayState.Write(folder, "two", "2\n").Should().BeNull();

            File.ReadAllText(Path.Combine(folder, "one.txt")).Should().Be("1\n");
            Directory.GetFiles(folder).Length.Should().Be(2);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(folder)!, true);
        }
    }

    [TestMethod]
    public void AFileThatCannotBeWrittenIsAProblemNotAnException()
    {
        var blocker = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(blocker, "a file where the folder should be");
        try
        {
            var problem = PlayState.Write(Path.Combine(blocker, "out"), "x", "1");

            problem.Should().StartWith("cannot write '");
            problem.Should().Contain("x.txt");
        }
        finally
        {
            File.Delete(blocker);
        }
    }
}
