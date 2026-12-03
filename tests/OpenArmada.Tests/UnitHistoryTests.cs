using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The unit history of the combat world (ADR 0013): the entry, hits, the swallow, and the removal, and the play-script
// surface that reads them. Worlds are built in code (INV-0001); a beam of `life` 0.1 lands on the fifth tick.
[TestClass]
public class UnitHistoryTests
{
    sealed record Spec(PlacedObject Object, CombatProfile Profile);

    static Spec Shooter(string label, float damage = 10) =>
        new(Placed(label, 1, 0), Profile([Weapon(Beam(damage: damage, life: 0.1f), delay: 100, range: 300)]));

    static Spec Target(float shields = 100, float x = 100) =>
        new(Placed("b", 2, x), Profile(maxHealth: shields, hull: 0));

    static CombatWorld WorldOf(IReadOnlyList<BlackHole>? holes, params Spec[] specs) =>
        new(
            new UnitPoses(specs.Select(s => s.Object)),
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = false,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        )
        {
            BlackHoles = holes ?? [],
        };

    static void Ticks(CombatWorld world, int count)
    {
        for (var i = 0; i < count; i++)
        {
            world.Step(CombatWorld.Tick);
        }
    }

    [TestMethod]
    public void EveryUnitsHistoryStartsWithOneEnterChangeAtTickZeroHoldingEveryRecordedField()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        Ticks(world, 3);

        var entry = world.History.ChangesOf("b-1").First();

        (entry.Kind, entry.Tick, entry.Cause).Should().Be((ChangeKind.Enter, 0, Cause.None));
        entry
            .Fields.Select(f => f.Field)
            .Should()
            .Contain(["team", "pos", "vel", "shields", "crew", "special", "dying", "destroyed", "target", "damage"])
            .And.Contain(["transport", "specialWeapon", "debris", "shieldDown", "coasting", "immobile"]);
        world.History.ChangesOf("a-1").Count(c => c.Kind == ChangeKind.Enter).Should().Be(1);
    }

    [TestMethod]
    public void TwoShotsFromTwoShootersLandingInOneTickGiveTwoHitChangesWithTheirOwnCauses()
    {
        var a1 = Shooter("a1");
        var a2 = Shooter("a2");
        var b = Target();
        var world = WorldOf(null, a1, a2, b);
        world.Attack(a1.Object, b.Object);
        world.Attack(a2.Object, b.Object);
        Ticks(world, 10);

        var hits = world.History.ChangesOf("b-1").Where(c => c.Kind == ChangeKind.Hit).ToList();

        hits.Select(h => h.Tick).Distinct().Should().HaveCount(1, "both shots land in one tick");
        hits.Select(h => h.Cause)
            .Should()
            .Equal(new Cause(CauseRoot.Attack, "a1-1", "a1-1"), new Cause(CauseRoot.Attack, "a2-1", "a2-1"));
        hits[0].Fields.Single(f => f.Field == "shields").Should().Be(new FieldChange("shields", "100", "90"));
        hits[1].Fields.Single(f => f.Field == "shields").Should().Be(new FieldChange("shields", "90", "80"));
    }

    [TestMethod]
    public void AShotOfAUnitWithoutAnOrderHasThePickAsItsCause()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        Ticks(world, 10);

        world
            .History.ChangesOf("b-1")
            .First(c => c.Kind == ChangeKind.Hit)
            .Cause.Should()
            .Be(new Cause(CauseRoot.Pick, Actor: "a-1"));
    }

    // Three shooters on a unit no system, hull, or shield covers: the first beam dooms it, the two others only shorten
    // its dying time.
    [TestMethod]
    public void AHitThatOnlyShortensADyingUnitsTimeRecordsNothingAndTheRemovalKeepsTheDoomingHitsCause()
    {
        var shooters = new[] { Shooter("a1", 200), Shooter("a2", 200), Shooter("a3", 200) };
        var b = Target(shields: 0);
        var world = WorldOf(null, [.. shooters, b]);
        foreach (var s in shooters)
        {
            world.Attack(s.Object, b.Object);
        }

        Ticks(world, 300);

        var changes = world.History.ChangesOf("b-1");
        changes.Count(c => c.Kind == ChangeKind.Hit).Should().Be(1);
        var removal = changes.Single(c => c.Kind == ChangeKind.Removal);
        removal.Cause.Should().Be(changes.Single(c => c.Kind == ChangeKind.Hit).Cause);
        removal.Fields.Single(f => f.Field == "destroyed").Should().Be(new FieldChange("destroyed", "false", "true"));
        removal
            .Fields.Single(f => f.Field == "debris")
            .Should()
            .Be(new FieldChange("debris", "none", "0"), "no model, no pieces");
    }

    [TestMethod]
    public void ASwallowedUnitRecordsTheSwallowAndThenTheRemovalUnderTheBlackHole()
    {
        var b = Target(x: 900);
        var hole = new BlackHole
        {
            Object = Placed("hole", 0, 900),
            Center = new Vector3(900, 0, 0),
            GravityRadius = 50,
            EventRadius = 5,
        };
        var world = WorldOf([hole], b);
        Ticks(world, 5);

        var changes = world.History.ChangesOf("b-1").Skip(1).ToList();

        changes.Select(c => c.Kind).Should().Equal(ChangeKind.Swallow, ChangeKind.Removal);
        changes.Select(c => c.Cause).Distinct().Should().Equal(new Cause(CauseRoot.BlackHole, Actor: "black-hole:1"));
        (changes[1].Tick - changes[0].Tick).Should().Be(1);
    }

    [TestMethod]
    public void AnApplicationThatChangesNoRecordedFieldRecordsNothingAndOneThatThrowsRecordsWhatItWrote()
    {
        var b = Target();
        var world = WorldOf(null, b);
        var state = world.State(b.Object)!;
        var history = world.History;

        var thrown = () => history.Record(ChangeKind.Hit, Cause.None, state, () =>
            {
                state.Shields = 40;
                throw new InvalidOperationException("rule failed");
            });
        thrown.Should().Throw<InvalidOperationException>();
        history.Record(ChangeKind.Hit, Cause.None, state, () => state.Shields = 40);
        history.Record(ChangeKind.Hit, Cause.None, state, () => state.LastHit = 7);

        history
            .ChangesOf("b-1")
            .Skip(1)
            .Should()
            .ContainSingle()
            .Which.Fields.Should()
            .Equal(new FieldChange("shields", "100", "40"));
    }

    [TestMethod]
    public void TheHistoryTextListsUnitsInEntryOrderOneChangePerLineWithOldAndNewValues()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        Ticks(world, 10);

        var lines = world.History.Text().TrimEnd('\n').Split('\n');

        lines[0].Should().StartWith("tick=0 unit=a-1 enter cause=none actor=none team=->1 ");
        var hit = lines.First(l => l.Contains(" hit "));
        hit.Should().Contain("unit=b-1 hit cause=pick actor=a-1 shields=100->90");
        lines.Select(l => l.Split(' ')[1]).Distinct().Should().Equal("unit=a-1", "unit=b-1");
    }

    [TestMethod]
    public void ChangesCountAfterEntryOnARemovedUnitAndPerKind()
    {
        var shooters = new[] { Shooter("a1", 200) };
        var b = Target(shields: 0);
        var world = WorldOf(null, [.. shooters, b]);
        world.Attack(shooters[0].Object, b.Object);
        var play = new PlayState(
            new UnitNames([b.Object, shooters[0].Object], world.Tags()),
            new UnitPoses([b.Object, shooters[0].Object]).Pose,
            world.Units.ToList(),
            history: world.History
        );
        Ticks(world, 300);

        world.State(b.Object).Should().BeNull();
        (play.Expect(Step("b", "changes:hit", ">=", "1")), play.Expect(Step("b", "changes", "=", "2")))
            .Should()
            .Be((null, null));
        play.Expect(Step("b", "changes:swallow", ">=", "1")).Should().Contain("expected >= 1, actual 0");
    }

    static ExpectStep Step(string unit, string field, string op, string value) =>
        new()
        {
            Line = 1,
            Unit = unit,
            Field = field,
            Op = op,
            Value = value,
        };

    [TestMethod]
    public void AnUnknownNameAfterChangesIsAParseProblemNamingItsLineAndAKnownNameParses()
    {
        var script = PlayScript.Parse(
            "wait 1\nexpect b changes:nonsense >= 1\nexpect b changes:Hit >= 1\nexpect b changes = 0",
            "x.play"
        );

        script.Problems.Should().Equal("x.play line 2: unknown change kind 'nonsense'");
        script.Steps.OfType<ExpectStep>().Select(s => s.Field).Should().Equal("changes:hit", "changes");
    }

    [TestMethod]
    public void AHistoryStepWritesItsOwnFileBesideTheDumpsAndADumpNameEndingInHistoryDoesNotParse()
    {
        var script = PlayScript.Parse("history h\ndump h.history\ndump h.HISTORY\ndump h", "x.play");

        script.Steps.Select(s => s.GetType().Name).Should().Equal("HistoryStep", "DumpStep");
        script.Problems.Should().HaveCount(2).And.OnlyContain(p => p.Contains("ends in .history"));

        var folder = Path.Combine(Path.GetTempPath(), "play-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            var b = Target();
            var world = WorldOf(null, b);
            var play = new PlayState(
                new UnitNames([b.Object], world.Tags()),
                new UnitPoses([b.Object]).Pose,
                world.Units.ToList(),
                history: world.History
            );
            var run = new PlayRun(script, play, folder);
            run.Advance(0);

            Directory.GetFiles(folder).Select(Path.GetFileName).Order().Should().Equal("h.history.txt", "h.txt");
            File.ReadAllText(Path.Combine(folder, "h.history.txt")).Should().StartWith("tick=0 unit=b-1 enter ");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [TestMethod]
    public void AHistoryFileThatCannotBeWrittenFailsTheRunNamingScriptAndLine()
    {
        var folder = Path.Combine(Path.GetTempPath(), "play-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "h.history.txt")); // a folder where the file belongs
            var b = Target();
            var world = WorldOf(null, b);
            var play = new PlayState(
                new UnitNames([b.Object]),
                new UnitPoses([b.Object]).Pose,
                world.Units.ToList(),
                history: world.History
            );
            var run = new PlayRun(PlayScript.Parse("wait 0\nhistory h\n", "x.play"), play, folder);
            run.Advance(0);

            run.Problems.Should().ContainSingle().Which.Should().StartWith("x.play line 2: cannot write ");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // INV-0016: nothing reads the history except its type, the play state, the play run, and the view's wiring. The
    // combat world holds it and writes it through Record only.
    [TestMethod]
    public void NoSandboxOrViewerCodeReadsTheHistoryOutsideItsAllowList()
    {
        var root = RepositoryRoot();
        var allowed = new[] { "UnitHistory.cs", "PlayState.cs", "PlayRun.cs", "MapSandboxView.cs" };
        var reads = new System.Text.RegularExpressions.Regex(
            @"\bUnitHistory\b|\.History\b|\b_history\b|\bHistoryText\b"
        );
        var offenders = new List<string>();
        foreach (
            var file in new[] { "src/Sandbox", "src/Viewer" }.SelectMany(d =>
                Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories)
            )
        )
        {
            var name = Path.GetFileName(file);
            if (allowed.Contains(name))
                continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.StartsWith("//") || !reads.IsMatch(line.Replace("UnitHistory.KindNamed(", "")))
                    continue;
                // the combat world declares the history, hands it out, and writes it through Record
                if (
                    name == "CombatWorld.cs"
                    && (
                        line.Contains("_history.Record(")
                        || line.Contains("_history.Enter(")
                        || line.StartsWith("public UnitHistory History")
                        || line.StartsWith("readonly UnitHistory _history")
                        || line.StartsWith("_history = new UnitHistory(")
                    )
                )
                    continue;
                offenders.Add($"{name}:{i + 1}: {line}");
            }
        }

        offenders.Should().BeEmpty();
    }

    static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Sandbox")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new AssertFailedException("the repository root is not above the test binaries");
    }
}
