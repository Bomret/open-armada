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
            (_, _, pose) => pose.Position,
            recordHistory: true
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
    public void AWorldBuiltWithoutTheOptInKeepsNoHistoryHoweverLongItFights()
    {
        var shooters = new[] { Shooter("a1", 200), Shooter("a2") };
        var b = Target(shields: 50);
        var specs = new[] { shooters[0], shooters[1], b };
        var world = new CombatWorld(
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
        );
        world.Attack(shooters[0].Object, b.Object);

        Ticks(world, 300);

        world.State(b.Object).Should().BeNull("the fight ran: the target was destroyed and left");
        world.History.Should().BeNull();
    }

    // Every unit's recorded fields at full precision ("gone" once it left), and the live debris pieces.
    static string StateOf(CombatWorld world, UnitPoses poses, IEnumerable<PlacedObject> units) =>
        string.Join(
            '\n',
            units.Select(u =>
                world.State(u) is { } s
                    ? string.Join(
                        ' ',
                        RecordedFields.Of(s, poses.Pose(u), null, null).Select(f => $"{f.Field}={f.Value}")
                    )
                    : "gone"
            )
        ) + $"\ndebris={world.Debris.Count}";

    // Two fighters whose beams roll a hit chance and a damage variance and whose shields regain, and a target they
    // destroy; `compareEveryField` sets the combat world's seam that compares every field in every application.
    static List<string> FightStates(bool history, bool compareEveryField = false)
    {
        var beam = Beam(damage: 10, variance: 5, life: 0.1f);
        var fighter = Profile([Weapon(beam, delay: 0.5f, range: 300, hitChance: 0.5f)], shieldRate: 5);
        var specs = new[]
        {
            new Spec(Placed("a1", 1, 0), fighter),
            new Spec(Placed("a2", 1, 20), fighter),
            new Spec(Placed("b", 2, 100), Profile([Weapon(beam, delay: 0.5f, range: 300)], maxHealth: 20, hull: 10)),
        };
        var poses = new UnitPoses(specs.Select(s => s.Object));
        var world = new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = false,
            }),
            1,
            new Random(11).NextDouble,
            (_, _, pose) => pose.Position,
            recordHistory: history
        )
        {
            CompareEveryField = compareEveryField,
        };
        world.Attack(specs[0].Object, specs[2].Object);
        var states = new List<string>();
        for (var i = 0; i < 600; i++)
        {
            world.Step(CombatWorld.Tick);
            states.Add(StateOf(world, poses, specs.Select(s => s.Object)));
        }

        (world.History == null).Should().Be(!history);
        return states;
    }

    [TestMethod]
    public void TheSameFightWithAndWithoutTheOptInLeavesEveryUnitInTheSameStateAtEveryTick()
    {
        var recorded = FightStates(history: true);
        var unrecorded = FightStates(history: false);

        unrecorded.Should().Equal(recorded);
        recorded[^1].Should().Contain("gone", "the fight destroys the target");
        recorded[0].Should().NotBe(recorded[^1]);
    }

    [TestMethod]
    public void TheSameFightWithEveryFieldComparedLeavesEveryUnitInTheSameStateAtEveryTick()
    {
        FightStates(history: true, compareEveryField: true).Should().Equal(FightStates(history: true));
    }

    static readonly System.Text.RegularExpressions.Regex SetsCompareEveryField = new(@"\bCompareEveryField\s*=(?!=)");

    // The lines of src/ that turn the full-comparison seam on; it is for tests alone.
    static List<string> SeamSetters(string name, IReadOnlyList<string> lines) =>
        lines
            .Select((line, i) => (Line: line.Trim(), Number: i + 1))
            .Where(l => !l.Line.StartsWith("//") && SetsCompareEveryField.IsMatch(l.Line))
            .Select(l => $"{name}:{l.Number}: {l.Line}")
            .ToList();

    [TestMethod]
    public void NoSourceFileTurnsTheFullComparisonOnAndTheScanFindsASampleLineThatDoes()
    {
        var root = RepositoryRoot();
        Directory
            .GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => SeamSetters(Path.GetFileName(f), File.ReadAllLines(f)))
            .Should()
            .BeEmpty();
        SeamSetters("Other.cs", ["    CompareEveryField = true,"]).Should().ContainSingle();
        SeamSetters("Other.cs", ["world.CompareEveryField=x;"]).Should().ContainSingle();
        SeamSetters("Other.cs", ["if (CompareEveryField == true)"]).Should().BeEmpty();
    }

    [TestMethod]
    public void AShatterThatThrowsAfterWritingThrowsAndLeavesTheSameStateWithAndWithoutTheOptIn()
    {
        (int Debris, string? Unit) Shatter(bool history)
        {
            var draws = 0;
            var world = ModelWorld(
                Limits(),
                () => ++draws > 16 ? throw new InvalidOperationException("draw") : 0,
                history
            );
            var step = () => Ticks(world, 1);

            step.Should().Throw<InvalidOperationException>();
            (world.History == null).Should().Be(!history);
            var unit = world.Units.SingleOrDefault();
            return (world.Debris.Count, unit == null ? null : $"{unit.Destroyed} {unit.Dying} {unit.Shields}");
        }

        var recorded = Shatter(history: true);

        Shatter(history: false).Should().Be(recorded);
        recorded.Debris.Should().Be(2, "the pieces made before the throw still exist");
    }

    [TestMethod]
    public void EveryUnitsHistoryStartsWithOneEnterChangeAtTickZeroHoldingEveryRecordedField()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        Ticks(world, 3);

        var entry = world.History!.ChangesOf("b-1").First();

        (entry.Kind, entry.Tick, entry.Cause).Should().Be((ChangeKind.Enter, 0, Cause.None));
        entry
            .Fields.Select(f => f.Field)
            .Should()
            .Contain(["team", "pos", "vel", "shields", "crew", "special", "dying", "destroyed", "target", "damage"])
            .And.Contain(["transport", "specialWeapon", "debris", "shieldDown", "coasting", "immobile"]);
        world.History!.ChangesOf("a-1").Count(c => c.Kind == ChangeKind.Enter).Should().Be(1);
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

        var hits = world.History!.ChangesOf("b-1").Where(c => c.Kind == ChangeKind.Hit).ToList();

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
            .History!.ChangesOf("b-1")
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

        var changes = world.History!.ChangesOf("b-1");
        changes.Count(c => c.Kind == ChangeKind.Hit).Should().Be(1);
        var removal = changes.Single(c => c.Kind == ChangeKind.Removal);
        removal.Cause.Should().Be(changes.Single(c => c.Kind == ChangeKind.Hit).Cause);
        removal.Fields.Single(f => f.Field == "destroyed").Should().Be(new FieldChange("destroyed", "false", "true"));
        removal
            .Fields.Single(f => f.Field == "debris")
            .Should()
            .Be(new FieldChange("debris", "none", "0"), "no model, no pieces");
    }

    // A unit with a model of four faces (density 1 makes three pieces: the accumulator reads 1, 2, 2, 2), ended in the
    // next tick.
    static CombatWorld ModelWorld(DebrisLimits limits, Func<double>? random = null, bool history = true)
    {
        var spec = Target();
        var world = new CombatWorld(
            new UnitPoses([spec.Object]),
            [
                new CombatUnit
                {
                    Unit = spec.Object,
                    Profile = spec.Profile,
                    DefinitionName = "b.odf",
                    Radius = 0,
                    Mobile = false,
                    Model = DebrisTests.Model(DebrisTests.MeshNode("hull", "", 4)),
                },
            ],
            1,
            random ?? (() => 0),
            (_, _, pose) => pose.Position,
            debris: limits,
            recordHistory: history
        );
        var state = world.State(spec.Object)!;
        state.Dying = true;
        state.DyingRemaining = 0;

        return world;
    }

    static FieldChange DebrisOfRemoval(CombatWorld world) =>
        world
            .History!.ChangesOf("b-1")
            .Single(c => c.Kind == ChangeKind.Removal)
            .Fields.Single(f => f.Field == "debris");

    static DebrisLimits Limits(float density = 1, int max = 100) =>
        new()
        {
            Density = density,
            MaxChunks = max,
            MaxLifetime = 1,
            MaxAngularVelocity = 4,
            MaxVelocity = 10,
        };

    [TestMethod]
    public void TheRemovalOfAUnitWithAModelRecordsTheNumberOfPiecesItMade()
    {
        var world = ModelWorld(Limits());
        Ticks(world, 1);

        DebrisOfRemoval(world).Should().Be(new FieldChange("debris", "none", "3"));
    }

    [TestMethod]
    public void TheRemovalCountsThePiecesTheCapThenDroppedAndNotTheLiveOnes()
    {
        var world = ModelWorld(Limits(max: 2));
        Ticks(world, 1);

        world.Debris.Count.Should().Be(2);
        DebrisOfRemoval(world).Should().Be(new FieldChange("debris", "none", "3"));
    }

    [TestMethod]
    public void TheRemovalWithDebrisOffRecordsZeroPieces()
    {
        var world = ModelWorld(Limits(density: 0));
        Ticks(world, 1);

        DebrisOfRemoval(world).Should().Be(new FieldChange("debris", "none", "0"));
    }

    [TestMethod]
    public void AShatterThatThrowsAfterMakingPiecesRecordsThePiecesItMade()
    {
        var draws = 0;
        // eight draws make one piece: the third piece fails at its first draw
        var world = ModelWorld(Limits(), () => ++draws > 16 ? throw new InvalidOperationException("draw") : 0);

        var step = () => Ticks(world, 1);

        step.Should().Throw<InvalidOperationException>();
        world.Debris.Count.Should().Be(2);
        DebrisOfRemoval(world).Should().Be(new FieldChange("debris", "none", "2"));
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

        var changes = world.History!.ChangesOf("b-1").Skip(1).ToList();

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
        var history = world.History!;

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
    public void ASnapshotThatKeepsThrowingIsLoggedOnceAndTheOtherUnitsChangesAreStillRecorded()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        var (sa, sb) = (world.State(a.Object)!, world.State(b.Object)!);
        var (tick, broken) = (0L, false);
        var history = new UnitHistory(
            (u, _, _) =>
                broken && u == sb ? throw new InvalidOperationException("unreadable") : [("shields", $"{u.Shields}")],
            () => tick
        );
        history.Enter(sa);
        history.Enter(sb);
        broken = true;
        using var log = new CapturedLog();

        for (tick = 1; tick <= 3; tick++)
        {
            history.Record(ChangeKind.Hit, Cause.None, [sa, sb], () => sa.Shields -= 10);
            history.Record(ChangeKind.Regain, Cause.None, [sb, sa], () => sa.Shields += 5);
        }

        log.Lines.Count(l => l.Contains("unit history of b-1")).Should().Be(1);
        history.Count("a-1").Should().Be(6);
    }

    [TestMethod]
    public void TheHistoryTextListsUnitsInEntryOrderOneChangePerLineWithOldAndNewValues()
    {
        var a = Shooter("a");
        var b = Target();
        var world = WorldOf(null, a, b);
        Ticks(world, 10);

        var lines = world.History!.Text().TrimEnd('\n').Split('\n');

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
    public void TheEntryIsNotCountedSoChangesEnterIsAParseProblemNamingItsLine()
    {
        var script = PlayScript.Parse("wait 1\nexpect b changes:enter >= 1\nexpect b changes:hit >= 1", "x.play");

        script
            .Problems.Should()
            .Equal("x.play line 2: 'changes' counts the changes after the entry, so 'enter' has none");
        script.Steps.OfType<ExpectStep>().Select(s => s.Field).Should().Equal("changes:hit");
    }

    [TestMethod]
    public void ACountOfChangesThatIsNoWholeNumberIsAParseProblemNamingItsLine()
    {
        var script = PlayScript.Parse(
            "wait 1\nexpect b changes >= 1.5\nexpect b changes:hit = -1\nexpect b changes:hit >= 2",
            "x.play"
        );

        script
            .Problems.Should()
            .Equal("x.play line 2: '1.5' is not a whole number", "x.play line 3: '-1' is not a whole number");
        script.Steps.OfType<ExpectStep>().Select(s => s.Value).Should().Equal("2");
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

    static readonly System.Text.RegularExpressions.Regex HistoryRead = new(
        @"\bUnitHistory\b|\.History\b|\b_history\b|\bHistoryText\b"
    );

    // The lines of the file with the name that read the history and are no allowed use. The combat world declares the
    // history, hands it out, and writes it through Record; the view's one allowed line hands the history to the play
    // state.
    static List<string> HistoryReads(string name, IReadOnlyList<string> lines)
    {
        var offenders = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith("//") || !HistoryRead.IsMatch(line.Replace("UnitHistory.KindNamed(", "")))
                continue;
            if (
                name == "CombatWorld.cs"
                && (
                    line.Contains("_history.Record(")
                    || line.Contains("_history.Enter(")
                    || line.StartsWith("public UnitHistory? History")
                    || line.StartsWith("readonly UnitHistory? _history")
                    || line == "if (_history == null)"
                    || line.StartsWith("_history = new UnitHistory(")
                )
            )
                continue;
            if (name == "MapSandboxView.cs" && line == "orders.Combat.History")
                continue;
            offenders.Add($"{name}:{i + 1}: {line}");
        }

        return offenders;
    }

    // INV-0016: nothing reads the history except its type, the play state, the play run, and the view's one line that
    // hands it over. The combat world holds it and writes it through Record only.
    [TestMethod]
    public void NoSandboxOrViewerCodeReadsTheHistoryOutsideItsAllowList()
    {
        var root = RepositoryRoot();
        var allowed = new[] { "UnitHistory.cs", "PlayState.cs", "PlayRun.cs" };
        var offenders = new[] { "src/Sandbox", "src/Viewer" }
            .SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !allowed.Contains(Path.GetFileName(f)))
            .SelectMany(f => HistoryReads(Path.GetFileName(f), File.ReadAllLines(f)))
            .ToList();

        offenders.Should().BeEmpty();
    }

    [TestMethod]
    public void TheHistoryReadScanFindsTheReadsOfTheAllowListedFilesAndOfAnySampleLine()
    {
        var root = RepositoryRoot();
        HistoryReads("PlayState.cs", File.ReadAllLines(Path.Combine(root, "src/Sandbox/PlayState.cs")))
            .Should()
            .NotBeEmpty("the scan reaches the play state's own reads");
        HistoryReads("Other.cs", ["var text = combat.History.Text();"]).Should().ContainSingle();
        HistoryReads("Other.cs", ["var h = _history;"]).Should().ContainSingle();
        HistoryReads("Other.cs", ["// the History is not read here"]).Should().BeEmpty();
    }

    // The opt-in's null check is allowed in the combat world exactly as written, and a read beside it is found.
    [TestMethod]
    public void TheCombatWorldsNullCheckOfTheHistoryIsAllowedOnlyAsWrittenAndOnlyThere()
    {
        HistoryReads("CombatWorld.cs", ["        if (_history == null)"]).Should().BeEmpty();
        HistoryReads("CombatWorld.cs", ["if (_history == null || _history.Count(tag) > 0)"]).Should().ContainSingle();
        HistoryReads("CombatWorld.cs", ["var n = _history?.Count(tag);"]).Should().ContainSingle();
        HistoryReads("Other.cs", ["if (_history == null)"]).Should().ContainSingle();
    }

    [TestMethod]
    public void TheViewMayOnlyHandTheHistoryOverAndAnyOtherReadOfItThereIsFound()
    {
        HistoryReads("MapSandboxView.cs", ["    orders.Combat.History"]).Should().BeEmpty();
        HistoryReads("MapSandboxView.cs", ["var text = orders.Combat.History.Text();"]).Should().ContainSingle();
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
