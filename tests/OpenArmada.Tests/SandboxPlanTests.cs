using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The scene plan of a map sandbox, from maps built in code (INV-0001).
[TestClass]
public class SandboxPlanTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    // Plans the map; each definition is "class" -> odf text, each model is a name the install holds.
    SandboxPlan Plan(BznBuilder map, (string Class, string Odf)[] definitions, params string[] models) =>
        Plan(map, definitions, null, models);

    // `edit` changes the parsed map before planning, for values the BZN reader itself rejects.
    SandboxPlan Plan(
        BznBuilder map,
        (string Class, string Odf)[] definitions,
        Func<BznMap, BznMap>? edit,
        params string[] models
    )
    {
        var install = new GameFileSystem(
            temp.MakeInstall(definitions.Select(d => ($"addon/{d.Class}.odf", d.Odf)).ToArray())
        );
        var parsed = Bzn.Read(map.Build());
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = edit?.Invoke(parsed) ?? parsed,
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };

        return SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), models.Contains);
    }

    static BznBuilder MapOf(params BznBuilder.Obj[] objects)
    {
        var b = new BznBuilder { Background = "" };
        b.Objects.AddRange(objects);

        return b;
    }

    static BznBuilder.Obj Ship(
        string cls = "fbattle",
        int team = 1,
        Vector3? at = null,
        float[]? axes = null,
        string label = "s"
    ) =>
        new()
        {
            Class = cls,
            Team = team,
            Position = at ?? new Vector3(100, 38.5f, 200),
            Label = label,
            Axes = axes,
        };

    static readonly (string, string)[] Fbattle = { ("fbattle", "baseName = fdreadnought") };

    [TestMethod]
    public void AnObjectIsPlacedWithTheDefinitionsBaseNameAtItsMirroredPosition()
    {
        var plan = Plan(MapOf(Ship()), Fbattle, "fdreadnought");
        var o = plan.Objects.Single();
        o.Model.Should().Be("fdreadnought");
        o.Position.Should().Be(new Vector3(100, 38.5f, -200));
    }

    [TestMethod]
    public void AClassWithoutScaleSodLoadsItsModelAtItsStoredSize()
    {
        Plan(MapOf(Ship()), Fbattle, "fdreadnought").Objects.Single().Scale.Should().Be(1f);
    }

    [TestMethod]
    [DataRow("ScaleSOD = 1.3f", 1.3f)]
    [DataRow("scalesod = .8", 0.8f)]
    [DataRow("scaleSOD = 4.0 // a comment", 4f)]
    public void ScaleSodIsReadInAnyCaseWithASuffixOrNoLeadingDigit(string line, float scale)
    {
        var plan = Plan(MapOf(Ship()), new[] { ("fbattle", $"baseName = fdreadnought\n{line}") }, "fdreadnought");
        plan.Objects.Single().Scale.Should().Be(scale);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ADefinitionsOwnScaleSodBeatsAnIncludedOne()
    {
        var own = Plan(
            MapOf(Ship()),
            new[]
            {
                ("fbattle", "#include \"base.odf\"\nbaseName = fdreadnought\nscaleSOD = 1.4"),
                ("base", "scaleSOD = 2"),
            },
            "fdreadnought"
        );
        var inherited = Plan(
            MapOf(Ship()),
            new[] { ("fbattle", "#include \"base.odf\"\nbaseName = fdreadnought"), ("base", "scaleSOD = 2") },
            "fdreadnought"
        );
        own.Objects.Single().Scale.Should().Be(1.4f);
        inherited.Objects.Single().Scale.Should().Be(2f);
    }

    [TestMethod]
    public void AScaleSodThatIsNoNumberIsAGapAndTheStoredSizeIsUsed()
    {
        var plan = Plan(
            MapOf(Ship()),
            new[] { ("fbattle", "baseName = fdreadnought\nscaleSOD = big") },
            "fdreadnought"
        );
        plan.Objects.Single().Scale.Should().Be(1f);
        plan.Reports.Single()
            .Text.Should()
            .Be("scaleSOD is no number, model drawn at its stored size: fbattle (1 object)");
    }

    [TestMethod]
    public void AModelNameMayCarryItsExtension()
    {
        var plan = Plan(MapOf(Ship()), new[] { ("fbattle", "baseName = fdreadnought.sod") }, "fdreadnought");
        plan.Objects.Single().Model.Should().Be("fdreadnought");
    }

    [TestMethod]
    public void WithoutABaseNameTheModelIsTheOneNamedLikeTheClass()
    {
        var plan = Plan(MapOf(Ship("Msun1")), new[] { ("Msun1", "x = 1") }, "Msun1");
        plan.Objects.Single().Model.Should().Be("Msun1");
    }

    [TestMethod]
    public void AnObjectWithNoModelAtAllIsLeftOutWithoutAReport()
    {
        var plan = Plan(MapOf(Ship("waypoint")), new[] { ("waypoint", "x = 1") });
        plan.Objects.Count.Should().Be(0);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void TheOrientationIsTheMapsAxesMirroredLikeTheModelBuilder()
    {
        // Right, Up, Front of a quarter turn about Up: right = +Z, front = -X (map frame).
        var plan = Plan(MapOf(Ship(axes: new float[] { 0, 0, 1, 0, 1, 0, -1, 0, 0 })), Fbattle, "fdreadnought");
        var o = plan.Objects.Single();
        o.AxisX.Should().Be(new Vector3(0, 0, -1));
        o.AxisY.Should().Be(new Vector3(0, 1, 0));
        o.AxisZ.Should().Be(new Vector3(1, 0, 0));
    }

    [TestMethod]
    public void ADegenerateOrientationIsReportedAndUsesTheIdentity()
    {
        var plan = Plan(MapOf(Ship(axes: new float[] { 0, 0, 0, 0, 1, 0, 0, 0, 1 })), Fbattle, "fdreadnought");
        var o = plan.Objects.Single();
        ((o.AxisX, o.AxisY, o.AxisZ)).Should().Be((new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1)));
        var report = plan.Reports.Single();
        report.Cause.Should().Contain("orientation");
        report.Count.Should().Be(1);
    }

    [TestMethod]
    public void NonFiniteAxesAreReportedAndUseTheIdentity()
    {
        var plan = Plan(
            MapOf(Ship()),
            Fbattle,
            m =>
                m with
                {
                    Objects = m
                        .Objects.Select(o =>
                            o with
                            {
                                Right = new Vector3(float.NaN, 0, 0),
                                Front = new Vector3(0, 0, float.PositiveInfinity),
                            }
                        )
                        .ToList(),
                },
            "fdreadnought"
        );
        var o = plan.Objects.Single();
        ((o.AxisX, o.AxisY, o.AxisZ)).Should().Be((new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1)));
        plan.Reports.Single().Cause.Should().Contain("orientation");
    }

    [TestMethod]
    public void CollinearAxesAreReported()
    {
        var plan = Plan(MapOf(Ship(axes: new float[] { 1, 0, 0, 2, 0, 0, 0, 0, 1 })), Fbattle, "fdreadnought");
        plan.Reports.Single().Cause.Should().Contain("orientation");
    }

    [TestMethod]
    public void SmallButIndependentAxesAreAnOrientation()
    {
        var plan = Plan(
            MapOf(Ship(axes: new float[] { 0.05f, 0, 0, 0, 0.05f, 0, 0, 0, 0.05f })),
            Fbattle,
            "fdreadnought"
        );
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ATeamBeyondTheMapsRecordsIsReportedAndUsesItsOwnSlot()
    {
        var plan = Plan(
            MapOf(Ship(team: 8)),
            Fbattle,
            m => m with { Teams = m.Teams.Take(4).ToList() },
            "fdreadnought"
        );
        plan.Objects.Single().Slot.Should().Be(8);
        plan.Reports.Single().Names[0].Should().Contain("team 8 has no record");
    }

    [TestMethod]
    public void ANegativeRecordIsReportedAndUsesTheTeamsOwnSlot()
    {
        var map = MapOf(Ship(team: 2));
        map.TeamColors = new[] { 0, 0, -3, 0, 0, 0, 0, 0, 0 };
        var plan = Plan(map, Fbattle, "fdreadnought");
        plan.Objects.Single().Slot.Should().Be(2);
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "-3" });
    }

    [TestMethod]
    public void ARecordPastTheLastSlotIsReported()
    {
        var map = MapOf(Ship(team: 2));
        map.TeamColors = new[] { 0, 0, TeamColors.SlotNames.Count, 0, 0, 0, 0, 0, 0 };
        var plan = Plan(map, Fbattle, "fdreadnought");
        plan.Objects.Single().Slot.Should().Be(2);
        plan.Reports.Single().Cause.Should().Contain("slot");
    }

    [TestMethod]
    public void AMissingDefinitionIsReportedOnceWithItsCountAndTheObjectsAreLeftOut()
    {
        var plan = Plan(MapOf(Ship("ghost", label: "a"), Ship("ghost", label: "b"), Ship()), Fbattle, "fdreadnought");
        plan.Objects.Count.Should().Be(1);
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "ghost" });
        report.Count.Should().Be(2);
        report.Text.Should().Contain("ghost");
        report.Text.Should().Contain("2");
    }

    [TestMethod]
    public void ADefinitionThatCannotBeReadIsReportedOnceWithItsCountAndTheObjectsAreLeftOut()
    {
        // a compressed archive entry: the install lists ghost.odf, but reading it throws UnsupportedFormatException
        var archive = System.Text.Encoding.Latin1.GetString(
            ZfsBuilder.Build(0, ZfsBuilder.M("ghost.odf", "baseName = fdreadnought", 2))
        );
        var install = new GameFileSystem(
            temp.MakeInstall(("addon/fbattle.odf", "baseName = fdreadnought"), ("addon/x.zfs", archive))
        );
        var map = MapOf(Ship("ghost", label: "a"), Ship("ghost", label: "b"), Ship());
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(map.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        var plan = SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
        plan.Objects.Count.Should().Be(1);
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "ghost" });
        report.Count.Should().Be(2);
        report.Text.Should().Contain("object definition cannot be read");
    }

    [TestMethod]
    public void ADefinitionThatCannotBeReadIsOneErrorEntryWithItsNameAndReason()
    {
        // a compressed archive entry used by two objects: an asset failed to load, one cause (INV-0005, INV-0002)
        var archive = System.Text.Encoding.Latin1.GetString(
            ZfsBuilder.Build(0, ZfsBuilder.M("ghost.odf", "baseName = fdreadnought", 2))
        );
        var install = new GameFileSystem(temp.MakeInstall(("addon/x.zfs", archive)));
        var map = MapOf(Ship("ghost", label: "a"), Ship("ghost", label: "b"));
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(map.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        using var log = new CapturedLog();
        SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
        var entries = log.Lines.Where(l => l.Contains("ghost")).ToList();
        entries.Single().Should().MatchRegex(new Regex(@" ERROR sandbox: object definition ghost\.odf: \S"));
    }

    [TestMethod]
    public void ABaseNameOfAMissingModelIsReportedWithoutAFallback()
    {
        var plan = Plan(MapOf(Ship(), Ship()), Fbattle, "fbattle");
        plan.Objects.Count.Should().Be(0);
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "fdreadnought" });
        report.Count.Should().Be(2);
    }

    [TestMethod]
    public void AnObjectOfClassLabelAsteroidFieldIsNotPlacedAsAModelObject()
    {
        // The map stores the class name ("mafield"); the definition's classLabel says it is an asteroid field,
        // and the model its baseName names is not in the install.
        var plan = Plan(MapOf(Ship("mafield")), new[] { ("mafield", "classLabel = AsteroidField\nbaseName = sscr_1") });
        plan.Objects.Count.Should().Be(0);
        plan.Reports.Any(r => r.Names.Contains("sscr_1")).Should().BeFalse();
    }

    [TestMethod]
    public void TheObstaclesAreTheFieldsByTheirRadiusAndThePlanetsByTheirModelRadius()
    {
        const string field =
            "classLabel = AsteroidField\nminAsteroids = 1\nmaxAsteroids = 2\nfieldRadius = 50\nrotationSpeed = 1\norbitingSpeed = 1";
        var plan = Plan(
            MapOf(
                Ship("mafield", at: new Vector3(1, 2, 3)),
                Ship("mearth", at: new Vector3(10, 20, 30), label: "earth"),
                Ship("fbattle", at: new Vector3(7, 7, 7), label: "ship")
            ),
            new[]
            {
                ("mafield", field),
                ("mearth", "classLabel = planet_obj\nbaseName = mplanet"),
                ("fbattle", "classLabel = ship\nbaseName = fdreadnought"),
            },
            "master",
            "mplanet",
            "fdreadnought"
        );
        var radii = new List<string>();
        var obstacles = plan.Obstacles(o =>
        {
            radii.Add(o.Label);

            return 33;
        });
        obstacles
            .ToArray()
            .Should()
            .BeEquivalentTo(
                new[] { new Obstacle(new Vector3(1, 2, -3), 50, true), new Obstacle(new Vector3(10, 20, -30), 33) }
            );
        radii.Should().Equal(new[] { "earth" }); // only the planet's model is asked for
    }

    const string HoleKeys =
        "classLabel = blackhole_obj\nbaseName = hole\nGravityRadius = 450\nEventRadius = 70\nGravityForce = 60\nRotation = 0.5\ndistanceBelowGrid = 70";

    [TestMethod]
    public void ABlackHoleIsReadFromItsDefinitionAndItsCenterIsLoweredByDistanceBelowGrid()
    {
        var plan = Plan(
            MapOf(Ship("mblk", at: new Vector3(10, 20, 30), label: "hole1")),
            new[] { ("mblk", HoleKeys) },
            "hole"
        );
        var hole = plan.BlackHoles.Single();
        hole.Object.Should().BeSameAs(plan.Objects.Single());
        hole.Center.Should().Be(new Vector3(10, -50, -30)); // the placed position, Z mirrored, 70 lower
        hole.GravityRadius.Should().Be(450f);
        hole.EventRadius.Should().Be(70f);
        hole.GravityForce.Should().Be(60f);
        hole.Rotation.Should().Be(0.5f);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ABlackHoleDefinitionWithoutKeysTakesTheGamesDefaultsAndEachMissingKeyIsReportedOnce()
    {
        using var log = new CapturedLog();
        var plan = Plan(
            MapOf(Ship("mblk", label: "one"), Ship("mblk", label: "two")),
            new[] { ("mblk", "classLabel = blackhole_obj\nbaseName = hole") },
            "hole"
        );
        plan.BlackHoles.Count.Should().Be(2);
        foreach (var hole in plan.BlackHoles)
        {
            hole.GravityRadius.Should().Be(50f);
            hole.EventRadius.Should().Be(10f);
            hole.GravityForce.Should().Be(50f);
            hole.Rotation.Should().Be(0.02f);
            hole.Center.Y.Should().Be(38.5f); // no lowering
        }

        var report = plan.Reports.Single(r => r.Cause.Contains("missing", StringComparison.Ordinal));
        report.Count.Should().Be(2);
        report
            .Names.ToArray()
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "mblk: GravityRadius",
                    "mblk: EventRadius",
                    "mblk: GravityForce",
                    "mblk: Rotation",
                    "mblk: distanceBelowGrid",
                }
            );
        log.Lines.Count(l => l.Contains("GravityForce", StringComparison.Ordinal)).Should().Be(1, log.Text);
    }

    [TestMethod]
    public void ABlackHoleDefinitionMissingOnlyGravityForceUsesFiftyAndReportsItOnce()
    {
        var plan = Plan(MapOf(Ship("mblk")), new[] { ("mblk", HoleKeys.Replace("GravityForce = 60\n", "")) }, "hole");
        plan.BlackHoles.Single().GravityForce.Should().Be(50f);
        plan.BlackHoles.Single().GravityRadius.Should().Be(450f);
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "mblk: GravityForce" });
    }

    [TestMethod]
    public void ABlackHoleKeyThatIsNoNumberOrANegativeRadiusIsReportedAndTheDefaultIsUsed()
    {
        var plan = Plan(
            MapOf(Ship("mblk")),
            new[]
            {
                (
                    "mblk",
                    "classLabel = blackhole_obj\nbaseName = hole\nGravityRadius = big\nEventRadius = -3\nGravityForce = 1 2\nRotation = 0.1\ndistanceBelowGrid = 0"
                ),
            },
            "hole"
        );
        var hole = plan.BlackHoles.Single();
        hole.GravityRadius.Should().Be(50f);
        hole.EventRadius.Should().Be(10f);
        hole.GravityForce.Should().Be(50f);
        hole.Rotation.Should().Be(0.1f);
        var report = plan.Reports.Single();
        report
            .Names.ToArray()
            .Should()
            .BeEquivalentTo(new[] { "mblk: GravityRadius", "mblk: EventRadius", "mblk: GravityForce" });
    }

    [TestMethod]
    public void ABlackHoleWhoseModelIsMissingIsNotPlacedAndHasNoPull()
    {
        var plan = Plan(MapOf(Ship("mblk")), new[] { ("mblk", HoleKeys) });
        plan.BlackHoles.Count.Should().Be(0);
    }

    [TestMethod]
    public void APlanetWithoutAModelRadiusPushesNothingAndAPlanetWithoutAModelIsNotPlaced()
    {
        var plan = Plan(
            MapOf(Ship("mearth", label: "bare"), Ship("mearth", label: "nomodel")),
            new[] { ("mearth", "classLabel = planet_obj\nbaseName = mplanet") },
            "mplanet"
        );
        plan.Obstacles(_ => 0).Count.Should().Be(0);
        plan.Obstacles(_ => float.NaN).Count.Should().Be(0);
        var missing = Plan(MapOf(Ship("mearth")), new[] { ("mearth", "classLabel = planet_obj\nbaseName = mplanet") });
        missing.Obstacles(_ => 30).Count.Should().Be(0);
    }

    [TestMethod]
    public void AnAsteroidFieldIsPlannedWithItsRocksAndItsGapsAreReported()
    {
        const string odf =
            "classLabel = AsteroidField\nminAsteroids = 1\nmaxAsteroids = 2\nfieldRadius = 50\nrotationSpeed = 1\norbitingSpeed = 1";
        var plan = Plan(MapOf(Ship("mafield")), new[] { ("mafield", odf) }, "master", "master1");
        plan.Fields.Count.Should().Be(1);
        plan.Reports.Count.Should().Be(1); // six of the eight models are missing
        plan.Reports.Single().Names.Count.Should().Be(6);
    }

    [TestMethod]
    public void AGapOfOneCauseOnManyObjectsIsOneWarnEntryWithTheLabelLine()
    {
        using var log = new CapturedLog();
        var plan = Plan(
            MapOf(Ship(), Ship(), Ship("fother")),
            Fbattle.Append(("fother", "baseName = fdreadnought")).ToArray()
        );
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" WARN sandbox: " + plan.Reports.Single().Text);
    }

    [TestMethod]
    public void AnAsteroidFieldsGapIsLoggedOnceBySandboxPlanAndNotAgain()
    {
        const string odf =
            "classLabel = AsteroidField\nminAsteroids = 1\nmaxAsteroids = 2\nfieldRadius = 50\nrotationSpeed = 1\norbitingSpeed = 1";
        using var log = new CapturedLog();
        var plan = Plan(MapOf(Ship("mafield")), new[] { ("mafield", odf) }, "master", "master1");
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(plan.Reports.Single().Text);
    }

    [TestMethod]
    public void APlanWithoutGapsLogsNothing()
    {
        using var log = new CapturedLog();
        Plan(MapOf(Ship()), Fbattle, "fdreadnought");
        log.Lines.Count.Should().Be(0);
    }

    [TestMethod]
    public void ATeamUsesTheSlotItsMapRecordGives()
    {
        var map = MapOf(Ship(team: 2));
        map.TeamColors = new[] { 0, 0, 9, 0, 0, 0, 0, 0, 0 };
        Plan(map, Fbattle, "fdreadnought").Objects.Single().Slot.Should().Be(9);
    }

    [TestMethod]
    public void ARecordOfZeroUsesTheSlotOfTheTeamsOwnNumber()
    {
        var map = MapOf(Ship(team: 3), Ship(team: 0));
        map.TeamColors = new int[9];
        Plan(map, Fbattle, "fdreadnought").Objects.Select(o => o.Slot).ToArray().Should().Equal(new[] { 3, 0 });
    }

    [TestMethod]
    public void ASlotOutsideTheGamesSlotsIsReportedAndUsesTheStandIn()
    {
        var map = MapOf(Ship(team: 2), Ship(team: 2));
        map.TeamColors = new[] { 0, 0, 30, 0, 0, 0, 0, 0, 0 };
        var plan = Plan(map, Fbattle, "fdreadnought");
        plan.Objects.Select(o => o.Slot).ToArray().Should().Equal(new[] { 2, 2 });
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "30" });
        report.Count.Should().Be(2);
        report.Cause.Should().Contain("slot");
    }

    [TestMethod]
    public void SlotOfATeamIsTheSlotItsMapRecordGivesAndReportsNothingMore()
    {
        var map = MapOf(Ship(team: 2));
        map.TeamColors = new[] { 0, 0, 30, 0, 9, 0, 0, 0, 0 };
        var plan = Plan(map, Fbattle, "fdreadnought");
        var reported = plan.Reports.Count;

        plan.SlotOf(4).Should().Be(9);
        plan.SlotOf(2).Should().Be(2); // the unusable record 30: the team's own slot
        plan.SlotOf(8).Should().Be(8); // a record of 0: the team's own slot
        plan.SlotOf(40).Should().Be(0); // a team beyond the records and the slots
        plan.Reports.Count.Should().Be(reported);
    }

    [TestMethod]
    public void ObjectsOfOneModelOnDifferentTeamsGetDifferentSlots()
    {
        var plan = Plan(MapOf(Ship(team: 1), Ship(team: 2)), Fbattle, "fdreadnought");
        plan.Objects.Select(o => o.Slot).ToArray().Should().Equal(new[] { 1, 2 });
    }

    [TestMethod]
    public void TheAmbientLightAndTheBackgroundModelAreTheMaps()
    {
        var map = MapOf();
        map.Ambient = new[] { 0.1f, 0.2f, 0.3f };
        map.Background = "mbgnebula.sod";
        var plan = Plan(map, Array.Empty<(string, string)>(), "mbgnebula");
        plan.Ambient.Should().Be(new Vector3(0.1f, 0.2f, 0.3f));
        plan.Background.Should().Be("mbgnebula");
        plan.Bounds.Width.Should().Be(6400f);
    }

    [TestMethod]
    public void AMissingBackgroundModelIsReportedAndTheMapStillPlans()
    {
        var map = MapOf(Ship());
        map.Background = "mbgstars.sod";
        var plan = Plan(map, Fbattle, "fdreadnought");
        plan.Background.Should().BeNull();
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "mbgstars" });
        plan.Objects.Count.Should().Be(1);
    }

    // A map can stack two objects of the same values; each is its own value, so every collection keeps both.
    [TestMethod]
    public void TwoPlacedObjectsWithIdenticalFieldsAreTwoValues()
    {
        PlacedObject Twin() =>
            new()
            {
                Label = "s",
                Class = "fbattle",
                Model = "fdreadnought",
                Team = 1,
                Slot = 0,
                Position = new Vector3(1, 2, 3),
                AxisX = Vector3.UnitX,
                AxisY = Vector3.UnitY,
                AxisZ = Vector3.UnitZ,
            };
        var (one, two) = (Twin(), Twin());
        two.Should().NotBe(one);
        new HashSet<PlacedObject> { one, two }
            .Count.Should()
            .Be(2);
        new Dictionary<PlacedObject, int> { [one] = 1, [two] = 2 }
            .Count.Should()
            .Be(2);
    }

    [TestMethod]
    public void AMapOfTwoIdenticalObjectsPlansBoth()
    {
        var plan = Plan(MapOf(Ship(), Ship()), Fbattle, "fdreadnought");
        plan.Objects.Count.Should().Be(2);
        plan.Objects[1].Should().NotBeSameAs(plan.Objects[0]);
        plan.Objects.Distinct().Count().Should().Be(2);
    }

    const string FieldKeys =
        "classLabel = asteroidfield\nminAsteroids = 1\nmaxAsteroids = 2\nfieldRadius = 100\nrotationSpeed = 1\norbitingSpeed = 1";

    static readonly string[] Masters =
    [
        "master",
        "master1",
        "master2",
        "master3",
        "master4",
        "master5",
        "master6",
        "master7",
    ];

    // the class-specific tokens of an asteroid field object (loader 0x44f8e0): have_belt, and for a belt the closest offset, three floats,
    // and the path label with its length
    static byte[][] BeltRecord(string label) =>
        [
            BznBuilder.Bool(true),
            BznBuilder.Vec(Vector3.Zero),
            BznBuilder.Float(1),
            BznBuilder.Float(1),
            BznBuilder.Float(0.04f),
            BznBuilder.Int(label.Length),
            BznBuilder.Str(label, label.Length),
        ];

    static BznBuilder.Obj FieldObject(string label, byte[][]? prefix, Vector3? at = null) =>
        Ship("mafield", 0, at ?? new Vector3(500, 20, 700), label: label) with
        {
            Prefix = prefix,
        };

    [TestMethod]
    public void AnAsteroidFieldWithoutABeltIsASiteAtItsMirroredPosition()
    {
        var plan = Plan(MapOf(FieldObject("f", [BznBuilder.Bool(false)])), new[] { ("mafield", FieldKeys) }, Masters);
        var site = plan.AsteroidSites.Single();
        ((site.Label, site.Class, site.Center)).Should().Be(("f", "mafield", new Vector3(500, 20, -700)));
        site.Belt.Should().BeNull();
        plan.AsteroidSites.Count(s => s.Belt != null).Should().Be(0);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AFieldWithABeltOfATypeThreePathIsABeltAlongThePathsMirroredPoints()
    {
        var map = MapOf(FieldObject("f", BeltRecord("path_1")));
        map.Paths.Add(("other", new[] { new Vector3(9, 9, 9) }));
        map.Paths.Add(("path_1", new[] { new Vector3(1, 20, 2), new Vector3(30, 20, 40) }));
        map.PathTypes["path_1"] = 3;
        var plan = Plan(map, new[] { ("mafield", FieldKeys) }, Masters);
        var belt = plan.AsteroidSites.Single(s => s.Belt != null);
        belt.Belt!.ToArray().Should().Equal(new[] { new Vector3(1, 20, -2), new Vector3(30, 20, -40) });
        belt.Center.Should().Be(new Vector3(500, 20, -700));
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ABeltWhosePathIsNotOfTypeThreeIsAPlainFieldAsTheGameClearsIt()
    {
        var map = MapOf(FieldObject("f", BeltRecord("path_1")));
        map.Paths.Add(("path_1", new[] { new Vector3(1, 20, 2) }));
        map.PathTypes["path_1"] = 2;
        var plan = Plan(map, new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.Single().Belt.Should().BeNull();
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ABeltWhosePathIsMissingIsAPlainFieldAndAGapNamesTheFields()
    {
        var plan = Plan(
            MapOf(FieldObject("a", BeltRecord("gone")), FieldObject("b", BeltRecord("gone"))),
            new[] { ("mafield", FieldKeys) },
            Masters
        );
        plan.AsteroidSites.Count.Should().Be(2);
        plan.AsteroidSites.All(s => s.Belt == null).Should().BeTrue();
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "a", "b" });
        report.Count.Should().Be(2);
    }

    [TestMethod]
    public void ABeltLabelWithNoNulReadsToTheRecordsEndAndFindsThePathNamedByTheWholeLabel()
    {
        // the record is exactly as long as the label, so no NUL ends it; a path named by a prefix of it is not the one
        var map = MapOf(FieldObject("f", BeltRecord("path_long")));
        map.Paths.Add(("path", new[] { new Vector3(9, 9, 9) }));
        map.Paths.Add(("path_long", new[] { new Vector3(1, 20, 2) }));
        map.PathTypes["path"] = 3;
        map.PathTypes["path_long"] = 3;
        var plan = Plan(map, new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.Single().Belt!.ToArray().Should().Equal(new[] { new Vector3(1, 20, -2) });
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnEmptyBeltLabelIsAPlainFieldAndOneGapNamesTheFieldsLabelOrItsClassWhenTheLabelIsEmpty()
    {
        byte[][] Empty() =>
            [
                BznBuilder.Bool(true),
                BznBuilder.Vec(Vector3.Zero),
                BznBuilder.Float(1),
                BznBuilder.Float(1),
                BznBuilder.Float(0.04f),
                BznBuilder.Int(4),
                BznBuilder.Str("", 4),
            ];
        var map = MapOf(FieldObject("named", Empty()), FieldObject("", Empty()));
        map.Paths.Add(("", new[] { new Vector3(9, 9, 9) })); // a path with an empty name is never matched
        map.PathTypes[""] = 3;
        var plan = Plan(map, new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.All(s => s.Belt == null).Should().BeTrue();
        var report = plan.Reports.Should().ContainSingle().Which;
        report.Cause.Should().Contain("path missing");
        report.Names.ToArray().Should().Equal(new[] { "named", "mafield" });
        report.Count.Should().Be(2);
    }

    [TestMethod]
    public void AnUnknownBeltLabelIsAPlainFieldAndOneGapNamesTheFieldNotThePath()
    {
        var map = MapOf(FieldObject("f", BeltRecord("gone")));
        map.Paths.Add(("other", new[] { new Vector3(9, 9, 9) }));
        var plan = Plan(map, new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.Single().Belt.Should().BeNull();
        plan.Reports.Should().ContainSingle().Which.Names.ToArray().Should().Equal(new[] { "f" });
    }

    [TestMethod]
    public void ABeltRecordThatCannotBeReadIsAGapAndTheFieldStaysAPlainSite()
    {
        var truncated = new[] { BznBuilder.Bool(true), BznBuilder.Int(5) };
        var plan = Plan(MapOf(FieldObject("f", truncated)), new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.Single().Belt.Should().BeNull();
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "mafield" });
        plan.Reports.Single().Cause.Should().Contain("belt");
    }

    [TestMethod]
    public void AFieldWithNoClassRecordOfItsOwnIsAPlainSite()
    {
        // a layout's field has no tokens; the plan reads both through the same code (INV-0009)
        var plan = Plan(MapOf(FieldObject("f", null)), new[] { ("mafield", FieldKeys) }, Masters);
        plan.AsteroidSites.Single().Belt.Should().BeNull();
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AFieldWhoseRocksCannotBePlannedIsStillASite()
    {
        var plan = Plan(MapOf(FieldObject("f", null)), new[] { ("mafield", "classLabel = asteroidfield") }, Masters);
        plan.Fields.Count.Should().Be(0);
        plan.AsteroidSites.Count.Should().Be(1);
    }

    const string NebulaKeys =
        "classLabel = nebula_obj\neffectRadius = 100\ncraft_speed_coefficient = 0.6\ncraft_speed_limit = 3\npathing_cost = 400";

    [TestMethod]
    public void ANebulaIsPlannedWithItsKindRadiusAndPathCostAtItsMirroredPosition()
    {
        var plan = Plan(
            MapOf(Ship("mnebula3", 0, new Vector3(1000, 0, 2000), label: "neb")),
            new[] { ("mnebula3", NebulaKeys) }
        );
        var nebula = plan.Nebulae.Single();
        nebula.Label.Should().Be("neb");
        nebula.Class.Should().Be("mnebula3");
        nebula.Kind.Should().Be(3);
        nebula.Center.Should().Be(new Vector3(1000, 0, -2000));
        nebula.EffectRadius.Should().Be(100f);
        nebula.PathingCost.Should().Be(400f);
        plan.Reports.Count.Should().Be(0);
        plan.Objects.Count.Should().Be(0); // its model is not in the install, and no gap says so: nothing new is drawn
    }

    [TestMethod]
    public void ANebulaPlansTheKindsValuesAndTheGridGivesThemToAShipInIt()
    {
        var plan = Plan(MapOf(Ship("mnebula3", 0, new Vector3(1000, 0, 2000))), new[] { ("mnebula3", NebulaKeys) });
        var kind = plan.NebulaKinds.Single();
        ((kind.Kind, kind.Coefficient, kind.Limit)).Should().Be((3, 0.6f, 3f));
        plan.NebulaGrid.At(new Vector3(1010, 30, -2010)).Single().Should().Be(kind);
        plan.NebulaGrid.At(new Vector3(1500, 30, -2010)).Count.Should().Be(0);
    }

    [TestMethod]
    public void ANebulaOfAnyOtherClassNameIsKindFiveAndTakesTheValuesOfMnebulaFive()
    {
        var plan = Plan(
            MapOf(Ship("mxneb", 0, new Vector3(1000, 0, 2000))),
            new[]
            {
                ("mxneb", "classLabel = nebula_obj\neffectRadius = 100\ncraft_speed_coefficient = 0.1"),
                ("mnebula5", "classLabel = nebula_obj\neffectRadius = 100\ncraft_speed_coefficient = 0.8"),
            }
        );
        plan.Nebulae.Single().Kind.Should().Be(5);
        plan.NebulaKinds.Single().Coefficient.Should().Be(0.8f); // the class of the kind, though the map places none
    }

    [TestMethod]
    public void ANebulaClassOfAnotherCaseThanTheKindNameIsKindFiveAsTheGameComparesTheNameExactly()
    {
        var plan = Plan(
            MapOf(Ship("MNebula3", 0, new Vector3(1000, 0, 2000))),
            new[]
            {
                ("MNebula3", "classLabel = nebula_obj\neffectRadius = 100"),
                ("mnebula5", "classLabel = nebula_obj\neffectRadius = 100\ncraft_speed_coefficient = 0.8"),
            }
        );
        plan.Nebulae.Single().Kind.Should().Be(5);
        plan.NebulaKinds.Single().Kind.Should().Be(5);
    }

    const string RtsCfg = "int CANNOT_PATH_INTO_COST = 300;";

    // Plans a map whose install holds the definitions and, where given, the game constants of RTS_CFG.h.
    SandboxPlan PlanWithConstants(BznBuilder map, (string Class, string Odf)[] definitions, string? constants)
    {
        var files = definitions.Select(d => ($"addon/{d.Class}.odf", d.Odf)).ToList();
        if (constants != null)
        {
            files.Add(("RTS_CFG.h", constants));
        }

        var install = new GameFileSystem(temp.MakeInstall(files.ToArray()));
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(map.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };

        return SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
    }

    [TestMethod]
    public void AnOmittedSpeedKeyTakesTheGamesDefaultsWithoutAGap()
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0)),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100\npathing_cost = 5") },
            RtsCfg
        );
        ((plan.NebulaKinds.Single().Coefficient, plan.NebulaKinds.Single().Limit)).Should().Be((0.5f, -1f));
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnOmittedPathingCostIsOneBelowCannotPathIntoCostOfTheInstallsConstants()
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0)),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100") },
            RtsCfg
        );
        plan.Nebulae.Single().PathingCost.Should().Be(299f);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnOmittedPathingCostWithoutTheConstantIsThe199OfTheGamesStaticValueAndOneGap()
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0, label: "a"), Ship("mnebula1", 0, label: "b")),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100") },
            null
        );
        plan.Nebulae.Count.Should().Be(2);
        plan.Nebulae.All(n => n.PathingCost == 199f).Should().BeTrue();
        var report = plan.Reports.Single(r => r.Cause.Contains("CANNOT_PATH_INTO_COST", StringComparison.Ordinal));
        plan.Reports.Count.Should().Be(1);
        report.Names.Count.Should().Be(1);
    }

    [TestMethod]
    [DataRow("int OTHER_CONSTANT = 300;")] // the header lacks the constant
    [DataRow("int CANNOT_PATH_INTO_COST = lots;")] // the constant is no number
    public void AnOmittedPathingCostWithAHeaderThatGivesNoNumberIsTheStaticValueAndOneGap(string constants)
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0)),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100") },
            constants
        );
        plan.Nebulae.Single().PathingCost.Should().Be(199f);
        plan.Reports.Count(r => r.Cause.Contains("CANNOT_PATH_INTO_COST", StringComparison.Ordinal)).Should().Be(1);
    }

    [TestMethod]
    [DataRow("float CANNOT_PATH_INTO_COST = 3.5e38;")] // overflows a float
    [DataRow("#define CANNOT_PATH_INTO_COST 1e400")] // overflows a double, which the reader returns as infinity
    public void ACannotPathIntoCostThatIsNoFiniteFloatIsTheStaticValueAndOneGapNamingTheCase(string constants)
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0, label: "a"), Ship("mnebula1", 0, label: "b")),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100") },
            constants
        );
        plan.Nebulae.Count.Should().Be(2);
        plan.Nebulae.All(n => n.PathingCost == 199f).Should().BeTrue();
        var report = plan.Reports.Should().ContainSingle().Which;
        report.Cause.Should().Contain("missing, no number, or no finite number");
        report.Names.Count.Should().Be(1);
    }

    [TestMethod]
    public void ANebulaWithAPathingCostNeedsNoConstantAndReportsNoGap()
    {
        var plan = PlanWithConstants(
            MapOf(Ship("mnebula1", 0)),
            new[] { ("mnebula1", "classLabel = nebula_obj\neffectRadius = 100\npathing_cost = 5") },
            null
        );
        plan.Nebulae.Single().PathingCost.Should().Be(5f);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void OnlyTheKindClassesOfThePlacedNebulaeAreResolved()
    {
        // mnebula1 is in the install and cannot be read, and no placed nebula is of kind 1: no ERROR, no gap
        var archive = System.Text.Encoding.Latin1.GetString(
            ZfsBuilder.Build(0, ZfsBuilder.M("mnebula1.odf", "classLabel = nebula_obj", 2))
        );
        var install = new GameFileSystem(
            temp.MakeInstall(("addon/mnebula3.odf", NebulaKeys), ("RTS_CFG.h", RtsCfg), ("addon/x.zfs", archive))
        );
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(MapOf(Ship("mnebula3", 0)).Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        using var log = new CapturedLog();
        var plan = SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
        plan.NebulaKinds.Single().Kind.Should().Be(3);
        plan.Reports.Count.Should().Be(0);
        log.Lines.Count(l => l.Contains("mnebula1", StringComparison.Ordinal)).Should().Be(0, log.Text);
    }

    [TestMethod]
    public void ANebulaWithoutAUsableEffectRadiusIsAGapNamingItAndTheMapOpens()
    {
        var plan = Plan(
            MapOf(Ship("mnebula1", 0, label: "a"), Ship("mnebula2", 0, label: "b"), Ship()),
            new[]
            {
                ("mnebula1", "classLabel = nebula_obj"),
                ("mnebula2", "classLabel = nebula_obj\neffectRadius = wide"),
                ("fbattle", "baseName = fdreadnought"),
            },
            "fdreadnought"
        );
        plan.Nebulae.Count.Should().Be(0);
        plan.Objects.Count.Should().Be(1);
        var report = plan.Reports.Single(r => r.Cause.Contains("effectRadius", StringComparison.Ordinal));
        report.Names.ToArray().Should().BeEquivalentTo(new[] { "mnebula1", "mnebula2" });
        report.Count.Should().Be(2);
    }

    [TestMethod]
    public void ASpeedKeyThatIsNoNumberIsAGapAndTheGamesDefaultIsUsed()
    {
        var plan = Plan(
            MapOf(Ship("mnebula3", 0)),
            new[]
            {
                (
                    "mnebula3",
                    "classLabel = nebula_obj\neffectRadius = 100\npathing_cost = 5\ncraft_speed_coefficient = slow"
                ),
            }
        );
        plan.NebulaKinds.Single().Coefficient.Should().Be(0.5f);
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "mnebula3: craft_speed_coefficient" });
    }

    [TestMethod]
    public void ANebulaKindClassThatCannotBeReadIsAGapNamingItAndTheGamesDefaultsAreUsed()
    {
        var archive = System.Text.Encoding.Latin1.GetString(
            ZfsBuilder.Build(0, ZfsBuilder.M("mnebula5.odf", "classLabel = nebula_obj", 2))
        );
        var install = new GameFileSystem(
            temp.MakeInstall(
                ("addon/mxneb.odf", "classLabel = nebula_obj\neffectRadius = 100"),
                ("addon/x.zfs", archive)
            )
        );
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(MapOf(Ship("mxneb", 0)).Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        using var log = new CapturedLog();
        var plan = SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
        plan.Nebulae.Count.Should().Be(1);
        plan.NebulaKinds.Single().Coefficient.Should().Be(0.5f);
        var report = plan.Reports.Single(r => r.Cause.Contains("nebula kind", StringComparison.Ordinal));
        report.Names.ToArray().Should().Equal(new[] { "mnebula5" });
        log.Lines.Count(l => l.Contains("mnebula5", StringComparison.Ordinal)).Should().Be(1, log.Text); // one ERROR, no WARN
    }
}
