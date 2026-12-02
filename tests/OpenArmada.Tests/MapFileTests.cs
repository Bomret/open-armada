using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class MapFileTests
{
    [TestMethod]
    public void ReadsFlatKeyBindings()
    {
        var m = MapFile.Read("Gamekey.map", "# c\n\nSAVE_GAME\t\t\tCTRL+S\n");
        var e = m.Entries.Single();
        ((e.Section, e.Sign, e.Key, e.Value, e.Line)).Should().Be(("", "", "SAVE_GAME", "CTRL+S", 3));
    }

    [TestMethod]
    public void ReadsInputBlocksWithSigns()
    {
        var m = MapFile.Read("Input.map", "chat {\n\t+ keyboard\tEnter\n\t- keyboard \tControl\n}\n");
        m.Entries.Count.Should().Be(2);
        ((m.Entries[1].Section, m.Entries[1].Sign, m.Entries[1].Key, m.Entries[1].Value))
            .Should()
            .Be(("chat", "-", "keyboard", "Control"));
    }

    [TestMethod]
    public void ReadsLabelsWithoutTheirBraces()
    {
        var m = MapFile.Read("label.map", "multi {\n\t+ insert_CD\t\t{Please insert Armada CD}\n}\n");
        m.Entries.Single().Value.Should().Be("Please insert Armada CD");
    }

    [TestMethod]
    public void UnrecognizedLinesAreNotesWithFileAndLineAndTheRestLoads()
    {
        var m = MapFile.Read("x.map", "a {\n\t+ k v\n\tjunk\n}\n}\nb {\n\t+ k2 v2\n");
        m.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "k", "k2" });
        m.Notes.Any(n => n.StartsWith("x.map:3:")).Should().BeTrue(string.Join("|", m.Notes));
        m.Notes.Any(n => n.StartsWith("x.map:5:")).Should().BeTrue(string.Join("|", m.Notes));
        m.Notes.Any(n => n.StartsWith("x.map:6:") && n.Contains("not closed"))
            .Should()
            .BeTrue(string.Join("|", m.Notes));
    }

    [TestMethod]
    public void ASignLineOutsideABlockIsANote()
    {
        var m = MapFile.Read("x.map", "+ k v\n");
        m.Entries.Count.Should().Be(0);
        m.Notes.Count.Should().Be(1);
    }
}
