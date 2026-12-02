using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class InterfaceConfigTests
{
    static InterfaceConfig Read(string text, params (string Name, string Text)[] others)
    {
        var map = others.ToDictionary(o => o.Name, o => o.Text);

        return InterfaceConfig.Read("gui_x.cfg", text, n => map.GetValueOrDefault(n));
    }

    [TestMethod]
    public void ReadsTextAndNumberValuesIgnoringCommentsAndBlanks()
    {
        var c = Read("// head\n\nspeedCursor\t=\t\"standard\"\t// why\nbarColor = 1       0.6   .5\n");
        var e = c.Entries;
        e.Count.Should().Be(2);
        e[0].IsText.Should().BeTrue();
        e[0].Values.Should().Equal(new[] { "standard" });
        e[1].Values.Should().Equal(new[] { "1", "0.6", ".5" });
        e[1].Line.Should().Be(4);
        c.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void IncludeExpandsWhereItStandsAndEntriesNameTheirFile()
    {
        var c = Read("a = 1\n#include \"g.cfg\"\nc = 3\n", ("g.cfg", "b = 2\n"));
        c.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "a", "b", "c" });
        c.Entries[1].File.Should().Be("g.cfg");
    }

    [TestMethod]
    public void IncludeCycleAndMissingIncludeAreNotesAndTheRestLoads()
    {
        var c = Read(
            "#include \"a.cfg\"\n#include \"nope.cfg\"\nz = 1\n",
            ("a.cfg", "#include \"gui_x.cfg\"\n#include \"a.cfg\"\ny = 2\n"),
            ("gui_x.cfg", "q = 9\n")
        );
        (c.Entries.Any(e => e.Key == "z") && c.Entries.Any(e => e.Key == "y")).Should().BeTrue();
        c.Notes.Any(n => n.StartsWith("a.cfg:2:") && n.Contains("cycle")).Should().BeTrue(string.Join("|", c.Notes));
        c.Notes.Any(n => n.StartsWith("gui_x.cfg:2:") && n.Contains("nope.cfg"))
            .Should()
            .BeTrue(string.Join("|", c.Notes));
    }

    [TestMethod]
    public void UnrecognizedLinesAreNotesWithFileAndLineAndTheRestLoads()
    {
        var c = Read("a = 1\nthis is junk\nb = 1 x\nc = \"open\nd = 2\n");
        c.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "a", "d" });
        c.Notes.Count.Should().Be(3);
        c.Notes[0].Should().StartWith("gui_x.cfg:2:");
        c.Notes[1].Should().StartWith("gui_x.cfg:3:");
        c.Notes[2].Should().StartWith("gui_x.cfg:4:");
    }

    [TestMethod]
    public void ElementsSitAtTheirPositionsAndChildrenOffsetByTheirPanel()
    {
        var c = Read(
            """
            speedDefaultCursor = "c"
            speedPanelArea = 146 327 247 40
            speedSeparatorArea = 15 4 8 33
            speedSeparator = "speed_separator"
            otherPanelArea = 5 6 7 8
            stray = 1 2 3 4
            """
        );
        var panel = c.Elements.Single(e => e.Name == "speedPanelArea");
        ((panel.X, panel.Y, panel.Width, panel.Height)).Should().Be((146f, 327f, 247f, 40f));
        panel.IsPanel.Should().BeTrue();
        var sep = c.Elements.Single(e => e.Name == "speedSeparatorArea");
        ((sep.X, sep.Y, sep.Width, sep.Height)).Should().Be((161f, 331f, 8f, 33f));
        sep.Sprite.Should().Be("speed_separator");
        var other = c.Elements.Single(e => e.Name == "otherPanelArea");
        ((other.X, other.Y)).Should().Be((5f, 6f));
        other.IsPanel.Should().BeFalse();
    }

    [TestMethod]
    public void BackgroundPanelPiecesNameTheirSpriteAndSitInThePanel()
    {
        var c = Read(
            """
            speedDefaultCursor = "c"
            speedPanelArea = 100 200 247 40
            speedBackgroundPanel = "speed_panel"
            speedBackgroundPanelSize = 2
            speedBackgroundPanel_0 = 0 0 128 40
            speedBackgroundPanel_1 = 128 0 119 40
            """
        );
        var pieces = c
            .Elements.Where(e => e.Sprite != null && e.Sprite.StartsWith("speed_panel."))
            .OrderBy(e => e.Sprite)
            .ToList();
        pieces.Count.Should().Be(2);
        pieces[1].Sprite.Should().Be("speed_panel.1");
        ((pieces[1].X, pieces[1].Y, pieces[1].Width, pieces[1].Height)).Should().Be((228f, 200f, 119f, 40f));
    }

    [TestMethod]
    public void IncludeOfAFileAlreadyReadIsANoteNotACycle()
    {
        var c = Read("#include \"g.cfg\"\n#include \"g.cfg\"\n", ("g.cfg", "b = 2\n"));
        c.Entries.Count.Should().Be(1);
        var note = c.Notes.Single();
        note.Should().StartWith("gui_x.cfg:2:");
        note.Should().Contain("already read");
    }

    [TestMethod]
    public void APanelPieceWithoutFourNumbersIsANote()
    {
        var c = Read(
            "speedDefaultCursor = \"c\"\nspeedPanelArea = 1 2 3 4\nspeedBackgroundPanel = \"p\"\nspeedBackgroundPanel_0 = 0 0 5\n"
        );
        c.Elements.Any(e => e.Sprite == "p.0").Should().BeFalse();
        c.Notes.Single().Should().StartWith("gui_x.cfg:4:");
    }

    [TestMethod]
    public void NonFiniteNumbersAreNotNumbers()
    {
        var c = Read("a = NaN\nb = Infinity 1\nc = 2\n");
        c.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "c" });
        c.Notes.Count.Should().Be(2);
    }

    [TestMethod]
    public void AnAreaWithoutFourNumbersIsANote()
    {
        var c = Read("aArea = 1 2 3\n");
        c.Elements.Count.Should().Be(0);
        c.Notes.Single().StartsWith("gui_x.cfg:1:").Should().BeTrue();
    }
}
