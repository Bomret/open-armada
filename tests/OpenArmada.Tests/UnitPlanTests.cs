using System;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The units of a map sandbox's scene plan, from maps and installs built in code (INV-0001).
[TestClass]
public class UnitPlanTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    // Each definition is "class" -> odf text; the install also holds the loose files given.
    UnitPlan Plan(
        string[] classes,
        (string Class, string Odf)[] definitions,
        params (string Path, string Content)[] loose
    ) => Plan(_ => true, classes, definitions, loose);

    UnitPlan Plan(
        Func<PlacedObject, bool> selectable,
        string[] classes,
        (string Class, string Odf)[] definitions,
        params (string Path, string Content)[] loose
    )
    {
        var install = new GameFileSystem(
            temp.MakeInstall(definitions.Select(d => ($"addon/{d.Class}.odf", d.Odf)).Concat(loose).ToArray())
        );
        var map = new BznBuilder { Background = "" };
        foreach (var c in classes)
        {
            map.Objects.Add(
                new BznBuilder.Obj
                {
                    Class = c,
                    Team = 1,
                    Position = new Vector3(1, 2, 3),
                    Label = c,
                }
            );
        }

        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(map.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        var plan = SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);

        return UnitPlan.Build(install, plan, selectable);
    }

    const string Physics = "physicsFile = \"p.odf\"\r\n";

    [TestMethod]
    public void OnlyObjectsWhoseDefinitionNamesPhysicsAreUnits()
    {
        var plan = Plan(
            new[] { "ship", "base", "planet" },
            new[]
            {
                ("ship", Physics + "unitName = \"Ship\""),
                ("base", Physics + "unitName = \"Base\"\r\nis_starbase = 1"),
                ("planet", "unitName = \"Planet\""),
            },
            ("addon/p.odf", "maxRoll = 1")
        );
        plan.Units.Select(u => u.Unit)
            .ToArray()
            .Should()
            .Equal(
                new Unit[]
                {
                    new Ship { Name = "Ship" },
                    new Station { Name = "Base" },
                }
            );
        plan.Units[1].Object.Class.Should().Be("base");
    }

    [TestMethod]
    public void AUnitWithAPhysicsDefinitionIsMovable()
    {
        var plan = Plan(new[] { "ship" }, new[] { ("ship", Physics) }, ("addon/p.odf", "maxRoll = 1"));
        plan.Units.Single().Movable.Should().BeTrue();
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AMissingPhysicsDefinitionIsReportedOncePerCauseWithACountAndTheUnitStaysSelectable()
    {
        var plan = Plan(new[] { "a", "b", "a" }, new[] { ("a", Physics), ("b", Physics) });
        plan.Units.Count.Should().Be(3);
        plan.Units.Any(u => u.Movable).Should().BeFalse();
        var report = plan.Reports.Single();
        report.Names.ToArray().Should().Equal(new[] { "a", "b" });
        report.Count.Should().Be(3);
        report.Text.Should().Contain("physics definition missing");
    }

    [TestMethod]
    public void AGroupedUnitGapIsOneWarnEntryWithTheLabelLine()
    {
        using var log = new CapturedLog();
        var plan = Plan(new[] { "a", "b", "a" }, new[] { ("a", Physics), ("b", Physics) });
        var line = log.Lines.Should().ContainSingle().Which;
        line.Should().EndWith(" WARN sandbox: " + plan.Reports.Single().Text);
    }

    [TestMethod]
    public void AStarbaseValueThatIsNoNumberIsReportedAndTheUnitIsAShip()
    {
        var plan = Plan(
            new[] { "x" },
            new[] { ("x", Physics + "unitName = \"X\"\r\nis_starbase = yes") },
            ("addon/p.odf", "")
        );
        plan.Units.Single().Unit.Should().Be(new Ship { Name = "X" });
        plan.Reports.Single().Cause.Should().Contain("is_starbase");
    }

    [TestMethod]
    public void AUnitNameThatIsNoSingleValueIsReportedByItsOwnCauseAndTheClassNameStandsIn()
    {
        var plan = Plan(new[] { "x", "x" }, new[] { ("x", Physics + "unitName = Borg Cube") }, ("addon/p.odf", ""));
        plan.Units[0].Unit.Should().Be(new Ship { Name = "x" });
        var report = plan.Reports.Single();
        report.Cause.Should().Contain("unitName");
        report.Count.Should().Be(2);
    }

    [TestMethod]
    public void AUnitNameAndAStarbaseValueThatAreBothBadAreReportedEachOnce()
    {
        var plan = Plan(
            new[] { "x" },
            new[] { ("x", Physics + "unitName = Borg Cube\r\nis_starbase = yes") },
            ("addon/p.odf", "")
        );
        plan.Units.Single().Unit.Should().Be(new Ship { Name = "x" });
        plan.Reports.Count.Should().Be(2);
        plan.Reports.Count(r => r.Cause.Contains("unitName")).Should().Be(1);
        plan.Reports.Count(r => r.Cause.Contains("is_starbase")).Should().Be(1);
    }

    [TestMethod]
    public void APhysicsFileThatIsNoSingleValueIsReportedAndTheUnitStaysSelectableButNotMovable()
    {
        var plan = Plan(new[] { "x" }, new[] { ("x", "physicsFile = a b") });
        plan.Units.Single().Movable.Should().BeFalse();
        plan.Reports.Single().Cause.Should().Contain("physicsFile");
    }

    [TestMethod]
    public void AnObjectThatCannotBeSelectedIsNoUnitAndNoGap()
    {
        var plan = Plan(o => o.Class != "b", new[] { "a", "b" }, new[] { ("a", Physics), ("b", Physics) });
        plan.Units.Single().Object.Class.Should().Be("a");
        plan.Reports.Single().Names.ToArray().Should().Equal(new[] { "a" });
    }

    [TestMethod]
    public void ADefinitionWithPhysicsButNoUnitNameTakesTheClassName()
    {
        var plan = Plan(new[] { "x" }, new[] { ("x", Physics) }, ("addon/p.odf", ""));
        plan.Units.Single().Unit.Should().Be(new Ship { Name = "x" });
    }

    // The map holds two objects of the same class, team, position, and label.
    [TestMethod]
    public void TwoIdenticalObjectsAreTwoUnits()
    {
        var plan = Plan(new[] { "ship", "ship" }, new[] { ("ship", Physics) }, ("addon/p.odf", "maxRoll = 1"));
        plan.Units.Count.Should().Be(2);
        plan.Units[1].Should().NotBe(plan.Units[0]);
        plan.Units[1].Object.Should().NotBeSameAs(plan.Units[0].Object);
    }
}
