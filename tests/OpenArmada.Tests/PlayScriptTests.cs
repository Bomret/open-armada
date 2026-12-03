using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlayScriptTests
{
    [TestMethod]
    public void StepsKeepFileOrderAndLineNumbersAcrossBlankLinesAndComments()
    {
        var script = PlayScript.Parse(
            "# start\n\nwait 1.5\n  dump first  \n\r\nexpect a shields >= 10\n",
            "play/x.play"
        );

        script.Problems.ToArray().Should().Equal(Array.Empty<string>());
        script.Steps.Select(s => s.Line).ToArray().Should().Equal(new[] { 3, 4, 6 });
        ((WaitStep)script.Steps[0]).Seconds.Should().Be(1.5);
        ((DumpStep)script.Steps[1]).Name.Should().Be("first");
        var expect = (ExpectStep)script.Steps[2];
        ((expect.Unit, expect.Field, expect.Op, expect.Number!.Value)).Should().Be(("a", "shields", ">=", 10.0));
    }

    [TestMethod]
    public void InputStepsParseToTheirRecords()
    {
        var script = PlayScript.Parse(
            string.Join(
                "\n",
                "select kbattle58",
                "attack enemy#2",
                "move 100 -250.5",
                "box 10 20 300 400",
                "box a b#2",
                "press Escape",
                "hold Left 1.5",
                "scroll up",
                "scroll down 3",
                "turn -40",
                "shot after",
                "shot close kbattle58",
                "shot closer enemy#2 3",
                "transport enemy#3"
            ),
            "x.play"
        );

        script.Problems.ToArray().Should().Equal(Array.Empty<string>());
        ((SelectStep)script.Steps[0]).Unit.Should().Be("kbattle58");
        ((AttackStep)script.Steps[1]).Unit.Should().Be("enemy#2");
        ((((MoveStep)script.Steps[2]).X, ((MoveStep)script.Steps[2]).Z)).Should().Be((100.0, -250.5));
        var rect = (BoxRectStep)script.Steps[3];
        ((rect.Left, rect.Top, rect.Right, rect.Bottom)).Should().Be((10f, 20f, 300f, 400f));
        ((BoxUnitsStep)script.Steps[4]).Units.ToArray().Should().Equal(new[] { "a", "b#2" });
        ((PressStep)script.Steps[5]).Key.Should().Be("Escape");
        var hold = (HoldStep)script.Steps[6];
        ((hold.Key, hold.Seconds)).Should().Be(("Left", 1.5));
        ((((ScrollStep)script.Steps[7]).Up, ((ScrollStep)script.Steps[7]).Count)).Should().Be((true, 1));
        ((((ScrollStep)script.Steps[8]).Up, ((ScrollStep)script.Steps[8]).Count)).Should().Be((false, 3));
        ((TurnStep)script.Steps[9]).Pixels.Should().Be(-40.0);
        var shot = (ShotStep)script.Steps[10];
        ((shot.Name, shot.Unit, shot.Scale)).Should().Be(("after", (string?)null, 1));
        var close = (ShotStep)script.Steps[11];
        ((close.Name, close.Unit, close.Scale)).Should().Be(("close", "kbattle58", 1));
        var closer = (ShotStep)script.Steps[12];
        ((closer.Name, closer.Unit, closer.Scale)).Should().Be(("closer", "enemy#2", 3));
        ((TransportStep)script.Steps[13]).Unit.Should().Be("enemy#3");
    }

    [TestMethod]
    public void ASpecialStepParsesWithItsKeyNumberAndAnOptionalTarget()
    {
        var script = PlayScript.Parse("special 4 enemy#2\nspecial 4\n", "x.play");

        script.Problems.ToArray().Should().Equal(Array.Empty<string>());
        var order = (SpecialStep)script.Steps[0];
        ((order.Slot, order.Unit)).Should().Be((4, "enemy#2"));
        var off = (SpecialStep)script.Steps[1];
        ((off.Slot, off.Unit)).Should().Be((4, (string?)null));
    }

    [TestMethod]
    public void HoverAndLeaveParseToTheirRecords()
    {
        var script = PlayScript.Parse("hover Vorcha6\nleave\n", "x.play");

        script.Problems.ToArray().Should().Equal(Array.Empty<string>());
        ((((HoverStep)script.Steps[0]).Unit, script.Steps[0].Line)).Should().Be(("Vorcha6", 1));
        ((LeaveStep)script.Steps[1]).Line.Should().Be(2);
    }

    [TestMethod]
    [DataRow("hover", "'hover' takes 1 argument, found 0")]
    [DataRow("hover a b", "'hover' takes 1 argument, found 2")]
    [DataRow("leave a", "'leave' takes 0 arguments, found 1")]
    [DataRow("select", "'select' takes 1 argument, found 0")]
    [DataRow("attack a b", "'attack' takes 1 argument, found 2")]
    [DataRow("transport", "'transport' takes 1 argument, found 0")]
    [DataRow("special", "'special' takes 1 or 2 arguments, found 0")]
    [DataRow("special 4 a b", "'special' takes 1 or 2 arguments, found 3")]
    [DataRow("special x", "'x' is not a special weapon key number from 1 to 6")]
    [DataRow("special 7 a", "'7' is not a special weapon key number from 1 to 6")]
    [DataRow("move 1", "'move' takes 2 arguments, found 1")]
    [DataRow("move 1 x", "'x' is not a number")]
    [DataRow("box", "'box' takes 4 numbers or one or more unit names, found 0 arguments")]
    [DataRow("box 1 2 3 x", "'x' is not a number")]
    [DataRow("box 1 2 3", "'box' takes 4 numbers or unit names, found 3 numbers")]
    [DataRow("box 1 2 3 4 5", "'box' takes 4 numbers or unit names, found 5 numbers")]
    [DataRow("press", "'press' takes 1 argument, found 0")]
    [DataRow("hold Left", "'hold' takes 2 arguments, found 1")]
    [DataRow("hold Left -1", "'-1' is not a number of seconds of zero or more")]
    [DataRow("scroll sideways", "'sideways' is not up or down")]
    [DataRow("scroll up 0", "'0' is not a whole number of one or more")]
    [DataRow("scroll", "'scroll' takes 1 or 2 arguments, found 0")]
    [DataRow("turn left", "'left' is not a number")]
    [DataRow("shot ../x", "'../x' is no file name")]
    [DataRow("shot", "'shot' takes 1 to 3 arguments, found 0")]
    [DataRow("shot x a 2 4", "'shot' takes 1 to 3 arguments, found 4")]
    [DataRow("shot x a 0", "'0' is not a whole number of one or more")]
    [DataRow("shot x a 1.5", "'1.5' is not a whole number of one or more")]
    public void AnUnreadableInputStepIsOneProblemNamingTheFileAndTheLine(string line, string reason)
    {
        var script = PlayScript.Parse($"wait 1\n{line}\n", "play/x.play");

        script.Steps.Count.Should().Be(1);
        script.Problems.ToArray().Should().Equal(new[] { $"play/x.play line 2: {reason}" });
    }

    [TestMethod]
    public void TheStemIsTheFileNameWithoutExtension() =>
        PlayScript.Parse("", "play/duel.play").Stem.Should().Be("duel");

    [TestMethod]
    [DataRow("jump 3", "unknown step 'jump'")]
    [DataRow("wait", "'wait' takes 1 argument, found 0")]
    [DataRow("dump a b", "'dump' takes 1 argument, found 2")]
    [DataRow("expect a shields >", "'expect' takes 4 arguments, found 3")]
    [DataRow("wait soon", "'soon' is not a number of seconds of zero or more")]
    [DataRow("wait -1", "'-1' is not a number of seconds of zero or more")]
    [DataRow("wait NaN", "'NaN' is not a number of seconds of zero or more")]
    [DataRow("dump ../x", "'../x' is no file name")]
    [DataRow("expect a hull > 1", "unknown field 'hull'")]
    [DataRow("expect a shields ~ 1", "unknown operator '~', use one of < <= = >= >")]
    [DataRow("expect a shields > many", "'many' is not a number")]
    [DataRow("expect a destroyed < true", "'destroyed' takes only '=', not '<'")]
    [DataRow("expect a destroyed = maybe", "'maybe' is not true or false")]
    [DataRow("expect a dying < true", "'dying' takes only '=', not '<'")]
    [DataRow("expect a dying = maybe", "'maybe' is not true or false")]
    [DataRow("expect a team < 1", "'team' takes only '=', not '<'")]
    [DataRow("expect a team = 1.5", "'1.5' is not an integer")]
    [DataRow("expect a team = red", "'red' is not an integer")]
    [DataRow("expect a race < borg", "'race' takes only '=', not '<'")]
    [DataRow("expect a move < open", "'move' takes only '=', not '<'")]
    [DataRow("expect a move = 100,200", "'100,200' is not open or none")]
    [DataRow("fast-forward a move = none", "'fast-forward' takes 'until <unit> <field> <op> <value> max <seconds>'")]
    [DataRow(
        "fast-forward until a move = none for 30",
        "'fast-forward' takes 'until <unit> <field> <op> <value> max <seconds>'"
    )]
    [DataRow("fast-forward until a move = none max 0", "'0' is not a number of seconds above zero and at most 3600")]
    [DataRow(
        "fast-forward until a move = none max soon",
        "'soon' is not a number of seconds above zero and at most 3600"
    )]
    [DataRow(
        "fast-forward until a move = none max 3600.5",
        "'3600.5' is not a number of seconds above zero and at most 3600"
    )]
    [DataRow("fast-forward until a hull > 1 max 5", "unknown field 'hull'")]
    public void AnUnreadableLineIsOneProblemNamingTheFileAndTheLine(string line, string reason)
    {
        var script = PlayScript.Parse($"wait 1\n{line}\n", "play/x.play");

        script.Steps.Count.Should().Be(1);
        script.Problems.ToArray().Should().Equal(new[] { $"play/x.play line 2: {reason}" });
    }

    [TestMethod]
    public void ADyingExpectationParsesLikeADestroyedOne()
    {
        var step = (ExpectStep)PlayScript.Parse("expect a dying = true", "x.play").Steps.Single();

        step.Field.Should().Be("dying");
        step.Value.Should().Be("true");
    }

    [TestMethod]
    public void AFastForwardStepHoldsItsConditionAsAnExpectationAndItsMostSeconds()
    {
        var step = (FastForwardStep)
            PlayScript.Parse("fast-forward until Mover move = none max 30", "x.play").Steps.Single();

        step.MaxSeconds.Should().Be(30);
        step.Until.Unit.Should().Be("Mover");
        step.Until.Field.Should().Be("move");
        step.Until.Value.Should().Be("none");
        step.Until.Line.Should().Be(1);
    }

    [TestMethod]
    [DataRow("expect a Engines <= 3", "Engines")]
    [DataRow("expect a lifesupport = 0", "LifeSupport")]
    public void ASystemNameIsAFieldWhateverItsCase(string line, string field)
    {
        var script = PlayScript.Parse(line, "x.play");

        ((ExpectStep)script.Steps.Single()).Field.Should().Be(field);
    }

    [TestMethod]
    public void AMissingScriptIsOneProblemNamingTheFile()
    {
        var script = PlayScript.Read(Path.Combine(Path.GetTempPath(), "no-such-dir", "gone.play"));

        script.Steps.Count.Should().Be(0);
        script.Problems.Count.Should().Be(1);
        script.Problems[0].Should().Contain("gone.play: script cannot be read");
    }

    [TestMethod]
    public void AScriptFileIsReadFromItsPath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.play");
        File.WriteAllText(path, "wait 2\n");
        try
        {
            ((WaitStep)PlayScript.Read(path).Steps.Single()).Seconds.Should().Be(2.0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow("dump", ".")]
    [DataRow("dump", "..")]
    [DataRow("dump", "a/b")]
    [DataRow("dump", "a\\b")]
    [DataRow("dump", "C:x")]
    [DataRow("dump", "a:b")]
    [DataRow("dump", ":")]
    [DataRow("shot", ".")]
    [DataRow("shot", "..")]
    [DataRow("shot", "a/b")]
    [DataRow("shot", "a\\b")]
    [DataRow("shot", "C:x")]
    [DataRow("shot", "a:b")]
    [DataRow("shot", ":")]
    [DataRow("dump", "NUL")]
    [DataRow("history", "..")]
    [DataRow("history", "a/b")]
    [DataRow("history", "nul.x")]
    [DataRow("shot", "con")]
    [DataRow("dump", "com1.x")]
    [DataRow("shot", "Aux.txt")]
    [DataRow("dump", "PRN")]
    [DataRow("shot", "LPT9")]
    [DataRow("dump", "nul.a.b")]
    [DataRow("dump", "COM¹")]
    [DataRow("shot", "lpt².png")]
    [DataRow("dump", "Com³")]
    [DataRow("dump", "CONIN$")]
    [DataRow("shot", "conout$.x")]
    public void ADumpHistoryOrShotNameThatIsNoPlainFileNameIsOneProblemAndTheNextLineStillParses(
        string step,
        string name
    )
    {
        var script = PlayScript.Parse($"{step} {name}\nwait 1\n", "play/x.play");

        script.Problems.ToArray().Should().Equal(new[] { $"play/x.play line 1: '{name}' is no file name" });
        script.Steps.Single().Line.Should().Be(2);
    }

    [TestMethod]
    [DataRow("console")]
    [DataRow("com10")]
    [DataRow("lpt0")]
    [DataRow("x.nul")]
    [DataRow("nulx.txt")]
    [DataRow("com⁴")]
    [DataRow("conin")]
    public void ADumpOrShotNameThatOnlyResemblesAReservedDeviceNameParses(string name)
    {
        var script = PlayScript.Parse($"dump {name}\nshot {name}\n", "play/x.play");

        script.Problems.Count.Should().Be(0, string.Join("; ", script.Problems));
    }

    [TestMethod]
    public void AScriptFileHoldingADriveRelativeDumpNameReadsAsOneProblemNamingTheLine()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.play");
        File.WriteAllText(path, "wait 1\ndump C:x\n");
        try
        {
            var script = PlayScript.Read(path);

            script.Problems.Count.Should().Be(1);
            script.Problems[0].Should().Contain($"{path} line 2: 'C:x' is no file name");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
