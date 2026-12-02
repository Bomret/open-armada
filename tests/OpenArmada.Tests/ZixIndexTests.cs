using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class ZixIndexTests
{
    // Built in code (INV-0001); same layout as startrek.zix: count, volume section, DIR section, entries.
    const string Text =
        "000003\r\n0 d:\\x x 'Disc\r\n----\r\nDIR: assets.zfs\r\nDIR: sounds\\music\r\n----\r\n1 A.ODF\r\n2 song.wav\r\n";

    [TestMethod]
    public void ParsesDirsInOrderAndEntriesAgainstThem()
    {
        var zix = ZixIndex.Parse(Text);
        zix.Dirs.ToArray().Should().Equal(new[] { "assets.zfs", "sounds\\music" });
        zix.Entries["a.odf"].Should().Be(1);
        zix.Entries["SONG.WAV"].Should().Be(2);
        zix.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void CommentsAndBlankLinesAreIgnored()
    {
        var zix = ZixIndex.Parse("1\n-\n-\n\n# note\n  1 a.odf # trailing\n".Replace("-\n-", "-\nDIR: d\n-"));
        zix.Entries["a.odf"].Should().Be(1);
    }

    [TestMethod]
    public void EntryWithUnknownDirIsReportedAndOthersLoad()
    {
        var zix = ZixIndex.Parse(Text + "7 lost.odf\n3 zero.odf\n0 z.odf\nx y\n");
        zix.Entries.ContainsKey("lost.odf").Should().BeFalse();
        zix.Faults.Count.Should().Be(4);
        zix.Faults[0].Should().Contain("lost.odf");
        zix.Entries["song.wav"].Should().Be(2);
    }

    [TestMethod]
    public void LongNameIsKeptWhole()
    {
        // The stock index has a line whose name runs on past the 16 characters of an archive entry.
        var zix = ZixIndex.Parse(Text + "1 testobjectives.tôJ\n");
        zix.Entries["testobjectives.tôJ"].Should().Be(1);
        ZixIndex.MemberKey("testobjectives.tôJ").Should().Be("testobjectives.t");
    }

    [TestMethod]
    public void HeaderWithoutCountLineIsUnreadable() =>
        FluentActions
            .Invoking(() => ZixIndex.Parse("-\nDIR: d\n-\n1 a.odf\n"))
            .Should()
            .ThrowExactly<InvalidDataException>();

    [TestMethod]
    public void NonDirPathLineIsReportedAndKeepsItsSlot()
    {
        var zix = ZixIndex.Parse("1\n-\nCD0 \\disc\nDIR: d\n-\n2 a.odf\n");
        zix.Faults.Count.Should().Be(1);
        zix.Entries["a.odf"].Should().Be(2);
        zix.Dirs[0].Should().BeNull();
    }

    [TestMethod]
    public void MissingSectionsAreUnreadable() =>
        FluentActions.Invoking(() => ZixIndex.Parse("1\n0 d:\\x x\n")).Should().ThrowExactly<InvalidDataException>();

    [TestMethod]
    public void AnUnclosedDirSectionIsUnreadableAndNamesTheSection()
    {
        var e = FluentActions
            .Invoking(() => ZixIndex.Parse("1\n-\nDIR: d\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Be("index section 2 is not closed by a '-' line");
    }

    [TestMethod]
    public void ANameListedTwiceResolvesToTheFirstLinesDir()
    {
        var zix = ZixIndex.Parse(Text + "2 a.odf\n2 B.ODF\n1 b.odf\n");
        zix.Entries["a.odf"].Should().Be(1);
        zix.TryGetDir("A.ODF", out var a).Should().BeTrue();
        a.Should().Be(1);
        zix.TryGetDir("b.odf", out var b).Should().BeTrue();
        b.Should().Be(2);
        zix.Faults.Count.Should().Be(0);
    }
}
