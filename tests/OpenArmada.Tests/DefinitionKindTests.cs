using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;

namespace OpenArmada.Tests;

[TestClass]
public class DefinitionKindTests
{
    readonly ResolvedDefinitionTests defs = new();

    [TestCleanup]
    public void CleanUp() => defs.CleanUp();

    [TestMethod]
    public void CheckFailsForADefinitionWithAnUnreadableIncludeButNotAMissingOne()
    {
        var install = defs.Install(
            new[] { ("a.odf", "#include \"gone.odf\""), ("b.odf", "x = 1"), ("c.odf", "#include \"c.odf\"") }
        );
        new DefinitionKind().Check(install, "a.odf").Count.Should().Be(0);
        new DefinitionKind().Check(install, "b.odf").Count.Should().Be(0);
        var e = FluentActions
            .Invoking(() => new DefinitionKind().Check(install, "c.odf"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("cycle");
    }

    [TestMethod]
    public void CheckNotesAnUnrecognizedLineWithoutFailing()
    {
        var notes = new DefinitionKind().Check(defs.Install(new[] { ("a.odf", "x = 1\r\nwhat is this") }), "a.odf");
        notes.Count.Should().Be(1);
        notes[0].Should().Contain("line 2");
    }

    [TestMethod]
    public void PreviewMarksOwnInheritedAndOverriddenValues()
    {
        var install = defs.Install(
            new[]
            {
                ("p.odf", "speed = 5\r\nhull = 1"),
                ("c.odf", "#include \"p.odf\"\r\nname = \"K\u0092s ship\"\r\nlist = \"a b\" c"),
            },
            ("p.odf", "speed = 9")
        );
        var text = DefinitionText.Format(ResolvedDefinition.Resolve(install, "c.odf"));
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        lines.Should().Contain("name = \"K’s ship\"    [own]");
        lines.Should().Contain("list = \"a b\" c    [own]");
        lines.Should().Contain("speed = 9    [overridden by the override layer, p.odf]");
        lines.Any(l => l.StartsWith("hull")).Should().BeFalse("the override replaces p.odf whole");
    }

    [TestMethod]
    public void PreviewMarksInheritedWithItsSourceAndListsProblems()
    {
        var install = defs.Install(
            new[] { ("p.odf", "speed = 5"), ("c.odf", "#include \"p.odf\"\r\n#include \"gone.odf\"") }
        );
        var text = DefinitionText.Format(ResolvedDefinition.Resolve(install, "c.odf"));
        text.Should().Contain("speed = 5    [inherited from p.odf]");
        text.Should().Contain("gone.odf");
    }

    [TestMethod]
    public void FailuresAreTheRemarksOfAChainFaultAndTheOtherRemarksStayNotes()
    {
        var install = defs.Install(
            new[]
            {
                ("p.odf", "speed = 5\r\nwhat is this\r\n#include \"c.odf\""),
                ("c.odf", "#include \"p.odf\"\r\n#include \"gone.odf\""),
            }
        );
        var def = ResolvedDefinition.Resolve(install, "c.odf");

        var failures = DefinitionText.Failures(def);
        var notes = DefinitionText.Notes(def);

        failures.Should().Equal(def.Failures.Select(f => "problem: " + f));
        failures.Should().ContainSingle(f => f.Contains("cycle"));
        notes.Should().Contain(n => n.StartsWith("problem: ") && n.Contains("gone.odf"));
        notes.Should().Contain(n => n.StartsWith("note: "));
        failures.Concat(notes).Should().BeEquivalentTo(DefinitionText.Remarks(def));
    }

    [TestMethod]
    public void RemarksListEachProblemAndNoteTheTextShows()
    {
        var install = defs.Install(
            new[] { ("p.odf", "speed = 5\r\nwhat is this"), ("c.odf", "#include \"p.odf\"\r\n#include \"gone.odf\"") }
        );
        var def = ResolvedDefinition.Resolve(install, "c.odf");
        var remarks = DefinitionText.Remarks(def);
        remarks.Count.Should().Be(def.Problems.Count + def.Notes.Count);
        (remarks.Count >= 2).Should().BeTrue();
        remarks.Any(r => r.StartsWith("problem: ") && r.Contains("gone.odf")).Should().BeTrue();
        foreach (var remark in remarks)
        {
            DefinitionText.Format(def).Should().Contain(remark);
        }
    }
}
