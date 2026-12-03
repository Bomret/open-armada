using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// INV-0008: one play script over one sandbox plan writes identical state dumps and unit histories on every run. The plan is built in
// code (INV-0001): two fighters whose weapons roll a hit chance and a damage variance, so the dumps depend on the
// combat random source. The run steps the combat world at the fixed tick before each Advance, as the viewer does.
[TestClass]
public class PlayRunDeterminismTests
{
    const string Script =
        "dump first\nfast-forward until b shields < 60 max 20\ndump middle\nwait 1\ndump last\nhistory fight";

    // Runs the script over a fresh world of the plan, with the combat random source `random`, writing the dumps to
    // `folder`; the world records its unit history unless `history` is false.
    static void Run(string folder, Func<double> random, bool history = true)
    {
        var a = Placed("a", 1, 0);
        var b = Placed("b", 2, 50);
        var beam = Beam(damage: 10, variance: 5);
        CombatUnit Unit(PlacedObject o) =>
            new()
            {
                Unit = o,
                Profile = Profile([Weapon(beam, delay: 0.5f, range: 100, hitChance: 0.5f)], maxHealth: 100),
                DefinitionName = o.Label + ".odf",
                Radius = 0,
                Mobile = false,
            };
        var poses = new UnitPoses([a, b]);
        var world = new CombatWorld(
            poses,
            [Unit(a), Unit(b)],
            1,
            random,
            (_, _, pose) => pose.Position,
            recordHistory: history
        );
        world.Attack(a, b);
        world.Attack(b, a);
        var play = new PlayState(
            new UnitNames([a, b]),
            poses.Pose,
            [world.State(a)!, world.State(b)!],
            history: world.History
        );
        var run = new PlayRun(PlayScript.Parse(Script, "determinism.play"), play, folder, skip: seconds =>
        {
            world.Step(seconds);

            return null;
        });
        for (var frame = 0; frame < 1000 && !run.Finished; frame++)
        {
            world.Step(CombatWorld.Tick);
            run.Advance(CombatWorld.Tick);
        }

        run.Finished.Should().BeTrue("the script ends");
        run.Problems.Count.Should().Be(0, string.Join("; ", run.Problems));
    }

    // The folder's dumps in file-name order: first, last, middle.
    static string[] Dumps(string folder)
    {
        var files = Directory.GetFiles(folder).Where(f => !f.EndsWith(".history.txt")).Order().ToArray();
        files
            .Select(Path.GetFileName)
            .ToArray()
            .Should()
            .Equal(new[] { "first.txt", "last.txt", "middle.txt" }, "every dump step writes its dump");

        return files.Select(File.ReadAllText).ToArray();
    }

    [TestMethod]
    public void TwoRunsOfOneScriptOverOnePlanWriteIdenticalDumpsAndTheFightChangesTheState()
    {
        var root = Path.Combine(Path.GetTempPath(), "play-determinism-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] Once(string name)
            {
                var folder = Path.Combine(root, name);
                Run(folder, new Random(PlayScript.Seed).NextDouble);

                return Dumps(folder);
            }

            var one = Once("one");
            var two = Once("two");

            two.Should().Equal(one, "the two runs write the same dumps");
            var history = (string run) => File.ReadAllText(Path.Combine(root, run, "fight.history.txt"));
            history("two").Should().Be(history("one"), "the two runs write the same unit history");
            history("one").Should().Contain(" hit cause=attack(a-1) actor=a-1 ", "the fight is in the history");
            one[1].Should().NotBe(one[0], "the fight changes the state between the first and the last dump");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    // INV-0016: recording the history changes no rule's decision, so a run without it writes the same dumps.
    [TestMethod]
    public void ARunWritesTheSameDumpsWhetherItsWorldRecordsAHistoryOrNot()
    {
        var root = Path.Combine(Path.GetTempPath(), "play-determinism-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] Once(string name, bool history)
            {
                var folder = Path.Combine(root, name);
                Run(folder, new Random(PlayScript.Seed).NextDouble, history);

                return Dumps(folder);
            }

            var recorded = Once("recorded", history: true);
            var unrecorded = Once("unrecorded", history: false);

            unrecorded.Should().Equal(recorded);
            File.ReadAllText(Path.Combine(root, "unrecorded", "fight.history.txt"))
                .Should()
                .BeEmpty("a world without the opt-in has no history to write");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
