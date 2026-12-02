using System;
using System.Linq;
using System.Numerics;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Diagnostics;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// Opening a map sandbox from the command line's values, on installs built in code (INV-0001).
[TestClass]
public class MapSandboxTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static readonly string[] NoProblems = Array.Empty<string>();

    string Install(string mapFile = "bzn/2duel.bzn", string? content = null)
    {
        var b = new BznBuilder { Background = "" };
        b.Objects.Add(
            new()
            {
                Class = "fbattle",
                Team = 1,
                Position = new Vector3(1, 2, 3),
            }
        );

        return temp.MakeInstall(
            (mapFile, content ?? Encoding.Latin1.GetString(b.Build())),
            ("addon/fbattle.odf", "baseName = fdreadnought"),
            ("SOD/fdreadnought.sod", "")
        );
    }

    [TestMethod]
    [DataRow("2duel")]
    [DataRow("BZN/2DUEL.BZN")]
    public void ASpellingOfTheMapOpensItsPlan(string spelling)
    {
        var sandbox = MapSandbox.Open(Install(), spelling, NoProblems);
        sandbox.Problem.Should().BeNull();
        sandbox.Plan!.Objects.Count.Should().Be(1);
    }

    [TestMethod]
    public void AMissingInstallIsAProblemNamingIt()
    {
        var sandbox = MapSandbox.Open("/no/such/install", "2duel", NoProblems);
        sandbox.Problem.Should().Contain("/no/such/install");
        sandbox.Plan.Should().BeNull();
    }

    [TestMethod]
    public void NoInstallGivenIsAProblem()
    {
        MapSandbox.Open(null, "2duel", NoProblems).Problem.Should().Contain("--game");
    }

    [TestMethod]
    public void ACommandLineProblemIsShownInPlaceOfTheScene()
    {
        var sandbox = MapSandbox.Open(Install(), null, new[] { "--map needs a value" });
        sandbox.Problem.Should().Contain("--map needs a value");
        sandbox.Plan.Should().BeNull();
    }

    [TestMethod]
    public void ASandboxThatCannotOpenIsOneErrorEntry()
    {
        using var log = new CapturedLog();
        var sandbox = MapSandbox.Open(Install(), "nope", NoProblems);
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().Contain(" ERROR sandbox: ");
        line.Should().EndWith(sandbox.Problem!);
    }

    [TestMethod]
    public void ACommandLineProblemIsNotLoggedAgainBySandbox()
    {
        using var log = new CapturedLog();
        MapSandbox.Open(Install(), null, new[] { "--map needs a value" });
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().Contain(" ERROR sandbox: ");
        line.Should().NotContain("--map needs a value");
    }

    [TestMethod]
    public void AnOpenedMapIsOneInfoEntryWithItsNameAndCounts()
    {
        var sandbox = MapSandbox.Open(Install(), "2duel", NoProblems);
        using var log = new CapturedLog();
        sandbox.LogOpened(units: 1);
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" INFO sandbox: map opened: bzn/2duel.bzn, 1 objects, 1 units");
    }

    [TestMethod]
    public void AModelThatCannotBeReadIsOneErrorEntryWithItsNameAndReasonAndTheLabelLine()
    {
        using var log = new CapturedLog();
        var text = MapSandbox.LogUnreadableModel("fdreadnought", "bad magic");
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" ERROR sandbox: " + text);
        text.Should().Contain("fdreadnought");
        text.Should().Contain("bad magic");
    }

    [TestMethod]
    public void ASavedScreenshotIsOneInfoEntryWithItsAbsolutePath()
    {
        using var log = new CapturedLog();
        ViewerLog.Screenshot(Area.Sandbox, "shot.png", null);
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" INFO sandbox: screenshot saved: " + Log.Quote(System.IO.Path.GetFullPath("shot.png")));
    }

    [TestMethod]
    public void AScreenshotThatFailedToSaveIsOneErrorEntryWithPathAndReason()
    {
        using var log = new CapturedLog();
        ViewerLog.Screenshot(Area.Sandbox, "shot.png", "ERR_FILE_CANT_WRITE");
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().Contain(" ERROR sandbox: ");
        line.Should().Contain(Log.Quote(System.IO.Path.GetFullPath("shot.png")));
        line.Should().Contain("ERR_FILE_CANT_WRITE");
    }

    [TestMethod]
    public void AnUnknownMapIsAProblemNamingIt()
    {
        MapSandbox.Open(Install(), "nope", NoProblems).Problem.Should().Contain("'nope'");
    }

    [TestMethod]
    public void ACorruptMapIsAProblemNamingItAndItsReason()
    {
        var sandbox = MapSandbox.Open(Install(content: "not a map\r\n"), "2duel", NoProblems);
        sandbox.Problem.Should().Contain("2duel");
        sandbox.Problem.Should().Contain("not a BZN map");
        sandbox.Plan.Should().BeNull();
    }

    string LayoutFile(string objects, string top = "")
    {
        var path = System.IO.Path.Combine(temp.MakeDir(), "duel.jsonc");
        System.IO.File.WriteAllText(
            path,
            $$"""{ "bounds": { "minX": 0, "maxX": 100, "minZ": 0, "maxZ": 100 }, {{top}} "objects": [ {{objects}} ] }"""
        );

        return path;
    }

    const string Battleship = """{ "class": "fbattle", "team": 1, "position": [1, 2, 3] }""";

    [TestMethod]
    public void ALayoutOpensThePlanOfExactlyItsObjects()
    {
        var path = LayoutFile(Battleship + ", " + Battleship);
        var sandbox = MapSandbox.OpenLayout(Install(), path, NoProblems);
        sandbox.Problem.Should().BeNull();
        sandbox.Name.Should().Be(path);
        sandbox.Plan!.Objects.Count.Should().Be(2);
        sandbox.Plan.Objects.All(o => o.Class == "fbattle" && o.Team == 1).Should().BeTrue();
        sandbox.Plan.Objects[0].Position.Should().Be(new Vector3(1, 2, -3));
        sandbox.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ALayoutProblemIsReportedWithNoInstallGiven()
    {
        var path = LayoutFile("""{ "class": "fbattle", "team": 9, "position": [0, 0, 0] }""");
        var sandbox = MapSandbox.OpenLayout(null, path, NoProblems);
        sandbox.Problem.Should().Be($"layout '{path}': objects[0].team: team 9 is outside 0..8");
        sandbox.Plan.Should().BeNull();
    }

    [TestMethod]
    public void AMissingLayoutIsOneErrorEntryAndNoScene()
    {
        using var log = new CapturedLog();
        var sandbox = MapSandbox.OpenLayout(Install(), "/no/such/layout.jsonc", NoProblems);
        sandbox.Problem.Should().StartWith("layout '/no/such/layout.jsonc': cannot be read: ");
        sandbox.Plan.Should().BeNull();
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" ERROR sandbox: " + sandbox.Problem);
    }

    [TestMethod]
    public void ALayoutCommandLineProblemIsShownInPlaceOfTheScene()
    {
        var sandbox = MapSandbox.OpenLayout(Install(), null, new[] { "--layout needs a value" });
        sandbox.Problem.Should().Contain("--layout needs a value");
        sandbox.Plan.Should().BeNull();
    }

    [TestMethod]
    public void AClassTheInstallLacksIsAGapAndTheRestOfTheLayoutOpens()
    {
        var path = LayoutFile(Battleship + """, { "class": "nosuch", "team": 2, "position": [0, 0, 0] }""");
        var plan = MapSandbox.OpenLayout(Install(), path, NoProblems).Plan!;
        plan.Objects.Count.Should().Be(1);
        plan.Reports.Should().ContainSingle().Which.Text.Should().Contain("nosuch");
    }

    [TestMethod]
    public void AnObjectOutsideTheBoundsReachesThePlanAsOnAMap()
    {
        var path = LayoutFile("""{ "class": "fbattle", "team": 1, "position": [500, 0, -50] }""");
        var plan = MapSandbox.OpenLayout(Install(), path, NoProblems).Plan!;
        plan.Objects.Should().ContainSingle().Which.Position.Should().Be(new Vector3(500, 0, 50));
    }

    [TestMethod]
    public void AnEmptyObjectListOpensAnEmptyScene()
    {
        var sandbox = MapSandbox.OpenLayout(Install(), LayoutFile(""), NoProblems);
        sandbox.Problem.Should().BeNull();
        sandbox.Plan!.Objects.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnObjectThatGivesAxesIsPlacedWithThatFacingAndOneThatGivesNoneFacesAsIdentity()
    {
        var path = LayoutFile(
            Battleship
                + """, { "class": "fbattle", "team": 1, "position": [0, 0, 0], "right": [0, 0, -1], "up": [0, 1, 0], "front": [1, 0, 0] }"""
        );
        var objects = MapSandbox.OpenLayout(Install(), path, NoProblems).Plan!.Objects;
        ((objects[0].AxisX, objects[0].AxisY, objects[0].AxisZ))
            .Should()
            .Be((Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ));
        objects[1].AxisX.Should().Be(new Vector3(0, 0, 1));
        objects[1].AxisZ.Should().Be(new Vector3(-1, 0, 0));
    }

    [TestMethod]
    public void APartialFacingIsAProblemAndNoSceneOpens()
    {
        var path = LayoutFile("""{ "class": "fbattle", "team": 1, "position": [0, 0, 0], "right": [1, 0, 0] }""");
        var sandbox = MapSandbox.OpenLayout(Install(), path, NoProblems);
        sandbox.Problem.Should().Contain("objects[0]: gives right but not up, front");
        sandbox.Plan.Should().BeNull();
    }

    [TestMethod]
    public void ALeftOutLabelIsTheClassNameAndAGivenOneIsKept()
    {
        var path = LayoutFile(
            Battleship + """, { "class": "fbattle", "team": 1, "position": [0, 0, 0], "label": "flagship" }"""
        );
        var objects = MapSandbox.OpenLayout(Install(), path, NoProblems).Plan!.Objects;
        objects[0].Label.Should().Be("fbattle");
        objects[1].Label.Should().Be("flagship");
    }

    [TestMethod]
    [DataRow("fdreadnought")]
    [DataRow("fdreadnought.sod")]
    [DataRow("FDREADNOUGHT.SOD")]
    public void ABackgroundWithOrWithoutSodOpensTheSameModel(string background)
    {
        var path = LayoutFile(Battleship, $$""" "background": "{{background}}", """);
        (MapSandbox.OpenLayout(Install(), path, NoProblems).Plan!.Background?.ToLowerInvariant())
            .Should()
            .Be("fdreadnought");
    }

    [TestMethod]
    public void ALeftOutBackgroundGivesNoBackground()
    {
        MapSandbox.OpenLayout(Install(), LayoutFile(Battleship), NoProblems).Plan!.Background.Should().BeNull();
    }

    [TestMethod]
    public void ALeftOutTeamColorGivesTheTeamsOwnSlotAndAGivenSlotColorsThatTeam()
    {
        var two = """{ "class": "fbattle", "team": 2, "position": [0, 0, 0] }""";
        var plan = MapSandbox
            .OpenLayout(Install(), LayoutFile(Battleship + ", " + two, """ "teamColors": { "2": 5 }, """), NoProblems)
            .Plan!;
        plan.Objects[0].Slot.Should().Be(1);
        plan.Objects[1].Slot.Should().Be(5);
    }

    [TestMethod]
    public void AGivenAmbientColorLightsTheSceneAndALeftOutOneIsTheStandIn()
    {
        var given = MapSandbox.OpenLayout(
            Install(),
            LayoutFile(Battleship, """ "ambient": [0.1, 0.2, 0.3], """),
            NoProblems
        );
        given.Plan!.Ambient.Should().Be(new Vector3(0.1f, 0.2f, 0.3f));
        var left = MapSandbox.OpenLayout(Install(), LayoutFile(Battleship), NoProblems);
        left.Plan!.Ambient.Should().Be(new Vector3(0.35f, 0.35f, 0.4f));
    }

    [TestMethod]
    public void AValidLayoutWithABadInstallIsOneErrorEntryNamingTheInstallAndNoFilesOrPlan()
    {
        var path = LayoutFile(Battleship);
        using var log = new CapturedLog();
        var sandbox = MapSandbox.OpenLayout("/no/such/install", path, NoProblems);
        sandbox.Problem.Should().Contain("/no/such/install");
        sandbox.Files.Should().BeNull();
        sandbox.Plan.Should().BeNull();
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" ERROR sandbox: " + sandbox.Problem);
    }

    [TestMethod]
    public void ABadLayoutWithABadInstallReportsTheLayoutProblemOnly()
    {
        var path = LayoutFile("""{ "class": "fbattle", "team": 9, "position": [0, 0, 0] }""");
        using var log = new CapturedLog();
        var sandbox = MapSandbox.OpenLayout("/no/such/install", path, NoProblems);
        sandbox.Problem.Should().Be($"layout '{path}': objects[0].team: team 9 is outside 0..8");
        sandbox.Files.Should().BeNull();
        sandbox.Plan.Should().BeNull();
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().NotContain("/no/such/install");
    }

    [TestMethod]
    public void AMapWithANebulaAndAnOverflowingCannotPathIntoCostOpensWithTheGapAmongItsReports()
    {
        var b = new BznBuilder { Background = "" };
        b.Objects.Add(
            new()
            {
                Class = "mnebula1",
                Team = 0,
                Position = new Vector3(1, 2, 3),
            }
        );
        var install = temp.MakeInstall(
            ("bzn/2duel.bzn", Encoding.Latin1.GetString(b.Build())),
            ("addon/mnebula1.odf", "classLabel = nebula_obj\neffectRadius = 100"),
            ("RTS_CFG.h", "#define CANNOT_PATH_INTO_COST 1e400")
        );
        var sandbox = MapSandbox.Open(install, "2duel", NoProblems);
        sandbox.Problem.Should().BeNull();
        sandbox.Plan!.Nebulae.Single().PathingCost.Should().Be(199f);
        sandbox.Plan.Reports.Should().ContainSingle().Which.Cause.Should().Contain("no finite number");
    }

    // The combat reports the map sandbox shows are CombatPlan.Reports of the plan MapSandbox.Open returns.
    [TestMethod]
    public void ATransporterMaxBeyondTheWholeNumberRangeIsListedAmongTheCombatReportsOfAnOpenedMap()
    {
        var b = new BznBuilder { Background = "" };
        b.Objects.Add(
            new()
            {
                Class = "fbattle",
                Team = 1,
                Position = new Vector3(1, 2, 3),
            }
        );
        var install = temp.MakeInstall(
            ("bzn/2duel.bzn", Encoding.Latin1.GetString(b.Build())),
            ("addon/fbattle.odf", "baseName = fdreadnought"),
            ("SOD/fdreadnought.sod", ""),
            ("RTS_CFG.h", "float TRANSPORTER_MAX = 1e10;\r\n")
        );
        var sandbox = MapSandbox.Open(install, "2duel", NoProblems);
        var units = UnitPlan.Build(sandbox.Files!, sandbox.Plan!, _ => true).Units.ToArray();
        var combat = CombatPlan.Build(
            sandbox.Files!,
            sandbox.Plan!,
            units,
            MovePlan.Build(sandbox.Plan!, units, sandbox.Files!)
        );
        combat
            .Reports.Single(g => g.Cause.Contains("TRANSPORTER_MAX"))
            .Cause.Should()
            .Be("game constant TRANSPORTER_MAX is no whole number in range, stand-in 5 used");
    }
}
